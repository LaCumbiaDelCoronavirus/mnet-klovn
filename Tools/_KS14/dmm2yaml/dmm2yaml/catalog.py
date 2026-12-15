"""Build a searchable index of Klovnstation 14 prototypes from YAML sources.

Only prototype metadata and component presence/properties are kept.  This is
enough to (a) reject mappings to prototypes that do not exist, (b) rank
candidates for the local LLM, and (c) decide placement details such as whether
an entity is a wall mount or anchored by default.
"""

from __future__ import annotations

import json
import time
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any

import yaml

from .util import (
    STOP_WORDS,
    expand_compound_token,
    expand_tokens,
    meaningful_words,
    split_camel,
    split_ss13_words,
)


def _expand_tokens(tokens: set[str]) -> set[str]:
    return expand_tokens(tokens)


CATALOG_VERSION = 3


class _PrototypeLoader(yaml.SafeLoader):
    pass


def _construct_unknown_tag(loader: _PrototypeLoader, tag_suffix: str, node: yaml.Node):
    if isinstance(node, yaml.MappingNode):
        return loader.construct_mapping(node, deep=True)
    if isinstance(node, yaml.SequenceNode):
        return loader.construct_sequence(node, deep=True)
    return loader.construct_scalar(node)


_PrototypeLoader.add_multi_constructor("!", _construct_unknown_tag)
# SS14 YAML uses ``!type:...`` tags on nodes. PyYAML also occasionally sees
# anchors/aliases in prototype files, which SafeLoader already supports.


def _load_yaml_file(path: Path) -> Any:
    with path.open("r", encoding="utf-8-sig", errors="replace") as handle:
        return yaml.load(handle, Loader=_PrototypeLoader)


@dataclass
class EntityProto:
    id: str
    name: str = ""
    description: str = ""
    suffix: str = ""
    abstract: bool = False
    parents: list[str] = field(default_factory=list)
    categories: list[str] = field(default_factory=list)
    components: dict[str, dict[str, Any]] = field(default_factory=dict)
    hide_spawn_menu: bool = False
    wall_mount: bool = False
    anchored: bool = False
    has_sprite: bool = False
    sprite: str = ""
    save: bool = True
    placement_mode: str = ""

    @property
    def display_name(self) -> str:
        if self.name and not self.name.startswith(("ent-", "comp-", "tiles-")):
            return self.name
        fallback = " ".join(split_camel(self.id))
        return self.name or fallback


@dataclass
class TileProto:
    id: str
    name: str = ""
    description: str = ""
    parent: str = ""
    is_space: bool = False
    is_subfloor: bool = False
    sprite: str = ""

    @property
    def display_name(self) -> str:
        return self.name or " ".join(split_camel(self.id))


@dataclass
class Catalog:
    source: str
    generated_at: float
    entities: dict[str, EntityProto]
    tiles: dict[str, TileProto]
    warnings: list[str] = field(default_factory=list)
    locale: dict[str, str] = field(default_factory=dict)
    _entity_tokens: dict[str, set[str]] = field(default_factory=dict, repr=False)
    _tile_tokens: dict[str, set[str]] = field(default_factory=dict, repr=False)
    _idf: dict[str, float] = field(default_factory=dict, repr=False)

    def is_entity(self, proto_id: str) -> bool:
        proto = self.entities.get(proto_id)
        return proto is not None and not proto.abstract

    def is_tile(self, proto_id: str) -> bool:
        return proto_id in self.tiles

    def entity(self, proto_id: str) -> EntityProto | None:
        return self.entities.get(proto_id)

    def tile(self, proto_id: str) -> TileProto | None:
        return self.tiles.get(proto_id)

    def localized(self, value: str) -> str:
        if not value:
            return ""
        if value in self.locale:
            return self.locale[value]
        # Prefix matching handles Fluent attribute keys too.
        if "-" in value and value.startswith(("ent-", "tiles-")):
            return self.locale.get(value, value)
        return value

    def _prepare_search(self) -> None:
        self._entity_tokens = {}
        self._tile_tokens = {}
        self._entity_strong_tokens: dict[str, set[str]] = {}
        self._tile_strong_tokens: dict[str, set[str]] = {}
        document_frequency: dict[str, int] = {}
        candidates = [
            proto
            for proto in self.entities.values()
            if not proto.abstract and proto.save
        ]
        for proto in candidates:
            id_tokens = set(split_camel(proto.id))
            name_tokens = set(meaningful_words(split_ss13_words(proto.display_name)))
            desc_tokens = set(meaningful_words(split_ss13_words(proto.description)))
            strong = _expand_tokens(id_tokens | name_tokens)
            tokens = {
                token
                for token in strong | _expand_tokens(desc_tokens)
                if len(token) > 1
            }
            self._entity_tokens[proto.id] = tokens
            self._entity_strong_tokens[proto.id] = strong
            for token in tokens:
                document_frequency[token] = document_frequency.get(token, 0) + 1
        for proto in self.tiles.values():
            id_tokens = set(split_camel(proto.id))
            name_tokens = set(meaningful_words(split_ss13_words(self.localized(proto.name) or proto.id)))
            strong = _expand_tokens(id_tokens | name_tokens)
            tokens = {token for token in strong if len(token) > 1}
            self._tile_tokens[proto.id] = tokens
            self._tile_strong_tokens[proto.id] = strong
            for token in tokens:
                document_frequency[token] = document_frequency.get(token, 0) + 1
        total = max(1, len(candidates) + len(self.tiles))
        import math

        self._idf = {
            token: math.log((total + 1) / (frequency + 1)) + 1.0
            for token, frequency in document_frequency.items()
        }

    def _ensure_search(self) -> None:
        if not self._entity_tokens and self.entities:
            self._prepare_search()

    # SS13 and SS14 vocabulary rarely agrees word-for-word. These synonyms are
    # cheap and let the candidate shortlist contain the right prototype before
    # the local LLM ever sees it.
    _SYNONYMS = {
        "atmospherics": ("gas",),
        "pipe": ("pipe",),
        "pipes": ("pipe",),
        "manifold": ("junction", "manifold"),
        "manifold4w": ("fourway",),
        "vent": ("vent",),
        "pump": ("pump",),
        "scrubbers": ("scrubber",),
        "scrubber": ("scrubber",),
        "supply": ("distribution", "supply"),
        "plasteel": ("steel",),
        "iron": ("steel",),
        "r_wall": ("reinforced",),
        "rwall": ("reinforced",),
        "reinforced": ("reinforced",),
        "lighting": ("light",),
        "lights": ("light",),
        "secure_closet": ("locker",),
        "closet": ("closet", "locker"),
        "firedoor": ("firelock",),
        "poddoor": ("blastdoor",),
        "chainlink": ("fence",),
        "grille": ("grille",),
        "window": ("window",),
        "camera": ("camera", "surveillance"),
        "apc": ("apc",),
        "airalarm": ("air", "alarm"),
        "air_alarm": ("air", "alarm"),
        "firealarm": ("fire", "alarm"),
        "fire_alarm": ("fire", "alarm"),
        "vending": ("vending",),
        "computer": ("computer",),
        "table": ("table",),
        "chair": ("chair",),
        "stool": ("stool",),
        "bed": ("bed",),
        "lattice": ("lattice",),
        "catwalk": ("catwalk",),
        "cable": ("cable",),
        "pipes": ("pipe",),
        "vent_pump": ("vent", "pump"),
        "vent_scrubber": ("vent", "scrubber"),
        "portables_connector": ("port", "connector"),
        "tank": ("canister", "tank"),
        "canister": ("canister",),
        "fuel": ("fuel",),
        "clockwork": ("clockwork",),
        "shuttle": ("shuttle",),
    }

    _SPLIT_WORDS = (
        "wall",
        "glass",
        "door",
        "light",
        "cable",
        "pipe",
        "table",
        "window",
        "alarm",
        "air",
        "fire",
        "locker",
    )

    def query_tokens(self, path: str, name: str = "", description: str = "", icon_state: str = "") -> set[str]:
        raw = set(split_ss13_words(path))
        raw.update(split_ss13_words(name) if name else [])
        if description:
            raw.update(meaningful_words(split_ss13_words(description)))
        if icon_state:
            raw.update(split_ss13_words(icon_state))
        tokens: set[str] = set()
        for token in raw:
            if token in STOP_WORDS:
                continue
            if len(token) <= 1 and token not in {"r"}:
                continue
            tokens.add(token)
            if token in self._SYNONYMS:
                tokens.update(self._SYNONYMS[token])
            if token.startswith("r_") and len(token) > 2:
                tokens.add(token[2:])
            tokens.update(expand_compound_token(token))
            if len(token) > 5:
                for word in self._SPLIT_WORDS:
                    if token.startswith(word) and token != word:
                        tokens.add(word)
                        tokens.add(token[len(word) :])
                    if token.endswith(word) and token != word:
                        tokens.add(word)
                        tokens.add(token[: -len(word)])
        return {token for token in tokens if len(token) > 1}

    _IGNORED_PATH_SEGMENTS = {
        "auto_name",
        "autoname",
        "directional",
        "north",
        "south",
        "east",
        "west",
        "northeast",
        "northwest",
        "southeast",
        "southwest",
        "on",
        "off",
        "layer1",
        "layer2",
        "layer3",
        "layer4",
        "layer5",
        "hidden",
        "supply",
        "scrubbers",
        "waste",
    }

    def _path_phrases(self, path: str) -> list[str]:
        phrases: list[str] = []
        for segment in path.strip("/").split("/"):
            lowered = segment.replace("_", "").lower()
            if len(lowered) < 3 or lowered in self._IGNORED_PATH_SEGMENTS:
                continue
            if lowered in STOP_WORDS:
                continue
            phrases.append(lowered)
        return phrases

    def _score(
        self,
        query: set[str],
        tokens: set[str],
        strong_tokens: set[str],
        proto_id: str,
        query_phrases: list[str],
    ) -> float:
        if not query:
            return 0.0
        score = 0.0
        idf = self._idf
        for token in query & tokens:
            weight = idf.get(token, 1.0)
            if token in strong_tokens:
                weight *= 2.5
            score += weight
        # Reward id substring matches, which are a strong signal for things
        # like "engineering" -> AirlockEngineering and "apc" -> APCBasic.
        lowered_id = proto_id.lower()
        for phrase in query_phrases:
            if phrase == lowered_id:
                score += 8.0
            elif len(phrase) >= 4 and phrase in lowered_id:
                score += 5.0
            if len(phrase) >= 3 and lowered_id.endswith(phrase):
                score += 2.5
        return score

    def find_entity_candidates(
        self,
        path: str,
        *,
        name: str = "",
        description: str = "",
        icon_state: str = "",
        limit: int = 24,
        include_predicate=None,
    ) -> list[str]:
        self._ensure_search()
        query = self.query_tokens(path, name, description, icon_state)
        phrases = self._path_phrases(path)
        scored: list[tuple[float, int, str]] = []
        for proto_id, tokens in self._entity_tokens.items():
            proto = self.entities[proto_id]
            if include_predicate is not None and not include_predicate(proto):
                continue
            score = self._score(
                query,
                tokens,
                self._entity_strong_tokens.get(proto_id, set()),
                proto_id,
                phrases,
            )
            if score > 0:
                scored.append((score, len(proto_id), proto_id))
        scored.sort(key=lambda item: (-item[0], item[1], item[2]))
        if not scored:
            # Never return an empty candidate list for a query: fall back to
            # short, common prototypes so the LLM still sees valid choices.
            fallback = [
                proto_id
                for proto_id, proto in self.entities.items()
                if not proto.abstract and proto.save
            ]
            fallback.sort(key=lambda value: (len(value), value))
            return fallback[:limit]
        return [item[2] for item in scored[:limit]]

    def find_tile_candidates(
        self,
        path: str,
        *,
        name: str = "",
        description: str = "",
        limit: int = 24,
    ) -> list[str]:
        self._ensure_search()
        query = self.query_tokens(path, name, description)
        phrases = self._path_phrases(path)
        scored: list[tuple[float, int, str]] = []
        for tile_id, tokens in self._tile_tokens.items():
            score = self._score(
                query,
                tokens,
                self._tile_strong_tokens.get(tile_id, set()),
                tile_id,
                phrases,
            )
            if score > 0:
                scored.append((score, len(tile_id), tile_id))
        scored.sort(key=lambda item: (-item[0], item[1], item[2]))
        if not scored:
            return sorted(self.tiles)[:limit]
        return [item[2] for item in scored[:limit]]


def _iter_prototype_files(prototypes_dir: Path) -> list[Path]:
    files = []
    for path in sorted(prototypes_dir.rglob("*.yml")):
        posix = path.as_posix()
        if "/Partials/" in posix or path.name.endswith(".partial.yml"):
            continue
        if "/obj/" in posix or "/bin/" in posix:
            continue
        files.append(path)
    return files


def _resolve_entities(raw: dict[str, dict[str, Any]]) -> dict[str, EntityProto]:
    resolving: set[str] = set()
    resolved: dict[str, EntityProto] = {}

    def normalize_component_list(value: Any) -> dict[str, dict[str, Any]]:
        result: dict[str, dict[str, Any]] = {}
        if not isinstance(value, list):
            return result
        for item in value:
            if not isinstance(item, dict):
                continue
            comp_type = item.get("type")
            if not isinstance(comp_type, str):
                continue
            props = {key: val for key, val in item.items() if key != "type"}
            result[comp_type] = props
        return result

    def resolve(proto_id: str) -> EntityProto | None:
        if proto_id in resolved:
            return resolved[proto_id]
        raw_proto = raw.get(proto_id)
        if raw_proto is None:
            return None
        if proto_id in resolving:
            return None
        resolving.add(proto_id)

        parents_value = raw_proto.get("parent")
        if isinstance(parents_value, str):
            parents = [parents_value]
        elif isinstance(parents_value, list):
            parents = [str(value) for value in parents_value if value is not None]
        else:
            parents = []

        result = EntityProto(id=proto_id)
        result.parents = parents
        for parent_id in parents:
            parent = resolve(parent_id)
            if parent is None:
                continue
            if not result.name:
                result.name = parent.name
            if not result.description:
                result.description = parent.description
            if not result.suffix:
                result.suffix = parent.suffix
            result.categories = list(dict.fromkeys(result.categories + parent.categories))
            result.components.update({key: dict(value) for key, value in parent.components.items()})
            result.hide_spawn_menu = result.hide_spawn_menu or parent.hide_spawn_menu

        name = raw_proto.get("name")
        if isinstance(name, str) and name:
            result.name = name
        description = raw_proto.get("description")
        if isinstance(description, str) and description:
            result.description = description
        suffix = raw_proto.get("suffix")
        if isinstance(suffix, str):
            result.suffix = suffix
        result.abstract = bool(raw_proto.get("abstract", False))
        if raw_proto.get("categories") is not None:
            categories_value = raw_proto.get("categories")
            if isinstance(categories_value, list):
                result.categories = list(
                    dict.fromkeys(result.categories + [str(item) for item in categories_value])
                )
        save = raw_proto.get("save")
        if isinstance(save, bool):
            result.save = save
        placement = raw_proto.get("placement")
        if isinstance(placement, dict) and isinstance(placement.get("mode"), str):
            result.placement_mode = placement["mode"]

        result.components.update(normalize_component_list(raw_proto.get("components")))
        result.hide_spawn_menu = "HideSpawnMenu" in result.categories
        transform = result.components.get("Transform", {})
        result.anchored = bool(transform.get("anchored", False))
        result.wall_mount = "WallMount" in result.components
        sprite = result.components.get("Sprite")
        if isinstance(sprite, dict):
            result.has_sprite = True
            result.sprite = str(sprite.get("sprite", ""))
        resolving.remove(proto_id)
        resolved[proto_id] = result
        return result

    for proto_id in raw:
        resolve(proto_id)
    return resolved


def _resolve_tiles(raw: dict[str, dict[str, Any]]) -> dict[str, TileProto]:
    resolved: dict[str, TileProto] = {}

    def resolve(tile_id: str) -> TileProto | None:
        if tile_id in resolved:
            return resolved[tile_id]
        raw_tile = raw.get(tile_id)
        if raw_tile is None:
            return None
        parent_id = raw_tile.get("parent")
        tile = TileProto(id=tile_id)
        if isinstance(parent_id, str):
            tile.parent = parent_id
            parent = resolve(parent_id)
            if parent is not None:
                tile.name = parent.name
                tile.description = parent.description
                tile.is_space = parent.is_space
                tile.is_subfloor = parent.is_subfloor
                tile.sprite = parent.sprite
        name = raw_tile.get("name")
        if isinstance(name, str) and name:
            tile.name = name
        description = raw_tile.get("description")
        if isinstance(description, str) and description:
            tile.description = description
        if "isSpace" in raw_tile:
            tile.is_space = bool(raw_tile.get("isSpace"))
        if "isSubfloor" in raw_tile:
            tile.is_subfloor = bool(raw_tile.get("isSubfloor"))
        sprite = raw_tile.get("sprite")
        if isinstance(sprite, str):
            tile.sprite = sprite
        resolved[tile_id] = tile
        return tile

    for tile_id in raw:
        resolve(tile_id)
    return resolved


def _load_locale(prototypes_dir: Path) -> dict[str, str]:
    repo_root = prototypes_dir.parent
    locale_dir = repo_root / "Locale" / "en-US"
    result: dict[str, str] = {}
    if not locale_dir.exists():
        return result
    for path in locale_dir.rglob("*.ftl"):
        try:
            text = path.read_text(encoding="utf-8", errors="replace")
        except OSError:
            continue
        for line in text.splitlines():
            if not line or line.lstrip().startswith("#") or "=" not in line:
                continue
            key, value = line.split("=", 1)
            key = key.strip()
            if key and " " not in key:
                result[key] = value.strip()
    return result


def build_catalog(repo_root: str | Path, progress=None) -> Catalog:
    repo_root = Path(repo_root)
    prototypes_dir = repo_root / "Resources" / "Prototypes"
    if not prototypes_dir.exists():
        raise FileNotFoundError(f"prototypes directory not found: {prototypes_dir}")

    raw_entities: dict[str, dict[str, Any]] = {}
    raw_tiles: dict[str, dict[str, Any]] = {}
    warnings: list[str] = []
    files = _iter_prototype_files(prototypes_dir)
    for index, path in enumerate(files, 1):
        try:
            documents = _load_yaml_file(path)
        except Exception as error:  # noqa: BLE001 - report and keep indexing
            warnings.append(f"{path.relative_to(repo_root)}: {error}")
            continue
        if progress is not None and index % 100 == 0:
            progress(index, len(files))
        if not isinstance(documents, list):
            continue
        for document in documents:
            if not isinstance(document, dict):
                continue
            proto_type = document.get("type")
            proto_id = document.get("id")
            if not isinstance(proto_id, str) or not proto_id:
                continue
            if proto_type == "entity":
                # Duplicate ids without partial syntax are a YAML error; keep
                # the first definition and let the linter report the clash.
                raw_entities.setdefault(proto_id, document)
            elif proto_type == "tile":
                raw_tiles.setdefault(proto_id, document)

    entities = _resolve_entities(raw_entities)
    tiles = _resolve_tiles(raw_tiles)
    catalog = Catalog(
        source=str(repo_root),
        generated_at=time.time(),
        entities=entities,
        tiles=tiles,
        warnings=warnings,
        locale=_load_locale(prototypes_dir),
    )
    catalog._prepare_search()
    return catalog


def _catalog_to_json(catalog: Catalog) -> dict[str, Any]:
    return {
        "version": CATALOG_VERSION,
        "source": catalog.source,
        "generated_at": catalog.generated_at,
        "warnings": catalog.warnings,
        "locale": catalog.locale,
        "entities": {
            proto.id: {
                "name": proto.name,
                "description": proto.description,
                "suffix": proto.suffix,
                "abstract": proto.abstract,
                "parents": proto.parents,
                "categories": proto.categories,
                "components": proto.components,
                "save": proto.save,
                "placement_mode": proto.placement_mode,
            }
            for proto in catalog.entities.values()
        },
        "tiles": {
            tile.id: {
                "name": tile.name,
                "description": tile.description,
                "parent": tile.parent,
                "is_space": tile.is_space,
                "is_subfloor": tile.is_subfloor,
                "sprite": tile.sprite,
            }
            for tile in catalog.tiles.values()
        },
    }


def _catalog_from_json(data: dict[str, Any]) -> Catalog:
    entities: dict[str, EntityProto] = {}
    for proto_id, raw in data.get("entities", {}).items():
        components = raw.get("components", {})
        transform = components.get("Transform", {}) if isinstance(components, dict) else {}
        sprite = components.get("Sprite") if isinstance(components, dict) else None
        proto = EntityProto(
            id=proto_id,
            name=raw.get("name", ""),
            description=raw.get("description", ""),
            suffix=raw.get("suffix", ""),
            abstract=raw.get("abstract", False),
            parents=raw.get("parents", []),
            categories=raw.get("categories", []),
            components=components,
            hide_spawn_menu="HideSpawnMenu" in raw.get("categories", []),
            wall_mount=isinstance(components, dict) and "WallMount" in components,
            anchored=bool(transform.get("anchored", False)) if isinstance(transform, dict) else False,
            has_sprite=isinstance(sprite, dict),
            sprite=str(sprite.get("sprite", "")) if isinstance(sprite, dict) else "",
            save=raw.get("save", True),
            placement_mode=raw.get("placement_mode", ""),
        )
        entities[proto_id] = proto
    tiles: dict[str, TileProto] = {}
    for tile_id, raw in data.get("tiles", {}).items():
        tiles[tile_id] = TileProto(
            id=tile_id,
            name=raw.get("name", ""),
            description=raw.get("description", ""),
            parent=raw.get("parent", ""),
            is_space=raw.get("is_space", False),
            is_subfloor=raw.get("is_subfloor", False),
            sprite=raw.get("sprite", ""),
        )
    catalog = Catalog(
        source=data.get("source", ""),
        generated_at=data.get("generated_at", 0.0),
        entities=entities,
        tiles=tiles,
        warnings=data.get("warnings", []),
        locale=data.get("locale", {}),
    )
    catalog._prepare_search()
    return catalog


def _source_fingerprint(repo_root: Path) -> dict[str, Any]:
    prototypes_dir = repo_root / "Resources" / "Prototypes"
    newest = 0.0
    count = 0
    if prototypes_dir.exists():
        for path in prototypes_dir.rglob("*.yml"):
            count += 1
            try:
                newest = max(newest, path.stat().st_mtime)
            except OSError:
                pass
    return {"version": CATALOG_VERSION, "count": count, "newest_mtime": newest}


def load_catalog(
    repo_root: str | Path,
    *,
    cache_dir: str | Path | None = None,
    refresh: bool = False,
    progress=None,
) -> Catalog:
    repo_root = Path(repo_root).resolve()
    cache_path: Path | None = None
    fingerprint = _source_fingerprint(repo_root)
    if cache_dir is not None:
        cache_path = Path(cache_dir) / "catalog.json"
        meta_path = Path(cache_dir) / "catalog.meta.json"
        if cache_path.exists() and meta_path.exists() and not refresh:
            try:
                stored = json.loads(meta_path.read_text(encoding="utf-8"))
                if stored == fingerprint:
                    data = json.loads(cache_path.read_text(encoding="utf-8"))
                    if data.get("version") == CATALOG_VERSION:
                        if progress is not None:
                            progress(1, 1, "catalog cache")
                        return _catalog_from_json(data)
            except (OSError, ValueError):
                pass
    catalog = build_catalog(repo_root, progress=progress)
    if cache_path is not None:
        cache_path.parent.mkdir(parents=True, exist_ok=True)
        cache_path.write_text(
            json.dumps(_catalog_to_json(catalog), separators=(",", ":")),
            encoding="utf-8",
        )
        (cache_path.parent / "catalog.meta.json").write_text(
            json.dumps(fingerprint), encoding="utf-8"
        )
    return catalog
