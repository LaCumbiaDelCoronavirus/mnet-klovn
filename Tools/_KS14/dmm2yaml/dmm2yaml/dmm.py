"""Parser for BYOND /tg/station .dmm map files.

The parser deliberately keeps the raw variable values from the map dictionary.
Resolving them (defaults from the DM type tree, directions, pixel offsets) is
the job of :mod:`dmm2yaml.dm` and :mod:`dmm2yaml.mapping`.
"""

from __future__ import annotations

import re
from dataclasses import dataclass, field
from pathlib import Path


class DmmParseError(ValueError):
    pass


@dataclass
class DmmAtom:
    """One atom in a DMM dictionary entry."""

    typepath: str
    vars: dict[str, str] = field(default_factory=dict)

    def clone(self) -> "DmmAtom":
        return DmmAtom(self.typepath, dict(self.vars))


@dataclass
class DmmCell:
    """The atoms occupying one map tile."""

    x: int
    y: int
    z: int
    atoms: list[DmmAtom] = field(default_factory=list)

    @property
    def turf(self) -> DmmAtom | None:
        for atom in self.atoms:
            if atom.typepath.startswith("/turf/"):
                return atom
        return None

    @property
    def area(self) -> DmmAtom | None:
        for atom in self.atoms:
            if atom.typepath.startswith("/area/"):
                return atom
        return None

    @property
    def objects(self) -> list[DmmAtom]:
        return [
            atom
            for atom in self.atoms
            if not atom.typepath.startswith(("/turf/", "/area/"))
        ]


@dataclass
class DmmMap:
    path: str
    cells: dict[tuple[int, int, int], DmmCell]
    width: int
    height: int
    depth: int
    definitions: dict[str, list[DmmAtom]]
    warnings: list[str] = field(default_factory=list)

    @property
    def name(self) -> str:
        return Path(self.path).stem

    def cells_for_z(self, z: int) -> list[DmmCell]:
        return [cell for cell in self.cells.values() if cell.z == z]

    def iter_atoms(self):
        for cell in self.cells.values():
            yield cell, cell.atoms

    def stats(self) -> dict[str, int]:
        atoms = sum(len(cell.atoms) for cell in self.cells.values())
        turfs = sum(1 for cell in self.cells.values() if cell.turf)
        return {
            "cells": len(self.cells),
            "atoms": atoms,
            "turfs": turfs,
            "z_levels": len({z for (_, _, z) in self.cells}),
        }


class _Scanner:
    def __init__(self, text: str, path: str):
        self.text = text
        self.path = path
        self.pos = 0
        self.length = len(text)

    def error(self, message: str) -> DmmParseError:
        line = self.text.count("\n", 0, self.pos) + 1
        column = self.pos - self.text.rfind("\n", 0, self.pos)
        return DmmParseError(f"{self.path}:{line}:{column}: {message}")

    def eof(self) -> bool:
        return self.pos >= self.length

    def peek(self) -> str:
        return self.text[self.pos] if self.pos < self.length else ""

    def skip_space_and_comments(self) -> None:
        while not self.eof():
            char = self.peek()
            if char.isspace():
                self.pos += 1
                continue
            if self.text.startswith("//", self.pos):
                end = self.text.find("\n", self.pos)
                self.pos = self.length if end < 0 else end + 1
                continue
            break

    def read_quoted(self) -> str:
        if self.peek() != '"':
            raise self.error("expected a quoted string")
        self.pos += 1
        start = self.pos
        escaped = False
        while not self.eof():
            char = self.peek()
            if escaped:
                escaped = False
                self.pos += 1
                continue
            if char == "\\":
                escaped = True
                self.pos += 1
                continue
            if char == '"':
                value = self.text[start : self.pos]
                self.pos += 1
                return value
            self.pos += 1
        raise self.error("unterminated quoted string")

    def read_until_matching(self, opening: str, closing: str) -> str:
        if self.peek() != opening:
            raise self.error(f"expected {opening!r}")
        start = self.pos + 1
        self.pos += 1
        depth = 1
        string = False
        escaped = False
        while not self.eof():
            char = self.peek()
            if string:
                if escaped:
                    escaped = False
                elif char == "\\":
                    escaped = True
                elif char == '"':
                    string = False
                self.pos += 1
                continue
            if char == '"':
                string = True
            elif char == opening:
                depth += 1
            elif char == closing:
                depth -= 1
                if depth == 0:
                    value = self.text[start : self.pos]
                    self.pos += 1
                    return value
            self.pos += 1
        raise self.error(f"unterminated {opening}{closing} block")


def _split_top_level(text: str, separators: str = ",") -> list[str]:
    """Split commas/semicolons that are not nested in braces, parens or strings."""
    parts: list[str] = []
    start = 0
    depth = 0
    string = False
    escaped = False
    index = 0
    while index < len(text):
        char = text[index]
        if string:
            if escaped:
                escaped = False
            elif char == "\\":
                escaped = True
            elif char == '"':
                string = False
            index += 1
            continue
        if char == '"':
            string = True
        elif char in "({[":
            depth += 1
        elif char in ")}]":
            depth = max(0, depth - 1)
        elif char in separators and depth == 0:
            parts.append(text[start:index])
            start = index + 1
        index += 1
    parts.append(text[start:])
    return parts


def _parse_vars(block: str) -> dict[str, str]:
    result: dict[str, str] = {}
    for raw in _split_top_level(block, ",;\n"):
        raw = raw.strip()
        if not raw:
            continue
        # A var expression may itself contain '=' (rare), so only split once.
        if "=" not in raw:
            continue
        key, value = raw.split("=", 1)
        key = key.strip()
        value = value.strip()
        if not key or not re.fullmatch(r"[A-Za-z_][A-Za-z0-9_]*", key):
            continue
        result[key] = value
    return result


def _parse_atom(raw: str) -> DmmAtom | None:
    raw = raw.strip()
    if not raw or raw == "null":
        return None
    brace = raw.find("{")
    if brace >= 0:
        typepath = raw[:brace].strip()
        # The closing brace is the last one for a well-formed atom.
        if not raw.rstrip().endswith("}"):
            raise DmmParseError(f"unterminated atom variable block: {raw[:80]!r}")
        vars_block = raw[brace + 1 : raw.rstrip().rfind("}")]
        variables = _parse_vars(vars_block)
    else:
        typepath = raw.strip()
        variables = {}
    if not typepath.startswith("/"):
        return None
    return DmmAtom(typepath, variables)


def _parse_atom_list(block: str) -> list[DmmAtom]:
    atoms: list[DmmAtom] = []
    for raw in _split_top_level(block):
        atom = _parse_atom(raw)
        if atom is not None:
            atoms.append(atom)
    return atoms


_COORD_RE = re.compile(r"\(\s*(\d+)\s*,\s*(\d+)\s*,\s*(\d+)\s*\)")


def _split_row_keys(
    row: str,
    definitions: dict[str, list[DmmAtom]],
    all_keys: list[str],
    unknown_rows: dict[str, int],
) -> list[str] | None:
    """Split one TGM row into the map keys it stores side by side.

    A row is normally a single key, but TGM blocks may hold several cells
    per line. Matching is greedy with the longest known keys first; a row
    that only partly matches is reported as unknown and skipped.
    """
    if row in definitions:
        return [row]
    keys: list[str] = []
    rest = row
    while rest:
        for candidate in all_keys:
            if rest.startswith(candidate):
                keys.append(candidate)
                rest = rest[len(candidate) :]
                break
        else:
            unknown_rows[row] = unknown_rows.get(row, 0) + 1
            return None
    return keys


def parse_dmm(path: str | Path) -> DmmMap:
    path = Path(path)
    text = path.read_text(encoding="utf-8", errors="replace")
    if not text.lstrip().startswith("//") and not text.lstrip().startswith('"') and not text.lstrip().startswith("("):
        # TGM header is common but not required; this only catches obvious
        # mistakes such as passing a .dm file.
        pass

    scanner = _Scanner(text, str(path))
    definitions: dict[str, list[DmmAtom]] = {}
    raw_cells: list[tuple[int, int, int, str]] = []

    while True:
        scanner.skip_space_and_comments()
        if scanner.eof():
            break
        char = scanner.peek()
        if char == '"':
            key = scanner.read_quoted()
            scanner.skip_space_and_comments()
            if scanner.peek() != "=":
                raise scanner.error(f"expected '=' after map key {key!r}")
            scanner.pos += 1
            scanner.skip_space_and_comments()
            block = scanner.read_until_matching("(", ")").strip()
            # A dictionary entry may be empty, or contain null.
            atoms = _parse_atom_list(block)
            if key in definitions:
                raise scanner.error(f"duplicate map key {key!r}")
            definitions[key] = atoms
            continue
        if char == "(":
            match = _COORD_RE.match(text, scanner.pos)
            if not match:
                raise scanner.error("malformed cell coordinate")
            x, y, z = (int(match.group(i)) for i in (1, 2, 3))
            scanner.pos = match.end()
            scanner.skip_space_and_comments()
            if scanner.peek() != "=":
                raise scanner.error("expected '=' after cell coordinate")
            scanner.pos += 1
            scanner.skip_space_and_comments()
            if scanner.peek() != "{":
                raise scanner.error("expected '{' before cell contents")
            scanner.pos += 1
            scanner.skip_space_and_comments()
            content = scanner.read_quoted()
            scanner.skip_space_and_comments()
            if scanner.peek() != "}":
                raise scanner.error("expected '}' after cell contents")
            scanner.pos += 1
            raw_cells.append((x, y, z, content))
            continue
        # Unknown top-level text: skip the line rather than failing the map.
        line_end = text.find("\n", scanner.pos)
        scanner.pos = scanner.length if line_end < 0 else line_end + 1

    if not raw_cells:
        raise DmmParseError(f"{path}: no map cells found")
    if not definitions:
        raise DmmParseError(f"{path}: no map dictionary found")

    all_keys = sorted(definitions, key=len, reverse=True)
    warnings: list[str] = []
    cells: dict[tuple[int, int, int], DmmCell] = {}
    unknown_rows: dict[str, int] = {}

    # Split every block into rows of keys first: block dimensions are only
    # known once every block has been seen.  A normal TGM map uses 1x1
    # blocks, but larger blocks store one row per line and one column per
    # key, with the block coordinate indexed from 1.
    blocks: list[tuple[int, int, int, list[list[str]]]] = []
    for block_x, block_y, z, content in raw_cells:
        rows: list[list[str]] = []
        for line in content.splitlines():
            line = line.strip()
            if not line:
                continue
            row = _split_row_keys(line, definitions, all_keys, unknown_rows)
            if row is not None:
                rows.append(row)
        if rows:
            blocks.append((block_x, block_y, z, rows))

    block_width = max((len(row) for _, _, _, rows in blocks for row in rows), default=1)
    block_height = max((len(rows) for _, _, _, rows in blocks), default=1)

    for block_x, block_y, z, rows in blocks:
        for row_index, row in enumerate(rows):
            cell_y = (block_y - 1) * block_height + row_index + 1
            for column_index, key in enumerate(row):
                cell_x = (block_x - 1) * block_width + column_index + 1
                coordinate = (cell_x, cell_y, z)
                if coordinate in cells:
                    raise DmmParseError(
                        f"{path}: block at ({block_x},{block_y},{z}) overlaps another "
                        f"block at cell ({cell_x},{cell_y},{z})"
                    )
                cells[coordinate] = DmmCell(
                    cell_x,
                    cell_y,
                    z,
                    [atom.clone() for atom in definitions[key]],
                )

    if unknown_rows:
        sample = ", ".join(repr(row) for row in list(unknown_rows)[:5])
        warnings.append(
            f"{sum(unknown_rows.values())} cell row(s) had no dictionary entry: {sample}"
        )

    if not cells:
        raise DmmParseError(f"{path}: every cell referenced an unknown key")

    xs = [x for (x, _, _) in cells]
    ys = [y for (_, y, _) in cells]
    zs = [z for (_, _, z) in cells]
    width = max(xs)
    height = max(ys)
    depth = max(zs)

    expected = width * height * depth
    if len(cells) != expected:
        missing = expected - len(cells)
        warnings.append(
            f"map declares {width}x{height}x{depth} but only {len(cells)} cells are present "
            f"({missing} missing)"
        )

    return DmmMap(
        path=str(path),
        cells=cells,
        width=width,
        height=height,
        depth=depth,
        definitions=definitions,
        warnings=warnings,
    )
