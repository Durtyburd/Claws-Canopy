"""Offline synthetic traces only. No player or recorded gameplay."""
import json
import math
from pathlib import Path
import tempfile
import unittest
import uuid

from paired_gait import verify


def rotation(degrees):
    a = math.radians(degrees / 2)
    return dict(x=math.sin(a), y=0, z=0, w=math.cos(a))


def trace(role, lo=101.5, hi=103):
    samples = []
    for i in range(35):
        z = 100.5 + i / 10
        samples.append(dict(frame=10*i+1, time=2 + i/12, x=-109, y=.63, z=z, yaw=0,
                            mode="FogApproach" if role == "host" else "replica",
                            normalized=i/36 + (.2 if role == "client" else 0),
                            clip="Iguanodon_Walk", transition=False, playback=.56,
                            left=rotation(i), right=rotation(-i), group=int(lo <= z <= hi)))
    return samples


class PairedGait(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        token = uuid.uuid4().hex
        (self.root / (token + ".start")).touch()
        base = dict(run=token, passed=True, checks=["isolated", "bound-7", "planted"],
                    host=1, client=2, actor=7, planted=True, alwaysAnimate=True,
                    skin="SuppliedIguanodonSkin", legs="Knee_L,Knee_R", guestZ=88, hostZ=94,
                    startZ=100.5, endZ=103.9, started=1, ended=6, maxStep=.02, maxGap=.016,
                    maxLegDegrees=1, maxAdvance=.03, longest=1.5)
        self.host = dict(base, role="host", samples=trace("host"), guestRangeMargin=1.6,
                         goalZ=104, hostSeen=True, guestSeen=False)
        self.client = dict(base, role="client", samples=trace("client"))

    def check(self):
        for row in (self.host, self.client):
            (self.root / (row["role"] + ".json")).write_text(json.dumps(row), encoding="utf-8")
        return verify(self.root)

    def test_different_clip_phases(self):
        self.client["samples"] = trace("client", 102, 102.5)
        self.assertEqual(self.check()["metres"], .5)

    def test_separate_routes(self):
        self.host["samples"] = trace("host", 101.5, 102.2)
        self.client["samples"] = trace("client", 102.1, 103)
        with self.assertRaises(ValueError):
            self.check()

    def test_broken_evidence(self):
        for row, key, value in [(self.host, "goalZ", 105), (self.host, "guestSeen", True),
                                (self.host, "hostSeen", False), (self.client, "actor", 8),
                                (self.client, "run", "old"), (self.client, "maxStep", 1),
                                (self.client, "alwaysAnimate", False)]:
            with self.subTest(key=key):
                old = row[key]
                row[key] = value
                with self.assertRaises(ValueError):
                    self.check()
                row[key] = old

    def test_stalled_or_invalid_stride(self):
        for key, value in [("normalized", 0), ("transition", True), ("clip", "Iguanodon_Idle"),
                           ("z", 102), ("yaw", 90), ("time", 5), ("group", 0)]:
            with self.subTest(key=key):
                rows = self.client["samples"] = trace("client")
                rows[16][key] = value
                with self.assertRaises(ValueError):
                    self.check()

    def test_numerical_noise(self):
        for i, row in enumerate(self.client["samples"]):
            row["left"] = row["right"] = rotation(i * .01)
        with self.assertRaises(ValueError):
            self.check()


if __name__ == "__main__":
    unittest.main()
