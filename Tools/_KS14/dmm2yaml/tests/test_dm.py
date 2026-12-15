"""DreamMaker index tests: inheritance, defaults and directional helpers."""

from __future__ import annotations

import tempfile
import unittest
from pathlib import Path

from dmm2yaml.dm import DmIndex

SOURCE = """
/mob
	name = "mob"

/obj/machinery/light
	name = "light fixture"
	desc = "A light."
	icon_state = "tube"
	dir = 5

/obj/machinery/light/small
	name = "small light"

/obj/machinery/airalarm
	name = "air alarm"
	dir = 2

MAPPING_DIRECTIONAL_HELPERS(/obj/machinery/airalarm, 28)
"""


class DmIndexTest(unittest.TestCase):
    def setUp(self) -> None:
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        (self.root / "machines.dm").write_text(SOURCE, encoding="utf-8")
        self.index = DmIndex()
        self.index.load_tree(self.root)

    def test_inheritance_and_overrides(self) -> None:
        light = self.index.resolve("/obj/machinery/light")
        self.assertEqual(light.name, "light fixture")
        self.assertEqual(light.icon_state, "tube")
        self.assertEqual(light.dir, 5)

        small = self.index.resolve("/obj/machinery/light/small")
        self.assertEqual(small.name, "small light")
        # Inherited from /obj/machinery/light.
        self.assertEqual(small.icon_state, "tube")
        self.assertEqual(small.dir, 5)

    def test_unknown_paths_use_the_last_segment(self) -> None:
        resolved = self.index.resolve("/obj/machinery/very_odd_thing")
        self.assertEqual(resolved.name, "very odd thing")
        self.assertEqual(resolved.dir, 2)

    def test_simple_assignment(self) -> None:
        (self.root / "world.dm").write_text("obj/global = 1\n", encoding="utf-8")
        index = DmIndex()
        index.load_file(self.root / "world.dm")
        self.assertEqual(index.files_read, 1)

    def test_directional_helpers_from_macro(self) -> None:
        north = self.index.resolve("/obj/machinery/airalarm/directional/north")
        self.assertEqual(north.dir, 1)
        self.assertEqual(north.pixel_y, 28)

        south = self.index.resolve("/obj/machinery/airalarm/directional/south")
        self.assertEqual(south.dir, 2)
        self.assertEqual(south.pixel_y, -28)

        east = self.index.resolve("/obj/machinery/airalarm/directional/east")
        self.assertEqual(east.dir, 4)
        self.assertEqual(east.pixel_x, 28)

        west = self.index.resolve("/obj/machinery/airalarm/directional/west")
        self.assertEqual(west.dir, 8)
        self.assertEqual(west.pixel_x, -28)

    def test_diagonal_helpers(self) -> None:
        (self.root / "diagonal.dm").write_text(
            "MAPPING_DIAGONAL_HELPERS(/obj/machinery/widget, 12)\n", encoding="utf-8"
        )
        index = DmIndex()
        index.load_tree(self.root)
        northeast = index.resolve("/obj/machinery/widget/directional/northeast")
        self.assertEqual(northeast.dir, 5)
        self.assertEqual((northeast.pixel_x, northeast.pixel_y), (12, 12))
        southwest = index.resolve("/obj/machinery/widget/directional/southwest")
        self.assertEqual(southwest.dir, 10)
        self.assertEqual((southwest.pixel_x, southwest.pixel_y), (-12, -12))

    def test_tolerant_of_malformed_lines(self) -> None:
        bad = self.root / "bad.dm"
        bad.write_text(
            "/obj/thing\n"
            "\tname = \"thing\"\n"
            "\tthis line is nonsense\n"
            "\tproc/do_thing()\n"
            "\t\tsrc.name = \"no\"\n"
            "/datum/other\n"
            "\tdesc = \"other\"\n",
            encoding="utf-8",
        )
        index = DmIndex()
        index.load_file(bad)
        self.assertEqual(index.resolve("/obj/thing").name, "thing")
        self.assertEqual(index.resolve("/datum/other").desc, "other")

    def test_stats(self) -> None:
        stats = self.index.stats()
        self.assertGreaterEqual(stats["types"], 4)
        self.assertGreaterEqual(stats["files"], 1)


if __name__ == "__main__":
    unittest.main()
