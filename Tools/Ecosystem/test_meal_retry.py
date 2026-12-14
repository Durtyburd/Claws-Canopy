import unittest

from meal_memory import Meal
from meal_retry import FEET, MEAT, RetryMemory, blocked, choose


class RetryTests(unittest.TestCase):
    def test_bounded_attempts(self):
        for cap, expected in ((12, 71), (48, 24), (96, 14)):
            for idle in (None, 120):
                model = RetryMemory(cap, idle)
                starts, effort = blocked(model, 0, 1200)
                self.assertEqual(len(starts), expected)
                self.assertEqual(effort, 5*expected)
                self.assertEqual(starts[1], 17)
                self.assertEqual(len(model.failed), 1)
                for i, (a, b) in enumerate(zip(starts, starts[1:])):
                    self.assertEqual(b-a, 5+min(cap, 12*2**i))

    def test_return_after_observed_gap(self):
        for idle, expected in ((None, [566.41, 595.41, 648.41]), (120, [566.41, 583.41, 612.41])):
            for cap in (48, 96):
                model = RetryMemory(cap, idle)
                model.remember(436.13, MEAT)
                starts, effort = blocked(model, 566.41, 657.81)
                self.assertEqual([round(t, 2) for t in starts], expected)
                self.assertEqual(effort, 15)

    def test_cleared_route_still_waits(self):
        for cap in (12, 48, 96):
            model = RetryMemory(cap, 120)
            blocked(model, 0, 109)
            last = model.failed[-1]
            self.assertEqual(last.delay, cap)
            # Assume the obstacle disappears one second after the failure.
            self.assertFalse(model.available(last.at+1, MEAT))
            self.assertFalse(model.available(last.at+cap-.001, MEAT))
            self.assertTrue(model.available(last.at+cap, MEAT))
            self.assertEqual(model.approach(last.at+cap, .1, MEAT.position, MEAT, 1.2), "in reach")
            self.assertEqual(len(model.failed), 1)
            model.consumed(MEAT)
            model.remember(last.at+cap+10, MEAT)
            self.assertEqual(model.failed[-1].delay, 12)

    def test_displacement_claim_and_new_site(self):
        model = RetryMemory(96)
        model.remember(1, MEAT)
        x,y,z = MEAT.position
        self.assertFalse(model.available(2, Meal(27, (x+1,y,z))))
        moved = Meal(27, (x,y+1.01,z))
        self.assertFalse(model.available(2, Meal(27, moved.position, False)))
        self.assertTrue(model.available(2, moved))
        self.assertTrue(model.available(2, MEAT))
        model.remember(7, moved)
        self.assertEqual(model.failed[-1].delay, 12)

    def test_distinct_entries_and_prey(self):
        model = RetryMemory(48, 120)
        other = Meal(28, MEAT.position)
        model.remember(0, MEAT)
        self.assertTrue(RetryMemory(48).available(1, MEAT))
        self.assertEqual(choose(model, 1, [MEAT, other], "prey"), other)
        model.remember(5, other)
        self.assertEqual(choose(model, 6, [MEAT, other], "prey"), "prey")
        model.remember(17, MEAT)
        self.assertEqual([a.meal.identity for a in model.failed], [28, 27])
        model.remember(22, Meal(29, FEET))
        self.assertEqual([a.meal.identity for a in model.failed], [27, 29])
        self.assertFalse(model.available(23, MEAT))
        self.assertTrue(model.available(23, other))

    def test_idle_expiry_boundary(self):
        for now, delay in ((119.99, 24), (120, 12)):
            model = RetryMemory(96, 120)
            model.remember(0, MEAT)
            model.remember(now, MEAT)
            self.assertEqual(model.failed[-1].delay, delay)
