"""Read and validate the per-size BodyFit geometry before rendering."""

import tomllib
from dataclasses import dataclass
from pathlib import Path
from typing import Any

DATA = Path(__file__).resolve().parent


# Channel B shading values for BodyFitDisplacedDraw (128 = neutral, >128 = highlight, <128 = shadow).
FRONT_SHADES = {"L": 176, "M": 128, "D": 86, "S": 60}


@dataclass(frozen=True)
class Contour:
    front_y: int
    front: list[str]
    edge_y: int
    edge: list[int]


@dataclass(frozen=True)
class Straps:
    front: list[int]
    side: list[int]


@dataclass(frozen=True)
class Geometry:
    contours: dict[str, dict[str, Contour]]
    backpack: dict[str, Straps]
    salvage: dict[str, Straps]
    security: dict[str, list[int]]
    armor: dict[str, list[int]]


def table(value: Any, name: str, keys: set[str]) -> dict[str, Any]:
    if not isinstance(value, dict):
        raise ValueError(f"{name}: expected a table")
    if set(value) != keys:
        raise ValueError(f"{name}: missing {sorted(keys - value.keys())}, unexpected {sorted(value.keys() - keys)}")
    return value


def sizes(section: str, value: Any, count: int, *, rigid: bool = False) -> dict[str, Any]:
    keys = [str(i) for i in range(1, count + 1)]
    if rigid:
        keys.append("rigid")
    rows = table(value, section, set(keys))
    return {key: rows[key] for key in keys}


def numbers(value: Any, name: str, low: int, high: int, length: int | None = None) -> list[int]:
    if not isinstance(value, list) or not value or (length is not None and len(value) != length):
        raise ValueError(f"{name}: expected {length or 'one or more'} values")
    if any(type(n) is not int or not low <= n <= high for n in value):
        raise ValueError(f"{name}: expected integers in {low}..{high}")
    return value


def contour(name: str, value: Any) -> Contour:
    row = table(value, name, {"front_y", "front", "edge_y", "edge"})
    front = row["front"]
    if not isinstance(front, list) or not front or any(
        not isinstance(line, str) or not 1 <= len(line) <= 15 or set(line) - FRONT_SHADES.keys() for line in front
    ):
        raise ValueError(f"{name}.front: expected rows of 1..15 shading codes (L, M, D, S)")
    edge = numbers(row["edge"], f"{name}.edge", 18, 31)
    for key, rows in (("front_y", front), ("edge_y", edge)):
        y = row[key]
        if type(y) is not int or y < 11 or y + len(rows) > 20:
            raise ValueError(f"{name}.{key}: contour must fit within rows 11..19")
    return Contour(row["front_y"], front, row["edge_y"], edge)


def straps(name: str, value: Any, *, backpack: bool) -> Straps:
    row = table(value, name, {"front", "side"})
    if not backpack:
        return Straps(numbers(row["front"], f"{name}.front", 0, 11, 3),
                      numbers(row["side"], f"{name}.side", 0, 12, 5))
    front = numbers(row["front"], f"{name}.front", 0, 11, 6)
    side = numbers(row["side"], f"{name}.side", 0, 31, 5)
    for path in (front, [15, *side]):
        if any(abs(a - b) > 1 for a, b in zip(path, path[1:])):
            raise ValueError(f"{name}: disconnected strap {path}")
    return Straps(front, side)


def load_geometry(directory: Path = DATA) -> Geometry:
    with (directory / "contours.toml").open("rb") as file:
        shapes = table(tomllib.load(file), file.name, {"pair", "pairround"})
    with (directory / "equipment.toml").open("rb") as file:
        gear = table(tomllib.load(file), file.name, {"backpack", "salvage", "security", "armor"})
    return Geometry(
        contours={
            shape: {n: contour(f"{shape}.{n}", row) for n, row in sizes(shape, data, 9).items()}
            for shape, data in shapes.items()
        },
        backpack={n: straps(f"backpack.{n}", row, backpack=True)
                  for n, row in sizes("backpack", gear["backpack"], 9, rigid=True).items()},
        salvage={n: straps(f"salvage.{n}", row, backpack=False)
                 for n, row in sizes("salvage", gear["salvage"], 9).items()},
        security={n: numbers(row, f"security.{n}", 0, 11, 2)
                  for n, row in sizes("security", gear["security"], 5).items()},
        armor={n: numbers(row, f"armor.{n}", 11, 19)
               for n, row in sizes("armor", gear["armor"], 3).items()},
    )
