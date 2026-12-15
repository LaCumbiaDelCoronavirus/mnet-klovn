"""A small, purpose-built DM source index.

The converter only needs the handful of atom variables that influence placement:
``name``, ``desc``, ``icon``, ``icon_state``, ``dir``, ``pixel_x``, ``pixel_y``
and ``anchored``.  Parsing the whole DreamMaker language is neither necessary
nor desirable, but the parent chain matters because /tg/station uses it heavily
(``/obj/machinery/light/directional/east`` gets its direction from a macro).

The parser is line based and intentionally tolerant.  A malformed or unfamiliar
file is skipped with a warning instead of aborting a map conversion.
"""

from __future__ import annotations

import re
from dataclasses import dataclass, field
from functools import lru_cache
from pathlib import Path
from typing import Iterable

from .util import (
    DIRECTION_NAMES,
    ancestors,
    parse_dir,
    parse_float,
    parse_int,
    strip_dm_string,
)

INTERESTING_VARS = {
    "name",
    "desc",
    "icon",
    "icon_state",
    "base_state",
    "dir",
    "pixel_x",
    "pixel_y",
    "pixel_z",
    "anchored",
    "density",
    "layer",
    "plane",
    "alpha",
    "invisibility",
}

_TYPE_LINE_RE = re.compile(r"^(/[A-Za-z0-9_/]+)\s*(?://.*)?$")
_ASSIGN_RE = re.compile(r"^([A-Za-z_][A-Za-z0-9_]*)\s*=\s*(.*?)\s*$")
_MACRO_RE = re.compile(
    r"MAPPING_(DIRECTIONAL|DIAGONAL)_HELPERS\(\s*(/[A-Za-z0-9_/]+)\s*,\s*(-?\d+)\s*\)"
)

_DIAGONAL_HELPERS = {
    "northeast": ("NORTHEAST", 1, 1),
    "northwest": ("NORTHWEST", -1, 1),
    "southeast": ("SOUTHEAST", 1, -1),
    "southwest": ("SOUTHWEST", -1, -1),
}
_CARDINAL_HELPERS = {
    "north": ("NORTH", 0, 1),
    "south": ("SOUTH", 0, -1),
    "east": ("EAST", 1, 0),
    "west": ("WEST", -1, 0),
}


@dataclass
class DmType:
    path: str
    vars: dict[str, str] = field(default_factory=dict)


@dataclass
class ResolvedDmType:
    path: str
    vars: dict[str, str]

    @property
    def name(self) -> str:
        value = strip_dm_string(self.vars.get("name"))
        if value:
            return value
        return self.path.rsplit("/", 1)[-1].replace("_", " ")

    @property
    def desc(self) -> str:
        return strip_dm_string(self.vars.get("desc")) or ""

    @property
    def icon(self) -> str:
        return strip_dm_string(self.vars.get("icon")) or ""

    @property
    def icon_state(self) -> str:
        return strip_dm_string(self.vars.get("icon_state")) or ""

    @property
    def dir(self) -> int:
        return parse_dir(self.vars.get("dir")) or 2

    @property
    def pixel_x(self) -> int:
        return parse_int(self.vars.get("pixel_x"), 0) or 0

    @property
    def pixel_y(self) -> int:
        return parse_int(self.vars.get("pixel_y"), 0) or 0

    @property
    def anchored(self) -> bool | None:
        raw = self.vars.get("anchored")
        if raw is None:
            return None
        value = raw.strip().lower()
        if value in {"1", "true", "yes"}:
            return True
        if value in {"0", "false", "no"}:
            return False
        return None


class DmIndex:
    def __init__(self) -> None:
        self.types: dict[str, DmType] = {}
        self.files_read = 0
        self.lines_read = 0
        self.warnings: list[str] = []
        self._resolved: dict[str, ResolvedDmType] = {}

    def add_type(self, path: str) -> DmType:
        existing = self.types.get(path)
        if existing is None:
            existing = DmType(path)
            self.types[path] = existing
        return existing

    def add_var(self, path: str, key: str, value: str) -> None:
        if key not in INTERESTING_VARS:
            return
        self.add_type(path).vars[key] = value

    def load_tree(self, root: str | Path, progress=None) -> None:
        root = Path(root)
        if not root.exists():
            raise FileNotFoundError(root)
        files = sorted(root.rglob("*.dm")) if root.is_dir() else [root]
        for index, path in enumerate(files, 1):
            self.load_file(path)
            if progress is not None and index % 250 == 0:
                progress(index, len(files))
        if root.is_dir():
            self._load_directional_helpers(files)
        self._resolved.clear()

    def load_file(self, path: str | Path) -> None:
        path = Path(path)
        try:
            text = path.read_text(encoding="utf-8", errors="replace")
        except OSError as error:
            self.warnings.append(f"{path}: {error}")
            return
        self.files_read += 1
        current: str | None = None
        for raw_line in text.splitlines():
            self.lines_read += 1
            if not raw_line.strip():
                continue
            if not raw_line[0].isspace():
                stripped = raw_line.strip()
                if not stripped.startswith("/"):
                    current = None
                    continue
                match = _TYPE_LINE_RE.match(stripped)
                if match:
                    current = match.group(1)
                    self.add_type(current)
                else:
                    # /obj/foo/proc/bar(), /datum/foo/New(), /obj/foo/verb/x
                    current = None
                continue
            if current is None:
                continue
            # Only direct children of the type block. Deeper indentation is a
            # proc body or a nested declaration.
            if not (raw_line.startswith("\t") or raw_line.startswith("    ")):
                continue
            if raw_line.startswith(("\t\t", "        ")):
                continue
            stripped = raw_line.strip()
            if stripped.startswith(("var/", "proc/", "verb/", "//", "/*", "#")):
                continue
            if stripped.startswith(("if(", "if (", "for(", "for (", "while(", "switch(")):
                continue
            match = _ASSIGN_RE.match(stripped)
            if not match:
                continue
            self.add_var(current, match.group(1), match.group(2))

    def _load_directional_helpers(self, files: Iterable[Path]) -> None:
        for path in files:
            try:
                text = path.read_text(encoding="utf-8", errors="replace")
            except OSError:
                continue
            if "MAPPING_DIRECTIONAL_HELPERS" not in text and "MAPPING_DIAGONAL_HELPERS" not in text:
                continue
            for match in _MACRO_RE.finditer(text):
                kind, base, raw_offset = match.groups()
                offset = int(raw_offset)
                helpers = _CARDINAL_HELPERS if kind == "DIRECTIONAL" else _DIAGONAL_HELPERS
                for suffix, (direction, sx, sy) in helpers.items():
                    type_path = f"{base}/directional/{suffix}"
                    type_def = self.add_type(type_path)
                    type_def.vars.setdefault("dir", direction)
                    if sx:
                        type_def.vars.setdefault("pixel_x", str(offset * sx))
                    if sy:
                        type_def.vars.setdefault("pixel_y", str(offset * sy))
                self.add_type(f"{base}/directional")

    def resolve(self, path: str) -> ResolvedDmType:
        cached = self._resolved.get(path)
        if cached is not None:
            return cached
        chain = list(ancestors(path))
        chain.reverse()
        merged: dict[str, str] = {}
        for ancestor in chain:
            entry = self.types.get(ancestor)
            if entry is not None:
                merged.update(entry.vars)
        # If the source tree only knows a parent, do not leak a parent's
        # directional suffix onto unrelated custom paths; this is a lookup by
        # exact path and its true DM ancestors, so it is correct.
        resolved = ResolvedDmType(path, merged)
        self._resolved[path] = resolved
        return resolved

    def has(self, path: str) -> bool:
        return path in self.types

    def __len__(self) -> int:
        return len(self.types)

    def stats(self) -> dict[str, int]:
        return {
            "files": self.files_read,
            "lines": self.lines_read,
            "types": len(self.types),
        }
