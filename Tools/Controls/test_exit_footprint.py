"""Synthetic support tests. No dependency on ignored player captures."""
import math
import unittest

if __package__:
    from . import exit_footprint as fp
else:
    import exit_footprint as fp


def hit(y=0, ny=1, **kwargs):
    return dict(hit=True, body=False, controller=False, normal={"y": ny},
                point={"y": y}, path="surface") | kwargs


def profile(height, ny=1):
    return tuple(fp.supports(hit(), hit(height(x, z), ny)) for x, z in fp.OFFSETS)


class ExitFootprintTests(unittest.TestCase):
    def test_measured_rail_shape_and_prior_refusal(self):
        case = dict(first=hit(1.2552), allowed=True, name="rail",
                    footprint=[hit(y) for y in (1.2552, .1452, .1284, 1.2552, 1.2552)])
        self.assertEqual(fp.policies(fp.measure(case)), (False, True, False, False))
        self.assertIsNone(fp.measure(dict(allowed=False)))
        case["footprint"].pop()
        with self.assertRaises(ValueError):
            fp.measure(case)

    def test_rotated_and_offset_strips(self):
        self.assertTrue(fp.policies(fp.rail(math.pi/2, 0))[0])
        self.assertTrue(fp.policies(fp.rail(0, .15))[2])
        # Full diamond width perpendicular to the strip is at least sqrt(2)*R.
        self.assertGreater(math.sqrt(2)*fp.R, .31)
        for degree in range(180):
            for mm in range(-155, 156):
                self.assertFalse(all(fp.rail(math.radians(degree), mm/1000)))
        # A broader diagonal strip can pass without containing the whole disc.
        self.assertTrue(all(fp.rail(math.pi/4, 0, width=.43)))

    def test_planes_and_normal_threshold(self):
        for ny in (1, .93, .8, fp.MIN_Y):
            slope = math.sqrt(1-ny*ny)/ny
            for angle in range(0, 360, 5):
                a = math.radians(angle)
                self.assertTrue(all(profile(lambda x, z: slope*(math.cos(a)*x+math.sin(a)*z), ny)))
        self.assertFalse(fp.supports(hit(), hit(0, fp.MIN_Y-.00001)))
        for s in ({"hit": False}, hit(body=True), hit(controller=True), hit(-.301), hit(.301)):
            self.assertFalse(fp.supports(hit(), s))

    def test_steps_and_ledges(self):
        # A single step within 30 cm passes the rim rule. Capsule clearance
        # remains a separate prerequisite, including on raised stair treads.
        self.assertTrue(all(profile(lambda x, z: .30 if x > .15 else 0)))
        self.assertTrue(all(profile(lambda x, z: -.18 if x < -.15 else 0)))
        # Two short treads can exceed the height budget within one radius.
        self.assertFalse(all(profile(lambda x, z: .18*math.floor((x+.24)/.25))))
        ledge = profile(lambda x, z: -1 if x > .2 else 0)
        self.assertEqual(fp.policies(ledge), (False, True, True, False))
        # An oblique edge 25 cm away can lie between the cardinal rays.
        self.assertTrue(all(profile(lambda x, z: -1 if (x+z)/math.sqrt(2) > .25 else 0)))

    def test_no_water_filter_or_plane_height_dependence(self):
        for y in (-1.588, 0, 150):
            case = dict(first=hit(y), allowed=True, name="grade",
                        footprint=[hit(y+h, .93) for h in (0, -.0096, .0006, -.1185, .1185)])
            self.assertTrue(all(fp.measure(case)))

    def test_flat_is_an_estimate_only_after_acceptance(self):
        self.assertIsNone(fp.deck_estimate({"samples": [{"attached": True}]}))
        trial = dict(scenario="clear", samples=[{"attached": False}],
                     landing=dict(deckHit=True, feet=dict(x=-3.4, y=150.1, z=1)))
        self.assertTrue(all(fp.deck_estimate(trial)))
