"""Conversion reports: a JSON sidecar and a short human summary.

The report is meant for two readers.  A person wants to know how much of the
map survived the conversion and which type paths need a rule; an agent (or a
follow-up conversion) wants the exact per-type-path counts to extend
``data/mappings.yml`` without replaying the whole map.
"""

from __future__ import annotations

import json
from collections import Counter
from dataclasses import dataclass, field
from datetime import datetime
from pathlib import Path
from typing import Any, Iterable

from .catalog import Catalog
from .dmm import DmmCell, DmmMap
from .mapping import MappingPlan
from .ss14map import CompiledMap, RenderedMap


@dataclass
class RenderedLevel:
    """What was written for one z-level."""

    z: int
    path: str
    rendered: RenderedMap
    tiles: int = 0


@dataclass
class ConversionReport:
    input_path: str
    map_name: str
    width: int
    height: int
    z_levels: list[int]
    cells: int
    atoms: int
    elapsed_seconds: float
    catalog: Catalog
    plan: MappingPlan
    compiled: CompiledMap
    cell_list: list[DmmCell] = field(default_factory=list, repr=False)
    levels: list[RenderedLevel] = field(default_factory=list)
    warnings: list[str] = field(default_factory=list)
    timestamp: datetime = field(default_factory=datetime.now)

    # ------------------------------------------------------------------
    # Aggregation
    # ------------------------------------------------------------------

    @staticmethod
    def _source_counts(
        targets: dict[str, Any], counts: Counter[str], dropped: dict[str, int]
    ) -> dict[str, int]:
        totals: Counter[str] = Counter()
        for typepath, count in counts.items():
            target = targets.get(typepath)
            if target is not None:
                totals[_source_bucket(target.source)] += count
            elif typepath in dropped:
                totals["dropped"] += count
            else:
                totals["unknown"] += count
        return dict(sorted(totals.items()))

    def _counts(self) -> tuple[Counter[str], Counter[str]]:
        turf_counts: Counter[str] = Counter()
        object_counts: Counter[str] = Counter()
        for cell in self.cell_list:
            turf = cell.turf
            if turf is not None:
                turf_counts[turf.typepath] += 1
            for atom in cell.objects:
                object_counts[atom.typepath] += 1
        return turf_counts, object_counts

    def to_dict(self) -> dict[str, Any]:
        turf_counts, object_counts = self._counts()

        placed: Counter[str] = Counter()
        for level in self.compiled.levels:
            for entity in level.entities:
                placed[entity.proto] += 1

        levels: list[dict[str, Any]] = []
        for rendered in self.levels:
            compiled_level = self.compiled.level_for(rendered.z)
            levels.append(
                {
                    "z": rendered.z,
                    "file": rendered.path,
                    "tiles": rendered.tiles
                    if rendered.tiles
                    else (compiled_level.tile_count if compiled_level else 0),
                    "chunks": rendered.rendered.chunk_count,
                    "entities": rendered.rendered.entity_count,
                }
            )

        return {
            "generated_at": self.timestamp.isoformat(timespec="seconds"),
            "elapsed_seconds": round(self.elapsed_seconds, 2),
            "input": {
                "path": self.input_path,
                "name": self.map_name,
                "width": self.width,
                "height": self.height,
                "z_levels": self.z_levels,
                "cells": self.cells,
                "atoms": self.atoms,
                "turf_types": len(turf_counts),
                "object_types": len(object_counts),
            },
            "output": {
                "files": [level.path for level in self.levels],
                "levels": levels,
                "placed_entities": sum(placed.values()),
            },
            "catalog": {
                "source": self.catalog.source,
                "entities": len(self.catalog.entities),
                "tiles": len(self.catalog.tiles),
                "warnings": len(self.catalog.warnings),
            },
            "mapping": {
                "turfs": {
                    "total": sum(turf_counts.values()),
                    "types": len(turf_counts),
                    "by_source": self._source_counts(
                        self.plan.turfs, turf_counts, self.compiled.dropped
                    ),
                },
                "objects": {
                    "total": sum(object_counts.values()),
                    "types": len(object_counts),
                    "by_source": self._source_counts(
                        self.plan.objects, object_counts, self.compiled.dropped
                    ),
                },
            },
            "placed": dict(sorted(placed.items(), key=lambda item: (-item[1], item[0]))),
            "dropped": dict(
                sorted(self.compiled.dropped.items(), key=lambda item: (-item[1], item[0]))
            ),
            "unknown": [
                {
                    "typepath": unknown.typepath,
                    "kind": unknown.kind,
                    "count": unknown.count,
                    "name": unknown.name,
                    "reason": unknown.reason,
                }
                for unknown in sorted(
                    self.plan.unknown.values(), key=lambda item: (-item.count, item.typepath)
                )
            ],
            "llm": {
                "requests": self.plan.llm_requests,
                "prompt_tokens": self.plan.llm_prompt_tokens,
                "completion_tokens": self.plan.llm_completion_tokens,
                "learned_entries": self.plan.learned_updated,
            },
            "warnings": list(self.warnings),
        }

    # ------------------------------------------------------------------
    # Summary
    # ------------------------------------------------------------------

    def summary(self) -> str:
        data = self.to_dict()
        input_info = data["input"]
        output_info = data["output"]
        mapping = data["mapping"]
        lines = [
            f"{input_info['name']}: {input_info['width']}x{input_info['height']}x"
            f"{len(input_info['z_levels'])}, {input_info['cells']} cells, "
            f"{input_info['atoms']} atoms",
            f"  wrote {len(output_info['files'])} file(s), "
            f"{output_info['placed_entities']} placed entities:",
        ]
        for level in output_info["levels"]:
            lines.append(
                f"    {level['file']}: z={level['z']}, {level['tiles']} tiles, "
                f"{level['chunks']} chunks, {level['entities']} entities"
            )
        for section in ("turfs", "objects"):
            info = mapping[section]
            sources = ", ".join(f"{name}={count}" for name, count in info["by_source"].items())
            lines.append(
                f"  {section}: {info['total']} placements over {info['types']} types ({sources})"
            )
        unknown = data["unknown"]
        if unknown:
            lines.append(f"  unmapped: {len(unknown)} type(s)")
            for entry in unknown[:15]:
                lines.append(
                    f"    {entry['count']:4d}  {entry['typepath']}"
                    + (f"  ({entry['name']})" if entry["name"] else "")
                )
            if len(unknown) > 15:
                lines.append(f"    ... and {len(unknown) - 15} more")
        llm = data["llm"]
        if llm["requests"]:
            lines.append(
                f"  llm: {llm['requests']} request(s), "
                f"{llm['prompt_tokens']}+{llm['completion_tokens']} tokens, "
                f"{llm['learned_entries']} learned"
            )
        if self.warnings:
            lines.append(f"  warnings: {len(self.warnings)}")
            for warning in self.warnings[:10]:
                lines.append(f"    {warning}")
        return "\n".join(lines)


def _source_bucket(source: str) -> str:
    if source.startswith("rule:"):
        return "rule"
    if source == "learned":
        return "learned"
    if source.startswith("llm"):
        return "llm"
    if source == "default":
        return "default"
    if source == "unmapped":
        return "unmapped"
    return source or "unknown"


def write_report(path: str | Path, report: ConversionReport) -> Path:
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(
        json.dumps(report.to_dict(), indent=2, ensure_ascii=False) + "\n",
        encoding="utf-8",
    )
    return path


def build_report(
    *,
    dmm: DmmMap,
    plan: MappingPlan,
    compiled: CompiledMap,
    levels: list[RenderedLevel],
    catalog: Catalog,
    input_path: str,
    elapsed_seconds: float,
    warnings: Iterable[str] = (),
    map_name: str | None = None,
) -> ConversionReport:
    stats = dmm.stats()
    return ConversionReport(
        input_path=input_path,
        map_name=map_name or dmm.name,
        width=dmm.width,
        height=dmm.height,
        z_levels=sorted({z for (_, _, z) in dmm.cells}) or [1],
        cells=stats["cells"],
        atoms=stats["atoms"],
        elapsed_seconds=elapsed_seconds,
        catalog=catalog,
        plan=plan,
        compiled=compiled,
        cell_list=list(dmm.cells.values()),
        levels=levels,
        warnings=list(warnings),
    )
