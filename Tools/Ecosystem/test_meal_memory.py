import unittest

from meal_memory import Meal, MealMemory


class FailedMeals(unittest.TestCase):
    def setUp(self):
        self.memory = MealMemory()
        self.meal = Meal(23, (-59.352, -2.291, 68.958))
        self.feet = (-59.613, -.528, 65.008)

    def test_recorded_raptor_19(self):
        # NightRecovery seed 180158199. Upper bound on stop from reach cap,
        # Compy controller radius and padding. Use actual sample intervals.
        samples = [(559.35, -59.613, -.528, 65.008, -2.290),
                   (560.35, -59.613, -.528, 65.008, -2.291),
                   (561.36, -59.497, -.537, 65.053, -2.291),
                   (562.36, -59.320, -.528, 65.029, -2.291),
                   (563.37, -59.625, -.526, 65.000, -2.291),
                   (564.37, -59.575, -.543, 65.069, -2.291)]
        previous = samples[0][0]
        outcomes = []
        for t, x, y, z, height in samples:
            meat = Meal(23, (-59.352, height, 68.958))
            outcomes.append(self.memory.approach(t, t-previous, (x,y,z), meat, 2.65+.11+.35))
            previous = t
        self.assertEqual(outcomes, ["walking"]*5 + ["defer"])
        self.assertFalse(self.memory.available(576.36, self.meal))
        self.assertTrue(self.memory.available(576.37, self.meal))

    def test_nearshore_arrival_and_interrupted_consumption(self):
        food = Meal(12, (-59, -.8, 65.4))
        for frame in range(24):
            self.assertEqual(self.memory.approach(frame/10, .1, self.feet, food, 1), "in reach")
        self.memory.reset()
        self.assertEqual(self.memory.approach(3, .1, self.feet, food, 1), "in reach")
        self.assertEqual(len(self.memory.failed), 0)

    def test_vertical_gap_and_progress(self):
        food = Meal(1, (0, 0, 0))
        for fps in (15, 30, 60, 120):
            model = MealMemory()
            for i in range(1, 5*fps+1):
                outcome = model.approach(i/fps, 1/fps, (0, 4, 0), food, 1)
                self.assertEqual(outcome, "defer" if i==5*fps else "out of reach")
        for i in range(10):
            self.assertEqual(self.memory.approach(i, 1, (0, 8-.5*i, 0), food, 1), "out of reach")

    def test_travel_steering_pause_and_target_change(self):
        for i in range(15):
            self.assertEqual(self.memory.approach(i, 1, (0,0,20-i), Meal(1,(0,0,0)), 1), "walking")
        self.memory.approach(19, 4, self.feet, self.meal, 1)
        self.assertEqual(self.memory.approach(20, .5, self.feet, self.meal, 1), "walking")
        other = Meal(24, self.meal.position)
        self.assertEqual(self.memory.approach(21, 1, self.feet, other, 1), "walking")
        self.assertEqual(self.memory.effort, 1)

    def test_movement_and_carry(self):
        moved = Meal(23, (-59.352, -.55, 68.958))
        self.memory.approach(4, 4, self.feet, self.meal, 1)
        self.assertEqual(self.memory.approach(5, 1, self.feet, moved, 1), "walking")
        self.assertEqual(self.memory.effort, 1)
        carried = Meal(23, moved.position, False)
        self.assertEqual(self.memory.approach(6, 1, self.feet, carried, 1), "unavailable")
        self.assertEqual(self.memory.effort, 0)
        self.memory.approach(11, 5, self.feet, self.meal, 1)
        self.assertTrue(self.memory.available(12, moved))
        self.assertFalse(self.memory.available(12, carried))

    def test_independent_alternatives_and_eviction(self):
        other = Meal(24, self.meal.position)
        farther = Meal(25, (-60, -2, 71))
        self.memory.approach(5, 5, self.feet, self.meal, 1)
        self.assertTrue(MealMemory().available(6, self.meal))
        self.assertIsNone(self.memory.nearest(6, self.feet, [self.meal]))
        self.assertEqual(self.memory.nearest(6, self.feet, [self.meal, farther]), farther)
        self.assertEqual(self.memory.nearest(6, self.feet, [self.meal, other, farther]), other)
        self.memory.approach(10, 5, self.feet, other, 1)
        self.memory.approach(15, 5, self.feet, farther, 1)
        self.assertEqual(len(self.memory.failed), 2)
        self.assertTrue(self.memory.available(16, self.meal))
        self.assertFalse(self.memory.available(16, other))
        self.assertTrue(self.memory.available(22, other))
        self.assertFalse(self.memory.available(22, farther))
