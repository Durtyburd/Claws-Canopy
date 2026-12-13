"""Offline counterfactuals for Wildlife.Decide. These fixtures skip Unity and movement.

One decision tick per 0.25 s. Each destination has a synthetic remaining distance.
Tests compare current selection rules with a candidate policy on the same evidence.
"""
from dataclasses import dataclass, field
import unittest


@dataclass
class Trial:
    hunger: float
    thirst: float
    remaining: dict
    candidate: bool
    state: str = "rest"
    until: float = 0
    arrival: float | None = None
    best: float = 0
    progress: float = 0
    failed: dict = field(default_factory=dict)
    nearby: bool = False

    def decide(self, now, *, close=False, hunting=False):
        # The predator was already identified visually. Only passive proximity
        # is edge-triggered in the candidate. A visible hunt always overrides.
        alarm = hunting or (close and (not self.candidate or not self.nearby))
        self.nearby = close
        if alarm:
            self.state, self.until = "flee", now + 2.7
            return
        if self.state == "flee" and now < self.until:
            return
        if self.state in self.remaining:
            distance = self.remaining[self.state]
            if distance <= 0:
                if self.arrival is None:
                    self.arrival = now
                if now - self.arrival >= 2.4:
                    if self.state == "water":
                        self.thirst = .08
                    else:
                        self.hunger = .12
                    self.state = "rest"
                return
            if self.best - distance >= .5:
                self.progress, self.best = now, distance
            if self.candidate and now - self.progress >= 5:
                self.failed[self.state] = now + 12
            elif now < self.until:
                return

        eligible = {site for site in self.remaining if now >= self.failed.get(site, 0)}
        water = "water" in eligible and self.thirst >= .72
        food = "food" in eligible and self.hunger >= .67
        if water and food:
            # Current grazer logic always chooses water when meat and prey are absent.
            if self.candidate:
                if self.hunger == self.thirst:
                    water = self.remaining["water"] <= self.remaining["food"]
                else:
                    water = self.thirst > self.hunger
        self.state = "water" if water else "food" if food else "rest"
        self.until = now + (60 if water else 25)
        self.best = self.remaining.get(self.state, 0)
        self.progress = now
        self.arrival = now if self.best <= 0 else None


class NeedsTests(unittest.TestCase):
    def test_unreachable_bank_at_saturation(self):
        for candidate in (False, True):
            a = Trial(1, 1, {"water": 1, "food": 2}, candidate)
            for tick in range(41):
                if a.state == "food":
                    a.remaining["food"] = 0
                a.decide(tick / 4)
                if tick == 30:
                    self.assertEqual(a.hunger, 1)
            self.assertEqual(a.hunger, .12 if candidate else 1)
            self.assertEqual(a.thirst, 1)
            if candidate:
                a.decide(17)
                self.assertEqual(a.state, "water")

    def test_unreachable_food_then_thirst(self):
        for candidate in (False, True):
            a = Trial(1, .71, {"food": 4, "water": 0}, candidate)
            for tick in range(41):
                if tick == 12:
                    a.thirst = .8
                a.decide(tick / 4)
            self.assertEqual(a.thirst, .08 if candidate else .8)
            self.assertEqual(a.hunger, 1)

    def test_priority_and_equal_urgency(self):
        for hunger, thirst, food, water, expected in [
            (.98, .74, 8, 1, "food"), (.68, .99, 1, 8, "water"),
            (1, 1, 1, 8, "food"), (1, 1, 8, 1, "water"), (1, 1, 2, 2, "water")
        ]:
            for candidate in (False, True):
                a = Trial(hunger, thirst, {"food": food, "water": water}, candidate)
                a.decide(0)
                self.assertEqual(a.state, expected if candidate else "water")

    def test_progress_keeps_commitment(self):
        a = Trial(.1, 1, {"water": 15}, True)
        for tick in range(41):
            a.remaining["water"] = 15 - tick * .1
            a.decide(tick / 4)
        self.assertEqual(a.failed, {})
        self.assertEqual(a.state, "water")

    def test_passive_proximity_and_active_hunt(self):
        for candidate in (False, True):
            a = Trial(.9, .1, {"food": 0}, candidate)
            for tick in range(33):
                a.decide(tick / 4, close=True)
                if tick == 0:
                    self.assertEqual(a.state, "flee")
            self.assertEqual(a.hunger, .12 if candidate else .9)
            a.decide(9, close=True, hunting=True)
            self.assertEqual(a.state, "flee")
            a.decide(12, close=False)
            a.decide(13, close=True)
            self.assertEqual(a.state, "flee")

    def test_both_blocked_no_free_relief(self):
        a = Trial(1, 1, {"water": 2, "food": 2}, True)
        for tick in range(45):
            a.decide(tick / 4)
        self.assertEqual(a.state, "rest")
        self.assertEqual((a.hunger, a.thirst), (1, 1))


if __name__ == "__main__":
    unittest.main()
