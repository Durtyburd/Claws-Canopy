"""Synthetic evidence and fake process handles only. Never starts a player."""
import base64
import hashlib
import json
import tempfile
import unittest
from unittest.mock import Mock, patch
import uuid

import campaign_pair as c


class Campaign(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        scope = patch.object(c.tempfile, "gettempdir", return_value=temp.name)
        scope.start()
        self.addCleanup(scope.stop)
        self.root, self.token = c.create_run()
        self.host = Mock(pid=41)
        self.guest = Mock(pid=42)
        self.host.poll.return_value = self.guest.poll.return_value = None
        self.host.wait.return_value = 1
        self.pids = dict(host=41, client=42, fresh=43)
        self.receipts = [uuid.uuid4().hex, uuid.uuid4().hex]
        self.write_saves()
        for name in ("host.started", "client.started", "host-ready", "client-ready", "buy", "client-paid"):
            (self.root / name).write_text(self.token)
        for stage in ("joined", "paid", "both", "armed"):
            for role in ("host", "client"):
                self.sample(role, stage)

    def write_saves(self):
        for i, name in enumerate(("initial", "host-paid", "guest-paid")):
            q = dict(InitialQuota=500, QuotaTarget=500, QuotaCredit=0, Day=1, Cycle=1, StarterCash=100,
                     DaysPerQuota=3, RunFailed=False, Cash=100-40*i, DeliveryReceipts=[],
                     PurchaseReceipts=self.receipts[:i])
            data = json.dumps(dict(version=1, slot=1, hostHealth=125 if i else 100, economy=q))
            digest = base64.b64encode(hashlib.sha256(data.encode()).digest()).decode()
            raw = json.dumps(dict(json=data, digest=digest)).encode()
            (self.root / (name + ".camp")).write_bytes(raw)
            if i:
                (self.root / "slots" / ("camp-1.json" if i == 2 else "camp-1.json.bak")).write_bytes(raw)
        (self.root / "slots/camp-1.json.lock").touch()

    def sample(self, role, phase, **changes):
        cash, host, guest = c.EXPECTED[phase]
        data = dict(role=role, token=self.token, pid=self.pids[role], phase=phase, hostId=5, guestId=6,
                    hostHp=host, guestHp=guest, day=1, cycle=1, credit=0, target=500, cash=cash,
                    hunt=phase == "armed", seconds=120 if phase == "armed" else 0,
                    offline=role == "client" and phase == "restored",
                    endpoint="127.0.0.1:" + ("49333" if role == "client" else "17985"))
        data.update(changes)
        (self.root / f"{role}-{phase}.json").write_text(json.dumps(data))

    def loss(self):
        c.lose_original(self.root, self.token, self.host, self.guest)

    def blocked(self):
        with self.assertRaises((OSError, ValueError)):
            self.loss()
        self.host.terminate.assert_not_called()
        self.guest.terminate.assert_not_called()

    def complete(self):
        self.loss()
        for name in ("client-offline", "fresh.started", "fresh-ready", "fresh-done", "client-done"):
            (self.root / name).write_text(self.token)
        for role in ("client", "fresh"):
            self.sample(role, "restored")
        for role in c.ROLES:
            (self.root / (role + ".log")).write_text("fixture")
        (self.root / "processes.json").write_text(json.dumps(dict(
            token=self.token, pids=self.pids, checkpoints=c.checkpoint(self.root),
            logs=c.log_hashes(self.root), exits=dict(host=1, client=0, fresh=0))))

    def test_recovery(self):
        self.complete()
        self.assertTrue(c.verify(self.root).startswith("PASS"))
        self.host.terminate.assert_called_once_with()
        self.host.wait.assert_called_once_with(timeout=10)
        self.guest.terminate.assert_not_called()

    def test_missing_arm(self):
        (self.root / "client-armed.json").unlink()
        self.blocked()

    def test_bad_arm(self):
        for change in [dict(pid=7), dict(token="old"), dict(endpoint="0.0.0.0:17985"),
                       dict(guestId=44), dict(hunt=False), dict(seconds=float("nan"))]:
            with self.subTest(change=change):
                self.sample("host", "armed", **change)
                self.blocked()

    def test_guest_gone(self):
        self.guest.poll.return_value = 1
        self.blocked()

    def test_pending_or_contaminated(self):
        for name in ("slots/camp-1.json.tmp", "client.tmp", "slots/camp-2.json", "slots/camp-3.json.lock",
                     "guest/camp-1.json", "host-ended", "client.failure", "abort"):
            with self.subTest(name=name):
                path = self.root / name
                path.touch()
                self.blocked()
                path.unlink()

    def test_stale_token(self):
        (self.root / "token.start").write_text(uuid.uuid4().hex)
        self.blocked()

    def test_duplicate_receipt(self):
        self.receipts[1] = self.receipts[0]
        self.write_saves()
        self.blocked()

    def test_checksum(self):
        path = self.root / "initial.camp"
        data = json.loads(path.read_bytes())
        data["digest"] = "bad"
        path.write_text(json.dumps(data))
        self.blocked()

    def test_backup_changed(self):
        (self.root / "slots/camp-1.json.bak").write_bytes(b"other")
        self.blocked()

    def test_reset_and_ownership(self):
        self.complete()
        for change in [dict(guestHp=125), dict(hostHp=100), dict(offline=False),
                       dict(cash=100), dict(pid=999), dict(credit=3)]:
            with self.subTest(change=change):
                self.sample("client", "restored", **change)
                with self.assertRaises(ValueError):
                    c.verify(self.root)

    def test_shutdown_exception(self):
        self.complete()
        (self.root / "fresh.log").write_text("NullReferenceException: teardown")
        with self.assertRaises(ValueError):
            c.verify(self.root)
