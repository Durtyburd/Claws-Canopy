"""Offline CI launcher checks. No Unity player is started."""
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import Mock, patch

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
        run.side_effect = [RuntimeError("host failed"), None, ValueError("client failed")] + [
            None] * (len(pod_pair.CASES) - 3)
        self.assertEqual(self.invoke("--suite"), 1)
        report = self.report()
        self.assertFalse(report["pass"])
        self.assertEqual(report["failed"], 2)
        self.assertEqual([r["case"] for r in report["results"]], list(pod_pair.CASES))
        self.assertEqual(len({r["evidence"] for r in report["results"]}), len(pod_pair.CASES))
        self.assertEqual(report["results"][2]["error"], "client failed")
        self.assertTrue(report["results"][-1]["pass"])

    @patch.object(pod_pair, "run")
    def test_success_and_single_case(self, run):
        self.assertEqual(self.invoke("--suite"), 0)
        self.assertEqual(run.call_count, len(pod_pair.CASES))
        self.assertTrue(self.report()["pass"])
        self.assertEqual(self.invoke("exit"), 0)
        self.assertEqual([r["case"] for r in self.report()["results"]], ["exit"])

    def test_invalid_report(self):
        for invalid in ("[]", "{}", '{"checks":null}', "incomplete"):
            (self.root / "client.json").write_text(invalid, encoding="utf-8")
            with self.assertRaises(ValueError):
                pod_pair.verify(self.root, "exit", "client")

    def pilot_logs(self, position="-8.25, 0.12, -12.00", received="-825 12 -1200"):
        (self.root / "client.id").write_text("17", encoding="utf-8")
        for role in ("host", "client"):
            pos = position if role == "client" else "-8.25, 0.12, -12.00"
            sent = "-825 12 -1200" if role == "host" else "0 0 0"
            recv = received if role == "client" else "0 0 0"
            line = (f"PodPose disconnect/{role} frame=123 phase=pilot seated stable-350ms "
                    f"17 pos=({pos}) chair=2 alive=True sentQ=({sent}) receivedQ=({recv}) step=0.01\n")
            (self.root / f"{role}.log").write_text(line, encoding="utf-8")

    def test_pilot_pose_matches(self):
        self.pilot_logs()
        pod_pair.verify_disconnect_poses(self.root)

    def test_doubled_stable_pose_fails_even_with_matching_local_baseline(self):
        self.pilot_logs("-16.50, 0.24, -24.00", "-1650 24 -2400")
        with self.assertRaisesRegex(ValueError, "pilot 17 mismatch"):
            pod_pair.verify_disconnect_poses(self.root)
        self.pilot_logs("-16.50, 0.24, -24.00")
        with self.assertRaisesRegex(ValueError, "disagrees with receivedQ"):
            pod_pair.verify_disconnect_poses(self.root)

    def test_missing_stable_pose_cannot_pass_on_legacy_json_or_other_samples(self):
        self.pilot_logs()
        report = {"case": "disconnect", "role": "client", "pass": True,
                  "checks": dict.fromkeys(pod_pair.CASES["disconnect"], True)}
        (self.root / "client.json").write_text(json.dumps(report), encoding="utf-8")
        pod_pair.verify(self.root, "disconnect", "client")
        log = self.root / "client.log"
        line = log.read_text(encoding="utf-8")
        log.write_text(line.replace("chair=2", "chair=0") + line.replace("17 pos=", "3 pos=") +
                       line.replace("stable-350ms", "pilot_seated"), encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "UNVERIFIED.*client missing"):
            pod_pair.verify_disconnect_poses(self.root)

    @patch.object(pod_pair.time, "sleep")
    @patch.object(pod_pair.subprocess, "Popen")
    def test_loss_terminates_only_original_child_and_reuses_client(self, popen, sleep):
        dll = self.root / "ClawCanopyPrototype_Data/Managed/Assembly-CSharp.dll"
        dll.parent.mkdir(parents=True)
        dll.write_bytes("-cs-pod-check -cs-pod-fresh".encode("utf-16le"))
        children = {}

        def spawn(args, cwd):
            folder = Path(args[args.index("-cs-pod-dir") + 1])
            role = Path(args[args.index("-logFile") + 1]).stem
            child = children[role] = Mock()
            child.poll.return_value = None
            if role == "host":
                (folder / "ready.txt").touch()
                child.wait.return_value = 1
            elif role == "client":
                (folder / "host-armed").touch()
                (folder / "client-armed").touch()

                def offline():
                    if (folder / "host-ended").exists():
                        children["host"].terminate.assert_called_once_with()
                        (folder / "client-offline").touch()
                    return child.poll.return_value

                child.poll.side_effect = offline
            else:
                self.assertEqual(role, "fresh")
                self.assertIn("-cs-pod-fresh", args)
                self.assertTrue((folder / "client-offline").exists())
                for key in ("fresh", "client"):
                    checks = ("fresh_ship", "reconnected") if key == "fresh" else pod_pair.CASES["host-loss"]
                    report = {"role": key, "case": "host-loss", "checks": dict.fromkeys(checks, True), "pass": True}
                    (folder / f"{key}.json").write_text(json.dumps(report), encoding="utf-8")
                    children[key].poll.return_value = 0
            return child

        popen.side_effect = spawn
        self.assertEqual(self.invoke("host-loss"), 0)
        self.assertEqual(popen.call_count, 3)
        children["host"].terminate.assert_called_once_with()
        children["client"].terminate.assert_not_called()
        children["fresh"].terminate.assert_not_called()

    def test_no_loss_before_client_ready(self):
        host, client = Mock(), Mock()
        host.poll.return_value = None
        client.poll.return_value = 1
        (self.root / "host-armed").touch()
        with self.assertRaises(RuntimeError):
            pod_pair.lose_host(self.root, {"host": host, "client": client})
        host.terminate.assert_not_called()
        client.terminate.assert_not_called()


if __name__ == "__main__":
    unittest.main()
