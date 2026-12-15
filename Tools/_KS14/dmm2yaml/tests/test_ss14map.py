"""Map compilation and v7 serialisation tests."""

from __future__ import annotations

import unittest

from dmm2yaml.dmm import DmmAtom
from dmm2yaml.mapping import Rule, RuleSet
from dmm2yaml.ss14map import (
    CompiledLevel,
    MapSettings,
    PlacedEntity,
    compile_map,
    encode_chunks,
    render_level,
    stack_id_for,
)

from .helpers import decode_chunks, load_yaml, make_dmm, make_resolver


def rules() -> RuleSet:
    return RuleSet(
        tiles=[
            Rule(match="/turf/open/floor/iron", tile="FloorSteel"),
            Rule(match="/turf/closed/wall", tile="Plating", entity="WallSolid"),
            Rule(match="/turf/open/floor/catwalk_floor", tile="Lattice", entity="Catwalk"),
        ],
        objects=[
            Rule(match="/obj/structure/table", proto="Table"),
            Rule(match="/obj/structure/window", proto="Window", rot=False),
            Rule(match="/obj/effect", drop=True),
        ],
        source="tests",
    )


def sample_dmm():
    return make_dmm(
        width=2,
        height=2,
        cells={
            (1, 1, 1): [
                DmmAtom("/turf/open/floor/iron"),
                DmmAtom("/area/station/hallway"),
                DmmAtom("/obj/structure/table", {"dir": "4"}),
                DmmAtom("/obj/effect/decal/cleanable/dirt"),
            ],
            (2, 1, 1): [DmmAtom("/turf/closed/wall/r_wall")],
            (1, 2, 1): [DmmAtom("/turf/open/floor/catwalk_floor")],
            (2, 2, 1): [
                DmmAtom("/turf/open/floor/iron"),
                DmmAtom("/obj/structure/window", {"dir": "1"}),
            ],
        },
    )


class CompileTest(unittest.TestCase):
    def test_coordinates_tiles_and_entities(self) -> None:
        compiled = compile_map(sample_dmm(), make_resolver(rules=rules()))
        level = compiled.level_for(1)
        self.assertIsNotNone(level)
        self.assertEqual(level.tiles[(0, 1)], "FloorSteel")
        self.assertEqual(level.tiles[(1, 1)], "Plating")
        self.assertEqual(level.tiles[(0, 0)], "Lattice")
        self.assertEqual(level.tiles[(1, 0)], "FloorSteel")

        placed = {(entity.proto, entity.x, entity.y): entity for entity in level.entities}
        self.assertIn(("WallSolid", 1, 1), placed)
        self.assertIn(("Catwalk", 0, 0), placed)
        self.assertIn(("Table", 0, 1), placed)
        self.assertIn(("Window", 1, 0), placed)
        self.assertAlmostEqual(placed[("Table", 0, 1)].rotation, 1.5707963267948966)
        # Full-tile windows ignore the SS13 direction.
        self.assertIsNone(placed[("Window", 1, 0)].rotation)
        self.assertEqual(compiled.dropped["/obj/effect/decal/cleanable/dirt"], 1)

    def test_name_override(self) -> None:
        dmm = make_dmm(
            cells={
                (1, 1, 1): [
                    DmmAtom("/turf/open/floor/iron"),
                    DmmAtom("/obj/structure/table", {"name": '"Custom Table"'}),
                ]
            }
        )
        compiled = compile_map(dmm, make_resolver(rules=rules()))
        named = [entity for entity in compiled.level_for(1).entities if entity.proto == "Table"]
        self.assertEqual(named[0].name, "Custom Table")

    def test_missing_cells_are_space(self) -> None:
        dmm = make_dmm(width=2, height=2, cells={(1, 1, 1): [DmmAtom("/turf/open/floor/iron")]})
        compiled = compile_map(dmm, make_resolver(rules=rules()))
        level = compiled.level_for(1)
        self.assertEqual(level.tiles[(1, 0)], "Space")
        self.assertEqual(level.tile_count, 4)


class RenderTest(unittest.TestCase):
    def render(self, level: CompiledLevel | None = None, **settings) -> dict:
        level = level or compile_map(sample_dmm(), make_resolver(rules=rules())).level_for(1)
        merged = {"name": "Test Station"}
        merged.update(settings)
        rendered = render_level(level, MapSettings(**merged))
        return load_yaml(rendered.text)

    def test_document_shape(self) -> None:
        document = self.render()
        self.assertEqual(document["meta"]["format"], 7)
        self.assertEqual(document["meta"]["category"], "Map")
        self.assertEqual(document["maps"], [1])
        self.assertEqual(document["grids"], [2])
        self.assertEqual(document["orphans"], [])
        self.assertEqual(document["nullspace"], [])
        self.assertEqual(document["meta"]["entityCount"], len(
            [
                entry
                for section in document["entities"]
                for entry in section["entities"]
            ]
        ))

    def test_tilemap_starts_with_space(self) -> None:
        document = self.render()
        self.assertEqual(document["tilemap"][0], "Space")
        self.assertEqual(
            set(document["tilemap"].values()),
            {"Space", "FloorSteel", "Plating", "Lattice"},
        )
        self.assertEqual(len(set(document["tilemap"])), 4)

    def test_chunks_round_trip(self) -> None:
        document = self.render()
        tile_ids = decode_chunks(document)
        tilemap = document["tilemap"]
        self.assertEqual(tilemap[tile_ids[(0, 1)]], "FloorSteel")
        self.assertEqual(tilemap[tile_ids[(1, 1)]], "Plating")
        self.assertEqual(tilemap[tile_ids[(0, 0)]], "Lattice")
        self.assertEqual(tilemap[tile_ids[(1, 0)]], "FloorSteel")
        # Space tiles are not encoded.
        self.assertNotIn((2, 0), tile_ids)

    def test_entity_positions_and_rotation(self) -> None:
        document = self.render()
        transforms = {}
        for section in document["entities"]:
            proto = section["proto"]
            if not proto:
                continue
            for entry in section["entities"]:
                transform = next(
                    component
                    for component in entry["components"]
                    if component["type"] == "Transform"
                )
                transforms[proto] = transform
        self.assertEqual(transforms["Table"]["pos"], "0.5,1.5")
        self.assertEqual(transforms["Table"]["rot"], "1.5707963267948966 rad")
        self.assertNotIn("rot", transforms["Window"])
        self.assertEqual(transforms["Table"]["parent"], 2)

    def test_multi_z_linking(self) -> None:
        low = CompiledLevel(z=1, width=1, height=1, tiles={(0, 0): "Plating"})
        high = CompiledLevel(z=2, width=1, height=1, tiles={(0, 0): "Plating"})
        settings = {"name": "Zed", "z_stack_id": "zed", "lowest_z": 1}

        low_doc = self.render(low, **settings)
        high_doc = self.render(high, **settings)
        low_map = next(
            entry
            for entry in low_doc["entities"][0]["entities"]
            if any(c["type"] == "Map" for c in entry["components"])
        )
        high_map = next(
            entry
            for entry in high_doc["entities"][0]["entities"]
            if any(c["type"] == "Map" for c in entry["components"])
        )
        low_z = next(c for c in low_map["components"] if c["type"] == "KsAutoZLevel")
        high_z = next(c for c in high_map["components"] if c["type"] == "KsAutoZLevel")
        self.assertEqual(low_z["location"], "Under")
        self.assertEqual(high_z["location"], "Above")
        self.assertEqual(low_z["id"], "zed")

    def test_no_z_link_without_stack(self) -> None:
        document = self.render()
        for section in document["entities"]:
            for entry in section["entities"]:
                self.assertFalse(
                    any(c["type"] == "KsAutoZLevel" for c in entry["components"])
                )

    def test_empty_level_has_no_chunks(self) -> None:
        level = CompiledLevel(z=1, width=1, height=1, tiles={(0, 0): "Space"})
        rendered = render_level(level, MapSettings(name="Empty"))
        document = load_yaml(rendered.text)
        self.assertEqual(rendered.chunk_count, 0)
        self.assertEqual(document["meta"]["entityCount"], 2)

    def test_gravity_sound_keeps_its_tag(self) -> None:
        rendered = render_level(
            CompiledLevel(z=1, width=1, height=1, tiles={(0, 0): "Space"}),
            MapSettings(name="Empty"),
        )
        self.assertIn("!type:SoundPathSpecifier", rendered.text)
        self.assertIn("gravityShakeSound:", rendered.text)

    def test_stack_id_is_a_slug(self) -> None:
        self.assertEqual(stack_id_for("Meta Station MK2"), "meta-station-mk2")


class EncodeChunksTest(unittest.TestCase):
    def test_negative_and_boundary_coordinates(self) -> None:
        chunks = encode_chunks({(-1, -1): 1, (16, 16): 2, (0, 0): 3})
        self.assertEqual(set(chunks), {"-1,-1", "0,0", "1,1"})
        for key, chunk in chunks.items():
            self.assertEqual(chunk["version"], 7)
            self.assertEqual(chunk["ind"], key)


if __name__ == "__main__":
    unittest.main()
