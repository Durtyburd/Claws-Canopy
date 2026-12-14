"""Negative campaign isolation checks. Run from Claws-Canopy with
python -B Tools/Multiplayer/campaign_isolation_test.py -v

Independent synthetic reports, temporary directories and inert child handles only.
"""
import base64
import contextlib
import hashlib
import io
import json
from pathlib import Path
from types import SimpleNamespace
import tempfile
import unittest
from unittest.mock import Mock, patch
import uuid

import campaign_pair as pair


IDS = {"host": 1001, "client": 1002, "fresh": 1003}
EARLY = ("host.started", "client.started", "host-ready", "client-ready", "buy", "client-paid")
LATE = ("host-ended", "client-offline", "fresh.started", "fresh-ready", "fresh-done", "client-done")
STATES = {"joined": (100, 100, 100), "paid": (60, 125, 100), "both": (20, 125, 125),
          "armed": (20, 125, 125), "restored": (20, 125, 100)}


def ledger(root):
    receipts = [uuid.uuid4().hex, uuid.uuid4().hex]
    for index, label in enumerate(("initial", "host-paid", "guest-paid")):
        economy = dict(Day=1, Cycle=1, RunFailed=False, StarterCash=100, Cash=100-40*index,
                       InitialQuota=500, QuotaTarget=500, DaysPerQuota=3, QuotaCredit=0,
                       DeliveryReceipts=[], PurchaseReceipts=receipts[:index])
        body = json.dumps(dict(version=1, slot=1, hostHealth=125 if index else 100, economy=economy))
        digest = base64.b64encode(hashlib.sha256(body.encode()).digest()).decode()
        raw = json.dumps(dict(json=body, digest=digest)).encode()
        (root / (label + ".camp")).write_bytes(raw)
        if index:
            (root / "slots" / ("camp-1.json.bak" if index == 1 else "camp-1.json")).write_bytes(raw)
    (root / "slots/camp-1.json.lock").touch()


def populate(root, token, complete):
    ledger(root)
    for name in EARLY + (LATE if complete else ()):
        (root / name).write_text(token)
    for phase, (cash, host, guest) in STATES.items():
        restored = phase == "restored"
        if restored and not complete:
            continue
        for role in ("client", "fresh" if restored else "host"):
            sample = dict(token=token, role=role, phase=phase, pid=IDS[role],
                          endpoint="127.0.0.1:" + ("51424" if role == "client" else "17985"),
                          hostId=41 if restored else 7, guestId=42 if restored else 9,
                          cash=cash, hostHp=host, guestHp=guest, target=500, credit=0, cycle=1, day=1,
                          hunt=phase == "armed", seconds=40 if phase == "armed" else 0,
                          offline=restored and role == "client")
            (root / f"{role}-{phase}.json").write_text(json.dumps(sample))
    if complete:
        for role in IDS:
            (root / (role + ".log")).write_text(f"synthetic {role} {token}")
        (root / "processes.json").write_text(json.dumps(dict(
            token=token, pids=IDS, checkpoints=pair.checkpoint(root),
            logs=pair.log_hashes(root), exits=dict(host=1, client=0, fresh=0))))


class Isolation(unittest.TestCase):
    def setUp(self):
        sandbox = tempfile.TemporaryDirectory()
        self.addCleanup(sandbox.cleanup)
        self.base = Path(sandbox.name)
        scope = patch.object(pair, "tempfile", SimpleNamespace(gettempdir=lambda: sandbox.name))
        scope.start()
        self.addCleanup(scope.stop)
        self.children = {role: Mock(pid=pid, spec=["pid", "terminate", "poll", "wait", "kill"])
                         for role, pid in IDS.items()}
        for role, child in self.children.items():
            child.poll.return_value = None
            child.wait.return_value = 1 if role == "host" else 0

    def run_folder(self, complete=False):
        root, token = pair.create_run()
        populate(root, token, complete)
        # Establish validity before each mutation so a malformed baseline cannot
        # silently turn every rejection test green.
        if complete:
            pair.verify(root)
        else:
            pair.evidence(root, token, IDS)
        return root, token

    def refuse(self, root, token):
        with self.assertRaises((ValueError, OSError)):
            pair.lose_original(root, token, self.children["host"], self.children["client"])
        for child in self.children.values():
            child.terminate.assert_not_called()
            child.kill.assert_not_called()

    def test_interrupted_directory_never_reused(self):
        root, token = self.run_folder()
        (root / "abort").write_text(token)
        with patch.object(pair.uuid, "uuid4", return_value=uuid.UUID(token)):
            with self.assertRaises(FileExistsError):
                pair.create_run()
        self.assertEqual((root / "abort").read_text(), token)
        self.refuse(root, token)
        other, _ = pair.create_run()
        self.assertNotEqual(other, root)
        self.assertEqual({p.name for p in other.iterdir()}, {"guest", "slots", "token.start"})

    def test_wrong_live_directory(self):
        root, token = self.run_folder()
        archive = self.base / "archive"
        archive.mkdir()
        moved = root.rename(archive / root.name)
        self.refuse(moved, token)
        self.refuse(moved.rename(self.base / "campaign-pair-wrong"), token)

    def test_stale_pre_loss_barriers(self):
        root, token = self.run_folder()
        for name in ("token.start", *EARLY):
            with self.subTest(name=name):
                (root / name).write_text(uuid.uuid4().hex)
                self.refuse(root, token)
                (root / name).write_text(token)

    def test_interrupted_reports_and_stale_post_loss_barriers(self):
        root, token = self.run_folder(True)
        for name in LATE:
            with self.subTest(name=name):
                (root / name).write_text(uuid.uuid4().hex)
                with self.assertRaises(ValueError):
                    pair.verify(root)
                (root / name).write_text(token)
        for name in ("processes.json", "client-restored.json", "host-armed.json"):
            with self.subTest(name=name):
                path = root / name
                saved = path.read_bytes()
                path.write_bytes(saved[:10])
                with self.assertRaises(ValueError):
                    pair.verify(root)
                path.write_bytes(saved)

    def test_old_report_same_pids_cannot_fill_gap(self):
        old, _ = self.run_folder(True)
        root, token = self.run_folder(True)
        for name in ("processes.json", "client-armed.json", "fresh-restored.json", "client-restored.json"):
            with self.subTest(name=name):
                current = (root / name).read_bytes()
                (root / name).write_bytes((old / name).read_bytes())
                with self.assertRaises(ValueError):
                    pair.verify(root)
                (root / name).write_bytes(current)
        live, live_token = self.run_folder()
        (live / "host-armed.json").write_bytes((old / "host-armed.json").read_bytes())
        self.refuse(live, live_token)

    def test_guest_artifacts_block_before_loss_and_after_reconnect(self):
        for complete in (False, True):
            root, token = self.run_folder(complete)
            for name in ("camp-1.json", "camp-2.json.tmp", "camp-3.json.lock", "empty-directory"):
                with self.subTest(complete=complete, name=name):
                    path = root / "guest" / name
                    if name == "empty-directory":
                        path.mkdir()
                    else:
                        path.touch()
                    if complete:
                        with self.assertRaisesRegex(ValueError, "guest wrote"):
                            pair.verify(root)
                    else:
                        self.refuse(root, token)
                    path.rmdir() if path.is_dir() else path.unlink()

    def interrupted_launch(self, after_arms):
        # Replace the launcher's entire subprocess namespace. The mocked build
        # also has no executable on disk.
        build = Mock()
        build.resolve.return_value = build
        build.__truediv__ = Mock(return_value=Mock())
        build.__truediv__.return_value.read_bytes.return_value = pair.HOOK.encode("utf-16le")
        roles = []

        def fake_start(args, cwd):
            self.assertIs(cwd, build)
            role = args[args.index("-cs-campaign-role") + 1]
            token = args[args.index("-cs-campaign-run") + 1]
            root = self.base / ("campaign-pair-" + token)
            roles.append(role)
            if role == "host":
                (root / "host-ready").write_text(token)
            elif role == "client" and after_arms:
                populate(root, token, False)
            else:
                self.assertEqual(role, "client")
            return self.children[role]

        timer = SimpleNamespace(monotonic=lambda: 0, sleep=Mock(side_effect=KeyboardInterrupt))
        with patch.object(pair, "subprocess", SimpleNamespace(Popen=fake_start)), \
                patch.object(pair, "sys", SimpleNamespace(platform="win32")), \
                patch.object(pair, "time", timer), contextlib.redirect_stdout(io.StringIO()):
            with self.assertRaises(KeyboardInterrupt):
                pair.launch(build)
        self.assertEqual(roles, ["host", "client"])
        root, = self.base.iterdir()
        token = (root / "token.start").read_text()
        self.assertEqual((root / "abort").read_text(), token)
        self.assertEqual((root / "host-ended").exists(), after_arms)
        self.assertFalse((root / "processes.json").exists())
        for role, child in self.children.items():
            self.assertEqual(child.terminate.call_count, int(after_arms and role == "host"))
            child.kill.assert_not_called()

    def test_interruption_before_arms(self):
        self.interrupted_launch(False)

    def test_interruption_awaiting_offline(self):
        self.interrupted_launch(True)

    def test_guest_write_during_host_exit_blocks_replacement(self):
        root, token = self.run_folder()

        def contaminate(timeout):
            (root / "guest/camp-1.json").touch()
            return 1

        self.children["host"].wait.side_effect = contaminate
        with self.assertRaisesRegex(ValueError, "guest wrote"):
            pair.lose_original(root, token, self.children["host"], self.children["client"])
        self.assertFalse((root / "host-ended").exists())
        self.children["client"].terminate.assert_not_called()

    def test_preexisting_final_report_blocks_loss(self):
        old, _ = self.run_folder(True)
        root, token = self.run_folder()
        (root / "processes.json").write_bytes((old / "processes.json").read_bytes())
        self.refuse(root, token)

    def test_coherent_old_checkpoint_bundle_rejected(self):
        old, _ = self.run_folder(True)
        root, _ = self.run_folder(True)
        for name in ("initial.camp", "host-paid.camp", "guest-paid.camp",
                     "slots/camp-1.json", "slots/camp-1.json.bak"):
            (root / name).write_bytes((old / name).read_bytes())
        with self.assertRaises(ValueError):
            pair.verify(root)

    def test_stale_clean_log_cannot_replace_exception_log(self):
        old, _ = self.run_folder(True)
        root, _ = self.run_folder(True)
        log = root / "client.log"
        log.write_text("NullReferenceException: synthetic")
        with self.assertRaises(ValueError):
            pair.verify(root)
        log.write_bytes((old / "client.log").read_bytes())
        with self.assertRaises(ValueError):
            pair.verify(root)

    def test_missing_host_exit_value_rejected(self):
        root, _ = self.run_folder(True)
        path = root / "processes.json"
        report = json.loads(path.read_bytes())
        report["exits"]["host"] = None
        path.write_text(json.dumps(report))
        with self.assertRaises(ValueError):
            pair.verify(root)


if __name__ == "__main__":
    unittest.main()
