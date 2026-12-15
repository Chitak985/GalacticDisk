"""Run with python -m unittest discover -s Tests -p TestChunkedCache.py."""
import hashlib
import importlib.util
from pathlib import Path
import random
import struct
import tempfile
import unittest

spec = importlib.util.spec_from_file_location('split_cache', Path(__file__).resolve().parents[1] / 'Tools/SplitGeneratedCache.py')
cache = importlib.util.module_from_spec(spec)
spec.loader.exec_module(cache)


class ChunkedCacheTests(unittest.TestCase):
    def fixture(self, root):
        payload = random.Random(814).randbytes(3019)
        original = struct.pack('<Iii32s32sq', 0x43424447, 1, 6, b'k' * 32, hashlib.sha256(payload).digest(), len(payload)) + payload
        path = Path(root) / 'fixture.gdstars'
        path.write_bytes(original)
        return path, original

    def test_roundtrip(self):
        with tempfile.TemporaryDirectory() as root:
            path, original = self.fixture(root)
            report = cache.split(path, 257)
            self.assertEqual(report['sha256'], hashlib.sha256(original).hexdigest())
            self.assertEqual(path.stat().st_size, 56)
            self.assertEqual(b''.join(p.read_bytes() for p in cache.parts(path)), original)
            self.assertTrue(all(p.stat().st_size <= 257 for p in cache.parts(path)))
            self.assertEqual(cache.split(path, 257), report)

    def test_small_legacy_unchanged(self):
        with tempfile.TemporaryDirectory() as root:
            path, original = self.fixture(root)
            cache.split(path)
            self.assertEqual(path.read_bytes(), original)

    def test_missing_truncated_corrupt_and_traversal(self):
        with tempfile.TemporaryDirectory() as root:
            path, _ = self.fixture(root)
            cache.split(path, 257)
            first = cache.parts(path)[0]
            saved = first.read_bytes()
            first.unlink()
            with self.assertRaises(FileNotFoundError):
                cache.verify(path)
            first.write_bytes(saved[:-1])
            with self.assertRaises(ValueError):
                cache.verify(path)
            first.write_bytes(saved[:100] + bytes([saved[100] ^ 1]) + saved[101:])
            with self.assertRaises(ValueError):
                cache.verify(path)
            index = bytearray(path.read_bytes())
            index[24] = ord('/')
            path.write_bytes(index)
            with self.assertRaises(ValueError):
                cache.parts(path)

    def test_reject_bad_source_without_modification(self):
        with tempfile.TemporaryDirectory() as root:
            path, original = self.fixture(root)
            path.write_bytes(original[:-1])
            with self.assertRaises(ValueError):
                cache.split(path, 257)
            self.assertEqual(list(Path(root).iterdir()), [path])
            self.assertEqual(path.read_bytes(), original[:-1])


if __name__ == '__main__':
    unittest.main()
