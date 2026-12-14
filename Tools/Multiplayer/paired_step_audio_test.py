"""Synthetic pairs and one recorded guest timing regression. No player processes."""
import json
import tempfile
import unittest
import uuid
from pathlib import Path

from paired_step_audio import check_hold, verify
from paired_gait_audio import BLOCKERS


class Preview(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        run = uuid.uuid4().hex
        (self.root / f"{run}.start").touch()
        quiet = dict(id="fog", actor=7, species="Iguanodon", start=1., end=9., startZ=100.5,
                     endZ=104., hideStart=5., hideDuration=4., observedHide=5.05, fogHiding=True,
                     hostSeen=True, guestSeen=False, approachFrames=35, sends=0, plays=0, receipts=0)
        base = dict(scenario="fog-rex", schema="gait-audio-v1", run=run, host=1, client=2, actor=8,
                    species="TRex", started=.5, ended=14., complete=True, despawned=True,
                    start=dict(x=-109, y=1, z=100.5), finish=dict(x=-109, y=1, z=103),
                    checks=["isolated", "fog-7", "held", "removed", "rex-8", "complete"])
        self.host = dict(base, role="host", silence=[quiet], stagedGoal=True, goal=dict(x=-109, y=1, z=110),
                         sends=2, plays=2, events=[])
        self.client = dict(base, role="client", silence=[dict(quiet)], received=2, plays=2, receipts=[])
        for seq in [1, 2]:
            e = dict(actor=8, sequence=seq, eventTime=10.+seq, species="TRex", contact=seq)
            self.host["events"].append(dict(e, mode="Ecology", gait="walk", ordinary=True,
                                            grounded=True, phaseCrossing=True, **dict.fromkeys(BLOCKERS, False)))
            self.client["receipts"].append(dict(e, playedAt=10.+seq, receivedAt=10.+seq, decision="accepted",
                                                clip=f"TRex_walk_{seq}", plays=1, active=True, distance=15,
                                                listener=dict(x=-109, y=1, z=88), position=base["finish"]))

    def check(self):
        for data in (self.host, self.client):
            (self.root / (data["role"] + ".audio.json")).write_text(json.dumps(data), encoding="utf-8")
        return verify(self.root)

    def test_pair(self):
        self.assertEqual(self.check()["listenerMetres"], [15, 15])

    def test_host_duplicate_or_missing_starts(self):
        for starts in (3, 4, 1, 0):
            self.host["plays"] = starts
            with self.subTest(starts=starts), self.assertRaisesRegex(ValueError, "Host playback mismatch"):
                self.check()

    def test_missing_or_invalid_host_counter(self):
        del self.host["plays"]
        with self.assertRaisesRegex(ValueError, "Invalid uint plays"):
            self.check()
        for value in (True, 2.0, -1, "2"):
            self.host["plays"] = value
            with self.subTest(value=value), self.assertRaisesRegex(ValueError, "Invalid uint plays"):
                self.check()

    def test_guest_loss_does_not_reduce_expected_host_count(self):
        self.host["events"].append(dict(self.host["events"][-1], sequence=3, eventTime=13., contact=1))
        self.host.update(sends=3, plays=3)
        result = self.check()
        self.assertEqual((result["hostPlays"], result["plays"], result["missing"]), (3, 2, [3]))
        self.host["plays"] = 2
        with self.assertRaisesRegex(ValueError, "Host playback mismatch"):
            self.check()

    def test_q899hr7b_short_guest_hold(self):
        # Actual client.audio.json times. The guest first saw the flag 34 ms
        # early, then stopped recording 6 ms before authoritative expiry.
        raw = dict(start=12.20460400434735, end=23.583673609723924,
                   hideStart=19.58972200255102, observedHide=19.555503601977257, hideDuration=4.)
        with self.assertRaisesRegex(ValueError, "Incomplete NW"):
            check_hold(raw, "client")
        full = dict(raw, end=raw["hideStart"] + 4)
        before = full.copy()
        self.assertEqual(check_hold(full, "client"), raw["hideStart"])
        self.assertEqual(full, before)
        with self.assertRaisesRegex(ValueError, "Incomplete NW"):
            check_hold(full, "host")

    def test_guest_only_onset_allowance(self):
        guest = self.client["silence"][0]
        guest["observedHide"] = 4.9
        self.assertEqual(self.check()["plays"], 2)
        for values in (dict(observedHide=4.899999), dict(end=8.999999),
                       dict(start=4.95), dict(observedHide=9.)):
            original = guest.copy()
            guest.update(values)
            with self.subTest(values=values), self.assertRaisesRegex(ValueError, "Incomplete NW"):
                self.check()
            guest.update(original)

    def test_host_strict_onset_and_expiry(self):
        host = self.host["silence"][0]
        for key, value in (("observedHide", 4.999999), ("end", 8.999999), ("hideDuration", 3.99)):
            original = host[key]
            host[key] = value
            with self.subTest(key=key), self.assertRaisesRegex(ValueError, "Incomplete NW"):
                self.check()
            host[key] = original

    def test_evidence(self):
        for row, updates in [
            (self.client, dict(despawned=False, checks=[], scenario="other")),
            (self.host, dict(stagedGoal=False, finish=self.host["start"])),
            (self.host["silence"][0], dict(hostSeen=False, guestSeen=True, approachFrames=0)),
            (self.client["silence"][0], dict(actor=8, species="TRex", fogHiding=False, end=8.9,
                                             receipts=1, hideStart=4.99, endZ=100.5)),
            (self.client["receipts"][0], dict(distance=1, clip="TRex_run_1", decision="stale", listener=None))
        ]:
            for key, value in updates.items():
                original = row[key]
                with self.subTest(key=key), self.assertRaises(ValueError):
                    row[key] = value
                    self.check()
                row[key] = original

    def test_range_boundary(self):
        self.client["receipts"][0].update(distance=30, listener=dict(x=-109, y=1, z=73))
        with self.assertRaisesRegex(ValueError, "outside range"):
            self.check()
