"""Build the 32px Human/Digitigrade body-fit displacement maps. Run with Python 3.11+ and Pillow."""
import argparse
import json
import sys
from collections.abc import Iterable
from pathlib import Path

from PIL import Image

from geometry import FRONT_SHADES, Contour, Straps, load_geometry

TEXTURES = Path(__file__).resolve().parents[3] / "Resources/Textures"
OUTPUT = TEXTURES / "_Erida/Clothing/BodyFit"
NEUTRAL_SHADE = 128
NEUTRAL = (128, 128, NEUTRAL_SHADE, 255)
HIDE = (128, 128, NEUTRAL_SHADE, 0)


def normalize_base(path: Path) -> Image.Image:
    """Load a native 64x64 displacement map and set neutral shading in channel B."""
    with Image.open(path) as source:
        if source.size != (64, 64):
            raise ValueError(f"{path}: expected 64x64, got {source.size}")
        img = source.convert("RGBA")
    pixels = img.load()
    for y in range(64):
        for x in range(64):
            r, g, _, a = pixels[x, y]
            pixels[x, y] = (r, g, NEUTRAL_SHADE, a)
    return img


def validate_sample(x: int, y: int, sx: int, sy: int) -> None:
    if not (0 <= x < 64 and 0 <= y < 64) or (x // 32, y // 32) != (sx // 32, sy // 32):
        raise ValueError(f"Sample ({sx}, {sy}) outside the frame of ({x}, {y})")


def sample(
    image: Image.Image,
    base: Image.Image,
    x: int,
    y: int,
    sx: int,
    sy: int,
    shade: int = NEUTRAL_SHADE,
) -> None:
    """Compose the local correction with the native map, in frame coordinates."""
    validate_sample(x, y, sx, sy)
    r, g, _, a = base.getpixel((sx, sy))
    image.putpixel((x, y), (r + sx - x, g + sy - y, shade, a) if a else HIDE)


def sample_raw(image: Image.Image, x: int, y: int, sx: int, sy: int, shade: int = NEUTRAL_SHADE) -> None:
    """Sample directly from the source sprite at (sx, sy) with channel B shading."""
    validate_sample(x, y, sx, sy)
    image.putpixel((x, y), (128 + sx - x, 128 + sy - y, shade, 255))


def side_shade(x: int, y: int, edge: int, last_y: int, peak_y: int, max_edge: int) -> int:
    """Compute channel B shading for the side profile chest contour."""
    distance = edge - x
    if y == last_y:
        return 76 if distance <= 1 else 96
    if y == last_y - 1 and edge > 19:
        if distance == 0:
            return 90
        if distance == 1:
            return 108
        return 122
    if edge <= 19:
        return NEUTRAL_SHADE
    if distance == 0:
        return 118 if y <= peak_y else 104
    if y <= peak_y:
        if x == 16:
            return 128
        if x == 17:
            return 140
        boost = 170 if y < peak_y else 156
        return boost if max_edge >= 21 else 150
    if x == 16:
        return 128
    return 128 if distance > 1 else 120


def shaded_front(front_rows: list[str], base: Image.Image, front_start_y: int) -> Image.Image:
    image = base.copy()

    # South: preserve native fabric pixels (stripes, zippers, ties) and apply volume via channel B shading.
    for y, row in enumerate(front_rows, front_start_y):
        for offset, shade_key in enumerate(reversed(row), 1):
            shade = FRONT_SHADES[shade_key]
            for x in (15 - offset, 15 + offset):
                r, g, _, a = image.getpixel((x, y))
                if a:
                    image.putpixel((x, y), (r, g, shade, a))

    return image


def suit(contour: Contour, base: Image.Image) -> Image.Image:
    image = shaded_front(contour.front, base, contour.front_y)
    edge_rows, edge_start_y = contour.edge, contour.edge_y
    # East/West: stretch the front torso span [16..19] per row to preserve horizontal patterns and gradients.
    last_y = edge_start_y + len(edge_rows) - 1
    max_edge = max(edge_rows)
    peak_indices = [i for i, e in enumerate(edge_rows) if e == max_edge]
    peak_y = edge_start_y + peak_indices[len(peak_indices) // 2]

    for y, edge in enumerate(edge_rows, edge_start_y):
        if edge < 19:
            if y == last_y:
                for x in (17, 18):
                    for mirror in (False, True):
                        tx = 63 - x if mirror else x
                        r, g, _, a = image.getpixel((tx, y + 32))
                        if a:
                            image.putpixel((tx, y + 32), (r, g, 96, a))
            continue

        src_start = 17
        span = edge - src_start
        for x in range(src_start, edge + 1):
            if edge == 19:
                sx = x
            elif x == edge:
                sx = 19
            else:
                t = (x - src_start) / span
                sx = min(18, src_start + round(t * (18 - src_start)))

            shade = side_shade(x, y, edge, last_y, peak_y, max_edge)
            for mirror in (False, True):
                tx = 63 - x if mirror else x
                tsx = 63 - sx if mirror else sx
                if edge == 19 and base.getpixel((tx, y + 32))[3] != 0:
                    r, g, _, a = base.getpixel((tx, y + 32))
                    image.putpixel((tx, y + 32), (r, g, shade, a))
                else:
                    sample_raw(image, tx, y + 32, tsx, y + 32, shade)

    # Soft cast shadow directly beneath the bust on the torso (never onto the belt at y=20).
    shadow_y = last_y + 1
    if max_edge >= 20 and shadow_y <= 19:
        cast = 84 if max_edge >= 22 else 100
        for x in (17, 18, 19):
            for mirror in (False, True):
                tx = 63 - x if mirror else x
                r, g, _, a = image.getpixel((tx, shadow_y + 32))
                if a:
                    image.putpixel((tx, shadow_y + 32), (r, g, cast, a))

    return image


def bra(contour: Contour, base: Image.Image, shape: str, size: int) -> Image.Image:
    """Expand the short cup panel while retaining the original straps and back."""
    front_rows, front_start = contour.front, contour.front_y
    image = shaded_front(front_rows, base, front_start)
    bottom = max(16, front_start + len(front_rows) - 1)
    for y in range(13, bottom + 1):
        sy = 13 + round(3 * (y - 13) / (bottom - 13))
        # Keep the first row aligned with the narrow straps above it.
        width = 4 if y == 13 else max(4, len(front_rows[min(y - front_start, len(front_rows) - 1)]))
        for dx in range(-width, width + 1):
            x = 15 + dx
            sx = 15 + round(4 * dx / width)
            sample_raw(image, x, y, sx, sy, image.getpixel((x, y))[2])

    # Full coverage hides the body layer, so the cup must supply its whole outline.
    folder = TEXTURES / "_WolfGate/Mobs/Customization/Genitals/breasts.rsi"
    with Image.open(folder / f"breasts_{shape}_{'abcdefghi'[size - 1]}_0_FRONT.png") as sprite:
        if sprite.size != (64, 64):
            raise ValueError(f"{sprite.filename}: expected a 64x64 mask")
        mask = sprite.convert("RGBA").getchannel("A")

    # Extend raised cups up to the strap line using the band shared by all styles.
    for y, start in ((12, 16), (13, 17)):
        for mirror in (False, True):
            xs = [63 - x if mirror else x for x in range(start, 20)]
            edge = next((i for i, x in enumerate(xs) if mask.getpixel((x, y + 32))), 0)
            for x in xs[:edge]:
                sample_raw(image, x, y + 32, 63 - 17 if mirror else 17, 15 + 32)

    for y in range(11, 24):
        for x in range(17, 25):
            for tx in (x, 63 - x):
                if not mask.getpixel((tx, y + 32)):
                    continue
                # Preserve the straps outside the mask. Only sample band and hem
                # pixels shared by every style, including the narrowest straps.
                sx = 17 if x <= 18 else 18
                sy = 15
                if not mask.getpixel((tx, y + 33)):
                    sx, sy = 18, 16
                    shade = 70
                elif not mask.getpixel((tx, y + 34)):
                    shade = 104
                elif not mask.getpixel((tx, y + 31)):
                    shade = 150
                else:
                    shade = NEUTRAL_SHADE
                sample_raw(image, tx, y + 32, sx if tx == x else 63 - sx, sy + 32, shade)
    return image


def pack(straps: Straps, base: Image.Image) -> Image.Image:
    image = base.copy()
    offsets = straps.front
    for side in (-1, 1):
        for y, offset in enumerate(offsets[1:-1], 12):
            old = 15 + side * 4
            image.putpixel((old, y), HIDE)
            sample(image, base, old + side * offset, y, old, y)

    # Keep the bag and shoulder cap intact. Bend the visible segment over the fabric.
    side_xs = straps.side
    for y, x in enumerate(side_xs, 12):
        old = 15 if y == 16 else 16
        for mirror in (False, True):
            src = 63 - old if mirror else old
            image.putpixel((src, y + 32), HIDE)
            sample(image, base, 63 - x if mirror else x, y + 32, src, y + 32)
    return image


def shift_rigid_block(image: Image.Image, base: Image.Image, y: int, x0: int, x1: int, dx: int) -> None:
    """Shift a rigid East/West horizontal span [x0..x1] forward by dx pixels."""
    if dx == 0:
        return
    for mirror in (False, True):
        for x in range(x0, x0 + dx):
            image.putpixel((63 - x if mirror else x, y + 32), HIDE)
        for x in range(x0, x1 + 1):
            tx = x + dx
            sample(image, base, 63 - tx if mirror else tx, y + 32,
                   63 - x if mirror else x, y + 32)


def salvage(straps: Straps, base: Image.Image) -> Image.Image:
    image = base.copy()
    # South: keep shoulders (10..11), crossbar (12), belt and pouches (17..20) intact.
    row_spans = ((13, (11, 12, 13)), (14, (12,)), (15, (12,)))
    for (y, xs), shift in zip(row_spans, straps.front, strict=True):
        if shift == 0:
            continue
        for side in (-1, 1):
            src_xs = xs if side == -1 else tuple(30 - x for x in xs)
            for x in src_xs:
                image.putpixel((x, y), HIDE)
            for x in src_xs:
                sample(image, base, x + side * shift, y, x, y)

    # East/West: keep shoulders (10..11) and belt/pouches (17..21) intact.
    side_spans = ((13, 15, 16), (14, 16, 16), (15, 16, 16), (16, 15, 17))
    for (y, x0, x1), dx in zip(side_spans, straps.side[1:], strict=True):
        shift_rigid_block(image, base, y, x0, x1, dx)
    # Extend the crossbar without moving its anchor.
    for x in range(20, 20 + straps.side[0]):
        sample(image, base, x, 12 + 32, 19, 12 + 32)
        sample(image, base, 63 - x, 12 + 32, 63 - 19, 12 + 32)
    return image


def security_webbing(shifts: list[int], base: Image.Image) -> Image.Image:
    image = base.copy()
    top_dx, panel_dx = shifts
    # Keep South, North, back strap (x=10..12), shoulders (y=9..10) and belt/holster (y=18..23) intact.
    shift_rigid_block(image, base, 11, 15, 19, top_dx)
    for y in range(12, 18):
        x0 = 16 if y <= 13 else 15
        x1 = 19 if y <= 14 else 20
        shift_rigid_block(image, base, y, x0, x1, panel_dx)
    return image


def armor(rows: list[int], base: Image.Image) -> Image.Image:
    image = base.copy()
    # Keep South, North, back strap (x=11), shoulders (y=10..11) and lower edge (y=18..19) intact.
    for y in rows:
        x0 = 16 if y in (13, 14) else 15
        shift_rigid_block(image, base, y, x0, 19, 1)
    return image


State = tuple[str, Image.Image, Image.Image]
Artifact = tuple[Path, Image.Image | str]


def validate_map(state: str, image: Image.Image, base: Image.Image) -> None:
    for y in range(64):
        for x in range(64):
            pixel = image.getpixel((x, y))
            r, g, _, a = pixel
            if a and not (0 <= x % 32 + r - 128 < 32 and 0 <= y % 32 + g - 128 < 32):
                raise ValueError(f"{state}: displacement leaves frame at ({x}, {y})")
            if (x >= 32 and y < 32) or not 11 <= y % 32 <= 19:
                if pixel != base.getpixel((x, y)):
                    raise ValueError(f"{state}: modified protected pixel ({x}, {y})")


def build(name: str, states: Iterable[State], copyright_text: str) -> Iterable[Artifact]:
    folder = Path(name + ".rsi")
    entries = []
    for state, image, base in states:
        validate_map(state, image, base)
        entries.append(dict(name=state, directions=4))
        yield folder / (state + ".png"), image
    metadata = dict(version=1, license="CC-BY-SA-3.0", copyright=copyright_text,
                    size=dict(x=32, y=32), load=dict(srgb=False), states=entries)
    yield folder / "meta.json", json.dumps(metadata, indent=2) + "\n"


def generate() -> Iterable[Artifact]:
    geometry = load_geometry()
    neutral = Image.new("RGBA", (64, 64), NEUTRAL)
    outer = normalize_base(TEXTURES / "_Corvax/Mobs/Species/Vulpkanin/displacement.rsi/outerwear.png")
    suit_bases = (
        ("plain", neutral),
        ("female", normalize_base(TEXTURES / "Mobs/Species/Human/displacement.rsi/jumpsuit-female.png")),
        ("digi-plain", normalize_base(TEXTURES / "_White/Mobs/Species/displacement.rsi/jumpsuit.png")),
        ("digi-female", normalize_base(TEXTURES / "_White/Mobs/Species/displacement.rsi/jumpsuit-female.png")),
    )

    suit_states: list[State] = []
    bra_states: list[State] = []
    for shape, prefix in (("pair", ""), ("pairround", "round-")):
        contours = geometry.contours[shape]
        for size, contour in contours.items():
            bra_states.append((f"{prefix}bra-{size}", bra(contour, neutral, shape, int(size)), neutral))
        for variant, base in suit_bases:
            for size, contour in contours.items():
                suit_states.append((f"{prefix}{variant}-{size}", suit(contour, base), base))

    yield from build(
        "bra",
        bra_states,
        "Generated by Tools/_Erida/BodyFit/generate.py. Side contours from "
        "https://github.com/ARF-SS13/coyote-frontier/commit/36062e6bf10f9f58ee81fe2cb19943298551bb31.",
    )
    yield from build(
        "grey",
        suit_states,
        "Generated by Tools/_Erida/BodyFit/generate.py. Female and digitigrade maps "
        "adapted from TheShuEd's Mobs/Species/Human/displacement.rsi and "
        "_White/Mobs/Species/displacement.rsi. Grey uniform by Paradise and Jvne.",
    )
    yield from build(
        "backpack",
        [(f"straps-{size}", pack(row, neutral), neutral) for size, row in geometry.backpack.items()],
        "Generated by Tools/_Erida/BodyFit/generate.py for the tgstation backpack "
        "(https://github.com/tgstation/tgstation/commit/2e24b7af2221928e4b844a29408e821b60a5fe29).",
    )
    yield from build(
        "salvagewebbing",
        [(f"harness-{size}", salvage(row, neutral), neutral) for size, row in geometry.salvage.items()],
        "Generated by Tools/_Erida/BodyFit/generate.py for the tgstation salvage webbing "
        "(https://github.com/tgstation/tgstation/commit/0310aaa254607855d7273ec849c4ecad48477dd5).",
    )
    yield from build(
        "securitywebbing",
        [(f"panel-{size}", security_webbing(row, neutral), neutral) for size, row in geometry.security.items()],
        "Generated by Tools/_Erida/BodyFit/generate.py for the tgstation security webbing "
        "(https://github.com/tgstation/tgstation/commit/c838ba21dae97db345e0113f99596decd1d66039).",
    )
    yield from build(
        "armor",
        [(f"armor-{size}", armor(row, neutral), neutral) for size, row in geometry.armor.items()]
        + [(f"digi-armor-{size}", armor(row, outer), outer) for size, row in geometry.armor.items()],
        "Generated by Tools/_Erida/BodyFit/generate.py for the basic armor vest "
        "by DieselMohawk and _Corvax/Mobs/Species/Vulpkanin/displacement.rsi.",
    )


def matches(path: Path, expected: Image.Image | str) -> bool:
    if isinstance(expected, str):
        return json.loads(path.read_bytes()) == json.loads(expected)
    with Image.open(path) as actual:
        return (actual.format == "PNG" and actual.mode == expected.mode
                and actual.size == expected.size and actual.tobytes() == expected.tobytes())


def sync(output: Path, *, check: bool) -> int:
    # Validate the entire batch before writing any files.
    artifacts: dict[Path, Image.Image | str] = {}
    for relative, content in generate():
        if relative in artifacts:
            raise ValueError(f"Duplicate output: {relative}")
        artifacts[relative] = content

    problems = 0
    for relative, content in artifacts.items():
        path = output / relative
        if check:
            try:
                if matches(path, content):
                    continue
                issue = "changed"
            except FileNotFoundError:
                issue = "missing"
            except (OSError, ValueError) as error:
                issue = f"invalid ({error})"
            print(f"{relative}: {issue}", file=sys.stderr)
            problems += 1
        else:
            path.parent.mkdir(parents=True, exist_ok=True)
            if isinstance(content, str):
                path.write_text(content, encoding="utf-8", newline="\n")
            else:
                content.save(path)

    for path in sorted(output.glob("*.rsi/*")):
        if path.suffix in (".png", ".json") and path.relative_to(output) not in artifacts:
            print(f"{path.relative_to(output)}: unexpected file", file=sys.stderr)
            problems += 1

    action = "Checked" if check else "Generated"
    print(f"{action} {len(artifacts)} files, {problems} issues")
    return int(problems > 0)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true", help="Compare generated maps and metadata without writing files")
    args = parser.parse_args()
    try:
        return sync(OUTPUT, check=args.check)
    except (OSError, ValueError) as error:
        parser.error(str(error))


if __name__ == "__main__":
    sys.exit(main())
