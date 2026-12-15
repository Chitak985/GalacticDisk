"""Run with: python -m unittest discover -s Tests -p TestDensityConverter.py"""
import importlib.util
import pathlib
import struct
import tempfile
import unittest

module_path = pathlib.Path(__file__).resolve().parents[1] / "Tools" / "ConvertDustDensity.py"
spec = importlib.util.spec_from_file_location("density_converter", module_path)
converter = importlib.util.module_from_spec(spec)
spec.loader.exec_module(converter)


class DensityConverterTests(unittest.TestCase):
    def test_layout_unknown_and_vacuum(self):
        with tempfile.TemporaryDirectory() as folder:
            source, target = pathlib.Path(folder)/"input.csv", pathlib.Path(folder)/"output.gdd"
            source.write_text("# x is fastest\n-1,0,1,2\n3 4 5 6\n", encoding="utf8")
            self.assertEqual(converter.convert(source, target, (2, 2, 2)), 8)
            self.assertEqual(target.read_bytes(), struct.pack("<4siii8f", b"GDD1", 2, 2, 2, -1, 0, 1, 2, 3, 4, 5, 6))
            with self.assertRaises(ValueError):
                converter.convert(source, target, (2, 2, 2))

    def test_rejects_invalid_density_and_count_without_output(self):
        for text in ("nan "+"0 "*7, "-2 "+"0 "*7, "inf "+"0 "*7, "0 "*7, "0 "*9):
            with self.subTest(text=text), tempfile.TemporaryDirectory() as folder:
                source, target = pathlib.Path(folder)/"in.txt", pathlib.Path(folder)/"out.gdd"
                source.write_text(text)
                with self.assertRaises(ValueError):
                    converter.convert(source, target, (2, 2, 2))
                self.assertFalse(target.exists())

    def test_rejects_invalid_shape(self):
        for shape in ((1, 2, 2), (513, 2, 2), (512, 512, 512)):
            with self.assertRaises(ValueError):
                converter.convert("unused", "unused", shape)


if __name__ == "__main__":
    unittest.main()
