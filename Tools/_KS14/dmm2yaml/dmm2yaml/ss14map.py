"""Compile parsed DMM levels into Space Station 14 v7 map documents."""

from __future__ import annotations

import base64
import math
import re
import struct
from dataclasses import dataclass, field
from datetime import datetime
from typing import Any, Iterable

import yaml

from .dmm import DmmAtom, DmmMap
from .mapping import MappingResolver
from .util import strip_dm_string

CHUNK_SIZE = 16
SIZE_OF_TILE = 7  # int32 tile id, byte flags, byte variant, byte rotation/mirroring

#: Fallback when the caller does not know the engine version.  Only a warning
#: for the loader; the map format is what actually matters.
DEFAULT_ENGINE_VERSION = "297.0.1"


class _SoundPathSpecifier(dict):
    """Marker for the polymorphic sound specifier used by the Gravity component."""


class _MapDumper(yaml.SafeDumper):
    pass


_MapDumper.add_representer(
    _SoundPathSpecifier,
    lambda dumper, data: dumper.represent_mapping("!type:SoundPathSpecifier", data),
)


@dataclass
class PlacedEntity:
    proto: str
    x: int
    y: int
    rotation: float | None = None  # radians
    name: str | None = None


@dataclass
class MapSettings:
    name: str
    engine_version: str = DEFAULT_ENGINE_VERSION
    category: str = "Map"
    fork_id: str = ""
    fork_version: str = ""
    station_id: str | None = None
    z_stack_id: str | None = None
    lowest_z: int | None = None
    timestamp: datetime | None = None


@dataclass
class CompiledLevel:
    z: int
    width: int
    height: int
    tiles: dict[tuple[int, int], str] = field(default_factory=dict)
    entities: list[PlacedEntity] = field(default_factory=list)
    warnings: list[str] = field(default_factory=list)

    @property
    def tile_count(self) -> int:
        return len(self.tiles)


@dataclass
class CompiledMap:
    levels: list[CompiledLevel] = field(default_factory=list)
    warnings: list[str] = field(default_factory=list)
    placed: dict[str, int] = field(default_factory=dict)
    dropped: dict[str, int] = field(default_factory=dict)

    def level_for(self, z: int) -> CompiledLevel | None:
        for level in self.levels:
            if level.z == z:
                return level
        return None


@dataclass
class RenderedMap:
    text: str
    entity_count: int
    chunk_count: int
    tilemap: dict[int, str]


def _rotation_degrees(atom: DmmAtom, resolver: MappingResolver, target) -> float | None:
    degrees = resolver.rotation_for(atom, target)
    if degrees is None:
        return None
    if abs(degrees) < 1e-6 or abs(degrees - 360.0) < 1e-6:
        return None
    return math.radians(degrees)


def compile_map(
    dmm: DmmMap,
    resolver: MappingResolver,
    *,
    on_progress=None,
) -> CompiledMap:
    """Turn every z-level of ``dmm`` into tiles and placed entities.

    Areas are ignored.  Turfs become tiles (plus a wall entity when the rule
    says so); objects become entities.  Type paths with a ``drop`` answer are
    silently skipped and counted for the report.
    """
    result = CompiledMap()
    z_levels = sorted({cell.z for cell in dmm.cells.values()}) or [1]
    total = len(z_levels) * dmm.height
    done = 0

    for z in z_levels:
        level = CompiledLevel(z=z, width=dmm.width, height=dmm.height)
        for ss13_y in range(1, dmm.height + 1):
            ss14_y = dmm.height - ss13_y
            for ss13_x in range(1, dmm.width + 1):
                ss14_x = ss13_x - 1
                cell = dmm.cells.get((ss13_x, ss13_y, z))
                if cell is None:
                    level.tiles[(ss14_x, ss14_y)] = "Space"
                    continue

                tile: str | None = None
                turf = cell.turf
                if turf is not None:
                    turf_target = resolver.resolve_turf(turf.typepath)
                    tile = turf_target.tile
                    if turf_target.entity is not None:
                        level.entities.append(
                            PlacedEntity(proto=turf_target.entity, x=ss14_x, y=ss14_y)
                        )
                else:
                    tile = "Space"

                for atom in cell.objects:
                    target = resolver.resolve_object(atom.typepath)
                    if target.floor is not None:
                        tile = target.floor
                    if target.proto is None:
                        result.dropped[atom.typepath] = result.dropped.get(atom.typepath, 0) + 1
                        continue
                    name = None
                    if "name" in atom.vars:
                        name = strip_dm_string(atom.vars["name"])
                    level.entities.append(
                        PlacedEntity(
                            proto=target.proto,
                            x=ss14_x,
                            y=ss14_y,
                            rotation=_rotation_degrees(atom, resolver, target),
                            name=name or None,
                        )
                    )
                    result.placed[atom.typepath] = result.placed.get(atom.typepath, 0) + 1

                level.tiles[(ss14_x, ss14_y)] = tile or "Space"

            done += 1
            if on_progress is not None:
                on_progress(done, total)
        result.levels.append(level)
    return result


def _tile_ids(tiles: Iterable[str]) -> dict[str, int]:
    """Assign YAML tile ids: Space is always 0, the rest are sequential."""
    ids: dict[str, int] = {"Space": 0}
    for proto in sorted({tile for tile in tiles if tile != "Space"}):
        if proto not in ids:
            ids[proto] = len(ids)
    return ids


def encode_chunks(
    tiles: dict[tuple[int, int], int],
) -> dict[str, dict[str, Any]]:
    """Base64-encode the non-empty 16x16 chunks of a level.

    ``tiles`` maps SS14 tile coordinates to YAML tile ids.  Missing cells read
    back as id 0 (Space).
    """
    grids: dict[tuple[int, int], list[list[int]]] = {}
    for (x, y), tile_id in tiles.items():
        chunk_x, chunk_y = x // CHUNK_SIZE, y // CHUNK_SIZE
        grid = grids.get((chunk_x, chunk_y))
        if grid is None:
            grid = [[0] * CHUNK_SIZE for _ in range(CHUNK_SIZE)]
            grids[(chunk_x, chunk_y)] = grid
        grid[y % CHUNK_SIZE][x % CHUNK_SIZE] = tile_id

    chunks: dict[str, dict[str, Any]] = {}
    for (chunk_x, chunk_y) in sorted(grids, key=lambda value: (value[1], value[0])):
        grid = grids[(chunk_x, chunk_y)]
        if not any(tile_id for row in grid for tile_id in row):
            continue
        payload = bytearray(CHUNK_SIZE * CHUNK_SIZE * SIZE_OF_TILE)
        offset = 0
        for y in range(CHUNK_SIZE):
            row = grid[y]
            for x in range(CHUNK_SIZE):
                struct.pack_into("<iBBB", payload, offset, row[x], 0, 0, 0)
                offset += SIZE_OF_TILE
        key = f"{chunk_x},{chunk_y}"
        chunks[key] = {
            "ind": key,
            "tiles": base64.b64encode(bytes(payload)).decode("ascii"),
            "version": 7,
        }
    return chunks


def _pos(x: int, y: int) -> str:
    return f"{x + 0.5:g},{y + 0.5:g}"


def _format_time(moment: datetime | None) -> str:
    moment = moment or datetime.now()
    return moment.strftime("%m/%d/%Y %H:%M:%S")


def _rot_value(rotation: float) -> str:
    return f"{rotation!r} rad"


def _transform_entry(
    grid_uid: int, x: int, y: int, rotation: float | None
) -> dict[str, Any]:
    component: dict[str, Any] = {"type": "Transform"}
    if rotation is not None:
        component["rot"] = _rot_value(rotation)
    component["pos"] = _pos(x, y)
    component["parent"] = grid_uid
    return component


def _slug(value: str) -> str:
    slug = re.sub(r"[^a-z0-9]+", "-", value.lower()).strip("-")
    return slug or "map"


def render_level(
    level: CompiledLevel,
    settings: MapSettings,
    *,
    extra_warnings: Iterable[str] = (),
) -> RenderedMap:
    """Render one compiled level as a complete v7 map document."""
    map_uid = 1
    grid_uid = 2
    next_uid = 3

    tile_ids = _tile_ids(level.tiles.values())
    numeric_tiles = {position: tile_ids[proto] for position, proto in level.tiles.items()}
    chunks = encode_chunks(numeric_tiles)

    grid_components: list[dict[str, Any]] = [
        {"type": "MetaData"},
        {"type": "Transform", "parent": map_uid},
        {"type": "MapGrid", "chunks": chunks},
        {"type": "Broadphase"},
        {
            "type": "Physics",
            "bodyStatus": "InAir",
            "angularDamping": 0.05,
            "linearDamping": 0.05,
            "fixedRotation": False,
            "bodyType": "Dynamic",
        },
        {"type": "Fixtures", "fixtures": {}},
    ]
    if settings.station_id:
        grid_components.append({"type": "BecomesStation", "id": settings.station_id})
    grid_components.extend(
        [
            {"type": "OccluderTree"},
            {"type": "Shuttle", "dampingModifier": 0.25},
            {"type": "GridPathfinding"},
            {
                "type": "Gravity",
                "gravityShakeSound": _SoundPathSpecifier(path="/Audio/Effects/alert.ogg"),
            },
            {"type": "DecalGrid", "chunkCollection": {"version": 2, "nodes": []}},
            {"type": "SpreaderGrid"},
            {"type": "ImplicitRoof"},
        ]
    )

    map_components: list[dict[str, Any]] = [
        {"type": "MetaData", "name": settings.name},
        {"type": "Transform"},
        {"type": "Map", "mapPaused": True},
    ]
    if settings.z_stack_id:
        lowest = settings.lowest_z if settings.lowest_z is not None else level.z
        location = "Under" if level.z == lowest else "Above"
        map_components.append(
            {
                "type": "KsAutoZLevel",
                "location": location,
                "id": settings.z_stack_id,
            }
        )
    map_components.extend(
        [{"type": "GridTree"}, {"type": "Broadphase"}, {"type": "OccluderTree"}]
    )

    groups: dict[str, list[dict[str, Any]]] = {"": []}
    groups[""].append({"uid": grid_uid, "components": grid_components})
    groups[""].append({"uid": map_uid, "components": map_components})

    for placed in level.entities:
        entry: dict[str, Any] = {
            "uid": next_uid,
            "components": [_transform_entry(grid_uid, placed.x, placed.y, placed.rotation)],
        }
        next_uid += 1
        if placed.name:
            entry["components"].insert(0, {"type": "MetaData", "name": placed.name})
        groups.setdefault(placed.proto, []).append(entry)

    entity_sections = [{"proto": proto, "entities": entries} for proto, entries in groups.items()]
    # Sorted after the "" section so diffs between conversions stay small.
    entity_sections[1:] = sorted(entity_sections[1:], key=lambda section: section["proto"])

    entity_count = next_uid - 1  # uids 1..next_uid-1 all exist
    tilemap = {tile_id: proto for proto, tile_id in tile_ids.items()}
    document: dict[str, Any] = {
        "meta": {
            "format": 7,
            "category": settings.category,
            "engineVersion": settings.engine_version,
            "forkId": settings.fork_id,
            "forkVersion": settings.fork_version,
            "time": _format_time(settings.timestamp),
            "entityCount": entity_count,
        },
        "maps": [map_uid],
        "grids": [grid_uid],
        "orphans": [],
        "nullspace": [],
        "tilemap": dict(sorted(tilemap.items())),
        "entities": entity_sections,
    }
    text = yaml.dump(
        document,
        Dumper=_MapDumper,
        sort_keys=False,
        default_flow_style=False,
        allow_unicode=True,
        width=1_000_000,
        indent=2,
        line_break="\n",
    )
    return RenderedMap(
        text=text,
        entity_count=entity_count,
        chunk_count=len(chunks),
        tilemap=tilemap,
    )


def stack_id_for(name: str) -> str:
    """Station-wide identifier shared by every level of a multi-z map."""
    return _slug(name)
