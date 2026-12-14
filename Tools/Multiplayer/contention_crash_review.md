# Delivery contention native crash review

## Finding

Only guest B in `9a1e66fa` showed the allocator crash signature among **155 player logs in 72 retained multiplayer test directories**. The later `4bc62836` repeat passed. The failed trial remains a failure. The evidence establishes a native incident during startup, while the reason B eventually exited remains unresolved.

### Timeline on 14 December 2026, UTC

* In `9a1e66fa/b.log`, lines 61–62 read `Overflow in memory allocator.` and `Crash!!!` after Mirror thread logging initialized. Lines 176 and 311 bracket the native stack. Line 313 reports Unity's crash handler. The local input message follows at line 315. Logging and fixture activity continued after the crash marker. A tail-only search would miss the first errors.
* B published its ID at 13:59:51.177. Host frame 5329 recorded A4 then B5 at the same network time. B published its clear marker at 14:00:01.905, roughly four seconds after A. All three acknowledgement markers existed by 14:00:01.913. A reached clean at 14:00:01.942. B left no clean marker, JSON or final completion marker. The launcher wrote abort at 14:00:02.464. Host and A recorded peer abort while waiting for departures and cleanup respectively. There is no closed manifest with B's exit code. The timestamps describe file writes and cannot locate a failing native instruction or prove StopClient ran on B.
* In `4bc62836`, B4 then A5 arrived in host frame 2588. All three processes cleared notices and completed slotless teardown. No native marker appeared. This is a clean comparison with a different arrival order. Neither this run nor the lack of repeat signatures rules out recurrence.

## Scope and controls

Read only role logs in recognized multiplayer fixture directories under the user temporary folder, with the ClawCanopyPrototype managed path in the log header. Reviewed existing contention markers, reports and launcher sources. No crash dumps were needed for this review. The retained logs span 13 December 23:10 through 14 December 14:01 UTC by modification time. All report Unity 6000.3.11f1. Build directory names do not certify identical binaries.

| Sample | Directories | Player logs | Logs with native signature |
| --- | ---: | ---: | ---: |
| Delivery contention, four attempts | 4 | 12 | 1 |
| Earlier driver, rescue, capacity, delivery, campaign, guest cover, same-host rejoin, encounter, paired gait, paired step audio and pod cases | 68 | 143 | 0 |

The earlier logs include 117 CrewPreview, 15 WildlifePreview and 11 RecoveryPrototype files. All contention logs were CrewPreview. These are available logs from mixed scenarios, including failed and deliberately interrupted trials. They do not measure a crash probability.

Both D3D12 messages about querying the info queue and the upload buffer being too small appeared in **all 155 logs**. They do not distinguish the failure. The physics cleanup line was missing in nine logs including deliberate host loss. Its absence alone is insufficient to diagnose a native crash. No evidence here establishes GPU exhaustion, packet contention or a managed gameplay fault.

## Current launcher gaps

Replayed the current Python log patterns line by line against the original B log without launching players.

* `delivery_pair_contention.py` now matches lines 61 and 62 and has marker tests. Its closed verification runs after the manifest is written. An early child exit can short-circuit that path and report only the role and “early exit”. If every child has exited, the wait predicate can also finish before checking individual failures. The evidence checks still reject incomplete runs.
* The filters in `delivery_pair.py`, `driver_pair.py`, `capacity_pair.py`, `campaign_pair.py`, `guest_cover_pair.py`, `same_host_rejoin.py` and `paired_step_audio.py` matched **zero** lines of B's log. They check managed exceptions and assertions. The crash-handler sentence and native stack banners also escape the current contention pattern if the first two lines are missing.
* `rescue_pair.py`, `encounter_pair.py` and `paired_gait.py` use process and fixture outcomes without a general native log check. `pod_pair.py` reads specific failure and pose markers. These gaps concern diagnosis and possible zero-exit incidents. No false passing historical run was demonstrated.

## Minimal next step for Lead

1. First exercise a read-only classifier offline using the failed log, the passing repeat and synthetic truncated excerpts. Match the exact allocator line, Unity crash banner and crash-handler sentence independently with optional log prefixes. Treat the paired native stack delimiters as corroboration. Keep ordinary managed stack output, generic warnings and missing cleanup alone out of the native classification.
2. If approved, reuse that classifier on complete role logs after children exit, including early exits, timeout and fixture failure. Preserve the original failure and label subsequent peer aborts. Report role, retained child PID, raw exit code if observed, earliest matching line and last completed marker even when JSON is absent. Keep expected host termination separate. Never convert a native incident into a pass on the strength of complete JSON.
3. No further live attempt is necessary to establish the logging gap. If investigating recurrence, use one existing `--contention` invocation per separately approved trial on the same identified preview with port 17985 free, unchanged display and transport, and no other test starting concurrently. Record the binary digest, per-role startup and teardown markers and process outcomes. Stop on the first native marker and retain the failed folder. If recurrence warrants a control, wait for A's existing owner ID before starting B in a separate explicitly labelled launcher trial, retaining the common action signal and every assertion. This would test overlapping initialization only. It would not establish a fix or justify changing gameplay or system settings.
