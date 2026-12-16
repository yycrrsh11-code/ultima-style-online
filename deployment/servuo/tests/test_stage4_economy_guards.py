"""Source transformation tests; not a substitute for ServUO integration tests."""
import importlib.util
from pathlib import Path
import unittest

path = Path(__file__).resolve().parents[1] / "audit" / "economy_guard_patch.py"
spec = importlib.util.spec_from_file_location("economy_guard_patch", path)
patch = importlib.util.module_from_spec(spec)
spec.loader.exec_module(patch)


class Stage4Tests(unittest.TestCase):
    def check_changes(self, pairs, transform):
        original = "\n---\n".join(old for old, new in pairs)
        expected = "\n---\n".join(new for old, new in pairs)
        self.assertEqual(transform(original), expected)
        self.assertEqual(transform(expected), expected)
        with self.assertRaises(ValueError):
            transform(original.replace(pairs[0][0], "", 1))

    def test_trade(self):
        self.check_changes(patch.TRADE_CHANGES, patch.patch_trade)

    def test_harvest(self):
        self.check_changes(patch.HARVEST_CHANGES, patch.patch_harvest)

    def test_vendor(self):
        pairs = [
            (patch.OLD_VENDOR, patch.NEW_VENDOR),
            (patch.OLD_LIMIT, patch.NEW_LIMIT),
            (patch.OLD_VENDOR_RETURN_1, patch.NEW_VENDOR_RETURN_1),
            (patch.OLD_VENDOR_RETURN_2, patch.NEW_VENDOR_RETURN_2),
        ]
        self.check_changes(pairs, patch.patch_vendor)


if __name__ == "__main__":
    unittest.main()
