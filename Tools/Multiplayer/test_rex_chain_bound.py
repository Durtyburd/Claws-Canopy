"""Analytical and synthetic checks for the necessary-condition screen."""
import unittest

import numpy as np

from rex_chain_bound import certify


class EscapeTests(unittest.TestCase):
    def test_vertical_vertex(self):
        # Anchor at y=.45. Need y>=-.05, hence cos(theta)<=.5.
        angle, gap = certify(np.array([[0., -.55, 0.]]), np.array([0., .45, 0.]),
                             np.zeros(3), 10., 10., np.array([0.]))
        self.assertAlmostEqual(angle[0], 60.)
        self.assertAlmostEqual(gap[0, 0], .50)
        self.assertGreater(gap[-1, 0], 0.)

    def test_side_exit_and_extra_freedom(self):
        # Nearest exit is a side instead of the top. A .5 m ball can also clear vertically.
        pos = np.array([[0., -.55, 0.], [0., -.55, 0.]])
        angle, _ = certify(pos, np.array([0., .45, 0.]), np.zeros(3), .5, 10., np.array([0., .5]))
        self.assertAlmostEqual(angle[0], 30.)
        self.assertAlmostEqual(angle[1], 0.)

    def test_every_blocked_sample_stays_inside(self):
        rng = np.random.default_rng(314159)
        points = rng.uniform(-2, 2, size=(200, 3))
        com = np.array([.1, .5, .2])
        reach = np.full(len(points), .25)
        angle, _ = certify(points, com, np.zeros(3), 1.5, 1.2, reach)
        blocked = points[angle > 15]
        self.assertGreater(len(blocked), 0)
        v = blocked-com
        for _ in range(200):
            axis = rng.normal(size=3)
            axis /= np.linalg.norm(axis)
            a = np.deg2rad(rng.uniform(-15, 15))
            q = com + v*np.cos(a) + np.cross(axis, v)*np.sin(a)
            q += np.outer(v@axis, axis)*(1-np.cos(a))
            self.assertTrue((q[:, 1]+.25 < -.05).all())
            self.assertTrue((np.abs(q[:, 0])+.25 < 1.5).all())
            self.assertTrue((np.abs(q[:, 2])+.25 < 1.2).all())


if __name__ == "__main__":
    unittest.main()
