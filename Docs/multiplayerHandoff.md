# Multiplayer handoff to Lead and Controls

## Packaged results on 2026-12-13

### CrewPreview at 23:34:14 UTC

Verified the packaged host-loss and disconnect reports, markers and Unity logs in the Windows temporary directory. Both runs used the LoggingForestBlockout player. Assembly-CSharp.dll SHA-256 was `CC3C8233D2AB80410F94E9085EE11598FB06475594B4471AE77F73072677BB28`.

- **Host loss passed** in `pod-host-loss-r0yme2sk`. Host 3 and spectator 17 both armed before the launcher terminated its original host child. The host-ended marker records exit 1, expected for abrupt termination. The client returned to offline mode with no local player, connection, owned or spawned identities, or roster entries. The lobby reset its joining and focus flags, displayed the disconnect notice in its state and released the cursor. The same client process then joined a new host as player 4. Both reports show two living ship occupants and the client verified one locally owned player with no spectator target.
- **Disconnect passed** in `pod-disconnect-5c8a1hn5`. Both peers reported chair 2 occupied by player 4 at (−8.25, 0.12, −12.00) m with matching quantized baselines (−825, 12, −1200). Departure time was 42.2159529903628 on both. The host removed player 4, canceled the timer and reused that chair.
- **Limits.** The reconnect used StartClient on loopback. It did not test physical lobby input, Steam, host migration or recovery of any saved campaign. The forced host produced an armed marker and log. Only the surviving client and fresh host produced completion reports.

The disconnect logs contained seven manual pose lines and no RPC or stable-350ms lines. The packaged fixture recognizes RpcSnapCrewPose. RuntimeInitializeOnLoads.json lists PodPairCheck.Launch at index 5 and Mirror.NetworkDiagnostics.ResetStatics at index 15 in the same phase. The latter clears both diagnostic events. This could erase earlier subscriptions, although the manifest alone does not prove invocation order. One matching pilot sample per peer cannot establish continuous stability.

**Follow-up pending packaged verification.** The fixture now waits one frame before subscribing and subscribes before starting networking. It also watches live crew without requiring an RPC. On the next disconnect run, check both logs for the subscription marker and a stable-350ms line for the seated pilot. The timer measures sampled positions within 1 cm of the reference point. Compare host sentQ and client receivedQ separately.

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
| disconnect | Ship. Deploy, seat client (pilot_seated), hold console for two seconds with host outside (countdown), then stop client normally (disconnect). Host additionally verifies removed, timer_cancelled and seat_reused. Repeat manually with abrupt process loss and with the outside player leaving. |
| late | Active expedition (active_night). Client joins as spectator (spectate) and confirms SpectatingCrew (observer_view). Host loses its only living crew member. Spectator stays inactive through wipe and ship reset (settlement), then deploys once (next_deploy). |
| countdown | Host holds the console with a living outside player. All three verify the real timer (countdown) and spectate. Client confirms observer_view. Outside player stops its client and writes outside.json with disconnect. Host and late joiner verify settlement before expiry and next_deploy. |
| switch | Host deploys with alpha and beta before the observer joins. Check left/right mouse cycling, wrap, hold, menu suppression, renderer restoration, removal of the unviewed player, fallback after viewed player loss, settlement and redeployment. |
| host-loss | The launcher stops its own armed host child abruptly. The surviving client checks authority, spectator and lobby cleanup. A new host starts after the offline marker. The same client joins a fresh daytime session. |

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
