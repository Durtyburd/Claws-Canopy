"""Synthetic evidence tests. No Unity, sockets, gameplay captures or audio device."""
import json
import tempfile
import unittest
import uuid
from pathlib import Path

from paired_gait_audio import BLOCKERS, verify


class AudioPair(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.token = uuid.uuid4().hex
        (self.root / (self.token + ".start")).touch()
        target = dict(actor=17, species="Iguanodon")
        base = dict(schema="gait-audio-v1", run=self.token, complete=True, host=1, client=2,
                    started=3., ended=9., **target)
        quiet = dict(id="cover", start=6., end=7.)
        self.host = dict(base, role="host", silence=[dict(quiet, sends=0)], sends=4, events=[])
        self.client = dict(base, role="client", silence=[dict(quiet, plays=0)], received=4,
                           plays=4, receipts=[])
        self.events = self.host["events"]
        self.receipts = self.client["receipts"]
        for seq, time in enumerate([4., 5., 7.5, 8.], 1):
            event = dict(target, sequence=seq, contact=seq, eventTime=time)
            self.events.append(dict(event, mode="Ecology", ordinary=True, grounded=True,
                                    phaseCrossing=True, gait="walk" if seq < 3 else "run",
                                    **dict.fromkeys(BLOCKERS, False)))
            self.receipts.append(dict(event, receivedAt=time+.02, playedAt=time+.03,
                                      clip=f"synthetic-{seq}", active=True, plays=1))

    def check(self, run=None):
        for role, data in [("host", self.host), ("client", self.client)]:
            (self.root / f"{role}.audio.json").write_text(json.dumps(data), encoding="utf-8-sig")
        return verify(self.root, run)

    def invalid(self, row, key, values):
        old = row[key]
        for value in values:
            with self.subTest(key=key, value=value), self.assertRaises(ValueError):
                row[key] = value
                self.check()
        row[key] = old

    def test_identity(self):
        self.assertEqual(self.check(self.token)["plays"], 4)
        with self.assertRaises(ValueError):
            self.check(uuid.uuid4().hex)
        for report in self.host, self.client:
            for key, value in dict(schema="other", run=uuid.uuid4().hex, role="other", complete=False,
                                   actor=18, client=1, host=True, species="Raptor").items():
                self.invalid(report, key, [value])
        (self.root / (uuid.uuid4().hex + ".start")).touch()
        with self.assertRaises(ValueError):
            self.check()

    def test_payload(self):
        r = self.receipts[0]
        for key, vals in dict(eventTime=[4.001, float("nan"), float("inf")], sequence=[-1, 2**32, True, 7],
                              species=["Raptor"], actor=[99], contact=[0, 2, 5, True]).items():
            self.invalid(r, key, vals)
        self.invalid(self.events[1], "sequence", [0, 1])
        self.invalid(self.events[0], "gait", ["run", "idle"])
        self.invalid(self.host, "sends", [3])
        self.invalid(self.client, "received", [3])
        self.invalid(self.client, "plays", [5])

    def test_vetoes(self):
        row = self.events[0]
        for key in BLOCKERS:
            self.invalid(row, key, [True, None, 0])
        for key in ("grounded", "ordinary", "phaseCrossing"):
            self.invalid(row, key, [False, None, 1])
        self.invalid(row, "mode", ["FogApproach", "TreeApproach", "replica"])
        del row["dead"]
        with self.assertRaises(ValueError):
            self.check()

    def test_missing_or_silent_play(self):
        row = self.receipts[0]
        for key, vals in dict(active=[False, 1], plays=[0, 2, True], clip=["", " ", None],
                              playedAt=[4.01, 4.251, 10., None]).items():
            self.invalid(row, key, vals)

    def test_silence(self):
        for report, key in [(self.host, "sends"), (self.client, "plays")]:
            self.invalid(report, "silence", [[], None])
            window = report["silence"][0]
            self.invalid(window, key, [1, False])
            self.invalid(window, "id", ["different"])
            self.invalid(window, "end", [6., 9.1])
            self.invalid(window, "start", [5.])
        self.client["silence"][0].update(start=5.1, end=5.9)
        with self.assertRaisesRegex(ValueError, "No common silence"):
            self.check()

    def test_loss(self):
        del self.receipts[1:3]
        self.client.update(received=2, plays=2)
        self.assertEqual(self.check()["missing"], [2, 3])
        self.receipts.pop()
        self.client.update(received=1, plays=1)
        with self.assertRaisesRegex(ValueError, "two distinct"):
            self.check()

    def test_zero_counters_cannot_hide_actions(self):
        self.events[1]["eventTime"] = 6.
        with self.assertRaisesRegex(ValueError, "Send inside silence"):
            self.check()
        self.events[1]["eventTime"] = self.receipts[1]["eventTime"] = 5.99
        self.receipts[1].update(receivedAt=5.99, playedAt=6.)
        with self.assertRaisesRegex(ValueError, "Playback inside silence"):
            self.check()

    def test_no_records(self):
        self.host.update(sends=0, events=[])
        self.client.update(received=0, plays=0, receipts=[])
        with self.assertRaisesRegex(ValueError, "two distinct"):
            self.check()

    def test_repeat(self):
        duplicate = dict(self.receipts[0])
        self.receipts.insert(1, duplicate)
        self.client.update(received=5, plays=5)
        with self.assertRaisesRegex(ValueError, "repeat"):
            self.check()
        duplicate.update(active=False, clip="", playedAt=0, plays=0)
        self.client.update(plays=4)
        self.assertEqual(self.check()["suppressed"]["repeat"], 1)

    def test_reordered(self):
        self.events[1]["eventTime"] = 4.04
        self.receipts[1].update(eventTime=4.04, receivedAt=4.05, playedAt=4.06)
        self.receipts[0].update(receivedAt=4.07, playedAt=4.08)
        self.receipts[:2] = self.receipts[1::-1]
        with self.assertRaisesRegex(ValueError, "repeat"):
            self.check()

    def test_timing_bounds(self):
        self.receipts[0].update(receivedAt=3.9, playedAt=3.9)
        self.receipts[1].update(receivedAt=5.25, playedAt=5.25)
        self.assertAlmostEqual(self.check()["minAge"], -.1)
        self.assertEqual(self.check()["maxAge"], .25)

    def test_synthetic_stale_and_future(self):
        for when, reason in [(4.25001, "stale"), (3.89999, "future")]:
            row = self.receipts[0]
            row.update(receivedAt=when, playedAt=when, active=True, clip="synthetic", plays=1)
            self.client["plays"] = 4
            with self.assertRaisesRegex(ValueError, reason):
                self.check()
            row.update(plays=0, playedAt=0, active=False, clip="")
            self.client["plays"] = 3
            self.assertEqual(self.check()["suppressed"][reason], 1)


if __name__ == "__main__":
    unittest.main()
