"""Thresholds, claim ordering and interrupted lifts in the offline host model."""
from itertools import permutations
import unittest

from compy_carry import CarryHost, REQUIRED


class CarryTests(unittest.TestCase):
    def setUp(self):
        self.host = CarryHost({"p": "player", "s": "small", "g": "giant"}, range(1, 11))

    def check_membership(self, host):
        seen = {}
        for key, target in host.targets.items():
            self.assertEqual(target.owner == "compys", len(target.members) >= REQUIRED[target.kind])
            for carrier, ticket in target.members.items():
                self.assertNotIn(carrier, seen)
                self.assertEqual(ticket[0], key)
                seen[carrier] = ticket
        self.assertEqual(seen, host.attached)

    def test_thresholds_spare_and_drop(self):
        for key, needed in (("p", 3), ("s", 3), ("g", 5)):
            target = self.host.targets[key]
            for i in range(1, needed + 2):
                self.assertIsNotNone(self.host.attach(i, key))
                self.assertEqual(target.lifts, int(i >= needed))
            self.assertTrue(self.host.detach(1, self.host.attached[1]))
            self.assertEqual(target.owner, "compys")
            self.assertTrue(self.host.detach(2, self.host.attached[2]))
            self.assertEqual((target.owner, target.drops, target.members), ("", 1, {}))
            self.check_membership(self.host)

    def test_duplicates_and_mixed_targets(self):
        h = self.host
        self.assertIsNone(h.attach(1, "p", contact=False))
        self.assertIsNone(h.attach(99, "p"))
        for carrier in (1, 2):
            self.assertTrue(h.attach(carrier, "p"))
            self.assertIsNone(h.attach(carrier, "p"))
            self.assertIsNone(h.attach(carrier, "s"))
        for carrier in (3, 4, 5):
            h.attach(carrier, "s")
        self.assertEqual(h.targets["p"].lifts, 0)
        self.assertEqual(h.targets["s"].lifts, 1)
        self.check_membership(h)

    def test_hit_and_delayed_release(self):
        h = self.host
        old = h.attach(1, "p")
        h.attach(2, "p")
        h.attach(3, "p")
        self.assertTrue(h.interrupt_carrier(2))
        self.assertFalse(h.interrupt_carrier(2))
        self.assertIsNone(h.attach(2, "p"))
        for carrier in (1, 3, 4):
            h.attach(carrier, "p")
        self.assertFalse(h.detach(1, old))
        self.assertEqual((h.targets["p"].lifts, h.targets["p"].drops), (2, 1))
        self.check_membership(h)

    def test_disconnect_during_assembly_or_lift(self):
        for count in (2, 3):
            h = CarryHost({"p": "player"}, range(3))
            for i in range(count):
                h.attach(i, "p")
            h.invalidate("p")
            h.invalidate("p")
            self.assertEqual(h.targets["p"].drops, int(count == 3))
            self.assertFalse(h.attached)
            self.assertIsNone(h.attach(0, "p"))

    def test_all_claim_orders(self):
        # External claims compete with the final lift even on the same host tick.
        for kind, count, owner in (("small", 3, "winch"), ("small", 3, "drag"),
                                   ("giant", 5, "truck"), ("player", 3, "seat"),
                                   ("player", 3, "pteranodon")):
            for order in permutations(range(count + 1)):
                h = CarryHost({"a": kind}, range(count))
                for event in order:
                    if event == count:
                        h.external_claim("a", owner)
                    else:
                        h.attach(event, "a")
                    self.check_membership(h)
                target = h.targets["a"]
                self.assertEqual(target.owner, "compys" if order[-1] == count else owner)
                h.invalidate("a")
                self.assertEqual(target.owner, "" if order[-1] == count else owner)
                self.assertFalse(h.attached)


if __name__ == "__main__":
    unittest.main()
