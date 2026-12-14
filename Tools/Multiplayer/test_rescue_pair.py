"""Synthetic verifier and process-control tests. No Unity executable is used."""
import json
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest.mock import Mock, patch
import uuid

import rescue_pair as pair


class RescueTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.folder = Path(temp.name)
        self.run_id = uuid.uuid4().hex
        (self.folder / f"{self.run_id}.start").touch()
        self.write("host")
        self.write("client")

    def write(self, side, **updates):
        data = dict(run=self.run_id, role=side, passed=True, checks=pair.STEPS, error="",
                    host=3, client=5, cash=100, credit=17, afterCash=100, afterCredit=17,
                    shipCash=120, shipCredit=20, paidCash=80, paidCredit=20, paidHp=26,
                    podHp=1.0, shipHp=1.0, deathFrames=[201, 357] if side == "client" else [])
        data.update(updates)
        (self.folder / f"{side}.json").write_text(json.dumps(data), encoding="utf-8-sig")

    def test_valid(self):
        self.assertEqual(pair.verify(self.folder, self.run_id), ((3, 5), 100, 17, 120, 20))

    def test_purchase_requires_both_peers_and_ship_baseline(self):
        for side in pair.ROLES:
            for changes in (dict(checks=pair.STEPS[:-1]), dict(paidHp=25), dict(paidCash=120),
                            dict(paidCredit=19), dict(shipCash=100, paidCash=60),
                            dict(shipCredit=17, paidCredit=17)):
                with self.subTest(side=side, changes=changes):
                    self.write(side, **changes)
                    with self.assertRaises(ValueError):
                        pair.verify(self.folder)
                    self.write(side)

    def test_reject_bad_or_mismatched_evidence(self):
        for updates in (dict(run=uuid.uuid4().hex), dict(role="host"), dict(passed=False),
                        dict(checks=[s for s in pair.STEPS if s != "held_excluded"]),
                        dict(checks=pair.STEPS[::-1]), dict(error="failure"), dict(client=6),
                        dict(host=5), dict(afterCash=101), dict(afterCredit=18),
                        dict(credit=21, afterCredit=21), dict(shipHp=100), dict(podHp=0),
                        dict(shipHp=True), dict(deathFrames=[]), dict(deathFrames=[22, 22])):
            with self.subTest(updates=updates):
                self.write("client", **updates)
                with self.assertRaises(ValueError):
                    pair.verify(self.folder)

    def test_wrong_or_reused_folder(self):
        with self.assertRaises(ValueError):
            pair.verify(self.folder, uuid.uuid4().hex)
        (self.folder / f"{uuid.uuid4().hex}.start").touch()
        with self.assertRaises(ValueError):
            pair.verify(self.folder)

    def test_missing_client(self):
        (self.folder / "client.json").unlink()
        with self.assertRaises(FileNotFoundError):
            pair.verify(self.folder)

    def test_deadline_and_cleanup(self):
        host, client = Mock(), Mock()
        host.poll.return_value = 0
        client.poll.return_value = None
        client.wait.side_effect = [subprocess.TimeoutExpired("client", 10), -1]
        players = {"host": host, "client": client}
        with self.assertRaises(TimeoutError):
            pair.wait_for(players, self.folder, seconds=0)
        pair.cleanup(players)
        host.terminate.assert_not_called()
        client.terminate.assert_called_once()
        client.kill.assert_called_once()

    def test_missing_hook_never_starts(self):
        with patch.object(pair.subprocess, "Popen") as launch:
            with self.assertRaises(RuntimeError):
                pair.run_pair(self.folder)
            launch.assert_not_called()


if __name__ == "__main__":
    unittest.main()
