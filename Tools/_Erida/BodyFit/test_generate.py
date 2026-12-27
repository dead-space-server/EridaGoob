import io
import unittest
from contextlib import redirect_stderr, redirect_stdout
from pathlib import Path
from tempfile import TemporaryDirectory

from PIL import Image

import generate
from geometry import contour, sizes, straps


class BodyFitTests(unittest.TestCase):
    def test_invalid_geometry(self) -> None:
        with self.assertRaisesRegex(ValueError, "missing"):
            sizes("armor", {"1": []}, 3)
        with self.assertRaisesRegex(ValueError, "shading"):
            contour("pair.1", dict(front_y=13, front=["LX"], edge_y=12, edge=[19]))
        with self.assertRaisesRegex(ValueError, "disconnected"):
            straps("backpack.1", dict(front=[0, 0, 3, 0, 0, 1], side=[15] * 5), backpack=True)

    def test_frame_boundaries(self) -> None:
        with self.assertRaisesRegex(ValueError, "outside"):
            generate.validate_sample(31, 16, 32, 16)
        base = Image.new("RGBA", (64, 64), generate.NEUTRAL)
        image = base.copy()
        image.putpixel((12, 20), generate.HIDE)
        with self.assertRaisesRegex(ValueError, "protected"):
            generate.validate_map("belt", image, base)

    def test_read_only_check(self) -> None:
        with TemporaryDirectory() as directory, redirect_stdout(io.StringIO()):
            root = Path(directory)
            self.assertEqual(generate.sync(root, check=False), 0)
            self.assertEqual(generate.sync(root, check=True), 0)
            folder = root / "armor.rsi"
            changed = folder / "armor-1.png"
            with Image.open(changed) as image:
                image.putpixel((0, 0), generate.HIDE)
                image.save(changed.with_suffix(".tmp"), format="PNG")
            changed.with_suffix(".tmp").replace(changed)
            (folder / "armor-2.png").rename(folder / "obsolete.png")
            (folder / "meta.json").write_text("{", encoding="utf-8")

            def snapshot() -> dict[Path, bytes]:
                return {path: path.read_bytes() for path in root.rglob("*") if path.is_file()}

            before = snapshot()
            errors = io.StringIO()
            with redirect_stderr(errors):
                self.assertEqual(generate.sync(root, check=True), 1)
            for message in ("armor-1.png: changed", "armor-2.png: missing", "obsolete.png: unexpected", "meta.json: invalid"):
                self.assertIn(message, errors.getvalue())
            self.assertEqual(snapshot(), before)


if __name__ == "__main__":
    unittest.main()
