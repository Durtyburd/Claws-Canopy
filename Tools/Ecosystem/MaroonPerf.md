# Compy slope recovery performance

**Recommendation.** Advance the 1.64 m fallback to an opt-in full-night test with multiple Compys. Keep the default at 0.82 m pending that test. The longer route freed the animal in every measured replay of one shelf. Every paired run also cost more CPU time. Preserve the existing normal routes, short descent, ±32° fallback order, clearance, revalidation and interruption checks.

## Evidence

CrewPreview run `MaroonPerf/20261214-060336-588-UTC`, CSV and text trace. The local host replayed seed 180158199's #26 position (−125.315, 1.673, 55.057) facing −Z. All 44 runs passed their expected outcomes. I verified all 5,720 CSV rows against the alternating order and tick sequence. The statistics below exclude two warmup pairs and cover 20 measured pairs, ten in each order. Each arm ran 130 ticks at 20 ms, or 2.6 simulated seconds. Timings cover Wildlife.Age and Move including motor calls. They exclude the rest of the frame.

| Measured result | Default 0.82 m | With 1.64 m fallback |
|---|---:|---:|
| Escaped | 0/20 | 20/20 |
| First search rays / overlaps | 134 / 124 | 165 / 155 |
| Whole run rays / overlaps | 522 / 372 | 676 / 665 |
| First search median / p95 / max (µs) | 363.4 / 418.0 / 492.5 | 446.3 / 551.2 / 776.0 |
| All ticks p95 / max (µs) | 35.1 / 643.0 | 110.7 / 776.0 |
| Median total per run (ms) | 1.920 | 4.065 |

The default retried at ticks 61 and 122 and stayed at the start. The extended arm selected the longer route once, took its first step at tick 46, finished 27 steps, released descent at tick 102 and continued 0.5531 m in ordinary movement. These were repeats of the same pose. They do not establish a success rate across the forest.

The median **paired** extra time was 83.4 µs on the first search (p95 126.2 µs, maximum 417.0 µs) and 2.142 ms across the entire run. Both differences were positive in all 20 pairs. The full-run difference includes walking and repeated clearance checks while the default stayed blocked. The 540 extended step ticks had p95 128.7 µs and maximum 222.3 µs. The largest measured extended tick was the initial search in pair 19. The largest default tick was a retry in pair 8 at tick 61.

The first warmup search took 5.248 ms on the default and 1.955 ms with the extension. Neither measured arm reproduced the earlier 5.656 ms trial spike. These observations are consistent with first-use overhead, but the earlier trace did not identify its slowest tick or the cause.

## Simultaneous demand

Maximum estimated aligned tick cost, summing adjacent measured replays in milliseconds.

| Actors | Default | Extended |
|---:|---:|---:|
| 2 | 1.152 | 1.221 |
| 4 | 1.943 | 2.095 |
| 8 | 3.481 | 3.868 |

The eight-actor extended estimate consumes 19.3% of the 20 ms simulation interval. The default peak occurred on a retry and the extended peak on initial search. These maxima occur on different ticks. The sums reuse overlapping groups of independent runs and omit interactions, contention and other host work.

For the next test, record actual simultaneous searches per tick, whole-host frame times, failed longer searches, repeat stalls after landing and time to resume ordinary needs. Include blocked slopes and moving obstacles. Check the first use separately from warm performance before deciding whether to enable the fallback by default.
