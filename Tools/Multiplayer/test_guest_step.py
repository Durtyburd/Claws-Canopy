"""Synthetic report checks only. No game processes or recorded evidence."""
import json
from pathlib import Path
import tempfile
import unittest
import uuid

from guest_step import STEPS, verify


class GuestEvidence(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.folder = Path(tmp.name)
        self.run_id = uuid.uuid4().hex
        (self.folder / (self.run_id + ".start")).touch()
        common = dict(run=self.run_id, host=1, client=2, passed=True, checks=STEPS,
                      remoteSilent=True, idlePlays=0, airPlays=0, stopPlays=0, hostPlays=0,
                      airFrames=30, jumpingFrames=29, unsupportedFrames=23, startZ=96,
                      takeoffZ=101, landZ=103.5, endZ=108, peakHeight=.9, idleSeconds=.8,
                      stopSeconds=.8, airborneAt=5.1, landedAt=5.7, stoppedAt=7.5)
        self.host = dict(common, role="host", motorEnabled=True, contacts=[], requestedAt=0)
        step = dict(clip="leaves_walk_02", playing=True, frameSpeed=4, frameSeconds=.016,
                    windowSpeed=4, windowSeconds=.18, support="North shaped forest terrain")
        self.client = dict(common, role="client", motorEnabled=False, requestedAt=5,
                           contacts=[dict(step, time=4.2, z=98, phase="walk"),
                                     dict(step, time=6.2, z=105.5, phase="resumed")])

    def check_pair(self):
        for role, row in (("host", self.host), ("client", self.client)):
            (self.folder / (role + ".json")).write_text(json.dumps(row), encoding="utf-8")
        return verify(self.folder, self.run_id)

    def test_walk_with_logged_spike(self):
        self.client["contacts"].insert(1, dict(self.client["contacts"][0], time=4.7,
                                              z=100, clip="leaves_sprint_01", frameSpeed=6))
        self.assertEqual(self.check_pair(), (1, 2))

    def test_controls(self):
        for key, value in (("run", "old"), ("host", 4), ("motorEnabled", True),
                           ("remoteSilent", False), ("airPlays", 1), ("idlePlays", 1),
                           ("stopPlays", 1), ("jumpingFrames", 0), ("unsupportedFrames", 0),
                           ("requestedAt", 5.1), ("endZ", 104), ("peakHeight", float("nan"))):
            with self.subTest(key=key):
                old = self.client[key]
                self.client[key] = value
                with self.assertRaises(ValueError):
                    self.check_pair()
                self.client[key] = old

    def test_guest_playback(self):
        walk, resumed = self.client["contacts"]
        for trace in ([walk], [resumed], [dict(walk, clip="leaves_sprint_02"), resumed],
                      [walk, dict(resumed, playing=False)], [walk, dict(resumed, time=5.3)],
                      [walk, dict(resumed, clip="dirt_walk_03")], [walk, dict(resumed, z=103.5)],
                      [dict(walk, windowSpeed=float("nan")), resumed]):
            with self.subTest(trace=trace):
                self.client["contacts"] = trace
                with self.assertRaises(ValueError):
                    self.check_pair()

    def test_host_leak(self):
        self.host["contacts"] = self.client["contacts"]
        with self.assertRaises(ValueError):
            self.check_pair()


if __name__ == "__main__":
    unittest.main()
