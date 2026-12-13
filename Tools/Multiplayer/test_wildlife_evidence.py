"""Offline evidence replay and child ownership checks. Never starts Unity."""
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import Mock, patch

import wildlife_evidence as evidence


class EvidenceTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.enterContext(patch.object(tempfile, "tempdir", temp.name))
        self.build = Path(temp.name)
        dll = self.build / "ClawCanopyPrototype_Data/Managed/Assembly-CSharp.dll"
        dll.parent.mkdir(parents=True)
        dll.write_bytes(evidence.FLAG.encode("utf-16le"))
        self.folder, self.token = evidence.new_run()
        for role, checks in evidence.CHECKS.items():
            directory = self.folder / checks
            directory.mkdir()
            (directory / "result.txt").write_text("PASS fixture")
            for phase, value, meal, hp in [
                ("live", 90, "Rest", 100), ("death", 68, "Rest", 100),
                ("feed", 68, "Feed", 100), ("release", 54, "Rest", 100),
                ("refeed", 54, "Feed", 100), ("interrupted", 54, "Rest", 99),
                ("finalfeed", 54, "Feed", 99), ("fatal", 54, "Rest", 0)
            ]:
                sample = dict(run=self.token, role=role, phase=phase, predator=9, prey=14,
                              cargo="same-cargo", value=value, meal=meal, health=hp,
                              preyDead=phase != "live", predatorDead=phase == "fatal",
                              target=14 if role == "host" and meal == "Feed" else 0)
                (self.folder / f"{role}-{phase}.json").write_text(json.dumps(sample))

    def verify(self):
        return evidence.verify(self.folder, self.token)

    def test_complete_pair(self):
        self.assertEqual(self.verify(), (9, 14, "same-cargo"))

    def test_stale_run_and_swapped_samples(self):
        for file, key, wrong in [
            ("observer-feed", "run", "old-ticket"), ("host-feed", "phase", "refeed"),
            ("observer-release", "predator", 11), ("observer-fatal", "prey", 21),
            ("host-interrupted", "cargo", "other-cargo"), ("host-refeed", "target", 20),
            ("observer-finalfeed", "target", 14), ("observer-feed", "role", "host"),
            ("observer-death", "preyDead", False), ("observer-release", "value", 68),
            ("observer-interrupted", "health", 100), ("observer-interrupted", "meal", "Feed"),
            ("host-fatal", "predatorDead", False), ("observer-fatal", "value", 40)
        ]:
            with self.subTest(file=file, key=key):
                path = self.folder / (file + ".json")
                original = path.read_text()
                row = json.loads(original)
                row[key] = wrong
                path.write_text(json.dumps(row))
                with self.assertRaises(ValueError):
                    self.verify()
                path.write_text(original)

    def test_ticket_cannot_be_reused(self):
        other, token = evidence.new_run()
        self.assertNotEqual(other, self.folder)
        with self.assertRaisesRegex(ValueError, "ticket"):
            evidence.verify(self.folder, token)
        with patch.object(evidence.uuid, "uuid4", return_value=Mock(hex=self.token)):
            with self.assertRaises(FileExistsError):
                evidence.new_run()

    def test_no_partial_success(self):
        (self.folder / "observer-fatal.json").unlink()
        with self.assertRaises(FileNotFoundError):
            self.verify()

    def test_fixture_failure_overrides_complete_samples(self):
        (self.folder / "ObserverChecks/result.txt").write_text("FAIL observer")
        with self.assertRaisesRegex(ValueError, "observer failed"):
            self.verify()

    @patch.object(evidence.subprocess, "Popen")
    def test_timeout_cleans_only_owned_running_children(self, spawn):
        host, observer = Mock(), Mock()
        host.poll.return_value = None
        observer.poll.return_value = None
        spawn.side_effect = [host, observer]
        (self.folder / "WildlifeChecks/ready.txt").touch()
        (self.folder / "observer-interrupted.json").unlink()
        with patch.object(evidence, "new_run", return_value=(self.folder, self.token)), \
             patch.object(evidence.time, "monotonic", side_effect=[0, 0, 141]):
            with self.assertRaisesRegex(TimeoutError, "observer-interrupted"):
                evidence.run(self.build)
        self.assertEqual(spawn.call_count, 2)
        for child, call in zip((host, observer), spawn.call_args_list):
            self.assertIn(self.token, call.args[0])
            child.terminate.assert_called_once_with()
            child.wait.assert_called_once_with(timeout=10)

    @patch.object(evidence.subprocess, "Popen")
    def test_old_ready_cannot_start_observer(self, spawn):
        (self.folder / "WildlifeChecks/ready.txt").touch()
        spawn.return_value.poll.return_value = None
        with patch.object(evidence.time, "monotonic", side_effect=[0, 46]):
            with self.assertRaisesRegex(TimeoutError, "host readiness"):
                evidence.run(self.build)
        self.assertEqual(spawn.call_count, 1)


if __name__ == "__main__":
    unittest.main()
