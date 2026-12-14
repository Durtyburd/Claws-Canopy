# Multiplayer handoff to Lead and Controls

## CrewPreview same-Move review · seed 1843264534 · 2026-12-14 UTC

`NightMoves.log` recorded expiry at 1,200.0 s. The host fixture passed at 00:50:33.5738428Z. The final movement sample records predation deaths for #17 and #24. The run validates host instrumentation only.

**Reconciliation.** All 13 actors matched individually. The 3,384,557 callbacks in 14,094 contact groups equal the sum of scoped hits in every actor/window and both observed and written totals in `night-contacts-summary.csv`. Zero group drops, byte drops, Move errors or overflow. Contact rows account for 2,807,984 bytes plus the 153-byte header. Four #22 windows on #17's Spine1_M (-10574) show two groups with one printed Y normal of 0.7000 and one above. Four-decimal rounding prevents reconstructing the first group's exact band. Both counts are retained.

- `night-moves.csv` has 1,197 windows × 13 actors. Of 2,138,640 completed calls, 1,816,617 requested horizontal motion, 144,072 had qualifying lateral hits and 49,481 had opposition. There were 3,165 actor-windows with no calls.
- All 1,427 lateral representatives match a contact group by actor, collider, other ID and time range. In 95 the group's last frame and normal also match. Recorded position differences agree with deltas within 0.0001 m per axis and recomputed normalized XZ dots within 0.001. Scoped callbacks and group totals support same-call capture. The group retains only the last callback, so it cannot independently reconstruct every call.
- `night.csv` has 1,197 snapshots × 13 actors including time zero. Pair each following snapshot to the preceding completed window. The final flush from 1,199.071 to 1,200.021 s has 1,645 calls and 1,645 hits in nine groups. It has no endpoint snapshot and contributes only to reconciliation.

### Flagged windows by actor

Values are **summed window seconds**, using each row's toSeconds minus fromSeconds, rounded independently. Each category counts a window at most once. A flag requires walkingStuckSeconds ≥ 5 at the endpoint. This permits movement inside the 0.5 m anchor radius. Times describe sampled windows across separate episodes, with no claim of continuous obstruction or time spent in a representative Move.

- **Zero** means an explicit (0, 0) intended XZ at the endpoint. No flagged heading was missing.
- **Flip** counts the later of adjacent flagged samples with nonzero intended headings whose normalized XZ dot is below zero. Both windows must have zero lateral calls. Neither member of any qualifying pair had a printed contact normal Y below 0.7. **Repeat** counts flips immediately following another flip. **No request** counts flips where at least one of the two windows lacked horizontal requests. Both are subsets of Flip and can overlap. Gaps break the sequence.
- **Progress** and **Still** classify the single most opposing Move in each flagged window with opposition. A lateral hit requires a horizontal request, normal Y below 0.7 and horizontal normal length above 0.01. Opposition requires normalized request/normal XZ dot below −0.5. Progress means positive projected XZ displacement along that request. Still means exactly zero recorded XZ displacement. These labels describe the selected call only. No negative or sideways-only projections remained.

| Actor | Flagged | Zero | Flip | Repeat | No request | Progress | Still |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| #17 Raptor | 0.000 | 0.000 | 0.000 | 0.000 | 0.000 | 0.000 | 0.000 |
| #18 Raptor | 718.809 | 0.000 | 539.388 | 369.949 | 30.062 | 0.000 | 1.001 |
| #19 Raptor | 22.052 | 0.000 | 11.028 | 4.011 | 1.004 | 0.000 | 0.000 |
| #20 Iguanodon | 151.370 | 77.178 | 7.013 | 1.000 | 4.012 | 17.059 | 32.076 |
| #21 Parasaurolophus | 43.135 | 12.032 | 8.024 | 1.004 | 5.014 | 1.001 | 1.002 |
| #22 TRex | 86.207 | 3.007 | 21.054 | 5.010 | 0.000 | 12.029 | 14.028 |
| #23 Compsognathus | 101.254 | 20.051 | 43.103 | 25.059 | 5.011 | 0.000 | 0.000 |
| #24 Compsognathus | 0.000 | 0.000 | 0.000 | 0.000 | 0.000 | 0.000 | 0.000 |
| #25 Compsognathus | 32.087 | 0.000 | 16.043 | 10.027 | 1.005 | 0.000 | 0.000 |
| #26 Compsognathus | 21.059 | 2.010 | 8.019 | 3.006 | 1.005 | 1.002 | 0.000 |
| #27 Compsognathus | 2.008 | 1.003 | 0.000 | 0.000 | 0.000 | 0.000 | 0.000 |
| #28 Pachycephalosaurus | 75.185 | 0.000 | 31.084 | 14.044 | 0.000 | 6.020 | 1.003 |
| #29 Pachycephalosaurus | 394.940 | 115.260 | 103.253 | 55.138 | 15.046 | 2.003 | 3.005 |
| All actors | 1648.104 | 230.541 | 788.009 | 488.247 | 62.158 | 39.115 | 52.115 |

Of 1,644 flagged actor-windows, 230 had zero heading, 786 had flips (487 repeats and 62 with a missing horizontal request), and 91 had opposition (39 progress and 52 still). Only #20 had overlap between zero heading and opposition, with 15 windows totaling 15.040 s (nine progress and six still). A zero endpoint does not describe earlier requests. Flip excludes both other categories. The remaining 552 windows (553.362 s) meet none of those three criteria.

### Observations for follow-up

- **#18** had 699 flagged Feed windows (700.771 s) targeting dead #24, including 529 flips, 27 windows without calls and no qualifying lateral calls. At 649.67 s #18 was at XZ (−14.144, 75.110) while #24 was at (−13.484, 70.172). The final uninterrupted sequence of flagged samples runs from 967.46 to 1,199.07 s. Check target approach and steering around the bank. Missing lateral evidence cannot establish clearance.
- **#20** had 36 opposing representatives on rock_3a (53688) and 13 on redwood 062 (55034). **#22** had 20 on Pocket north log west (53140), two on Gate north end rock (53138), three on #17's Spine1_M and one on Pocket west upper log (53354). In frame 9461 #22 requested XZ (0.00099821, 0.00042229) with heading (0.536747, −0.843743). The rock normal opposed the request (−0.984678), flags were 5 and XZ displacement was zero.
- **#29** had 115 zero-heading and 103 flip windows. Its five opposing representatives include two with progress. Across actors the opposition metric can include a vertical subcontact. In unflagged frame 8557 #17 had a downward callback, dot −0.617824 and flags 4 while achieving nearly all requested XZ motion. A normal alone cannot establish the cause of a stall.

## CrewPreview host night · seed 726492957 · 2026-12-14 UTC

`NightContacts.log` recorded expiry at 1,200.0 s and three predation deaths (#25, #28 and #24 in the final sample). `WildlifeChecks/result.txt` reported PASS at 00:24:35.1787944Z. This local host run measured controller contacts. It did not test observer replication.

For each of the 13 IDs, the sum of `night-contacts.csv` hits matched both observedHits and writtenHits in `night-contacts-summary.csv`. Both drop counters were zero for every actor. The 11,108 groups contain 2,236,971 callbacks. Per-actor row bytes also matched, totaling 2,166,866 bytes plus 153 header bytes including CRLF. The file was 2,167,019 bytes.

`night.csv` has 1,197 complete samples of 13 distinct IDs (15,561 rows, 0.00–1,199.31 s). Match each actor's groups by lastSeconds to the first sample at or after it, allowing 0.0051 s for timestamp rounding. First times fit the preceding sample boundary within that tolerance. All nine groups wholly within the rounding margin shared a lastFrame with another group in the assigned interval. Actor order was consistent, with no duplicate actor/collider/normal-band keys and at most five groups per actor per interval. The final flush contributed seven groups and 725 callbacks through 1,199.992 s, included in totals and excluded from movement comparisons.

Of 3,233 walking stall rows (at least five seconds within 0.5 m of the anchor), 1,373 had nonzero intended XZ. Of those, 1,321 had recorded contacts, 50 had a normal with Y below 0.7 and 17 also had measurable horizontal movement and normal (XZ lengths above 0.01). Fourteen had a normalized XZ dot product below −0.5 between the last callback's normal and move direction. None of those 14 also met that threshold against the sampled heading.

| Actor | All groups | Callbacks | Stall rows | Nonzero heading | Low-Y intervals | Opposing movement |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| #18 Raptor | 1,280 | 241,931 | 67 | 66 | 8 | 3 |
| #22 TRex | 1,569 | 669,285 | 68 | 68 | 33 | 11 |

- #18 had opposing movement at redwood 060 (54990) at 320.84 s and rock_3a (53220) at 330.87 and 333.87 s. A different rock_3a (53088) appeared in 47 nonzero-heading stall intervals, all with upward-facing retained normals.
- #22 had all 11 opposing samples at Pocket north log west (53140), including 992.59–995.60 and 1,192.29–1,195.30 s. Foot gate lower cross-log (53030) had 12,700 callbacks across 74.19–79.20 s with downward final moves in all six groups. No low-Y group coincided with the 1,016.66–1,026.69 s Drink stall reaching 15 s.
- The only nonzero-heading stall rows with another animal recorded were #21 contacting #18 at 374.98 s and #19 contacting #28 at 789.02 s. Neither met the opposing movement threshold.

The dot test is descriptive. Each group retains only its last direction and normal. A sampled steering heading can differ from that move, and the packaged CSV lacks movement mode and interruption fields. A stall flag allows movement inside the anchor radius. These data cannot establish the cause of a stall or prove a path clear when contacts are absent.

## Packaged results on 2026-12-13

### Guarded WildlifePreview disconnect at 23:44:55–23:45:12 UTC

Lead reported a 17.286 s launcher pass for `pod-disconnect-13i18a32`. Both role reports passed. The original logs identify WildlifePreview. Pilot 4 in chair 2 was at (−8.25, 0.12, −12.00) m on host frame 1928 and client frame 142 at stable-350ms. Host sentQ and client receivedQ both read (−825, 12, −1200) at 0.01 m precision. The countdown samples retained that position and baseline. The host removed the client, canceled the timer and reused the seat. This was a normal pilot disconnect.

### WildlifePreview disconnect evidence at 23:37:46–23:37:56 UTC

Both role reports in `pod-disconnect-dt2xeiym` passed. Times above are from the original files. Both logs identify WildlifePreview and confirm diagnostic subscription before networking. The current build stamp postdates the test.

The client identity file identifies pilot 4. Both logs show the chair 2 snap at network time 11.7804 s and the following measurements. Position is in world metres and the compression step is 0.01 m.

| Peer | Stable frame | Stable time (s) | Position (X, Y, Z) | Baseline | Later countdown sample (s) |
| --- | ---: | ---: | --- | --- | ---: |
| Host | 1829 | 12.1605 | (−8.25, 0.12, −12.00) | sentQ (−825, 12, −1200) | 13.8368 |
| Client | 138 | 12.1324 | (−8.25, 0.12, −12.00) | receivedQ (−825, 12, −1200) | 13.7938 |

Both stable-350ms samples matched, and the later pilot_seated samples retained the same positions and baselines. The client also buffered the same position. This verifies the seated pilot during this run. It does not establish stability for every exit or network condition. The host subsequently removed the pilot, canceled the timer and reused the seat.

### CrewPreview at 23:34:14 UTC

Verified the packaged host-loss and disconnect reports, markers and Unity logs in the Windows temporary directory. Both runs used the LoggingForestBlockout player. Assembly-CSharp.dll SHA-256 was `CC3C8233D2AB80410F94E9085EE11598FB06475594B4471AE77F73072677BB28`.

- **Host loss passed** in `pod-host-loss-r0yme2sk`. Host 3 and spectator 17 both armed before the launcher terminated its original host child. The host-ended marker records exit 1, expected for abrupt termination. The client returned to offline mode with no local player, connection, owned or spawned identities, or roster entries. The lobby reset its joining and focus flags, displayed the disconnect notice in its state and released the cursor. The same client process then joined a new host as player 4. Both reports show two living ship occupants and the client verified one locally owned player with no spectator target.
- **Disconnect passed** in `pod-disconnect-5c8a1hn5`. Both peers reported chair 2 occupied by player 4 at (−8.25, 0.12, −12.00) m with matching quantized baselines (−825, 12, −1200). Departure time was 42.2159529903628 on both. The host removed player 4, canceled the timer and reused that chair.
- **Limits.** The reconnect used StartClient on loopback. It did not test physical lobby input, Steam, host migration or recovery of any saved campaign. The forced host produced an armed marker and log. Only the surviving client and fresh host produced completion reports.

The disconnect logs contained seven manual pose lines and no RPC or stable-350ms lines. The packaged fixture recognizes RpcSnapCrewPose. RuntimeInitializeOnLoads.json lists PodPairCheck.Launch at index 5 and Mirror.NetworkDiagnostics.ResetStatics at index 15 in the same phase. The latter clears both diagnostic events. This could erase earlier subscriptions, although the manifest alone does not prove invocation order. One matching pilot sample per peer cannot establish continuous stability.

**Follow-up verified in WildlifePreview above.** The fixture waits one frame before subscribing and subscribes before starting networking. It also watches live crew without requiring an RPC. The timer measures sampled positions within 1 cm of the reference point. Older reports without paired stable samples remain unverified for stability.

### CrewPreview at 23:21:15 UTC

Lead reported all six cases passing on CrewPreview built at 23:21:15 UTC. I checked both role reports and logs for the three runs below. Each log identifies the CrewPreview managed directory. Evidence folders are under the Windows user's temporary directory.

| Case and evidence folder | Observed result |
| --- | --- |
| exit · `pod-exit-_h90yzms` | Both roles passed deployment, exclusive seat ownership, standing and four forward walks. |
| occupied · `pod-occupied-s7vk346u` | Both roles passed all four blocked exits and walks. At seat 3 the client saw the exiting player at X −9.75 m and the blocker at −5.25 m, confirming wrap to lane 0. |
| disconnect · `pod-disconnect-fzpzdm9r` | Pilot 4 in chair 2 appeared at (−8.25, 0.12, −12.00) m on both peers. Both baselines were (−825, 12, −1200) at 1 cm precision. Host confirmed removal, canceled countdown and reused chair 2. |

At the seat-claim checkpoints, host sentQ and client receivedQ matched for both players across both four-seat tests (16 of 16 comparisons). Both pilot-countdown samples also matched. Immediately after standing, host sentQ still showed the prior seated position before serialization. All eight client stand samples showed the expected hatch X and Z with Y 0.15 m. Both peers completed all eight walks.

**Evidence limit.** None of the six logs contained a stable-350ms sample. The watcher starts on a NetworkTransformReliable RPC. MoveCrew now uses the player's RpcSnapCrewPose, clears interpolation buffers and skips host replay. The logs confirm agreement at checkpoints. Continuous 350 ms stability and the exact ordering of the earlier reset remain unproven.

**Earlier comparison.** On WildlifePreview built at 23:09:19 UTC, `pod-exit-0fajvnik` and `pod-occupied-87cnwemo` both timed out on the client at positions 0 before the first seat claim. The host had reached aim0host. In `pod-disconnect-qekllox6` the lifecycle checks passed while the client reported (−16.50, 0.24, −24.00) m for pilot 4, twice the host coordinates. Separate runs `pod-late-9ci7dppp` and `pod-countdown-besjmixa` confirmed spectator view, no activation through settlement and distinct hatch positions on next deployment.

## Historical RecoveryPrototype audit

RecoveryPrototype, LoggingForestBlockout, 2026-12-13 22:58:13 UTC. Inspected staged Assembly-CSharp.dll with Mono.Cecil, SHA-256 `4A9DAEF9022DB8B61794B944766EBF229F92CB6BBFDF488C110AD8B1209AE804`. Compared with PrototypeSessionManager, PrototypePlayer, HudCaptureCheck and [approved crew rules](DesignDecisions.md). No rebuild or live pair run.

**Confirmed mismatch.** OnServerAddPlayer registers a healthy player and calls PrepareForNight(IsNightActive). A night join goes straight to the hatch. TickDeparture counts living unseated players as outside and Update counts living players against a wipe. A newcomer can therefore delay departure or prevent a wipe. Lead confirmed that the spectator rule includes the countdown. Keep pending joiners out of gameplay, boarding, wipe and reset activation through settlement. Admit once on the next deployment. Test reconnect as a new arrival.

**Deployment and exit.** Server deployment uses roster index. StandUp clears chair and progress, calls HatchPosition and MoveCrew, then targets FaceHatch at the owner. The seated action 8 precedes the normal interaction cooldown. Hud720.log and Hud1080.log each show the initial walk and seats 0–3 reaching pod-relative Z 4.53. The solo fixture injects commands. Remote ownership, input timing and contested exits remain unverified.

**Occupied lanes.** HatchPosition scans cyclically from the preferred lane at X −2.25, −0.75, 0.75, 2.25 m, Y 0.06, Z 2.05. It rejects living standing peers within 1 m in 3D. It ignores geometry, cargo and trucks and falls back to the original point if every candidate fails. With four crew, three blockers can cover all four points if one stands midway between lanes. Test this separately with four players. Ship placement has no occupancy check. With three idle ship players, removing the middle one and adding a replacement can reuse the last survivor's position. Both risks need reproduction.

**Disconnect.** Mirror base disconnect and player OnStopServer release drag and truck and remove the roster entry. Chair ownership is checked against that roster. TickDeparture cancels when nobody alive remains seated and settles immediately when all survivors are seated. Verify both last pilot loss and last outside player loss. Host loss should end the session per design. Checkpoint resume remains unverified.

## Windows development fixture

From the project root run one case with `python Tools/Multiplayer/pod_pair.py late --build Builds/CrewPreview`. For all seven cases on a Windows development runner with an interactive desktop use

```powershell
python Tools/Multiplayer/pod_pair.py --suite --build Builds/CrewPreview --summary prototype-validation/pod-results.json
```

Cases run sequentially on port 17985. The suite continues after a failed case and returns 1 if any case fails, otherwise 0. The optional JSON summary includes the build directory, failed count and each case's duration, evidence path, outcome and any error. Archive each evidence directory before the runner clears temporary files. Run `python -B Tools/Multiplayer/test_pod_pair.py` for launcher-only tests without Unity.

The launcher passes `-csdev`, `-cs-pod-check`, `-cs-pod-case` and a unique absolute `-cs-pod-dir`. Host uses `-cs-paired` on KCP port 17985. For countdown only, outside.txt starts a third participant with `-cs-outside` before deployment. Host writes ready.txt at the case entry state for the joining `-cs-observe` client. Allow 45 seconds per readiness marker and 140 seconds after the final launch. File barriers synchronize observations. No network messages were added.

Each process writes a role-specific JSON report before exiting. An occupied client report looks like this

```json
{"case":"occupied","role":"client","pass":true,"checks":{"blocked_lane":true,"alternate_lane":true,"walk":true}}
```

Record positions, chair, crew counts, timer, owner and failure reason in the corresponding log. Assert authoritative state on host and replicated observations on client. Drive actions through the owning player's existing command path. Never infer remote success from host state.

| Case | Ready state and required checks on both sides |
| --- | --- |
| exit | Ship. Verify distinct deploy positions (deploy), simultaneous attempts at the same seat yield one occupant (seat_exclusive), immediate stand across acknowledgement clears chair and progress (stand), then move forward to relative Z ≥ 4.5 within 2 seconds without crouch or flight (walk). Repeat all four seats and swap roles. |
| occupied | Ship. Deploy together. Park host on the client's preferred exit (blocked_lane). Stand into the next clear lane, including wrap from 3 to 0, with host unmoved (alternate_lane). Repeat walk. |
| disconnect | Ship. Deploy, seat client (pilot_seated), hold console for two seconds with host outside (countdown), then stop client normally (disconnect). Host additionally verifies removed, timer_cancelled and seat_reused. The launcher requires stable-350ms lines for the client ID in chair 2 on both peers, matching positions and host sentQ versus client receivedQ. Missing samples are UNVERIFIED and fail a new run. Legacy role reports remain readable separately. |
| late | Active expedition (active_night). Client joins as spectator (spectate) and confirms SpectatingCrew (observer_view). Host loses its only living crew member. Spectator stays inactive through wipe and ship reset (settlement), then deploys once (next_deploy). |
| countdown | Host holds the console with a living outside player. All three verify the real timer (countdown) and spectate. Client confirms observer_view. Outside player stops its client and writes outside.json with disconnect. Host and late joiner verify settlement before expiry and next_deploy. |
| switch | Host deploys with alpha and beta before the observer joins. Check left/right mouse cycling, wrap, hold, menu suppression, renderer restoration, removal of the unviewed player, fallback after viewed player loss, settlement and redeployment. |
| host-loss | The launcher stops its own armed host child abruptly. The surviving client checks authority, spectator and lobby cleanup. A new host starts after the offline marker. The same client joins a fresh daytime session. |

## Wildlife replication audit

Source review of `Tools/Build/wildlife_pair.py`, `WildlifeCheck.Run` and the prototype wildlife components. The launcher uses two players on port 17984 and checks both result timestamps and exit codes. The on-disk WildlifePreview observer result was dated 22:49:33 UTC and the host result 23:32:14 UTC. They do not establish a paired pass for the current code.

| Area | Verified by current fixture | Missing evidence |
| --- | --- | --- |
| Death | Observer polls every 50 ms, rejects client wildlife brains and non-resting dead actors, and tracks one Compy network ID from live value 90 to dead 68 and salvage 54. Host checks a single death and unchanged cargo ID. | Observer never matches the staged victim's cargo ID or checks remote physics authority, ragdoll activation or bone playback. Polling can miss transitions. |
| Autonomous meals | The host forces needs and positions before a real predator pursuit and feed. The observer checks T. rex Feed and Rest. | Feed and Rest flags are shared across predators. They do not identify a specific predator and prey pair. The disabled grazer's manually stepped drink and graze checks bypass the normal update that publishes Meal. The optional full-night sample runs on the host after the observer leaves. |
| Carried remains | Host verifies free, edible remains with unchanged identity after feeding. PrototypeCarcass excludes attached and secured cargo from Edible. | The pair never claims, moves, secures or releases that carcass. No proof of replicated ownership, blocked feeding or resumed eligibility. Compy group lifting is separately modeled offline in Tools/Ecosystem/CompyCarry.md. |
| Observer pose | CheckMealPose directly samples and restores the host jaw. The observer checks the replicated activity enum. | PrototypeDinosaurVisual suppresses the pose during movement or attack. A correct enum can coexist with a missing visual. The observer exits before damage interruption, predator death and the host's six ragdoll checks. It never verifies the unreliable RpcBonePose stream. |

### Minimal isolated follow-up proposal

Add an opt-in paired extension using a unique evidence directory. Keep the normal short fixture unchanged. Use file acknowledgments between the existing players and leave gameplay replication unchanged.

1. Publish the staged predator, victim and grazer network IDs and victim cargo ID. Require the same entities throughout. Keep the observer connected until both sides acknowledge the final phase. Treat an early disconnect as failure.
2. Let the grazer run normal updates at an existing site. Record host meal transitions and target ID. On the observer, require the same actor's graze or drink, then rest. Compare jaw height relative to the root after LateUpdate against its idle baseline and verify release. Staged needs test ordinary decision execution. Natural meal frequency still needs a separate paired night.
3. Follow the existing hunt through 90 → 68 → 54. Require the exact predator to feed and return to rest. Check the dead victim remains kinematic on the observer with an active rig. Compare selected local bone transforms after settling against a host sample, allowing the one-second settled resend interval.
4. Before a second serving, claim the same remains using the existing server cargo API. Check owner, attachment, unchanged identity and value on both sides while moving the root. Keep it claimed past the 2.4 s meal interval, then release and verify eligibility. A scripted claim tests ownership and transport replication only. Physical drag and coordinated Compy carrying need separate tests. Keep the observer through the existing damage and death interruptions and require release without an additional debit.

## Host checkpoint review

[Approved decisions](DesignDecisions.md) specify a host-owned daytime checkpoint after extraction and shop purchases. Guests bring no progression. PrototypeRun and QuotaLedger currently hold state in memory. A fresh ship connection provides no evidence of durable recovery.

- Persist the authoritative ledger's cash, quota credit, target, day, cycle, failure state, quota rules and delivery and purchase receipt IDs. Those IDs survive cycle rollover. Include a schema version and run identity. Avoid persisting transient Mirror IDs, crew poses, countdowns, offers or active physics.
- Use explicit host ownership. PrototypeRun.CanMutate also allows an offline process, including a disconnected guest. NightExpired fires before AdvanceDay and Publish. Saving in that event would capture the previous day. A shop transaction must include its effect as well as its debit. Currently action 7 applies player health after TrySpend returns.
- Test interruption before and after commit, duplicate receipt rejection, corrupt-save recovery and quota failure reset. Check that a guest cannot overwrite the host's run. Confirm wipe and deadline handling and the ownership of a guest's paid health effect with Lead before defining a save schema.

## Controls coordination

[Controls handoff](controlsHandoff.md) covers local labels and swaps. The staged assembly reads Space directly and lacks FieldKeys. On the integrated build swap Use and Brake on one client only. Verify labels, hold Brake across seat acknowledgement, release before reboarding, interrupt Use by looking away, then hold Use to launch. Confirm forward movement after exit, unchanged host bindings and client persistence after restart. Run with flight off. Keep action 8 and CmdInput unchanged. Physical input requires separate evidence from command injection.

## Steam readiness and next milestone

The forest scene references KcpTransport. SessionMenus uses host or typed address. The staged player includes Steamworks.NET, FizzySteamworks, SteamManager code and x64 steam_api64.dll. Project-root steam_appid.txt contains 480 and the staged root lacks that file. The forest scene has no SteamManager or FizzySteamworks script reference. No first-party Steam lobby creation, invite callback or launch-argument routing surfaced in the audit. Initialization, account access and overlay behavior remain unverified.

Propose a development-only two-account direct Steam connection first. Confirm the test App ID with Lead, initialize Steam once, select Fizzy before starting Mirror, join by host Steam ID, verify both owners, disconnect and reconnect, then verify ordinary KCP still works with Steam unavailable. Keep publishing untouched. Once proven, add a private lobby and route running-game and cold-start invites through one join path with build compatibility and full-session checks. Preserve the spectator rule on all entry paths.
