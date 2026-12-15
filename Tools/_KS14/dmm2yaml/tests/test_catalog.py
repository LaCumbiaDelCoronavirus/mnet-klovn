"""Catalogue tests against the live prototypes in this repository."""

from __future__ import annotations

import unittest
from pathlib import Path

from dmm2yaml.catalog import load_catalog

from .helpers import repo_root

PROJECT = Path(__file__).resolve().parents[1]


@unittest.skipIf(repo_root() is None, "repository prototypes are not available")
class CatalogTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.catalog = load_catalog(repo_root(), cache_dir=PROJECT / ".cache")

    def test_expected_prototypes_exist(self) -> None:
        for proto in (
            "WallSolid",
            "WallReinforced",
            "Airlock",
            "AirlockMaint",
            "ReinforcedWindow",
            "WindowReinforcedDirectional",
            "Poweredlight",
            "APCBasic",
            "AirAlarm",
            "Catwalk",
            "CableMV",
            "TableReinforced",
            "KsPipeShapeSpawnerDistro",
        ):
            self.assertIn(proto, self.catalog.entities, proto)
        self.assertIn("Space", self.catalog.tiles)
        self.assertIn("Plating", self.catalog.tiles)
        self.assertIn("FloorSteel", self.catalog.tiles)

    def test_abstract_prototypes_are_flagged(self) -> None:
        self.assertTrue(self.catalog.entities["VendingMachine"].abstract)
        self.assertFalse(self.catalog.entities["VendingMachineSnack"].abstract)

    def test_tiles(self) -> None:
        self.assertIn("Space", self.catalog.tiles)
        self.assertIn("Plating", self.catalog.tiles)
        self.assertTrue(self.catalog.tiles["Space"].is_space)

    def test_entity_components_are_resolved_from_parents(self) -> None:
        airlock = self.catalog.entities["Airlock"]
        self.assertTrue(airlock.has_sprite)
        self.assertIn("Transform", airlock.components)
        self.assertTrue(airlock.parents)

    def test_entity_search_ranks_the_obvious_answer_first(self) -> None:
        candidates = self.catalog.find_entity_candidates(
            "/obj/machinery/airalarm", name="air alarm", limit=10
        )
        self.assertEqual(candidates[0], "AirAlarm")

        candidates = self.catalog.find_entity_candidates(
            "/obj/structure/table", name="table", limit=10
        )
        self.assertIn("Table", candidates[:3])

        candidates = self.catalog.find_entity_candidates(
            "/obj/machinery/power/apc", name="area power controller", limit=10
        )
        self.assertTrue(any(candidate.startswith("APC") for candidate in candidates))

    def test_tile_search(self) -> None:
        candidates = self.catalog.find_tile_candidates(
            "/turf/open/floor/iron", name="floor", limit=10
        )
        self.assertIn("FloorSteel", candidates)

    def test_localisation_is_loaded(self) -> None:
        self.assertTrue(self.catalog.locale)
        keys = [key for key in self.catalog.locale if key.startswith("ent-")]
        self.assertTrue(keys)
        self.assertNotEqual(self.catalog.localized(keys[0]), keys[0])


if __name__ == "__main__":
    unittest.main()
