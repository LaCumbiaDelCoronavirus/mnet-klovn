"""End-to-end CLI test: a tiny DMM becomes a loadable v7 map."""

from __future__ import annotations

import json
import tempfile
import unittest
from pathlib import Path

from dmm2yaml.__main__ import main

from .helpers import decode_chunks, load_yaml, repo_root

TINY_MAP = """"a" = (
/turf/open/floor/iron,
/area/station/hallway,
/obj/machinery/light/small/directional/east,
/obj/machinery/door/airlock/maintenance{name = "Maintenance"}
)
"b" = (
/turf/closed/wall/r_wall,
/area/station/engineering,
/obj/machinery/airalarm/directional/north
)
"c" = (
/turf/open/space/basic,
/area/space
)
(1,1,1) = {"
ab
ca
"}
"""


@unittest.skipIf(repo_root() is None, "repository prototypes are not available")
class CliTest(unittest.TestCase):
    def test_convert_tiny_map(self) -> None:
        with tempfile.TemporaryDirectory() as temp:
            directory = Path(temp)
            input_path = directory / "TinyStation.dmm"
            input_path.write_text(TINY_MAP, encoding="utf-8")
            output_dir = directory / "out"
            report_path = output_dir / "report.json"

            code = main(
                [
                    str(input_path),
                    "-o",
                    str(output_dir),
                    "--no-llm",
                    "--no-learn",
                    "--quiet",
                    "--repo-root",
                    str(repo_root()),
                    "--report",
                    str(report_path),
                ]
            )
            self.assertEqual(code, 0)

            output_path = output_dir / "TinyStation.yml"
            self.assertTrue(output_path.is_file())
            document = load_yaml(output_path.read_text(encoding="utf-8"))
            self.assertEqual(document["meta"]["format"], 7)
            self.assertEqual(document["tilemap"][0], "Space")

            tiles = decode_chunks(document)
            tilemap = document["tilemap"]
            # SS13 (1,2) is SS14 (0,1); (2,1) is (1,1); (2,2) is (1,0).
            self.assertEqual(tilemap[tiles[(0, 1)]], "FloorSteel")
            self.assertEqual(tilemap[tiles[(1, 1)]], "Plating")
            self.assertEqual(tilemap[tiles[(1, 0)]], "FloorSteel")
            self.assertNotIn((0, 0), tiles)  # Space is never encoded

            protos = {
                section["proto"]
                for section in document["entities"]
                if section["proto"]
            }
            self.assertIn("WallReinforced", protos)
            self.assertIn("AirlockMaint", protos)
            self.assertIn("PoweredSmallLight", protos)
            self.assertIn("AirAlarm", protos)

            report = json.loads(report_path.read_text(encoding="utf-8"))
            self.assertEqual(report["input"]["width"], 2)
            self.assertEqual(report["input"]["height"], 2)
            self.assertEqual(report["input"]["cells"], 4)
            self.assertEqual(report["output"]["placed_entities"], 6)
            self.assertEqual(report["mapping"]["turfs"]["by_source"]["rule"], 4)
            self.assertEqual(report["llm"]["requests"], 0)

    def test_z_selection_writes_suffixed_file(self) -> None:
        with tempfile.TemporaryDirectory() as temp:
            directory = Path(temp)
            input_path = directory / "TwoZ.dmm"
            input_path.write_text(
                """"a" = (/turf/open/space,/area/space)
"b" = (/turf/open/floor/iron,/area/space)
(1,1,1) = {"a"}
(1,1,2) = {"b"}
""",
                encoding="utf-8",
            )
            output_dir = directory / "out"
            code = main(
                [
                    str(input_path),
                    "-o",
                    str(output_dir),
                    "--no-llm",
                    "--no-learn",
                    "--quiet",
                    "--repo-root",
                    str(repo_root()),
                    "--z",
                    "2",
                ]
            )
            self.assertEqual(code, 0)
            self.assertTrue((output_dir / "TwoZ-z2.yml").is_file())


if __name__ == "__main__":
    unittest.main()
