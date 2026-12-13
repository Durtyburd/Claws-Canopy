# Multiplayer handoff to Lead and Controls

## Release evidence

RecoveryPrototype, LoggingForestBlockout, 2026-12-13 22:58:13 UTC. Inspected staged Assembly-CSharp.dll with Mono.Cecil, SHA-256 `4A9DAEF9022DB8B61794B944766EBF229F92CB6BBFDF488C110AD8B1209AE804`. Compared with PrototypeSessionManager, PrototypePlayer, HudCaptureCheck and [approved crew rules](DesignDecisions.md). No rebuild or live pair run.

**Confirmed mismatch.** OnServerAddPlayer registers a healthy player and calls PrepareForNight(IsNightActive). A night join goes straight to the hatch. TickDeparture counts living unseated players as outside and Update counts living players against a wipe. A newcomer can therefore delay departure or prevent a wipe. Lead confirmed that the spectator rule includes the countdown. Keep pending joiners out of gameplay, boarding, wipe and reset activation through settlement. Admit once on the next deployment. Test reconnect as a new arrival.

**Deployment and exit.** Server deployment uses roster index. StandUp clears chair and progress, calls HatchPosition and MoveCrew, then targets FaceHatch at the owner. The seated action 8 precedes the normal interaction cooldown. Hud720.log and Hud1080.log each show the initial walk and seats 0–3 reaching pod-relative Z 4.53. The solo fixture injects commands. Remote ownership, input timing and contested exits remain unverified.

**Occupied lanes.** HatchPosition scans cyclically from the preferred lane at X −2.25, −0.75, 0.75, 2.25 m, Y 0.06, Z 2.05. It rejects living standing peers within 1 m in 3D. It ignores geometry, cargo and trucks and falls back to the original point if every candidate fails. With four crew, three blockers can cover all four points if one stands midway between lanes. Test this separately with four players. Ship placement has no occupancy check. With three idle ship players, removing the middle one and adding a replacement can reuse the last survivor's position. Both risks need reproduction.

**Disconnect.** Mirror base disconnect and player OnStopServer release drag and truck and remove the roster entry. Chair ownership is checked against that roster. TickDeparture cancels when nobody alive remains seated and settles immediately when all survivors are seated. Verify both last pilot loss and last outside player loss. Host loss should end the session per design. Checkpoint resume remains unverified.

## Windows development fixture

Run `python Tools/Multiplayer/pod_pair.py late --build Builds/RecoveryPrototype` from the project root against a development player containing PodPairCheck.cs. Follow with countdown, exit, occupied and disconnect individually. The release audited above predates the hook and the spectator changes. Development Roslyn diagnostics and simulated launcher checks passed. Actual gameplay awaits packaged checks by Lead.

The launcher passes `-csdev`, `-cs-pod-check`, `-cs-pod-case` and a unique absolute `-cs-pod-dir`. Host uses `-cs-paired` on KCP port 17985. For countdown only, outside.txt starts a third participant with `-cs-outside` before deployment. Host writes ready.txt at the case entry state for the joining `-cs-observe` client. Allow 45 seconds per readiness marker and 140 seconds after the final launch. File barriers synchronize observations. No network messages were added.

Each side writes host.json or client.json before exiting zero. Example for the client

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

## Controls coordination

[Controls handoff](controlsHandoff.md) covers local labels and swaps. The staged assembly reads Space directly and lacks FieldKeys. On the integrated build swap Use and Brake on one client only. Verify labels, hold Brake across seat acknowledgement, release before reboarding, interrupt Use by looking away, then hold Use to launch. Confirm forward movement after exit, unchanged host bindings and client persistence after restart. Run with flight off. Keep action 8 and CmdInput unchanged. Physical input requires separate evidence from command injection.

## Steam readiness and next milestone

The forest scene references KcpTransport. SessionMenus uses host or typed address. The staged player includes Steamworks.NET, FizzySteamworks, SteamManager code and x64 steam_api64.dll. Project-root steam_appid.txt contains 480 and the staged root lacks that file. The forest scene has no SteamManager or FizzySteamworks script reference. No first-party Steam lobby creation, invite callback or launch-argument routing surfaced in the audit. Initialization, account access and overlay behavior remain unverified.

Propose a development-only two-account direct Steam connection first. Confirm the test App ID with Lead, initialize Steam once, select Fizzy before starting Mirror, join by host Steam ID, verify both owners, disconnect and reconnect, then verify ordinary KCP still works with Steam unavailable. Keep publishing untouched. Once proven, add a private lobby and route running-game and cold-start invites through one join path with build compatibility and full-session checks. Preserve the spectator rule on all entry paths.
