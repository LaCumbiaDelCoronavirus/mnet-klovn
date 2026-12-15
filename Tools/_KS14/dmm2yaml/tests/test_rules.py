"""Validate the curated rules against the real prototype catalogue."""

from __future__ import annotations

import unittest
from pathlib import Path

from dmm2yaml.catalog import load_catalog
from dmm2yaml.dm import DmIndex
from dmm2yaml.dmm import DmmAtom
from dmm2yaml.mapping import MappingResolver, RuleSet

from .helpers import repo_root

PROJECT = Path(__file__).resolve().parents[1]


@unittest.skipIf(repo_root() is None, "repository prototypes are not available")
class RealRulesTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.catalog = load_catalog(repo_root(), cache_dir=PROJECT / ".cache")
        cls.rules = RuleSet.load(PROJECT / "data" / "mappings.yml")
        cls.resolver = MappingResolver(cls.catalog, DmIndex(), cls.rules)

    def resolve_turf(self, typepath: str):
        return self.resolver.resolve_turf(typepath)

    def resolve_object(self, typepath: str):
        return self.resolver.resolve_object(typepath)

    def rotation(self, typepath: str, variables: dict[str, str] | None = None):
        target = self.resolve_object(typepath)
        return self.resolver.rotation_for(DmmAtom(typepath, variables or {}), target)

    def test_every_rule_target_exists(self) -> None:
        problems: list[str] = []
        for name, rules in (("tile", self.rules.tiles), ("object", self.rules.objects)):
            for rule in rules:
                targets = [
                    (rule.match, rule.proto, rule.tile, rule.entity),
                    *(
                        (f"{rule.match} variant", variant.proto, variant.tile, variant.entity)
                        for variant in rule.variants
                    ),
                ]
                for label, proto, tile, entity in targets:
                    if proto and not self.catalog.is_entity(proto):
                        problems.append(f"{name} {label}: no entity {proto}")
                    if tile and not self.catalog.is_tile(tile):
                        problems.append(f"{name} {label}: no tile {tile}")
                    if entity and not self.catalog.is_entity(entity):
                        problems.append(f"{name} {label}: no entity {entity}")
        self.assertEqual(problems, [])

    def test_turfs(self) -> None:
        self.assertEqual(self.resolve_turf("/turf/open/floor/iron").tile, "FloorSteel")
        self.assertEqual(self.resolve_turf("/turf/open/floor/plating").tile, "Plating")
        self.assertEqual(self.resolve_turf("/turf/open/space/basic").tile, "Space")

        wall = self.resolve_turf("/turf/closed/wall/r_wall")
        self.assertEqual(wall.tile, "Plating")
        self.assertEqual(wall.entity, "WallReinforced")

        catwalk = self.resolve_turf("/turf/open/floor/catwalk_floor/iron")
        self.assertEqual(catwalk.tile, "Lattice")
        self.assertEqual(catwalk.entity, "Catwalk")

        asteroid = self.resolve_turf("/turf/closed/mineral/volcanic")
        self.assertEqual(asteroid.entity, "WallRockBasalt")

    def test_doors_and_windows(self) -> None:
        self.assertEqual(
            self.resolve_object("/obj/machinery/door/airlock/maintenance").proto,
            "AirlockMaint",
        )
        self.assertEqual(
            self.resolve_object("/obj/machinery/door/airlock/external/glass").proto,
            "AirlockExternalGlass",
        )
        self.assertEqual(
            self.resolve_object("/obj/machinery/door/airlock/public/glass").proto,
            "AirlockGlass",
        )
        self.assertFalse(
            self.resolve_object("/obj/structure/window/reinforced/spawner").rotatable
        )
        self.assertEqual(
            self.resolve_object(
                "/obj/structure/window/reinforced/spawner/directional/west"
            ).proto,
            "WindowReinforcedDirectional",
        )

    def test_lighting_and_wall_mounts(self) -> None:
        self.assertEqual(
            self.resolve_object("/obj/machinery/light/small/directional/east").proto,
            "PoweredSmallLight",
        )
        self.assertEqual(
            self.resolve_object("/obj/machinery/light/floor").proto,
            "PoweredSmallLight",
        )
        self.assertEqual(
            self.resolve_object("/obj/machinery/light_switch/directional/west").proto,
            "ApcNetSwitchDirectional",
        )
        self.assertEqual(
            self.resolve_object("/obj/machinery/power/apc/auto_name/directional/north").proto,
            "APCBasic",
        )
        self.assertEqual(
            self.resolve_object("/obj/machinery/airalarm/directional/north").proto,
            "AirAlarm",
        )

    def test_rotations(self) -> None:
        self.assertEqual(
            self.rotation("/obj/machinery/light/small/directional/east"), 90.0
        )
        self.assertEqual(
            self.rotation("/obj/machinery/airalarm/directional/north"), 180.0
        )
        self.assertEqual(
            self.rotation(
                "/obj/structure/window/reinforced/spawner/directional/west"
            ),
            270.0,
        )
        self.assertEqual(
            self.rotation("/obj/machinery/door/airlock/maintenance", {"dir": "4"}),
            90.0,
        )

    def test_atmospherics_use_shape_spawners(self) -> None:
        distro = self.resolve_object(
            "/obj/machinery/atmospherics/pipe/smart/manifold4w/supply/hidden/layer4"
        )
        self.assertEqual(distro.proto, "KsPipeShapeSpawnerDistro")

        waste = self.resolve_object(
            "/obj/machinery/atmospherics/pipe/smart/manifold4w/scrubbers/hidden/layer2"
        )
        self.assertEqual(waste.proto, "KsPipeShapeSpawnerWaste")

        manifold = self.resolve_object(
            "/obj/machinery/atmospherics/pipe/layer_manifold/supply/scrubbers"
        )
        self.assertEqual(manifold.proto, "KsPipeShapeSpawnerDistroWaste")

        self.assertEqual(
            self.resolve_object(
                "/obj/machinery/atmospherics/components/unary/vent_pump/on/layer2"
            ).proto,
            "KsPipeShapeSpawnerVent",
        )
        self.assertEqual(
            self.resolve_object(
                "/obj/machinery/atmospherics/components/unary/vent_scrubber/on/layer4"
            ).proto,
            "KsPipeShapeSpawnerScrubber",
        )

    def test_cables_and_tables(self) -> None:
        self.assertEqual(self.resolve_object("/obj/structure/cable").proto, "CableMV")
        self.assertEqual(
            self.resolve_object("/obj/structure/cable/layer1").proto, "CableHV"
        )
        self.assertEqual(
            self.resolve_object("/obj/structure/cable/layer3").proto, "CableApcExtension"
        )
        self.assertEqual(
            self.resolve_object("/obj/structure/table/reinforced").proto,
            "TableReinforced",
        )
        self.assertEqual(
            self.resolve_object("/obj/structure/table/wood").proto, "TableWood"
        )

    def test_drops(self) -> None:
        for typepath in (
            "/obj/effect/turf_decal/stripes/line",
            "/obj/effect/decal/cleanable/dirt",
            "/obj/structure/sign/directions/evac",
            "/obj/item/storage/bag/plants",
        ):
            self.assertIsNone(self.resolve_object(typepath).proto, typepath)


if __name__ == "__main__":
    unittest.main()
