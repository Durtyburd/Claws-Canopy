"""Synthetic TOWPOSE1 compatibility and corruption tests. No gameplay data."""
from pathlib import Path
import struct
import tempfile
import unittest

from tow_pose import Support, depth, read, transform
from tow_pose_audit import analyze_frame, outside, terms_for


def packed(fmt, *values):
    return struct.pack("<" + fmt, *values)


def label(text):
    return packed("i", len(text)) + text.encode("ascii")


def fixture(steps=(0, 10, 13), total=14, status=-1, bad_slot=False):
    identity = (1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0)
    root = (1, 0, 0, 5, 0, 1, 0, 2, 0, 0, 1, 70)
    points = packed("9f", 0, -2.25, 0, 1, 0, 0, 0, 1, 0)
    data = b"TOWPOSE1" + label("east-south") + packed("if5i", 1, .02, 10, 15, 16, 3, 3)
    for i in range(15):
        data += label(f"body{i}") + packed("12f", *identity)
    for i in range(16):
        data += label(f"body{min(i, 14)}") + packed("ii5f", min(i, 14), -1 if i else 2,
                                                    0, 0, 0, .25, 0 if i else 1)
    data += points + 3 * packed("4i4f", 15 if bad_slot else 0, 0, 0, 0, 1, 0, 0, 0)
    data += packed("3i", 0, 1, 2)
    for step in steps:
        data += packed("i6f", step, step*.02, 5, 0, 70, 6.5, 10.5)
        data += packed("12f", -2, 0, 60, -1, 1, 80, 11, 0, 60, 12, 1, 80)
        data += 15 * packed("31f", 5, 2, 70, 0, 0, 0, 1, *root, *identity)
        data += 16 * packed("19f", *root, 5, 2, 70, 5, 2, 70, .25)
        data += points
    return data + packed("3i", status, len(steps), total)


class SweepTests(unittest.TestCase):
    def parse(self, data):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder, "towPose.bin")
            path.write_bytes(data)
            return read(path)

    def test_off_grid_and_world_recovery(self):
        sweep = self.parse(fixture())
        self.assertEqual([frame.step for frame in sweep.frames], [0, 10, 13])
        self.assertTrue(sweep.head_fit)
        self.assertEqual(sweep.shapes[-1].slot, 14)
        self.assertEqual(sweep.shapes[0].axis, 2)
        self.assertEqual(sweep.triangles, [(0, 1, 2)])
        frame = sweep.frames[-1]
        self.assertEqual(transform(frame.bodies[0].source, frame.vertices[0]), (5, -.25, 70))
        self.assertAlmostEqual(depth(frame), .25)

    def test_on_grid(self):
        self.assertEqual(len(self.parse(fixture((0, 10, 20), 21)).frames), 3)

    def test_support_distance(self):
        hull = Support((), (0, 0, 0), (0, 2, 0), .5)
        self.assertAlmostEqual(outside((1, 1, 0), hull), .5)
        self.assertAlmostEqual(outside((0, 3, 0), hull), .5)
        self.assertAlmostEqual(outside((0, 0, 0), hull._replace(b=hull.a)), -.5)

    def test_source_vs_copy(self):
        s = self.parse(fixture())
        f = s.frames[0]
        s.weights[0] = ((1, 0, 0, 0), (1., 0., 0., 0.))
        m = list(f.bodies[1].source)
        m[7] += .125
        f.bodies[1] = f.bodies[1]._replace(source=tuple(m))
        row = analyze_frame(s, f, list(terms_for(s)))
        self.assertEqual(row["maxBakeError"], 0.)
        self.assertEqual(row["depth"], .25)
        self.assertEqual(row["sourceDrop"], .125)
        self.assertEqual(row["addedDepth"], .125)
        self.assertEqual(row["maxPivotDrift"], .125)
        self.assertEqual(row["nearest"]["gap"], 2.)

    def test_reject_corruption(self):
        for name, data in dict(truncated=fixture()[:-1], extra=fixture()+b"x",
                               interrupted=fixture(status=-2), index=fixture(bad_slot=True),
                               gap=fixture((0, 13)), duplicate=fixture((0, 10, 10, 13)),
                               terminal=fixture((0, 10)), clock=fixture((0, 9, 13))).items():
            with self.subTest(name=name), self.assertRaises(ValueError):
                self.parse(data)


if __name__ == "__main__":
    unittest.main()
