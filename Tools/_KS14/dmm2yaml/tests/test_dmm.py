"""DMM parser tests: TGM columns, variables, dimensions and warnings."""

from __future__ import annotations

import tempfile
import unittest
from pathlib import Path

from dmm2yaml.dmm import DmmParseError, parse_dmm

TGM_MAP = """//MAP CONVERTED BY dmm2tgm.py
"a" = (
/turf/open/floor/iron,
/area/station/hallway,
/obj/machinery/light/directional/north,
/obj/machinery/door/airlock/maintenance{name = "Maint"},
/obj/structure/table{dir = 4; pixel_x = 8}
)
"b" = (
/turf/open/floor/plating,
/area/station/maintenance
)
(1,1,1) = {"
ab
ba
"}
(2,1,1) = {"
ba
ab
"}
"""


def write_map(text: str) -> Path:
    handle = tempfile.NamedTemporaryFile("w", suffix=".dmm", delete=False)
    handle.write(text)
    handle.close()
    return Path(handle.name)


class DmmParserTest(unittest.TestCase):
    def test_tgm_columns_and_dimensions(self) -> None:
        path = write_map(TGM_MAP)
        self.addCleanup(path.unlink)
        dmm = parse_dmm(path)

        self.assertEqual((dmm.width, dmm.height, dmm.depth), (4, 2, 1))
        self.assertEqual(dmm.stats()["cells"], 8)
        self.assertEqual(dmm.warnings, [])

        cell = dmm.cells[(1, 1, 1)]
        self.assertIsNotNone(cell.turf)
        self.assertEqual(cell.turf.typepath, "/turf/open/floor/iron")
        self.assertEqual(cell.area.typepath, "/area/station/hallway")
        self.assertEqual(
            [atom.typepath for atom in cell.objects],
            [
                "/obj/machinery/light/directional/north",
                "/obj/machinery/door/airlock/maintenance",
                "/obj/structure/table",
            ],
        )
        self.assertEqual(dmm.cells[(2, 1, 1)].turf.typepath, "/turf/open/floor/plating")
        self.assertEqual(dmm.cells[(2, 2, 1)].turf.typepath, "/turf/open/floor/iron")
        # The second 2x2 block starts at cell (3,1), not at the block index.
        self.assertEqual(dmm.cells[(3, 1, 1)].turf.typepath, "/turf/open/floor/plating")
        self.assertEqual(dmm.cells[(4, 1, 1)].turf.typepath, "/turf/open/floor/iron")
        self.assertEqual(dmm.cells[(4, 2, 1)].turf.typepath, "/turf/open/floor/plating")

    def test_variables_are_preserved_raw(self) -> None:
        path = write_map(TGM_MAP)
        self.addCleanup(path.unlink)
        dmm = parse_dmm(path)

        airlock = next(
            atom for atom in dmm.cells[(1, 1, 1)].objects if "airlock" in atom.typepath
        )
        self.assertEqual(airlock.vars["name"], '"Maint"')
        table = next(
            atom for atom in dmm.cells[(1, 1, 1)].objects if atom.typepath.endswith("table")
        )
        self.assertEqual(table.vars["dir"], "4")
        self.assertEqual(table.vars["pixel_x"], "8")

    def test_associative_dictionary_form(self) -> None:
        text = """"a" = (/turf/open/space,/area/space)
(1,1,1) = {"a"}
(2,1,1) = {"a"}
"""
        path = write_map(text)
        self.addCleanup(path.unlink)
        dmm = parse_dmm(path)
        self.assertEqual((dmm.width, dmm.height), (2, 1))
        self.assertEqual(dmm.cells[(2, 1, 1)].turf.typepath, "/turf/open/space")

    def test_multiple_z_levels(self) -> None:
        text = """"a" = (/turf/open/space,/area/space)
"b" = (/turf/open/floor/plating,/area/space)
(1,1,1) = {"a"}
(1,1,2) = {"b"}
"""
        path = write_map(text)
        self.addCleanup(path.unlink)
        dmm = parse_dmm(path)
        self.assertEqual(dmm.depth, 2)
        self.assertEqual(len(dmm.cells_for_z(1)), 1)
        self.assertEqual(dmm.cells[(1, 1, 2)].turf.typepath, "/turf/open/floor/plating")

    def test_unknown_key_is_a_warning(self) -> None:
        text = """"a" = (/turf/open/space,/area/space)
(1,1,1) = {"
a
z
"}
"""
        path = write_map(text)
        self.addCleanup(path.unlink)
        dmm = parse_dmm(path)
        self.assertEqual(len(dmm.cells), 1)
        self.assertTrue(any("no dictionary entry" in warning for warning in dmm.warnings))

    def test_duplicate_key_fails(self) -> None:
        text = """"a" = (/turf/open/space)
"a" = (/turf/open/floor/plating)
(1,1,1) = {"a"}
"""
        path = write_map(text)
        self.addCleanup(path.unlink)
        with self.assertRaises(DmmParseError):
            parse_dmm(path)

    def test_empty_map_fails(self) -> None:
        path = write_map("// nothing here\n")
        self.addCleanup(path.unlink)
        with self.assertRaises(DmmParseError):
            parse_dmm(path)


if __name__ == "__main__":
    unittest.main()
