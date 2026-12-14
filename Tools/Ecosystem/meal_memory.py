"""Offline Feed approach experiment. Each forager owns one MealMemory."""
from collections import deque
from dataclasses import dataclass
from math import dist


@dataclass(frozen=True)
class Meal:
    identity: int
    position: tuple
    edible: bool = True

    def matches(self, other):
        return self.identity == other.identity and dist(self.position, other.position) <= 1


class MealMemory:
    def __init__(self):
        self.failed = deque(maxlen=2)
        self.reset()

    def reset(self):
        self.target = None
        self.best = None
        self.effort = 0

    def available(self, now, meal):
        return meal.edible and not any(now < until and old.matches(meal)
                                       for old, until in self.failed)

    def remember(self, now, meal):
        self.failed.append((meal, now + 12))

    def nearest(self, now, feet, perceived):
        """Caller supplies candidates that already passed sensing and bank checks."""
        return min((m for m in perceived if self.available(now, m)),
                   key=lambda m: dist(feet, m.position), default=None)

    def approach(self, now, dt, feet, meal, stop):
        """One active Feed approach tick. The caller owns consumption and claims."""
        if not meal or not self.available(now, meal):
            self.reset()
            return "unavailable"
        distance = dist(feet, meal.position)
        horizontal = dist(feet[::2], meal.position[::2])
        if horizontal <= stop and distance <= stop + .15:
            self.reset()
            return "in reach"
        if self.target is None or not self.target.matches(meal) or distance <= self.best - .5:
            self.target = meal
            self.best = distance
            self.effort = 0
        self.effort += dt
        if self.effort >= 5 - 1e-9:
            self.remember(now, meal)
            self.reset()
            return "defer"
        return "out of reach" if horizontal <= stop else "walking"
