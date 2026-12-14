"""Run with python -B Tools/Ecosystem/test_haul_launch_text.py."""
from contextlib import redirect_stdout
from io import StringIO
import unittest

from return_haul import check_launch_text


class LaunchTextTests(unittest.TestCase):
    current = "Launched 1 specimen"
    legacy = "Launched 1 specimens"

    def test_versioned_success(self):
        with redirect_stdout(StringIO()) as output:
            check_launch_text({"launchTextVersion": 2, "first": self.current})
        self.assertEqual(output.getvalue(), "")

    def test_unversioned_replay_is_explicit(self):
        with redirect_stdout(StringIO()) as output:
            check_launch_text({"first": self.legacy})
        self.assertIn("Legacy replay", output.getvalue())

    def test_wording_cannot_cross_versions(self):
        with self.assertRaises(ValueError):
            check_launch_text({"launchTextVersion": 2, "first": self.legacy})
        with self.assertRaises(ValueError):
            check_launch_text({"first": self.current})

    def test_malformed_version_never_falls_back(self):
        for version in (None, True, False, 0, 1, 3, 2.0, "2", [], {}):
            for text in (self.current, self.legacy):
                with self.subTest(version=version, text=text), self.assertRaises(ValueError):
                    check_launch_text({"launchTextVersion": version, "first": text})

    def test_exact_single_specimen_only(self):
        for fields in ({}, {"launchTextVersion": 2}):
            for value in ("", "Launched 0 specimens", "Launched 2 specimens", "launched 1 specimen",
                          self.current + ".", self.current + " ", self.legacy + "\n",
                          self.current + ". Crew revived at pod (1)", None, True, 1, [], {}):
                with self.subTest(fields=fields, value=value), self.assertRaises(ValueError):
                    check_launch_text(dict(fields, first=value))
            with self.assertRaises(KeyError):
                check_launch_text(fields)


if __name__ == "__main__":
    unittest.main()
