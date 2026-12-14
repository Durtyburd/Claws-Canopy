# Failed-meal retry experiment

Run `python -B Tools/Ecosystem/meal_retry.py` and `python -B -m unittest discover -s Tools/Ecosystem` from the project root. This comparison runs offline. The observed build used a fixed 12-second cooldown.

## Observed sequence

In NightAfterOutcrop seed 647226642, Raptor #17 left Feed for Roam at 436.13 s after following Compy #27’s remains into the shallows. The remains settled at (53.552, −2.476, 69.592). The next Feed sample for this pair came 130.28 seconds after the Roam sample. From 566.41 through 657.81 s the trace shows six Feed spans, totaling 29 Feed samples with no hunger relief. Their starts were 566.41, 584.52, 601.59, 618.65, 635.73 and 652.80 s. One-second sampling cannot identify exact failure or expiry times.

## Modeled comparison

The model assumes a stationary edible target, continuous eligibility except for the retry timer, five seconds of active effort without half a metre of progress per failure, and immediate selection when eligible. It assumes a prior failure at 436.13 s for the short window. Other behaviors, visibility changes, decision latency, physical movement and a possible new route are excluded from these counts.

| Delay sequence (s) | Starts in 91.40 s | Effort (s) | Starts in 1,200 s from fresh history | Effort (s) | Wait if route clears 1 s after capped failure |
|---|---:|---:|---:|---:|---:|
| 12 | 6 | 30 | 71 | 355 | 11 s |
| 12, 24, 48 then 48 | 3 | 15 | 24 | 120 | 47 s |
| 12, 24, 48, 96 then 96 | 3 | 15 | 14 | 70 | 95 s |

With no idle expiry both adaptive schedules start at 566.41, 595.41 and 648.41 s. Forgetting the earlier failure after 120 s changes those starts to 566.41, 583.41 and 612.41 s. The first retry after rediscovery comes 12 s sooner. Continuous failures never reach the idle threshold. A separate 120 s history timeout cannot shorten an active cooldown because the longest delay is 96 s.

Each animal stores two distinct failed identities and locations, refreshing the latest failure and evicting the oldest on a third distinct failure. A newly observed displacement over one metre clears that identity immediately. Attached or otherwise ineligible remains stay unavailable. Successful consumption clears the matching entry, while reaching the site alone does not. Alternatives remain available through the caller’s existing eligibility checks. The implementation assumes the same target identity persists. Unobserved movement away and back cannot be detected.

The comparison holds cache behavior constant across schedules to isolate the delay. It models only selection and effort. With two entries the model checks at most two identities per candidate. A local Python timing run took approximately 0.54–0.57 microseconds per second-slot lookup across schedules, best of five batches of 100,000. This does not predict Unity frame cost.

**Recommendation for testing** — Start with the 48 s cap and 120 s idle expiry. It matched the longer cap’s reduction during the observed cluster and permits earlier rediscovery if a stationary route clears. The 96 s cap saved a further 50 s of futile effort in the deliberately continuous worst case, at the expense of up to 48 s more waiting after a route change. Neither schedule guarantees an animal finds another meal.
