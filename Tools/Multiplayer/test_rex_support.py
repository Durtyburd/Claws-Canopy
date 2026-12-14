"""Offline geometry and three-direction training checks. Requires NumPy."""
from pathlib import Path
import unittest

import numpy as np

from rex_support import (added_geometry, apply, bottom, deck_bottom, matrix, overlaps,
                         read, sphere_rail, trimmed)


class SupportTests(unittest.TestCase):
    def test_lower_envelope(self):
        pts = np.array([[1., 0., 0.], [0., 0., 0.], [4., 0., 0.]])
        p = np.array([[0., 2., 0.]])
        r = np.array([.5])
        low = bottom(pts, p, p, r)
        self.assertTrue(np.isinf(low[0]))
        self.assertAlmostEqual(low[1], 1.5)
        # y = 2 + x along this capsule, so the lower tangent at x=1
        # lies radius*sqrt(2) down from the axis at the same x.
        low = bottom(pts, p, np.array([[2., 4., 0.]]), r)
        self.assertAlmostEqual(low[0], 3-.5*np.sqrt(2))
        self.assertAlmostEqual(low[1], 1.5)
        self.assertTrue(np.isinf(low[2]))
        self.assertAlmostEqual(bottom(pts, p, np.zeros((1, 3)), r)[1], -.5)

    def test_different_bodies_only(self):
        a = np.array([[-1., 0., 0.], [0., -1., 0.], [0., 0., 0.]])
        b = -a
        pairs, d, mask, _ = overlaps(a, b, np.full(3, .2), np.array([0, 1, 1]))
        self.assertEqual(pairs, {(0, 1)})
        self.assertEqual(int(mask.sum()), 2)
        np.testing.assert_allclose(d[mask], .4)

    def test_rail_corner(self):
        rails = [([0., 0., 0.], [1., 1., 1.])]
        self.assertAlmostEqual(sphere_rail(np.array([[4., 5., .5]]), np.array([1.]), rails), 4.)

    def test_training_bounds(self):
        folder = Path(__file__).resolve().parents[2]/"Builds/CrewPreview/RexTowPoseChecks/baseline"
        files = sorted(folder.glob("*/towPose.bin"))
        if len(files) != 4:
            self.skipTest("Requires four baseline captures")
        data = [read(p) for p in files]
        for held in data:
            train = [s for s in data if s is not held]
            fit = trimmed(train)
            for s in train:
                slots = np.array([h.slot for h in s.shapes] + [i for i, _, _ in fit])
                for f in s.frames:
                    c, rad = added_geometry(f, fit)
                    self.assertGreaterEqual(sphere_rail(c, rad, f.rails), .05-1e-6)
                    world = apply(matrix(f.bodies[0].source), np.array(f.vertices))
                    x, _, z = (world-f.deck).T
                    over = (abs(x) <= f.half_width) & (abs(z) <= f.half_span)
                    low = world[over, 1].min()-.05 if over.any() else f.deck[1]
                    self.assertGreaterEqual(deck_bottom(f, c, rad), low-1e-6)
                    a = np.vstack(([h.a for h in f.supports], c))
                    b = np.vstack(([h.b for h in f.supports], c))
                    _, _, mask, j = overlaps(a, b, np.r_[[h.radius for h in f.supports], rad], slots)
                    self.assertFalse((mask & (j >= len(f.supports))).any())


if __name__ == "__main__":
    unittest.main()
