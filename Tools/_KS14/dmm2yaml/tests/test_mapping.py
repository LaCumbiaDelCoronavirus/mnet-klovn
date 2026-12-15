"""Mapping rules, learned cache, LLM fallback and rotation tests."""

from __future__ import annotations

import tempfile
import unittest
from pathlib import Path

from dmm2yaml.catalog import Catalog
from dmm2yaml.dmm import DmmAtom
from dmm2yaml.mapping import (
    LearnedCache,
    MappingResolver,
    Rule,
    RuleSet,
    RuleVariant,
    direction_from_path,
    parse_mapping_report,
)

from .helpers import make_catalog, make_dmm, make_resolver


class CandidateCatalog(Catalog):
    def find_entity_candidates(self, *args, **kwargs):  # noqa: D401 - test stub
        return ["Table"]


class FakeLlm:
    def __init__(self, answers: dict[str, dict]):
        self.answers = answers
        self.calls = 0
        self.questions: list[dict] = []

    def map_objects(self, questions):
        self.calls += 1
        self.questions.extend(questions)
        answers = {
            question["typepath"]: self.answers[question["typepath"]]
            for question in questions
            if question["typepath"] in self.answers
        }
        return answers, {"prompt_tokens": 10, "completion_tokens": 5}


def base_rules() -> RuleSet:
    return RuleSet(
        tiles=[
            Rule(match="/turf/open/floor/iron", tile="FloorSteel"),
            Rule(match="/turf/closed/wall", tile="Plating", entity="WallSolid"),
            Rule(match="/turf/open/floor/catwalk_floor", tile="Lattice", entity="Catwalk"),
        ],
        objects=[
            Rule(
                match="/obj/machinery/light",
                proto="Poweredlight",
                variants=[RuleVariant(contains=("emergency",), proto="EmergencyLight")],
            ),
            Rule(match="/obj/machinery/light/small", proto="PoweredSmallLight"),
            Rule(match="/obj/structure/table", proto="Table"),
            Rule(match="/obj/structure/table/reinforced", proto="TableReinforced"),
            Rule(match="/obj/effect", drop=True),
            Rule(match="/obj/structure/window", proto="Window", rot=False),
            Rule(match="/obj/machinery/door/airlock", proto="Airlock"),
        ],
        source="tests",
    )


class RuleResolutionTest(unittest.TestCase):
    def test_longest_prefix_wins(self) -> None:
        resolver = make_resolver(rules=base_rules())
        self.assertEqual(
            resolver.resolve_object("/obj/machinery/light").proto, "Poweredlight"
        )
        self.assertEqual(
            resolver.resolve_object("/obj/machinery/light/small").proto,
            "PoweredSmallLight",
        )
        self.assertEqual(
            resolver.resolve_object("/obj/structure/table/reinforced").proto,
            "TableReinforced",
        )
        self.assertEqual(
            resolver.resolve_object("/obj/structure/table/reinforced").source,
            "rule:/obj/structure/table/reinforced",
        )

    def test_drop_rule_has_no_prototype(self) -> None:
        resolver = make_resolver(rules=base_rules())
        target = resolver.resolve_object("/obj/effect/turf_decal/stripes/line")
        self.assertIsNone(target.proto)
        self.assertTrue(target.source.startswith("rule:"))


    def test_unmapped_object_is_reported(self) -> None:
        resolver = make_resolver(rules=base_rules())
        plan = resolver.plan_map(
            make_dmm(
                cells={
                    (1, 1, 1): [
                        DmmAtom("/turf/open/floor/iron"),
                        DmmAtom("/obj/machinery/unknown_thing"),
                    ]
                }
            )
        )
        self.assertIn("/obj/machinery/unknown_thing", plan.unknown)
        self.assertEqual(plan.unknown["/obj/machinery/unknown_thing"].reason, "no matching rule")
        self.assertEqual(plan.objects["/obj/machinery/unknown_thing"].source, "unmapped")

    def test_wall_gives_tile_and_entity(self) -> None:
        resolver = make_resolver(rules=base_rules())
        target = resolver.resolve_turf("/turf/closed/wall/r_wall")
        self.assertEqual(target.tile, "Plating")
        self.assertEqual(target.entity, "WallSolid")

    def test_unknown_turf_defaults(self) -> None:
        resolver = make_resolver(rules=base_rules())
        target = resolver.resolve_turf("/turf/open/floor/weird_future_floor")
        self.assertEqual(target.tile, "Plating")
        self.assertEqual(target.source, "default")
        wall = resolver.resolve_turf("/turf/closed/weird_wall")
        self.assertEqual(wall.tile, "Plating")
        self.assertEqual(wall.entity, "WallSolid")
        space = resolver.resolve_turf("/turf/open/space/basic")
        self.assertEqual(space.tile, "Space")


class LearnedCacheTest(unittest.TestCase):
    def test_round_trip(self) -> None:
        with tempfile.TemporaryDirectory() as temp:
            path = Path(temp) / "learned.yml"
            cache = LearnedCache(path)
            cache.set_object("/obj/weird/table", {"proto": "Table"})
            cache.set_tile("/turf/weird/floor", {"tile": "FloorDark"})
            self.assertTrue(cache.save())

            loaded = LearnedCache(path)
            self.assertEqual(loaded.get_object("/obj/weird/table"), {"proto": "Table"})
            self.assertEqual(loaded.get_tile("/turf/weird/floor"), {"tile": "FloorDark"})

    def test_rules_beat_learned_answers(self) -> None:
        with tempfile.TemporaryDirectory() as temp:
            cache = LearnedCache(Path(temp) / "learned.yml")
            cache.set_object("/obj/structure/table", {"proto": "Chair"})
            resolver = make_resolver(rules=base_rules(), learned=cache)
            self.assertEqual(resolver.resolve_object("/obj/structure/table").proto, "Table")

    def test_disabled_cache_is_read_only(self) -> None:
        cache = LearnedCache(None, enabled=False)
        self.assertFalse(cache.save())
        cache.set_object("/obj/thing", {"proto": "Table"})
        self.assertIsNone(cache.get_object("/obj/thing"))

    def test_learned_drop(self) -> None:
        with tempfile.TemporaryDirectory() as temp:
            cache = LearnedCache(Path(temp) / "learned.yml")
            cache.set_object("/obj/weird/thing", {"drop": True})
            resolver = make_resolver(rules=base_rules(), learned=cache)
            target = resolver.resolve_object("/obj/weird/thing")
            self.assertIsNone(target.proto)
            self.assertEqual(target.source, "learned")


class LlmFallbackTest(unittest.TestCase):
    def make_llm_resolver(self, answers: dict[str, dict]):
        catalog = CandidateCatalog(
            source="tests",
            generated_at=0.0,
            entities=make_catalog().entities,
            tiles=make_catalog().tiles,
        )
        llm = FakeLlm(answers)
        resolver = make_resolver(catalog=catalog, rules=base_rules(), llm=llm)
        return resolver, llm

    def test_answer_is_validated_and_learned(self) -> None:
        resolver, llm = self.make_llm_resolver({"/obj/machinery/widget": {"proto": "Table"}})
        with tempfile.TemporaryDirectory() as temp:
            resolver.learned = LearnedCache(Path(temp) / "learned.yml")
            plan = resolver.plan_map(
                make_dmm(cells={(1, 1, 1): [DmmAtom("/obj/machinery/widget")]})
            )
        self.assertEqual(plan.objects["/obj/machinery/widget"].proto, "Table")
        self.assertEqual(plan.llm_requests, 1)
        self.assertEqual(plan.learned_updated, 1)
        self.assertNotIn("/obj/machinery/widget", plan.unknown)
        self.assertEqual(llm.questions[0]["candidates"], ["Table|table"])

    def test_display_name_echo_is_normalised(self) -> None:
        resolver, _ = self.make_llm_resolver(
            {"/obj/machinery/widget": {"proto": "Table|table"}}
        )
        with tempfile.TemporaryDirectory() as temp:
            resolver.learned = LearnedCache(Path(temp) / "learned.yml")
            plan = resolver.plan_map(
                make_dmm(cells={(1, 1, 1): [DmmAtom("/obj/machinery/widget")]})
            )
        self.assertEqual(plan.objects["/obj/machinery/widget"].proto, "Table")

    def test_invalid_answer_stays_unknown(self) -> None:
        resolver, _ = self.make_llm_resolver(
            {"/obj/machinery/widget": {"proto": "NotAPrototype"}}
        )
        plan = resolver.plan_map(
            make_dmm(cells={(1, 1, 1): [DmmAtom("/obj/machinery/widget")]})
        )
        self.assertIn("/obj/machinery/widget", plan.unknown)
        self.assertIn("unknown entity", plan.unknown["/obj/machinery/widget"].reason)

    def test_null_answer_drops_and_learns(self) -> None:
        resolver, _ = self.make_llm_resolver(
            {"/obj/machinery/widget": {"drop": True, "reason": "no equivalent"}}
        )
        with tempfile.TemporaryDirectory() as temp:
            resolver.learned = LearnedCache(Path(temp) / "learned.yml")
            plan = resolver.plan_map(
                make_dmm(cells={(1, 1, 1): [DmmAtom("/obj/machinery/widget")]})
            )
        self.assertIsNone(plan.objects["/obj/machinery/widget"].proto)
        self.assertEqual(plan.objects["/obj/machinery/widget"].source, "llm:drop")
        self.assertEqual(resolver.learned.get_object("/obj/machinery/widget")["drop"], True)


class RotationTest(unittest.TestCase):
    def setUp(self) -> None:
        self.resolver = make_resolver(rules=base_rules())

    def rotation(self, typepath: str, variables: dict[str, str] | None = None):
        target = self.resolver.resolve_object(typepath)
        return self.resolver.rotation_for(DmmAtom(typepath, variables or {}), target)

    def test_cardinal_directions(self) -> None:
        self.assertEqual(self.rotation("/obj/machinery/door/airlock", {"dir": "2"}), 0.0)
        self.assertEqual(self.rotation("/obj/machinery/door/airlock", {"dir": "4"}), 90.0)
        self.assertEqual(self.rotation("/obj/machinery/door/airlock", {"dir": "1"}), 180.0)
        self.assertEqual(self.rotation("/obj/machinery/door/airlock", {"dir": "8"}), 270.0)

    def test_direction_encoded_in_the_path(self) -> None:
        self.assertEqual(
            self.rotation("/obj/machinery/door/airlock/directional/east"), 90.0
        )
        self.assertEqual(
            self.rotation("/obj/machinery/door/airlock/directional/west"), 270.0
        )
        self.assertIsNone(direction_from_path("/obj/machinery/door/airlock"))

    def test_explicit_rot_var_wins(self) -> None:
        self.assertEqual(
            self.rotation("/obj/machinery/door/airlock", {"dir": "1", "rot": "1.5"}),
            1.5,
        )

    def test_full_tile_prototypes_never_rotate(self) -> None:
        target = self.resolver.resolve_object("/obj/structure/window")
        self.assertFalse(target.rotatable)
        self.assertIsNone(self.resolver.rotation_for(DmmAtom("/obj/structure/window"), target))

    def test_report_contains_unknowns(self) -> None:
        plan = self.resolver.plan_map(
            make_dmm(cells={(1, 1, 1): [DmmAtom("/obj/machinery/unknown")]})
        )
        report = parse_mapping_report(plan)
        self.assertEqual(report["llm"]["requests"], 0)
        self.assertTrue(any(entry["typepath"] == "/obj/machinery/unknown" for entry in report["unknown"]))


if __name__ == "__main__":
    unittest.main()
