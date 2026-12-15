"""Shared fixtures for the dmm2yaml test-suite."""

from __future__ import annotations

import base64
import struct
from pathlib import Path

import yaml

from dmm2yaml.catalog import Catalog, EntityProto, TileProto
from dmm2yaml.dm import DmIndex
from dmm2yaml.dmm import DmmAtom, DmmCell, DmmMap
from dmm2yaml.mapping import LearnedCache, MappingResolver, RuleSet


def repo_root() -> Path | None:
    here = Path(__file__).resolve()
    for parent in here.parents:
        if (parent / "Resources" / "Prototypes").is_dir():
            return parent
    return None


class TolerantLoader(yaml.SafeLoader):
    """SafeLoader that keeps unknown ``!type:...`` tags as plain mappings."""


def _unknown_tag(loader: TolerantLoader, suffix: str, node: yaml.Node):
    if isinstance(node, yaml.MappingNode):
        return loader.construct_mapping(node, deep=True)
    if isinstance(node, yaml.SequenceNode):
        return loader.construct_sequence(node, deep=True)
    return loader.construct_scalar(node)


TolerantLoader.add_multi_constructor("!", _unknown_tag)


def load_yaml(text: str):
    return yaml.load(text, Loader=TolerantLoader)


def make_catalog() -> Catalog:
    entities = {
        proto_id: EntityProto(id=proto_id, name=name)
        for proto_id, name in {
            "Table": "table",
            "TableReinforced": "reinforced table",
            "Chair": "chair",
            "WallSolid": "wall",
            "WallReinforced": "reinforced wall",
            "Airlock": "airlock",
            "AirlockMaint": "maintenance access",
            "Poweredlight": "light",
            "PoweredSmallLight": "small light",
            "EmergencyLight": "emergency light",
            "AirAlarm": "air alarm",
            "Window": "window",
            "ReinforcedWindow": "reinforced window",
            "WindowDirectional": "directional window",
            "WindowReinforcedDirectional": "directional reinforced window",
            "Catwalk": "catwalk",
            "APCBasic": "APC",
            "ClosetEmergencyFilledRandom": "emergency closet",
            "KsPipeShapeSpawnerDistro": "distro pipe spawner",
            "KsPipeShapeSpawnerWaste": "waste pipe spawner",
            "Grille": "grille",
        }.items()
    }
    tiles = {
        proto_id: TileProto(id=proto_id, name=name)
        for proto_id, name in {
            "Space": "space",
            "Plating": "plating",
            "FloorSteel": "steel floor",
            "FloorDark": "dark floor",
            "Lattice": "lattice",
        }.items()
    }
    return Catalog(source="tests", generated_at=0.0, entities=entities, tiles=tiles)


def make_rules(objects=None, tiles=None) -> RuleSet:
    return RuleSet(
        tiles=list(tiles or []),
        objects=list(objects or []),
        source="tests",
    )


def make_resolver(
    *,
    rules: RuleSet | None = None,
    learned: LearnedCache | None = None,
    llm=None,
    dm_index: DmIndex | None = None,
    catalog: Catalog | None = None,
    relearn: bool = False,
    batch_size: int = 8,
) -> MappingResolver:
    return MappingResolver(
        catalog or make_catalog(),
        dm_index or DmIndex(),
        rules or make_rules(),
        learned=learned,
        llm=llm,
        relearn=relearn,
        batch_size=batch_size,
    )


def make_dmm(
    *,
    width: int = 1,
    height: int = 1,
    depth: int = 1,
    cells: dict[tuple[int, int, int], list[DmmAtom]] | None = None,
    path: str = "test.dmm",
) -> DmmMap:
    if cells is None:
        cells = {(1, 1, 1): [DmmAtom("/turf/open/space")]}
    built: dict[tuple[int, int, int], DmmCell] = {}
    for (x, y, z), atoms in cells.items():
        built[(x, y, z)] = DmmCell(x, y, z, atoms)
    return DmmMap(
        path=path,
        cells=built,
        width=width,
        height=height,
        depth=depth,
        definitions={},
    )


def decode_chunks(document: dict) -> dict[tuple[int, int], int]:
    """Decode a rendered map's MapGrid chunks back to ``(x, y) -> tile id``."""
    grid = None
    for section in document.get("entities", []):
        for entry in section.get("entities", []):
            if any(
                component.get("type") == "MapGrid"
                for component in entry.get("components", [])
            ):
                grid = entry
                break
        if grid is not None:
            break
    if grid is None:
        raise AssertionError("rendered map has no MapGrid entity")
    chunks = next(
        component["chunks"]
        for component in grid["components"]
        if component.get("type") == "MapGrid"
    )
    tiles: dict[tuple[int, int], int] = {}
    for key, chunk in chunks.items():
        chunk_x, chunk_y = (int(value) for value in key.split(","))
        payload = base64.b64decode(chunk["tiles"])
        assert len(payload) == 16 * 16 * 7
        for index in range(16 * 16):
            tile_id, _, _, _ = struct.unpack_from("<iBBB", payload, index * 7)
            if tile_id:
                tiles[(chunk_x * 16 + index % 16, chunk_y * 16 + index // 16)] = tile_id
    return tiles
