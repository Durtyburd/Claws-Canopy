# Multi-Compy full-night comparison

**The paired observation is opt-in for Windows development players.** Use separate fresh processes with the same build, baseline first. Run only one command at a time.

```powershell
.\ClawCanopyPrototype.exe -csdev -cs-wildlife-check -cs-wildlife-night -cs-maroon-baseline
.\ClawCanopyPrototype.exe -csdev -cs-wildlife-check -cs-wildlife-night -cs-maroon-cohort
```

Both runs disable listening before startup and use the normal preflight. Only the fresh observation uses seed 180158199 and 20 ms simulation frames. No forced poses or activation in ordinary nights. Preserve the outer WildlifeChecks/result.txt for each process. The timestamped observations are under WildlifeChecks/MaroonNight-180158199/baseline and trial. Check both outer results for PASS and compare the two explicit timestamp directories from the repository root.

```powershell
python -B Tools/Ecosystem/compare_maroon.py <baseline-directory> <trial-directory>
```

Roster and night samples are written during the run. Frame and per-Compy records are buffered until expiry. The expiry file records the observed engine clock and frame counts. The spawn frame and the teardown frame are excluded from movement telemetry. Wall intervals include scheduling, rendering and observation work. Move timing excludes Age and non-ecology branches. The counters cover only TryGround and StandingRoom within each Compy's Move. Releases include unsuccessful stops, so inspect grounded movement after release before counting a recovery. No extended searches means no direct exposure. Compare needs and survival separately in night.csv.

## Scheduling audit before integration

- `PrototypeEnvironmentBuildCheck.StartRequested` routes the development wildlife check to `WildlifeCheck.Run`. With `-cs-wildlife-night` it finishes staged tests and crew reset before `ObserveNight` starts a fresh expedition. It already checks host authority, records the roster, needs, deaths and survivors, flushes `night.csv` about once per game second and requires `NightExpired`. A walking stall needs five seconds within half a metre and excludes intentional stops and cover. These samples cannot time individual searches.
- `LoggingForestBlockout.unity` sets 1,200 seconds. `PrototypeRun.Update` subtracts scaled frame delta. `PrototypeSessionManager.OnNightExpired` destroys targets, so capture final actor data before teardown and record expiry separately. `BeginOrEndNight` creates a GUID-derived seed for random placement and Wildlife. `SpawnForest` requests five Compys, with first-member fallback and potentially omitted followers. Count actual living actors.
- `PrototypeHuntTarget.Update` ages each eligible live host actor every frame. Its 0.2 s perception interval does not schedule locomotion. Leap, encounter, cover, flight, listening, watch and pursuit can preempt ecology. Only the ecology branch calls `Animal.Move`. Interruptions can happen outside that call. Do not add a second movement loop.
- `Wildlife.Walk` normally rechecks steering at 0.16 s with earlier checks near banks and under overhangs. A failed normal route gates a per-animal descent search on a 1.2 s timer. The existing 0.82 m search comes first. Only the designated Compy can then try 1.64 m at ±32°. Turning, credit and per-step revalidation continue across frames. A shared timer would distort simultaneous demand.
- `MaroonCheck.Requested` rejects other check flags. Its performance mode disables other actors and uses one `TrialActor` reference for eligibility, with a removed token to count baseline queries. `ForestHabitat.TryGround` and `StandingRoom` increment shared static counters whenever that reference is non-null. These cover only those two query sites. An entire live frame includes unrelated callers. Swapping the reference just around Move would also miss interruption cleanup elsewhere. A single global token cannot represent the live cohort.

## Reproducible offline workload

From the repository root run `python -B Tools/Ecosystem/maroon_night.py`. The optional `--perf` accepts the measured CSV and `--nights` the parent directory of seed archives. Defaults use CrewPreview MaroonPerf 20261214-060336-588-UTC and `prototype-validation/nights`. See [single-actor evidence](MaroonPerf.md).

**Measured inputs** are the archived stall samples and 20 warmed pairs of 130-tick single-actor timings on one shelf. **Simulated outputs** use a 60,000-tick timeline per archive at 50 Hz. At the first positive stall sample or a timer decrease, assign one hypothetical 2.6 s window to that actor, rounded to the closest tick and clipped at expiry. Keep the same starts in both arms. Rotate the measured pairs through sorted actor IDs 20 ways, sum costs at matching ticks and report the largest sum. The five-actor stress case aligns all starts. Ticks outside windows contribute no modeled cost.

| Seed | Windows | Peak overlapping windows | Default peak ms | Extended peak ms |
|---|---:|---:|---:|---:|
| -1539486963 | 35 | 2 | 0.6430 | 0.8254 |
| -1719103292 | 17 | 2 | 1.1516 | 1.2209 |
| 180158199 | 14 | 1 | 0.6430 | 0.7760 |
| 1843264534 | 30 | 1 | 0.6430 | 0.7760 |
| 25924099 | 31 | 2 | 1.0486 | 1.2166 |
| 647226642 | 28 | 1 | 0.6430 | 0.7760 |
| 726492957 | 14 | 1 | 0.6430 | 0.7760 |
| Five synchronized | 5 | 5 | 2.3258 | 2.6510 |

The five synchronized searches are a stress scenario. Peaks in the two arms may occur on different ticks. Historical builds differ. A stall sample neither identifies steep ground nor establishes when a search occurred. This model can overcount unrelated stalls and miss short recoveries, repeated failed probes, deaths during a window and changed behavior after escape. It excludes actual contention and all other host work. Do not infer a frame budget, escape rate or maximum live concurrency from it.

## Original comparison plan

1. Use a mutually exclusive development option for baseline or extension within the wildlife night runner. Require one local host, listener disabled **before** host startup in both arms, no observer and identical contact settings. The current generic night flag alone does not disable listening. Keep preflight checks unchanged and enable the experiment only for the fresh observation roster. Reset on failure, interruption of the test or expiry. Keep normal sessions unchanged.
2. Run separate matched launches with an observation-only seed override, alternating order across seeds. Verify starting species, IDs, pose, needs, timestep, player inputs and build before pairing. Wildlife randomness also uses net IDs and population order. Flag mismatches. A matching seed does not guarantee identical paths. Preserve autonomous behavior through expiry. Record nights with no eligible event as unexposed.
3. Separate per-brain eligibility from counting. Keep eligibility valid across interruption and revalidation. Attribute query deltas to each actor inside its existing host update, using scoped counters restored in finally. Record frame number, actor ID, phase, ordinary failure, short and extended attempts, outcome, step count, landing support, interrupted credit and return to ordinary motion. Track actual simultaneous searches by frame. Buffer records outside timing scopes and distinguish habitat queries from all physics.
4. Compare first use separately from warmed frames. Report per-night frame and search p95/max, query bursts, repeats, stalls, needs, deaths and survival, including failed routes and blocked landings. Measure host frame elapsed time separately from actor CPU and simulated delta. Keep the isolated safety suite for blocker, interruption, invalid starts and prior short landings. A night without comparable recovery exposure cannot replace those controls. Retain the default until real multi-actor cost and outcomes are reviewed.
