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
        with patch("builtins.print") as output:
            self.assertEqual(pair.verify(self.folder, self.run_id), ((3, 5), 100, 17, 120, 20))
            output.assert_called_once_with("Historical report, isolation unverified")
        with self.assertRaises(ValueError):
            pair.verify(self.folder, self.run_id, require_isolation=True)

    def test_loopback_and_scopes(self):
        fields = {role: dict(isolation=pair.ISOLATION, endpoint="127.0.0.1:" +
                             ("17985" if role == "host" else "53001"),
                             slotless=True, scope="crew-save-" + uuid.uuid4().hex) for role in pair.ROLES}
        self.write("host", **fields["host"])
        with self.assertRaisesRegex(ValueError, "Mixed"):
            pair.verify(self.folder)
        self.write("client", **fields["client"])
        pair.verify(self.folder, require_isolation=True)
        for role in pair.ROLES:
            other = "client" if role == "host" else "host"
            for change in (dict(endpoint="0.0.0.0:17985"), dict(endpoint="::1:17985"),
                           dict(endpoint=fields[other]["endpoint"]), dict(endpoint="127.0.0.1:0"),
                           dict(endpoint="127.0.0.1:65536"), dict(endpoint=None),
                           dict(slotless=False), dict(isolation="legacy"), dict(scope="../invalid"),
                           dict(scope=fields[other]["scope"])):
                with self.subTest(role=role, change=change):
                    self.write(role, **{**fields[role], **change})
                    with self.assertRaises(ValueError):
                        pair.verify(self.folder)
            self.write(role, **fields[role])

    def test_old_build_cannot_launch(self):
        (self.folder / "ClawCanopyPrototype.exe").touch()
        managed = self.folder / "ClawCanopyPrototype_Data/Managed"
        managed.mkdir(parents=True)
        (managed / "Assembly-CSharp.dll").write_bytes("-cs-rescue-check\0rescue purchase".encode("utf-16le"))
        with patch.object(pair.subprocess, "Popen") as launch:
            with self.assertRaisesRegex(RuntimeError, "No players launched"):
                pair.run_pair(self.folder)
            (managed / "Assembly-CSharp.dll").write_bytes("\0".join(pair.HOOKS).encode("utf-16le"))
            with self.assertRaisesRegex(RuntimeError, "No players launched"):
                pair.run_pair(self.folder, reel=True)
            launch.assert_not_called()

    def test_reel_required(self):
        with self.assertRaisesRegex(ValueError, "mode"):
            pair.verify(self.folder, reel=True)

    def test_reel(self):
        reports = {}
        for role in pair.ROLES:
            reports[role] = dict(isolation=pair.ISOLATION, slotless=True, scope="crew-save-" + uuid.uuid4().hex,
                                 endpoint="127.0.0.1:" + ("17985" if role == "host" else "53345"),
                                 original=0, revived=1, truck=2, reel=True, restored=True, probes=[])
        probes = reports["host"]["probes"]
        for i, step in enumerate(("fence", "stale", "fresh", "neutral")):
            probes.append(dict(step=step, generation=int(i != 1), frame=i+1, bound=2 if i >= 2 else 0,
                               reel=i == 2, interact=i == 2, range=4.1, inputBefore=(0, 1, 1, 3)[i],
                               inputAfter=(1, 1, 3, 4)[i], refreshBefore=3 if i == 3 else 0,
                               refreshAfter=3 if i >= 2 else 0, fixedBefore=i, fixedAfter=i+.02))
        for role in pair.ROLES:
            self.write(role, **reports[role])
        pair.verify(self.folder, reel=True)
        for i, change in ((0, dict(step="late")), (1, dict(generation=1)), (1, dict(inputAfter=2)),
                          (1, dict(reel=True)), (1, dict(interact=True)), (1, dict(bound=2)),
                          (1, dict(range=5)), (1, dict(refreshAfter=.1)), (2, dict(refreshAfter=0)),
                          (2, dict(reel=False)), (2, dict(fixedAfter=2)), (2, dict(bound=0)),
                          (3, dict(refreshAfter=4)), (3, dict(inputAfter=3)), (3, dict(range=float("nan")))):
            with self.subTest(step=i, change=change):
                rows = probes.copy()
                rows[i] = dict(rows[i], **change)
                self.write("host", **dict(reports["host"], probes=rows))
                with self.assertRaises(ValueError):
                    pair.verify(self.folder, reel=True)
        self.write("host", **reports["host"])
        for changes in (dict(truck=12), dict(original=5, revived=6), dict(restored=False),
                        dict(probes=probes), dict(reel=False)):
            self.write("client", **dict(reports["client"], **changes))
            with self.assertRaises(ValueError):
                pair.verify(self.folder)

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
