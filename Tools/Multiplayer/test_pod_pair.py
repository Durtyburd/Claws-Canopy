"""Offline CI launcher checks. No Unity player is started."""
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

import pod_pair


class SuiteTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.summary = self.root / "ci" / "summary.json"
        self.enterContext(patch.object(tempfile, "tempdir", temp.name))

    def invoke(self, *args):
        return pod_pair.main([*args, "--build", str(self.root), "--summary", str(self.summary)])

    def report(self):
        return json.loads(self.summary.read_text(encoding="utf-8"))

    @patch.object(pod_pair, "run")
    def test_suite_continues_after_failures(self, run):
        run.side_effect = [RuntimeError("host failed"), None, ValueError("client failed"),
                           None, None, None]
        self.assertEqual(self.invoke("--suite"), 1)
        report = self.report()
        self.assertFalse(report["pass"])
        self.assertEqual(report["failed"], 2)
        self.assertEqual([r["case"] for r in report["results"]], list(pod_pair.CASES))
        self.assertEqual(len({r["evidence"] for r in report["results"]}), 6)
        self.assertEqual(report["results"][2]["error"], "client failed")
        self.assertTrue(report["results"][-1]["pass"])

    @patch.object(pod_pair, "run")
    def test_success_and_single_case(self, run):
        self.assertEqual(self.invoke("--suite"), 0)
        self.assertEqual(run.call_count, 6)
        self.assertTrue(self.report()["pass"])
        self.assertEqual(self.invoke("exit"), 0)
        self.assertEqual([r["case"] for r in self.report()["results"]], ["exit"])

    def test_invalid_report(self):
        for invalid in ("[]", "{}", '{"checks":null}', "incomplete"):
            (self.root / "client.json").write_text(invalid, encoding="utf-8")
            with self.assertRaises(ValueError):
                pod_pair.verify(self.root, "exit", "client")


if __name__ == "__main__":
    unittest.main()
