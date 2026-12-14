# Recovery input alternatives — offline comparison

Run `python -B Tools/Controls/test_recovery_options.py` from the project root. The seven cases model alternatives only. For current command routing, run `python -B Tools/Controls/test_controls.py ControlsTests.test_recovery_routing`.

## What one G press does

Assume a reachable, eligible winch and an accepted action. With a hook attached, the winch releases the hook and leaves secured cargo alone. Otherwise it unloads the newest secured body if available. “Winch” below means that operation.

| Input and state | Current | Return after cancelling an active server drag | Also honor a client request to cancel only |
| --- | --- | --- | --- |
| Intentional G with no drag or cancellation request | Winch | Winch | Winch |
| Active drag and G | Cancel and winch | Cancel only | Cancel only |
| Release V and press G between movement sends, client observed drag | Cancel and winch | Cancel only | Cancel only |
| Same gesture on a movement send, client observed drag | Drop then winch | Drop then winch | Drop only |
| Drag already ended, stale client still requests cancellation | Winch | Winch | Winch skipped |

The player samples movement nominally every 50 ms. On a due frame, the drag=false sample can release the body before G reaches the action handler. A server-only early return therefore depends on packet order. A distinct cancellation request captured before sending movement would preserve intent across those two orders. It could also swallow an intended unload while the client still displays a stale drag. If neither side knows about the drag at action time, the extra hint cannot help. The model leaves the shared cooldown intact. A deliberate second press can reach the winch at 120 ms after the accepted cancellation, assuming no other action and no stale hint.

## Reel timing after opening a menu

First physics tick without an eligible hook pull, in milliseconds from menu open. The model opens just before tick zero, receives packets before each tick, and assumes the last held input arrived 50 ms earlier. The preceding refresh was at −20 ms. The player refreshes every 20 ms while the input is fresh. A stationary truck, clear cable and no other operator are assumed.

| First neutral input received | Current 500 ms expiry | Refresh tick plus one tick | Check each operator directly |
| --- | ---: | ---: | ---: |
| 0 ms | 480 | 20 | 0 |
| 35 ms | 520 | 60 | 40 |
| 100 ms | 580 | 120 | 100 |
| No further packets | 740 | 280 | 260 |

With a queued held sample arriving at +15 ms and neutral at +85 ms, the first idle ticks were +580, +120 and +100 ms respectively. Without a neutral packet, the player's 300 ms freshness window must expire before the refreshes stop. These numbers describe eligible ticks under scripted ordering. They do not measure network latency or how long cargo coasts.

The smallest modeled winch change is to accept a refresh for its own physics tick and the next. This tolerates either player or winch updating first, without tracking each operator. It also shortens the tail on ordinary key release or interrupted refreshes. Checking the latest eligible operators directly stops on the first tick that sees neutral but requires tracking individual operators and their lifecycle. A global stop on menu open lost one teammate pull at +40 ms when neutral arrived at +35 ms and the winch ran before the teammate. Both other alternatives preserved every teammate tick in that test. Secured towing is separate from this hook model.

No option has been selected. The comparison excludes physics, live replication, claim validation and actual packet loss recovery.
