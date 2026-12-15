"""Resolve SS13 type paths to Klovnstation 14 prototypes.

Resolution order for every type path:

1. hand-written rules from ``data/mappings.yml`` (longest prefix wins),
2. the persistent learned cache (filled by earlier conversions),
3. the local LLM, when enabled and reachable,
4. a conservative default (space for turfs, dropped for objects).

Only prototype ids that exist in the current repository catalogue are accepted.
"""

from __future__ import annotations

import json
import re
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any, Iterable

import yaml

from .catalog import Catalog, EntityProto, TileProto
from .dm import DmIndex, ResolvedDmType
from .dmm import DmmAtom, DmmMap
from .llm import LlmClient, LlmError
from .util import is_typepath, parse_dir, strip_dm_string, typepath_kind


@dataclass
class RuleVariant:
    contains: tuple[str, ...] = ()
    equals: str | None = None
    proto: str | None = None
    tile: str | None = None
    entity: str | None = None
    drop: bool = False
    rot: bool | None = None


@dataclass
class Rule:
    match: str
    proto: str | None = None
    tile: str | None = None
    entity: str | None = None
    drop: bool = False
    rot: bool | None = None
    note: str = ""
    variants: list[RuleVariant] = field(default_factory=list)

    def applies(self, typepath: str) -> bool:
        return typepath == self.match or typepath.startswith(self.match + "/")

    def variant_for(self, typepath: str) -> RuleVariant | None:
        lowered = typepath.lower()
        for variant in self.variants:
            if variant.equals is not None and typepath != variant.equals:
                continue
            if variant.contains and not any(needle in lowered for needle in variant.contains):
                continue
            return variant
        return None


@dataclass
class RuleSet:
    tiles: list[Rule] = field(default_factory=list)
    objects: list[Rule] = field(default_factory=list)
    source: str = ""

    def __post_init__(self) -> None:
        # Longest prefix first so /obj/machinery/light/floor beats
        # /obj/machinery/light without relying on file order.
        self.tiles.sort(key=lambda rule: len(rule.match), reverse=True)
        self.objects.sort(key=lambda rule: len(rule.match), reverse=True)

    @staticmethod
    def _from_entry(entry: dict[str, Any], *, kind: str) -> Rule:
        match = entry.get("match")
        if not isinstance(match, str) or not match.startswith("/"):
            raise ValueError(f"{kind} rule without a valid 'match': {entry!r}")
        variants: list[RuleVariant] = []
        for raw_variant in entry.get("variants") or []:
            if not isinstance(raw_variant, dict):
                continue
            contains = raw_variant.get("contains") or []
            if isinstance(contains, str):
                contains = [contains]
            contains = tuple(str(value).lower() for value in contains)
            variants.append(
                RuleVariant(
                    contains=contains,
                    equals=raw_variant.get("equals"),
                    proto=raw_variant.get("proto"),
                    tile=raw_variant.get("tile"),
                    entity=raw_variant.get("entity"),
                    drop=bool(raw_variant.get("drop", False)),
                    rot=raw_variant.get("rot"),
                )
            )
        return Rule(
            match=match,
            proto=entry.get("proto"),
            tile=entry.get("tile"),
            entity=entry.get("entity"),
            drop=bool(entry.get("drop", False)),
            rot=entry.get("rot"),
            note=str(entry.get("note", "")),
            variants=variants,
        )

    @classmethod
    def load(cls, path: str | Path) -> "RuleSet":
        path = Path(path)
        if not path.exists():
            raise FileNotFoundError(f"mapping rules not found: {path}")
        with path.open("r", encoding="utf-8-sig") as handle:
            data = yaml.safe_load(handle) or {}
        if not isinstance(data, dict):
            raise ValueError(f"{path}: expected a mapping at the top level")
        tile_rules = [cls._from_entry(entry, kind="tile") for entry in data.get("tiles") or []]
        object_rules = [
            cls._from_entry(entry, kind="object") for entry in data.get("objects") or []
        ]
        return cls(tiles=tile_rules, objects=object_rules, source=str(path))

    def find_tile(self, typepath: str) -> Rule | None:
        for rule in self.tiles:
            if rule.applies(typepath):
                return rule
        return None

    def find_object(self, typepath: str) -> Rule | None:
        for rule in self.objects:
            if rule.applies(typepath):
                return rule
        return None


@dataclass
class TurfTarget:
    typepath: str
    tile: str
    entity: str | None = None
    entity_rotatable: bool = False
    source: str = "default"
    note: str = ""


@dataclass
class ObjectTarget:
    typepath: str
    proto: str | None
    source: str = "unmapped"
    rotatable: bool = True
    floor: str | None = None
    note: str = ""


@dataclass
class UnknownType:
    typepath: str
    kind: str
    count: int = 1
    name: str = ""
    reason: str = ""


@dataclass
class MappingPlan:
    turfs: dict[str, TurfTarget] = field(default_factory=dict)
    objects: dict[str, ObjectTarget] = field(default_factory=dict)
    unknown: dict[str, UnknownType] = field(default_factory=dict)
    llm_requests: int = 0
    llm_prompt_tokens: int = 0
    llm_completion_tokens: int = 0
    learned_updated: int = 0


@dataclass
class _Sample:
    atom: DmmAtom
    dm_type: ResolvedDmType
    count: int = 1

    @property
    def name(self) -> str:
        return strip_dm_string(self.atom.vars.get("name")) or self.dm_type.name


def _sample_info(atom: DmmAtom, dm_type: ResolvedDmType) -> dict[str, Any]:
    name = strip_dm_string(atom.vars.get("name")) or dm_type.name
    description = strip_dm_string(atom.vars.get("desc")) or dm_type.desc
    icon_state = strip_dm_string(atom.vars.get("icon_state")) or dm_type.icon_state
    variables: dict[str, str] = {}
    for key in ("dir", "pixel_x", "pixel_y", "anchored", "density", "opacity"):
        raw = atom.vars.get(key, dm_type.vars.get(key))
        if raw is None:
            continue
        variables[key] = str(raw)
    return {
        "name": name,
        "description": description,
        "icon_state": icon_state,
        "variables": variables,
    }


class LearnedCache:
    """Persistent type path -> prototype answers.

    Rules always win; the cache only answers paths the curated rules do not
    cover, so edits to ``mappings.yml`` immediately take effect.
    """

    def __init__(self, path: str | Path | None, *, enabled: bool = True):
        self.path = Path(path) if path is not None else None
        self.enabled = enabled and self.path is not None
        self.objects: dict[str, dict[str, Any]] = {}
        self.tiles: dict[str, dict[str, Any]] = {}
        self._dirty = False
        if self.enabled and self.path is not None and self.path.exists():
            self._load()

    def _load(self) -> None:
        assert self.path is not None
        try:
            with self.path.open("r", encoding="utf-8-sig") as handle:
                data = yaml.safe_load(handle) or {}
        except (OSError, ValueError):
            return
        if not isinstance(data, dict):
            return
        for section in ("objects", "tiles"):
            values = data.get(section) or {}
            if not isinstance(values, dict):
                continue
            target = self.objects if section == "objects" else self.tiles
            for typepath, entry in values.items():
                if not isinstance(typepath, str) or not typepath.startswith("/"):
                    continue
                if isinstance(entry, str):
                    target[typepath] = {"proto": entry}
                elif isinstance(entry, dict):
                    target[typepath] = dict(entry)

    def get_object(self, typepath: str) -> dict[str, Any] | None:
        if not self.enabled:
            return None
        return self.objects.get(typepath)

    def get_tile(self, typepath: str) -> dict[str, Any] | None:
        if not self.enabled:
            return None
        return self.tiles.get(typepath)

    def set_object(self, typepath: str, entry: dict[str, Any]) -> None:
        if not self.enabled:
            return
        if self.objects.get(typepath) == entry:
            return
        self.objects[typepath] = entry
        self._dirty = True

    def set_tile(self, typepath: str, entry: dict[str, Any]) -> None:
        if not self.enabled:
            return
        if self.tiles.get(typepath) == entry:
            return
        self.tiles[typepath] = entry
        self._dirty = True

    def save(self) -> bool:
        if not self.enabled or not self._dirty or self.path is None:
            return False
        payload = {
            "objects": dict(sorted(self.objects.items())),
            "tiles": dict(sorted(self.tiles.items())),
        }
        self.path.parent.mkdir(parents=True, exist_ok=True)
        self.path.write_text(
            yaml.safe_dump(payload, sort_keys=False, allow_unicode=True, width=1000),
            encoding="utf-8",
        )
        self._dirty = False
        return True


class MappingResolver:
    def __init__(
        self,
        catalog: Catalog,
        dm_index: DmIndex,
        rules: RuleSet,
        *,
        learned: LearnedCache | None = None,
        llm: LlmClient | None = None,
        relearn: bool = False,
        candidate_limit: int = 20,
        batch_size: int = 16,
        on_progress=None,
    ):
        self.catalog = catalog
        self.dm_index = dm_index
        self.rules = rules
        self.learned = learned or LearnedCache(None, enabled=False)
        self.llm = llm
        self.relearn = relearn
        self.candidate_limit = candidate_limit
        self.batch_size = batch_size
        self.on_progress = on_progress
        self.plan = MappingPlan()

    # ------------------------------------------------------------------
    # Validation
    # ------------------------------------------------------------------

    def _valid_entity(self, proto: str | None) -> bool:
        if not proto:
            return False
        entity: EntityProto | None = self.catalog.entities.get(proto)
        return entity is not None and not entity.abstract and entity.save

    def _valid_tile(self, proto: str | None) -> bool:
        if not proto:
            return False
        return proto in self.catalog.tiles

    # ------------------------------------------------------------------
    # Rules
    # ------------------------------------------------------------------

    def _turf_from_rule(self, typepath: str, rule: Rule) -> TurfTarget | None:
        tile = rule.tile
        entity = rule.entity
        source = f"rule:{rule.match}"
        note = rule.note
        variant = rule.variant_for(typepath)
        if variant is not None:
            if variant.drop:
                return None
            tile = variant.tile if variant.tile is not None else tile
            entity = variant.entity if variant.entity is not None else entity
            note = note or rule.note
        if not tile:
            return None
        if not self._valid_tile(tile):
            self._note_unknown(typepath, "tile", f"rule targets unknown tile {tile}")
            return None
        if entity is not None and not self._valid_entity(entity):
            self._note_unknown(typepath, "tile", f"rule targets unknown entity {entity}")
            entity = None
        return TurfTarget(
            typepath=typepath,
            tile=tile,
            entity=entity,
            entity_rotatable=False,
            source=source,
            note=note,
        )

    def _object_from_rule(self, typepath: str, rule: Rule) -> ObjectTarget | None:
        proto = rule.proto
        tile = rule.tile
        drop = rule.drop
        rot = rule.rot
        variant = rule.variant_for(typepath)
        if variant is not None:
            if variant.proto is not None:
                proto = variant.proto
            if variant.tile is not None:
                tile = variant.tile
            if variant.drop:
                drop = True
            if variant.rot is not None:
                rot = variant.rot
        if drop and proto is None and tile is None:
            return ObjectTarget(
                typepath=typepath,
                proto=None,
                source=f"rule:{rule.match}",
                note=rule.note or "dropped by rule",
            )
        if proto is not None and not self._valid_entity(proto):
            self._note_unknown(typepath, "object", f"rule targets unknown entity {proto}")
            return None
        if tile is not None and not self._valid_tile(tile):
            self._note_unknown(typepath, "object", f"rule targets unknown tile {tile}")
            tile = None
        if proto is None and tile is None:
            return None
        return ObjectTarget(
            typepath=typepath,
            proto=proto,
            source=f"rule:{rule.match}",
            rotatable=rot if rot is not None else True,
            floor=tile,
            note=rule.note,
        )

    # ------------------------------------------------------------------
    # Defaults and learned answers
    # ------------------------------------------------------------------

    def _default_turf(self, typepath: str) -> TurfTarget:
        if typepath.startswith("/turf/closed"):
            return TurfTarget(
                typepath=typepath,
                tile="Plating" if self._valid_tile("Plating") else "Space",
                entity="WallSolid" if self._valid_entity("WallSolid") else None,
                source="default",
                note="unknown closed turf: plating + solid wall",
            )
        if typepath.startswith("/turf/open/space") or typepath.startswith("/turf/open/openspace"):
            return TurfTarget(typepath=typepath, tile="Space", source="default")
        return TurfTarget(
            typepath=typepath,
            tile="Plating" if self._valid_tile("Plating") else "Space",
            source="default",
            note="unknown open turf: plating",
        )

    def _turf_from_learned(self, typepath: str, entry: dict[str, Any]) -> TurfTarget | None:
        tile = entry.get("tile") or entry.get("proto")
        if not isinstance(tile, str) or not self._valid_tile(tile):
            return None
        entity = entry.get("entity")
        if isinstance(entity, str) and not self._valid_entity(entity):
            entity = None
        return TurfTarget(
            typepath=typepath,
            tile=tile,
            entity=entity if isinstance(entity, str) else None,
            source="learned",
            note=str(entry.get("note", "")),
        )

    def _object_from_learned(self, typepath: str, entry: dict[str, Any]) -> ObjectTarget | None:
        if entry.get("drop") is True:
            return ObjectTarget(
                typepath=typepath,
                proto=None,
                source="learned",
                note=str(entry.get("note", "dropped by learned answer")),
            )
        proto = entry.get("proto")
        if not isinstance(proto, str) or not self._valid_entity(proto):
            return None
        floor = entry.get("tile")
        if isinstance(floor, str) and not self._valid_tile(floor):
            floor = None
        rot = entry.get("rot")
        return ObjectTarget(
            typepath=typepath,
            proto=proto,
            source="learned",
            rotatable=rot if isinstance(rot, bool) else True,
            floor=floor if isinstance(floor, str) else None,
            note=str(entry.get("note", "")),
        )

    # ------------------------------------------------------------------
    # Public resolution
    # ------------------------------------------------------------------

    def _note_unknown(self, typepath: str, kind: str, reason: str) -> None:
        existing = self.plan.unknown.get(typepath)
        if existing is None:
            self.plan.unknown[typepath] = UnknownType(
                typepath=typepath,
                kind=kind,
                reason=reason,
            )
        elif reason:
            # A later reason (an invalid LLM answer) is more specific than the
            # initial "no matching rule".
            existing.reason = reason

    def resolve_turf(self, typepath: str) -> TurfTarget:
        cached = self.plan.turfs.get(typepath)
        if cached is not None:
            return cached
        target: TurfTarget | None = None
        rule = self.rules.find_tile(typepath)
        if rule is not None:
            target = self._turf_from_rule(typepath, rule)
        if target is None:
            entry = self.learned.get_tile(typepath)
            if entry is not None:
                target = self._turf_from_learned(typepath, entry)
        if target is None:
            target = self._default_turf(typepath)
            if rule is None and not typepath.startswith("/turf/closed"):
                self._note_unknown(typepath, "tile", "no matching tile rule")
        self.plan.turfs[typepath] = target
        return target

    def resolve_object(self, typepath: str) -> ObjectTarget:
        cached = self.plan.objects.get(typepath)
        if cached is not None:
            return cached
        target: ObjectTarget | None = None
        rule = self.rules.find_object(typepath)
        if rule is not None:
            target = self._object_from_rule(typepath, rule)
        if target is None:
            entry = self.learned.get_object(typepath)
            if entry is not None:
                target = self._object_from_learned(typepath, entry)
        if target is None:
            target = ObjectTarget(typepath=typepath, proto=None, source="unmapped")
            self._note_unknown(typepath, "object", "no matching rule")
        self.plan.objects[typepath] = target
        return target

    # ------------------------------------------------------------------
    # Batch planning (LLM)
    # ------------------------------------------------------------------

    def plan_map(self, dmm: DmmMap) -> MappingPlan:
        turf_samples: dict[str, _Sample] = {}
        object_samples: dict[str, _Sample] = {}

        for cell in dmm.cells.values():
            for atom in cell.atoms:
                if not is_typepath(atom.typepath):
                    continue
                kind = typepath_kind(atom.typepath)
                if kind == "area":
                    continue
                dm_type = self.dm_index.resolve(atom.typepath)
                bucket = turf_samples if kind == "turf" else object_samples
                existing = bucket.get(atom.typepath)
                if existing is not None:
                    existing.count += 1
                else:
                    bucket[atom.typepath] = _Sample(atom, dm_type, 1)

        for typepath in turf_samples:
            target = self.resolve_turf(typepath)
            if target.source == "default":
                self.plan.unknown.setdefault(
                    typepath,
                    UnknownType(
                        typepath=typepath,
                        kind="tile",
                        count=turf_samples[typepath].count,
                        name=turf_samples[typepath].dm_type.name,
                        reason="default turf mapping",
                    ),
                )

        pending: list[tuple[str, _Sample]] = []
        for typepath, sample in object_samples.items():
            target = self.resolve_object(typepath)
            if target.source == "unmapped":
                pending.append((typepath, sample))

        if pending and self.llm is not None:
            self._ask_llm(pending)

        for typepath, unknown in self.plan.unknown.items():
            sample = object_samples.get(typepath) or turf_samples.get(typepath)
            if sample is not None:
                unknown.count = sample.count
                unknown.name = sample.name
        return self.plan

    def _ask_llm(self, pending: list[tuple[str, _Sample]]) -> None:
        assert self.llm is not None
        questions: list[dict[str, Any]] = []
        for typepath, sample in pending:
            info = _sample_info(sample.atom, sample.dm_type)
            candidates: list[str] = []
            for candidate in self.catalog.find_entity_candidates(
                typepath,
                name=info["name"],
                description=info["description"],
                icon_state=info["icon_state"],
                limit=self.candidate_limit,
            ):
                proto = self.catalog.entities.get(candidate)
                if proto is not None:
                    candidates.append(f"{candidate}|{proto.display_name}")
            questions.append(
                {
                    "typepath": typepath,
                    "name": info["name"],
                    "description": info["description"][:240],
                    "icon_state": info["icon_state"],
                    "variables": info["variables"],
                    "candidates": candidates,
                }
            )

        total = len(questions)
        for start in range(0, total, self.batch_size):
            batch = questions[start : start + self.batch_size]
            if self.on_progress is not None:
                self.on_progress(start + 1, min(total, start + len(batch)), total)
            try:
                answers, usage = self.llm.map_objects(batch)
                self.plan.llm_requests += 1
                self.plan.llm_prompt_tokens += usage.get("prompt_tokens", 0)
                self.plan.llm_completion_tokens += usage.get("completion_tokens", 0)
            except LlmError as error:
                for question in batch:
                    self._note_unknown(question["typepath"], "object", f"LLM error: {error}")
                continue
            for question in batch:
                typepath = question["typepath"]
                answer = answers.get(typepath)
                if answer is None:
                    self._note_unknown(typepath, "object", "LLM returned no answer")
                    continue
                proto = answer.get("proto")
                confidence = answer.get("confidence")
                if isinstance(proto, str) and not self._valid_entity(proto):
                    # Models sometimes echo the candidate's "Id|Display name".
                    for separator in ("|", ":"):
                        candidate = proto.split(separator, 1)[0].strip()
                        if self._valid_entity(candidate):
                            proto = candidate
                            break
                if proto is None:
                    self.learned.set_object(
                        typepath,
                        {
                            "drop": True,
                            "source": "llm",
                            "note": answer.get("reason", "LLM: no equivalent"),
                        },
                    )
                    self.plan.learned_updated += 1
                    self.plan.objects[typepath] = ObjectTarget(
                        typepath=typepath,
                        proto=None,
                        source="llm:drop",
                        note=answer.get("reason", ""),
                    )
                    self.plan.unknown.pop(typepath, None)
                    continue
                if not self._valid_entity(proto):
                    self._note_unknown(typepath, "object", f"LLM suggested unknown entity {proto!r}")
                    continue
                learned_entry: dict[str, Any] = {
                    "proto": proto,
                    "source": "llm",
                }
                if isinstance(confidence, (int, float)):
                    learned_entry["confidence"] = round(float(confidence), 3)
                if answer.get("reason"):
                    learned_entry["note"] = str(answer["reason"])[:200]
                self.learned.set_object(typepath, learned_entry)
                self.plan.learned_updated += 1
                self.plan.objects[typepath] = ObjectTarget(
                    typepath=typepath,
                    proto=proto,
                    source="llm",
                    note=str(answer.get("reason", "")),
                )
                self.plan.unknown.pop(typepath, None)

    # ------------------------------------------------------------------
    # Rotation
    # ------------------------------------------------------------------

    def rotation_for(self, atom: DmmAtom, target: ObjectTarget) -> float | None:
        if not target.rotatable:
            return None
        if "rot" in atom.vars:
            raw = atom.vars["rot"]
            try:
                return float(raw)
            except (TypeError, ValueError):
                pass
        direction = parse_dir(atom.vars.get("dir"))
        if direction is None:
            direction = direction_from_path(atom.typepath)
        if direction is None:
            direction = self.dm_index.resolve(atom.typepath).dir
        return _dir_to_rotation(direction)


_DIRECTION_WORDS = {
    "north": 1,
    "south": 2,
    "east": 4,
    "west": 8,
    "northeast": 5,
    "southeast": 6,
    "southwest": 10,
    "northwest": 9,
}
_DIRECTION_SUFFIX_RE = re.compile(
    r"/directional/(north|south|east|west|northeast|southeast|southwest|northwest)(?:/|$)",
    re.IGNORECASE,
)


def direction_from_path(typepath: str) -> int | None:
    """Read the direction encoded in tg's ``/directional/<dir>`` helper types."""
    match = _DIRECTION_SUFFIX_RE.search(typepath)
    if match is None:
        return None
    return _DIRECTION_WORDS.get(match.group(1).lower())


def _dir_to_rotation(direction: int) -> float | None:
    base = direction & (1 | 2 | 4 | 8)
    mapping = {
        2: 0.0,
        4: 90.0,
        1: 180.0,
        8: 270.0,
        6: 45.0,
        10: 315.0,
        5: 135.0,
        9: 225.0,
    }
    return mapping.get(base)


def parse_mapping_report(plan: MappingPlan) -> dict[str, Any]:
    return {
        "unknown": [
            {
                "typepath": unknown.typepath,
                "kind": unknown.kind,
                "count": unknown.count,
                "name": unknown.name,
                "reason": unknown.reason,
            }
            for unknown in sorted(
                plan.unknown.values(), key=lambda item: (-item.count, item.typepath)
            )
        ],
        "llm": {
            "requests": plan.llm_requests,
            "prompt_tokens": plan.llm_prompt_tokens,
            "completion_tokens": plan.llm_completion_tokens,
            "learned_entries": plan.learned_updated,
        },
    }
