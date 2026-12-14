"""Offline retry comparison. No Unity or CSV writes. Times in seconds."""
from dataclasses import dataclass
from timeit import repeat

from meal_memory import Meal, MealMemory


@dataclass(frozen=True)
class Failure:
    meal: Meal
    at: float
    delay: int


class RetryMemory(MealMemory):
    """Two distinct failures per forager, most recently failed last."""
    def __init__(self, cap, idle=None):
        super().__init__()
        if cap not in (12, 48, 96) or (idle is not None and idle < cap):
            raise ValueError("Unsupported cap or idle interval shorter than cap")
        self.cap, self.idle = cap, idle

    def find(self, now, meal):
        for failure in self.failed:
            if failure.meal.identity != meal.identity:
                continue
            if (not failure.meal.matches(meal) or
                    (self.idle is not None and now-failure.at >= self.idle)):
                self.failed.remove(failure)
                return None
            return failure
        return None

    def available(self, now, meal):
        old = self.find(now, meal)
        return meal.edible and (old is None or now >= old.at + old.delay)

    def remember(self, now, meal):
        old = self.find(now, meal)
        delay = 12
        if old:
            self.failed.remove(old)
            delay = min(self.cap, old.delay*2)
        self.failed.append(Failure(meal, now, delay))

    def consumed(self, meal):
        """Only after confirmed consumption. Arrival alone does not clear history."""
        for old in tuple(self.failed):
            if old.meal.identity == meal.identity:
                self.failed.remove(old)
        self.reset()


# Recorded final #27 location and an observed #17 approach position.
MEAT = Meal(27, (53.552, -2.476, 69.592))
FEET = (53.791, -.528, 65.115)


def blocked(model, start, end):
    """Continuous opportunity, no progress, immediate decision at each expiry."""
    attempts, effort, now = [], 0, start
    while now < end:
        if not model.available(now, MEAT):
            old = model.find(now, MEAT)
            now = old.at + old.delay
            continue
        attempts.append(now)
        dt = min(5, end-now)
        effort += dt
        now += dt
        model.approach(now, dt, FEET, MEAT, 1.2)
    return attempts, effort


def choose(model, now, meals, prey):
    """Only eligible perceived choices are passed in, with no competing need."""
    return model.nearest(now, FEET, meals) or prey


def compare():
    for cap in (12, 48, 96):
        model = RetryMemory(cap)
        attempts, effort = blocked(model, 0, 1200)
        print("cap", cap, "night starts", len(attempts), "attempt seconds", effort)
        for idle in (None, 120):
            model = RetryMemory(cap, idle)
            model.remember(436.13, MEAT)
            starts, effort = blocked(model, 566.41, 657.81)
            print("idle", idle, "starts", [round(t, 2) for t in starts], "effort", effort)
        # Isolate the eligibility check from the event simulation. Each timer
        # sees two entries, with a hit on the second and no expiry or writes.
        model = RetryMemory(cap, 120)
        model.remember(0, Meal(1, FEET))
        model.remember(1, MEAT)
        times = repeat(lambda: model.available(2, MEAT), number=100000, repeat=5)
        print("best ns/check", round(min(times)*1e4))


if __name__ == "__main__":
    compare()
