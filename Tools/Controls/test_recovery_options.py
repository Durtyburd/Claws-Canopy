"""Offline alternatives only. Run python -B Tools/Controls/test_recovery_options.py.

Results describe ordered command handling and eligible reel ticks, not forces,
distance, native input or Mirror delivery. No production code or preferences run.
The existing C# harness checks today's actual routing in test_recovery_routing.
"""
from dataclasses import dataclass
from pathlib import Path
import re
import unittest


ROOT = Path(__file__).resolve().parents[2]
PLAYER = (ROOT / "Assets/Scripts/Prototype/PrototypePlayer.cs").read_text(encoding="utf-8-sig")
WINCH = (ROOT / "Assets/Scripts/Recovery/PrototypeWinch.cs").read_text(encoding="utf-8-sig")
TIME = (ROOT / "ProjectSettings/TimeManager.asset").read_text(encoding="utf-8-sig")


def milliseconds(source, prefix):
    match = re.search(re.escape(prefix) + r"(\d+\.\d+)", source)
    if not match:
        raise ValueError(f"Recheck timing source for {prefix}")
    return round(float(match[1]) * 1000)


STEP = milliseconds(TIME, "Fixed Timestep: ")
SEND = milliseconds(PLAYER, "_sendTimer = ")
FRESH = milliseconds(PLAYER, "Time.time - _lastInput < ")
COOLDOWN = milliseconds(PLAYER, "_actionTime = Time.time + ")
TAIL = milliseconds(WINCH, "Time.time - _lastReelRequest < ")
OPTIONS = ("current", "server-drag", "cancel-intent")


@dataclass
class Operator:
    # Cargo and a hooked target are distinct from the body being dragged.
    dragging: bool = False
    hook: bool = False
    cargo: int = 1
    ready: int = 0
    suppressed: bool = False

    def sample(self, drag):
        if not drag:
            self.dragging = self.suppressed = False

    def release(self, now, option, *, cancel_intent=False, nearby=True):
        """One accepted G. Keep the existing cooldown and cancellation side effects.

        server-drag returns early on an active drag. cancel-intent also allows
        a client that observed a drag to request cancellation only. That hint
        can suppress a winch operation but never grant one.
        """
        if now < self.ready:
            return "cooldown"
        self.ready = now + COOLDOWN
        was_dragging = self.dragging
        self.dragging = False
        self.suppressed = True
        if ((option != "current" and was_dragging) or
                (option == "cancel-intent" and cancel_intent)):
            return "cancel only"
        if not nearby:
            return "no winch"
        if self.hook:
            self.hook = False
            return "unhook"
        if self.cargo:
            self.cargo -= 1
            return "unload"
        return "empty"


def eligible_ticks(option, neutral_ms, *, winch_first=False, teammate=False,
                   last_held=-SEND, horizon=1000):
    """Open menu at t=0 immediately before a server tick. Apply arrivals before ticks.

    last_held is the server receipt time of the final true sample. None for
    neutral_ms means no more packets. Assume an attached, clear, stationary
    winch and valid operators. The winch can run before or after player physics.
    A short lease counts the refresh tick and one subsequent tick, so a
    winch reading before the player can use the preceding refresh.
    """
    if neutral_ms is not None and last_held > neutral_ms:
        raise ValueError("Held sample must not overtake neutral")
    last_refresh = -STEP
    ticks = []
    for t in range(0, horizon, STEP):
        # When a held packet is still in flight, prior samples kept the input fresh.
        held = (neutral_ms is None or t < neutral_ms) and t-last_held < FRESH
        if option == "global-stop" and neutral_ms is not None and t-STEP < neutral_ms <= t:
            last_refresh = None
        if not winch_first and (held or teammate):
            last_refresh = t
        if option == "per-operator":
            # Hypothetical winch query of each operator's latest fresh state.
            active = held or teammate
        else:
            duration = 2*STEP if option == "two-ticks" else TAIL
            active = last_refresh is not None and t-last_refresh < duration
        if active:
            ticks.append(t)
        if winch_first and (held or teammate):
            last_refresh = t
    return ticks


def first_idle(*args, **kwargs):
    ticks = eligible_ticks(*args, **kwargs)
    return ticks[-1] + STEP if ticks else 0


class RecoveryOptions(unittest.TestCase):
    def test_intentional_unhook_unload_and_cooldown(self):
        for option in OPTIONS:
            op = Operator(hook=True, cargo=2)
            self.assertEqual(op.release(0, option), "unhook")
            self.assertEqual(op.cargo, 2)
            self.assertEqual(op.release(COOLDOWN-1, option), "cooldown")
            self.assertEqual(op.release(COOLDOWN, option), "unload")
            self.assertEqual(op.cargo, 1)
            self.assertEqual(op.release(2*COOLDOWN, option, nearby=False), "no winch")
            self.assertEqual(op.cargo, 1)

    def test_drag_guard_and_intentional_second_press(self):
        for hook in (True, False):
            for option in OPTIONS:
                op = Operator(dragging=True, hook=hook)
                result = op.release(0, option, cancel_intent=True)
                self.assertFalse(op.dragging)
                self.assertTrue(op.suppressed)
                expected = "unhook" if hook else "unload"
                if option == "current":
                    self.assertEqual(result, expected)
                else:
                    self.assertEqual((result, op.hook, op.cargo), ("cancel only", hook, 1))
                    op.sample(False)
                    self.assertFalse(op.suppressed)
                    self.assertEqual(op.release(COOLDOWN, option), expected)

    def test_release_packet_order(self):
        # Compare G while still holding drag with G on a drag release frame.
        # A transmitted drag now sends its release before G even between periodic sends.
        self.assertLess(PLAYER.index("CmdInput(movement,"), PLAYER.index("RequestWinchAction(false)"))
        for released_first in (False, True):
            for option in OPTIONS:
                op = Operator(dragging=True)
                if released_first:
                    op.sample(False)
                result = op.release(0, option, cancel_intent=True)
                if not released_first:
                    op.sample(False)
                protected = option == "cancel-intent" or (option == "server-drag" and not released_first)
                self.assertEqual(result, "cancel only" if protected else "unload")
                self.assertFalse(op.dragging)
                self.assertEqual(op.suppressed, released_first)

    def test_stale_or_missing_client_hint(self):
        # A stale client view can suppress an intended unload. A missed drag on
        # both sides cannot be reconstructed from a plain release command.
        self.assertEqual(Operator().release(0,"cancel-intent",cancel_intent=True),"cancel only")
        self.assertEqual(Operator().release(0,"cancel-intent"),"unload")
        self.assertEqual(Operator(dragging=True).release(0,"cancel-intent"),"cancel only")

    def test_stop_timing(self):
        self.assertEqual((STEP,SEND,FRESH,TAIL,COOLDOWN),(20,50,300,500,120))
        for arrival, expected in ((0,(480,20,0)), (35,(520,60,40)),
                                  (100,(580,120,100)), (None,(740,280,260))):
            for first in (False, True):
                self.assertEqual(tuple(first_idle(option,arrival,winch_first=first)
                                       for option in ("current","two-ticks","per-operator")),expected)

    def test_queued_held_sample_and_next_neutral(self):
        # One held sample arrives after opening. The first neutral is delayed
        # until the next send interval plus 35 ms transport time.
        for option, expected in (("current",580),("two-ticks",120),("per-operator",100)):
            self.assertEqual(first_idle(option,SEND+35,last_held=15),expected)

    def test_teammate_reeling(self):
        expected = list(range(0,200,STEP))
        for first in (False, True):
            for option in ("current","two-ticks","per-operator"):
                self.assertEqual(eligible_ticks(option,35,winch_first=first,
                                                teammate=True,horizon=200),expected)
        # A global Reel(false) before teammate refresh loses one eligible tick.
        self.assertEqual(eligible_ticks("global-stop",35,winch_first=True,teammate=True,
                                        horizon=200),[t for t in expected if t != 40])


if __name__ == "__main__":
    unittest.main(verbosity=2)
