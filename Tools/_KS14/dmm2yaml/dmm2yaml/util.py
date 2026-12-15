"""Small helpers shared by the dmm2yaml converter."""

from __future__ import annotations

import math
import re
from dataclasses import dataclass, field
from pathlib import Path
from typing import Iterable

# BYOND direction bits. Values are intentionally the same as the DM constants.
NORTH = 1
SOUTH = 2
EAST = 4
WEST = 8
NORTHEAST = NORTH | EAST
NORTHWEST = NORTH | WEST
SOUTHEAST = SOUTH | EAST
SOUTHWEST = SOUTH | WEST

DIRECTION_NAMES = {
    "NORTH": NORTH,
    "SOUTH": SOUTH,
    "EAST": EAST,
    "WEST": WEST,
    "NORTHEAST": NORTHEAST,
    "NORTHWEST": NORTHWEST,
    "SOUTHEAST": SOUTHEAST,
    "SOUTHWEST": SOUTHWEST,
    "UP": 16,
    "DOWN": 32,
}

# SS13 sprite default: south. Rotation is counter-clockwise in SS14, where the
# default sprite direction (south, -Y) maps to zero.
DIR_TO_ROT_DEG = {
    SOUTH: 0.0,
    EAST: 90.0,
    NORTH: 180.0,
    WEST: 270.0,
    SOUTHEAST: 45.0,
    SOUTHWEST: 315.0,
    NORTHEAST: 135.0,
    NORTHWEST: 225.0,
}

DIAGONAL_DIRS = {NORTHEAST, NORTHWEST, SOUTHEAST, SOUTHWEST}

_TYPEPATH_RE = re.compile(r"^/[A-Za-z0-9_]+(?:/[A-Za-z0-9_]+)*$")


def is_typepath(value: str) -> bool:
    return bool(value) and value.startswith("/")


def valid_typepath(value: str) -> bool:
    return bool(_TYPEPATH_RE.match(value.split("{", 1)[0].strip()))


def typepath_kind(path: str) -> str:
    """Return the top-level atom kind of a DM path (turf, obj, mob, area...)."""
    stripped = path.strip()
    if not stripped.startswith("/"):
        return ""
    return stripped.split("/", 2)[1] if stripped.count("/") >= 1 else ""


def parent_typepath(path: str) -> str | None:
    path = path.rstrip("/")
    if path.count("/") <= 1:
        return None
    parent = path.rsplit("/", 1)[0]
    return parent if parent != "" else None


def ancestors(path: str) -> Iterable[str]:
    """Yield /turf, /turf/open, /turf/open/floor for /turf/open/floor/iron."""
    path = path.rstrip("/")
    if not path:
        return
    yield path
    # Do not yield the root "/" as a DM type.
    while path.count("/") > 1:
        path = path.rsplit("/", 1)[0]
        yield path


def parse_int(value: object, default: int | None = None) -> int | None:
    if value is None:
        return default
    if isinstance(value, bool):
        return int(value)
    if isinstance(value, int):
        return value
    if isinstance(value, float) and math.isfinite(value):
        return int(value)
    text = str(value).strip()
    if not text:
        return default
    try:
        return int(text, 0)
    except ValueError:
        return default


def parse_float(value: object, default: float | None = None) -> float | None:
    if value is None:
        return default
    if isinstance(value, bool):
        return float(value)
    if isinstance(value, (int, float)):
        result = float(value)
        return result if math.isfinite(result) else default
    text = str(value).strip()
    if not text:
        return default
    try:
        result = float(text)
    except ValueError:
        return default
    return result if math.isfinite(result) else default


def parse_dir(value: object) -> int | None:
    """Parse a DM direction value, including simple ``NORTH|EAST`` bit fields."""
    if value is None:
        return None
    if isinstance(value, bool):
        return int(value)
    if isinstance(value, int):
        return value
    text = str(value).strip()
    if not text:
        return None
    if text.upper() in DIRECTION_NAMES:
        return DIRECTION_NAMES[text.upper()]
    result = 0
    found = False
    for part in re.split(r"\s*\|\s*", text):
        part = part.strip()
        if not part:
            continue
        upper = part.upper()
        if upper in DIRECTION_NAMES:
            result |= DIRECTION_NAMES[upper]
            found = True
            continue
        number = parse_int(part)
        if number is None:
            return None
        result |= number
        found = True
    return result if found else None


def strip_dm_string(value: object) -> str | None:
    """Extract a usable string from a simple DM literal.

    Returns None for expressions that need a real DM interpreter (macros,
    string interpolation, string concatenation and the like).
    """
    if value is None:
        return None
    text = str(value).strip()
    if not text:
        return None
    if text.startswith('"') and text.endswith('"') and len(text) >= 2:
        body = text[1:-1]
        body = body.replace('\\"', '"').replace("\\n", "\n").replace("\\t", "\t")
        # DM string interpolation is runtime-only; keep the literal text out of
        # names instead of emitting "foo [src]".
        body = re.sub(r"\[[^\]]*\]", "", body)
        body = re.sub(r"\\improper\s*", "", body)
        return body
    if text.startswith("'") and text.endswith("'") and len(text) >= 2:
        return text[1:-1]
    if re.fullmatch(r"[A-Za-z0-9_ .:/+-]+", text) and not text.startswith("/"):
        return text
    return None


def sanitize_yaml_string(value: str) -> str:
    return value.replace("\r", " ").replace("\n", " ").strip()


def split_ss13_words(path: str) -> list[str]:
    """Turn an SS13 type path into lowercase search words."""
    parts: list[str] = []
    for raw in path.strip().strip("/").split("/"):
        raw = raw.strip().lower()
        if not raw:
            continue
        for chunk in raw.split("_"):
            if chunk:
                parts.append(chunk)
    return parts


_CAMEL_RE = re.compile(r"[A-Z]+(?=[A-Z][a-z])|[A-Z]?[a-z]+|[A-Z]+|\d+")


def split_camel(value: str) -> list[str]:
    return [part.lower() for part in _CAMEL_RE.findall(value)]


STOP_WORDS = {
    "a",
    "an",
    "and",
    "base",
    "directional",
    "entity",
    "for",
    "in",
    "of",
    "on",
    "or",
    "the",
    "to",
    "with",
    "structure",
    "machinery",
    "machine",
    "station",
    "obj",
    "item",
    "map",
    "mapping",
}


def meaningful_words(words: Iterable[str]) -> list[str]:
    return [word for word in words if word and word not in STOP_WORDS]


# /tg/station and SS14 both glue words together in identifiers
# ("poweredlight", "apcbasic", "airlockengineering").  This small vocabulary
# lets the candidate search find "light" inside "Poweredlight".
_COMPOUND_KEYWORDS = (
    "airlock",
    "atmos",
    "alarm",
    "apc",
    "bar",
    "basic",
    "bed",
    "blast",
    "bridge",
    "button",
    "cable",
    "camera",
    "carpet",
    "cargo",
    "catwalk",
    "chair",
    "circuit",
    "closet",
    "command",
    "computer",
    "conveyor",
    "crate",
    "decal",
    "disposal",
    "door",
    "docking",
    "engineer",
    "engineering",
    "extinguisher",
    "fire",
    "floor",
    "frame",
    "freezer",
    "generator",
    "glass",
    "grass",
    "gravity",
    "grille",
    "hydroponics",
    "intercom",
    "janitor",
    "kitchen",
    "lattice",
    "light",
    "lock",
    "locker",
    "machine",
    "medical",
    "medbay",
    "mining",
    "mirror",
    "nav",
    "panel",
    "pipe",
    "plating",
    "point",
    "poster",
    "power",
    "pump",
    "reinforced",
    "research",
    "robot",
    "science",
    "scrubber",
    "security",
    "sensor",
    "shutters",
    "sign",
    "sink",
    "snow",
    "space",
    "spawn",
    "steel",
    "storage",
    "table",
    "tank",
    "telecom",
    "toilet",
    "vent",
    "vending",
    "wall",
    "white",
    "window",
    "wire",
    "wood",
)


def expand_compound_token(token: str) -> set[str]:
    """Split a glued identifier token into known vocabulary tokens."""
    result: set[str] = set()
    lowered = token.lower()
    for word in _COMPOUND_KEYWORDS:
        if word != lowered and word in lowered:
            result.add(word)
    return result


def expand_tokens(tokens: Iterable[str]) -> set[str]:
    result: set[str] = set(tokens)
    for token in list(tokens):
        result.update(expand_compound_token(token))
    return result


def quote_yaml(value: str) -> str:
    """Quote a scalar for the hand-written parts of the emitter."""
    if value == "":
        return '""'
    if re.fullmatch(r"[A-Za-z0-9_./+-]+", value) and value.lower() not in {
        "true",
        "false",
        "null",
        "yes",
        "no",
    }:
        return value
    return '"' + value.replace('\\', '\\\\').replace('"', '\\"') + '"'


def ensure_parent(path: Path) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
