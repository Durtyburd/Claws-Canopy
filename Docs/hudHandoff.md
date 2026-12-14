# HUD and menus handoff · 2026-12-13

## Source map

All paths below are in Assets/Scripts/Prototype. Include both new .meta files.

- PrototypePlayer.Hud.cs reads local and replicated state for the compact display, contextual prompts, visibility, charge, driving, winch, drag, boarding and deadline warnings. PrototypePlayer.cs routes OnGUI to either the field menu, inspection suppression, F5 or the HUD. The old DrawOrbital and DrawVisibilityMeter helpers are unused and available for Lead to remove.
- FieldMenu.cs shares the amber palette, styles and drawing helpers. SessionMenus.cs adds the generated forest lobby and developer panel. PrototypeSessionManager.cs routes pre-session UI to the lobby. Host starts an existing solo or LAN session. Join accepts a host address. Escape backs out or cancels a pending connection.
- PrototypePlayer.Development.cs routes F5 through existing command IDs and local-host checks. Player builds require -csdev. Editor access remains enabled. Reset vitals sets health, stamina and light to 100, including when health was boosted. Quit is on the main menu after leaving the session.

## Evidence and remaining checks

- Unity 6000.3.11f1 bundled Roslyn compiled Assembly-CSharp against the editor and development player response files with both new scripts added and outputs redirected to Temp. Both returned 0. Independent source review found no blocking issue.
- Sampled 63 layout rectangles per resolution across HUD, pod, lobby, join and cheats at 1280x720 and 1920x1080. Fixed a four-pixel help row overlap and reran successfully. Six representative Windows font widths fit at both scales. These checks do not cover Unity rendering or Mirror weaving.
- Lead owns Unity builds, scenes, tracker and release. Verify the forest build on foot, in truck, dragging, reeling and boarding with a second client. Capture both sizes. Check host, join, cancel, disconnect, Escape and F5 cursor restoration, ordinary launch suppression, host-only changes, inspection hiding and low batteries. No Unity play session, Windows release or screenshots produced here.

## Focus and aspect ratio audit

- Followed Mirror StopClient through Disconnecting and the offline callback. SessionMenus.cs waits for Offline before allowing another host or join, focuses the address once per entry and clears text focus on submission or Back. PrototypePlayer.cs SetFieldCursor now checks the live connection before locking after Escape or Leave. Preferences still save on menu close.
- Opening F5 now schedules neutral input immediately in PrototypePlayer.Development.cs, matching Escape. Previously a held E could continue for the rest of the 50 ms input interval. In-flight packets and server tick timing still apply. F5 or Escape closes the developer view. Escape takes a submenu back before resuming.
- Run Tools/Build/CheckHud.ps1 from PowerShell for source guard checks, 48 rectangle bounds and six Windows font width samples per size. Passed 1280x720, 1920x1080, 1280x800, 1920x1200, 2560x1080 and 3440x1440. Both Roslyn configurations compiled again. This was a code-path audit. Live keyboard, mouse and network checks remain queued with Lead. During a pod hold, open each menu before completion and verify progress clears. Release E before resuming. Check cancelling and reconnecting, leave to lobby and remote disconnection with the pointer unlocked.

## Offline capture review

Open [HudReview.html](HudReview.html) beside the repository updates directory. Regenerate with `python Tools/Build/hud_review.py` using Pillow. For new captures use a dated prefix followed by `_hud-foot.png`, `_hud-truck.png`, `_hud-pod.png` or `_hud-f5.png`. Existing named captures can be identified with repeated `--tag truck=filename.png` arguments. Dimensions come from PNG data. A labeled capture still needs manual verification.

The initial sheet had three archival references. The 22:59 UTC packaged sets now cover all eight gameplay slots. See the review below for limits.

## Windows HUD capture fixture

`Assets/Scripts/Prototype/HudCaptureCheck.cs` needs no scene hookup. Run a graphical Windows development player with the forest prototype, keyboard and mouse attached, the host port free and no other check flags. Leave input idle and keep the window visible. From the executable folder, run each command separately and wait for exit before starting the next.

```powershell
Start-Process -FilePath .\ClawCanopyPrototype.exe -ArgumentList '-csdev -cs-hud-check -screen-fullscreen 0 -screen-width 1280 -screen-height 720' -Wait -PassThru
Start-Process -FilePath .\ClawCanopyPrototype.exe -ArgumentList '-csdev -cs-hud-check -screen-fullscreen 0 -screen-width 1920 -screen-height 1080' -Wait -PassThru
```

The fixture requires both exact flags. Editor, batch mode and release players do not run it. Each launch creates a local host and deploys. It moves the player to the truck exit, aims at the chassis, enters via the existing interaction command, leaves and stages OrbitalSeat1 through UseStation. It sends held console input for partial boarding, then opens the developer view through SetDebugMenu and checks the hold cleared without launching. The truck capture is from the driver seat at rest.

Check `HudChecks/result.txt` beside the executable after each run. The latest report replaces the previous report. Exit 0 means four PNGs encoded at the requested dimensions with the expected host states. Exit 1 means failure. A stalled process, missing report or RUNNING alone is inconclusive. PNGs have timestamped names. Keep failed partial runs out of the review. Copy only verified complete sets to updates and rerun the offline tool. No automatic promotion.

Bundled Roslyn compiled editor and Windows development response files, plus a player variant with DEVELOPMENT_BUILD removed. The runner type name appeared only in the development DLL. No Unity build, Mirror weaving, live capture or visual verification performed here. The fixture cannot prove physical key delivery, moving truck feedback, client restrictions or final readability. A display that cannot accommodate the requested window may fail the frame size check.

## Separate Windows menu fixture

After the 22:51:13 UTC wildlife-build PASS, only HudCaptureCheck.cs was extended for this run. Use the graphical Windows development player in the foreground, no user input, with exactly one check flag. For example, from its folder run

```powershell
& .\ClawCanopyPrototype.exe -csdev -cs-menu-check -logFile (Join-Path (Get-Location) 'MenuNative.log') | Out-Null
```

Use the saved display mode for this check and defer unavailable sizes. The menu run writes MenuChecks/result.txt and four timestamped PNGs ending in menu-start, menu-join, menu-back and menu-escape. The existing -cs-hud-check paths and images stay separate. Supplying both flags disables the fixture.

The first three frames require an offline manager, unchanged address and unlocked visible pointer. The fixture sets the existing private lobby selection, page and focus request by reflection. It checks that Join consumes the focus request and Back displays the original list with Join selected. No address is submitted. It starts one local host, deploys, opens the actual field menu during the active hunt and checks cursor restoration after closing. A failure after four PNGs still counts as failure. Read the result before using captures.

Roslyn returned 0 for editor, Windows development and development-define-removed compiles. Both fixture paths appeared only in the development DLL. No live player run or UI changes. Physical Back and Escape inputs, actual text caret behavior, network joins and image readability still need manual checks. Renaming private lobby fields requires updating this development fixture.

## Controls coordination

PrototypePlayer.Hud.cs and SessionMenus.cs consume FieldKeys.Label on repaint. Forward at the pod hatch, Deploy, Use and hold, Brake and stand, shop, truck, recovery, light and flight sprint use local bindings. Held drag and light presses use FieldKeys.For. Fixed Escape, F5, mouse, double Space, Space rise and Left Ctrl descent match the current input code. The HUD translates the existing delivery warning locally by exact text. If the server message changes, check that mapping. Lead owns OrbitalArt.cs and its two physical signs.

Editor and Windows development Roslyn compiles passed with FieldKeys included. CheckHud.ps1 passed at six sizes. Twenty interpolated samples with Numpad Multiply as a long binding fit the 720p text boxes using Windows Consolas measurements. Verify actual rendered swaps and reset on a client, including a release key different from the host. No staging or Unity builds.

## Packaged HUD review · 2026-12-13

The [approved logging crew concept](../updates/2026-12-13_pause-concept-1.png) and [packaged Escape menu](../updates/2026-12-13_22-58-56_UTC_standalone-environment-field-menu.png) share amber selection, ivory text and a dark left panel. The packaged title takes two lines. Rows and quota still fit. Compared with the [prior controls overlay](../updates/2026-12-13_22-16-44_UTC_standalone-environment-trail-hud.png), the [compact HUD](../updates/2026-12-13_22-59-04-622_UTC_hud-foot.png) clears the upper-left view. No overlapping HUD labels observed in the reviewed frames. The eight 22:59 UTC PNGs in updates match the corresponding RecoveryPrototype/HudChecks files byte for byte. They predate the spectator changes.

1. **Driver sightline.** A dark surface reaches just below the reticle at [720p](../updates/2026-12-13_22-59-04-622_UTC_hud-truck.png) and [1080p](../updates/2026-12-13_22-59-18-428_UTC_hud-truck.png). The near road is hidden. Verify the driver eye position and cab clearance on a lit road before changing the HUD. The stationary images alone cannot identify the surface.
2. **F5 hint contrast.** In the [pod](../updates/2026-12-13_22-59-04-622_UTC_hud-pod.png), the small orange hint sits below the dark timer panel against the blue ceiling. Brightest glyph versus median blue background measures about 3.8 to 1 at both sizes. Extend the timer backing behind the hint. The [F5 panel](../updates/2026-12-13_22-59-04-622_UTC_hud-f5.png) itself fits at 720p.
3. **Pod progress.** The amber fill below the launch instruction has no visible empty track. At partial hold its endpoint is clear but the remaining distance is hard to judge. Use a dim full-width rail like the reference quota bar.

## Isolated spectator and camera QA · planned, unexecuted

Use a private local session on one candidate build without capture flags. Record build ID, role, resolution and time for each paired subject and observer capture. Repeat at 1280×720 and 1920×1080. Use separate runs for late arrival and crew death. Keep the host alive when testing a target disconnect.

| Case | Steps | Pass criteria |
| --- | --- | --- |
| Late arrival | Deploy host A and crew B and C. Join D mid-hunt. Give survivors distinct poses or lamp colors. | D sees a living first-person view, hunt timer and switch hint. Crew list shows spectator. No death, action, boarding or restart prompts. |
| Direction and camera | On D, left-click three times then right-click three times. Compare each view with the subject while turning, looking up, crouching, switching lamps, driving and sitting. | Each click cycles one living subject in the indicated direction and wraps. Eye height, aim and light follow the subject. No visible head interior, doubled flashlight or lingering hidden crew after switching. D never moves or acts for the subject. |
| Menu isolation | Open Escape on D. Visit Crew and Contract, click an offer, then resume. | Selection stays unchanged. Menu clicks do not cycle the view. Pointer releases and relocks. No click carries into gameplay. |
| Fallen crew and target loss | In a fresh hunt let one crew member die. Follow B, then have B disconnect or die. Repeat with only A alive. | Fallen crew can follow survivors. Invalid targets are skipped. One survivor remains stable when cycling. Check the previous subject is visible again, including the fallen body. |
| Return and reset | Join D during a departure warning while another active player is outside. Board remaining active crew. Repeat with a crew wipe. Observe D between hunts and deploy again. | D neither delays departure nor keeps a wiped crew alive. With no target D sees waiting for next deployment. Next deployment restores D's own camera, vitals and controls and clears switch hints. |

For each failure save both viewpoints and the input sequence. Mark cases without a matching build or sufficient peers untested. The four solo HUD captures cannot verify this matrix.

## CrewPreview native menu check · 2026-12-13 23:30 UTC

**PASS at 1920×1080, four of four.** One run, exit code 0. The saved Screenmanager width, height and mode were 1920, 1080 and 3 (Windowed) both before launch and after exit. Only those display values were inspected. No settings page, registry edits, screen flags, alternate account, build or gameplay changes. The 720p run was deferred to preserve the saved display. A future 720p pass needs a separately approved isolated environment or a matching saved mode.

Evidence paths relative to `Builds/CrewPreview/` on the test machine. Generated evidence remains local.

- `BUILD_INFO.txt` identifies 2026-12-13T23:21:15.2125918Z and LoggingForestBlockout. The managed Assembly-CSharp.dll SHA-256 was `BCD32372C1EF45CC9900C262A75FF4850FEC0401A976569DA6781203BE90D31B`.
- `ClawCanopyPrototype.exe` ran with `-csdev -cs-menu-check -logFile <absolute path to MenuNative.log>`. The scene uses KCP UDP 7777, available before launch and released afterward. WildlifePreview remained on UDP 17984 with the same PID. No wildlife, observer, HUD, fall or paired flags. The fixture never submitted a host address.
- `MenuNative.log` line 61 reports keyboard, mouse, focus and developer tools. Line 27 records a D3D12 info queue query failure. It did not prevent capture.
- `MenuChecks/result.txt` records PASS 1920x1080 4/4. All four PNG dimensions were independently checked and each image visually inspected.
- `MenuChecks/2026-12-13_23-30-00-340_UTC_menu-start.png` shows Host highlighted, with all three entries and footer hints visible.
- `MenuChecks/2026-12-13_23-30-00-340_UTC_menu-join.png` shows localhost selected in the focused field, Connect highlighted and Back visible.
- `MenuChecks/2026-12-13_23-30-00-340_UTC_menu-back.png` shows Join LAN Game highlighted after returning. The unchanged helper line still describes hosting while Join is selected.
- `MenuChecks/2026-12-13_23-30-00-340_UTC_menu-escape.png` shows the active hunt, Resume highlighted, crew count, quota and navigation. The live-hunt footer crosses the flashlight silhouette but remains readable.

No clipped controls or overlapping labels observed. The fixture asserts a visible unlocked cursor in the offline pages and field menu, then a hidden locked cursor on resume. The screenshots do not show the physical pointer. Staged navigation exercises lobby state and the field toggle, leaving actual keyboard and pointer actions, address editing, cancellation, LAN connections and 720p unverified.

## Host wildlife inspection · 2026-12-13

PrototypePlayer.Development.cs calls PrototypePlayer.WildlifeInspection.cs on F5 transitions and repaints. Include the new .meta. No scene setup, bindings, network fields or commands were added. Use the existing developer launch and local host. Center the crosshair on an animal within 100 m and open F5. A single camera ray accepts only the first solid hit and ignores triggers. A wall blocks selection. A miss requires closing and reopening after aiming again.

The left panel follows the selected identity while F5 is open, including when another animal crosses in front or the original moves behind cover. It never retargets automatically. Existing gameplay actions retain their own aim logic. The inspector reports species, netId, night seed, wildlife activity, hunger and thirst, world position and optional wildlife target ID and sampled goal. Values come from the host brain. A missing target or goal displays two dashes. Cover, inactive and dead states suppress stale goals. Sampled goals are decision points. The panel has no stall timer or live target map. Match the same night seed and ID when comparing with WildlifeChecks/night.csv. The existing CrewPreview recording for seed -1719103292 predates this UI.

**Offline evidence.** Unity Roslyn editor and development-player source compiles returned 0. A temporary C# harness compiled the real inspector against simulated Unity and Mirror objects. All 17 checks passed, covering closed and unauthorized use, blocking first hit, no automatic acquisition, crossing animals, live values, cover, death, despawn, reused ID, pooled object, authority loss, disconnect, server stop, destroyed object, disable and close. The harness checked the requested 100 m distance, all-layer mask and trigger exclusion. It supplied first hits directly. It cannot verify actual collider placement or Unity callbacks.

Twenty distinct labels fit using Windows Consolas metrics at both sizes, including a 10-digit ID, signed seed and Pachycephalosaurus. Maximum measured widths were 345 of 428 and 518 of 642 pixels. Inspector and developer controls have 20 and 30 pixels of separation respectively.

**Lead integration check.** At 720p and 1080p compare normal launch, developer client and developer host. Confirm a wall blocks initial acquisition, a crossing animal preserves the first ID and a despawn clears it. Reopen after a miss, check live movement and needs, then end the session with F5 open and reconnect. Confirm no previous selection persists. Check real panel rendering, no markers or extra action input and unchanged F5 close behavior. No player launches or Unity builds performed for this change.
## WildlifePreview F5 capture · 2026-12-13 23:51:51 UTC

Lead ran the rendered Windows development player with `-csdev -cs-inspector-check`. Evidence beside the executable in `Builds/WildlifePreview/InspectorChecks` includes `result.txt` and `2026-12-13_23-51-51-069_UTC_inspector.png`.

**PASS at 1920×1080.** The local host had listening disabled. The first solid hit at 7.25 m selected Raptor netId 4, seed -1700158328. Activity changed from Rest to Drink, hunger from 0.627 to 0.629 and thirst from 0.779 to 0.782. The PNG matches the live sample including position (-65.05, 0.03, 31.36). It shows no wildlife target and a sampled goal of (-70.00, -0.47, 63.80). Closing cleared the selection and restored the cursor.

The amber headings, species, needs, coordinates and all controls fit without clipping or overlap. A 30 px gap separates the panels. The muted seed and lock hint are legible at native size. The fixture uses SetDebugMenu directly. Physical F5 input, 720p rendering and multiplayer spectator transitions remain unverified by this run.

### Spectator targeting review

PrototypePlayer.Update processes F5 before the life check. FollowCrewView moves the local camera to the surviving teammate. Inspection uses that camera, while ApplyDevelopmentAction(6) uses the host body's eye and server angles. A dead host can therefore inspect one animal and act on another.

Recommend including IsAlive in CanInspectWildlife for acquisition and continued validation, rejecting action 6 on the server before its raycast and disabling that button while dead. IsAlive excludes both dead crew and waiting arrivals. Keep unrelated F5 controls available. Verify death with F5 open, reopening while following, no survivor and fresh acquisition after redeployment. This does not guarantee identical targets for living players. The inspector locks on open while the action ray is evaluated on click, and a driver's camera can have a different origin.

## Stealth audit · range-only baseline · 2026-12-13

**The local HUD and server use the same exposure multiplier.** In `PrototypePlayer.Hud.cs`, DrawFieldHud passes 100 × Clamp01(Visibility / 1.5) to Meter for living players. The bar uses the fraction and the label rounds to a whole percent. This is the fraction of maximum sight range. It does not report detection probability, active observers or line of sight. The older DrawVisibilityMeter in PrototypePlayer.cs has no caller.

**Host and client.** In PrototypePlayer.cs, CmdInput → ReceiveMovement sets low and CanStand gates standing up. PrototypeGrass trigger entry and exit adjust grassZones on the server. Any positive count applies one grass factor. CmdLamp changes power or lens independently. BeamActive requires power, positive charge and life. Host HUD and server sight read the same player state. A remote owner's HUD recomputes Visibility from Mirror SyncVars for low, grassZones, lightPowered, whiteLight, charge, health and waiting status. It can lag a command or trigger until replication. Compare the same player's server and local values after synchronization. A client does not decide sight.

**Dinosaur sight.** PrototypeHuntTarget.Update samples living players about every 0.2 s on the server during network play. HasSight calls PrototypeSight.CanSee using a 1.2 m observer eye. All six checked target prefabs use 22 m base range and an 80° half cone. The candidate scan first excludes feet distances ≥33 m and prioritizes nearer visible players. Each head or chest sample must independently pass the 3D cone, range (22 × Visibility) and clear segment tests. One eligible clear sample suffices. Use CanSee for evidence because provocation, ambush and memory also affect behavior.

### Minimum acceptance matrix

Repeat on foot for a host and a remote owner, one target at a time. Each cell is **HUD percent / sight sample limit in metres**. Values checked offline with C# float arithmetic and whole-percent formatting. Test just inside and outside sample range, keeping both rays in cone and accounting for height.

| Posture and grass trigger | Off or empty | Red | White |
|---|---:|---:|---:|
| Standing outside | 35% / 11.440 | 55% / 18.040 | 100% / 33.000 |
| Crouched outside | 17% / 5.720 | 27% / 9.020 | 50% / 16.500 |
| Standing inside | 21% / 6.864 | 33% / 10.824 | 60% / 19.800 |
| Crouched inside | 3% / 0.858 | 4% / 1.353 | 8% / 2.475 |

- **Posture and grass.** Standing and crouched head heights are 1.65 and 0.65 m. Chest is 55% of each. Release crouch beneath low clearance, then step clear. Verify the meter follows accepted posture. Cross two overlapping patches and exit each. Only the last exit removes concealment. Decorative grass alone has no effect.
- **Lamp.** Switch lenses while off, restore power and deplete charge. Verify both off cases match. Focus changes rendered reach without changing either scalar.
- **Hard cover.** Hold standing red at 5 m facing the observer. Expect 55% throughout. A solid wall across both rays blocks sight. Blocking only head or only chest leaves the other eligible. A trigger alone leaves sight clear. An observer eye embedded in world cover fails closed. Physics uses default raycast layers and ignores both actor hierarchies. Visual opacity alone cannot guarantee a block.
- **Water.** Compare equal posture, grass, lamp, sample distance and angle with and without submersion. RiverNightView.Submerged and ApplyBeam dim and shorten the rendered beam. LoggingForestBlockout's river surface has no collider. Current code leaves the meter and range unchanged and permits sight through water alone. A solid bank can still block both rays.

**Evidence and open decisions.** Reviewed PrototypeSightTests.cs without running Unity. In its 5 m partial-cover case the wall spans y 1.325–1.675 m at z offsets 2.85–3.15 m. The standing head ray crosses at y 1.457–1.484 m and chest at 1.016–1.033 m, so only the head is blocked. The full wall spans both. Existing tests cover a full wall, exposed chest, triggers, embedded eye and cone/range. Head-only exposure, live replication, water and HUD comparisons remain runtime checks. Seth's decisions on cover feedback and underwater detection are pending. The matrix records current behavior only.

## Cargo pad prompts and warnings · 2026-12-13

Read-only comparison of Docs/DesignDecisions.md (orbital extraction), PROTOTYPE_GUIDE.md (release and unpaid cargo), the LoggingForestBlockout scene and current source. No game launch. The active path is PrototypePlayer.OnGUI → DrawFieldHud → DrawFieldPrompts. The older DrawOrbital helper does not supply these prompts.

### Ranked gaps

1. **Lethal launch has no advance HUD warning.** AimedPrompt shows “Launch cargo” and replaces the general “Clear pad” hint. OrbitalPadArt has a one-sided “CARGO ONLY / LETHAL LAUNCH” sign, culled by distance and view direction. Neither the operator nor another living player on the square receives a HUD danger warning. The switch is just 0.7 m beyond the west edge and can be used from inside. PrototypeDeliveryBay.Launch immediately calls LostOnExpedition for every living player whose root is on the pad after at least one accepted receipt. There is no escape time during the four-second animation. Show “Launch kills everyone on the pad” with the bound Use hint and “Leave cargo pad — lethal launch” to occupants, including while dragging. Preserve the immediate hazard.
2. **Unpaid loss is missing at the decision point.** The seated hold says “launch” without identifying pod departure. The boarding warning mentions unseated crew only. PrototypeSessionManager.TickDeparture can depart immediately after the two-second hold if all survivors are seated. ClearExpeditionCargo runs on departure, expiry and crew wipe. Loose bodies at base or on the pad and unpaid truck loads are lost. Accepted receipts remain recorded. Identify the pod action as departure and show “Unlaunched cargo will be lost” before the hold completes and during boarding. The final-minute timer changes color only. Avoid claiming an unpaid count from winch state.
3. **Unload can mean a different action or no action.** CmdAction(2) cancels dragging and selects the nearest winch strictly within 5 m of its transform. PrototypeWinch.Release detaches a current hook first, otherwise releases one secured body, newest first. Small cargo moves to truck-local (3.5, 0.5, −1), large cargo releases in place. Neither guarantees placement on the pad. Show the bound Release key with “Release hook” or “Unload one” according to the nearby winch Target and SecuredCount. Suppress empty or out-of-range unload hints. The cached winchId comes from hooking or reeling and can be stale or absent for a teammate.
4. **Switch hint persists through known rejection states.** The HUD checks the first non-trigger camera hit within 4 m by name. CmdAction(0) uses server eye and aim, a 0.12 s action cooldown, active hunt and delivery-bay parent. Launch rejects a repeat for four seconds, any solid truck collider overlapping the pad box, or zero accepted loose specimens. The four-second _launchNotice belongs to the operator. Its truck message substitutes the local release binding but also says to unload an empty truck. Use replicated LaunchTime to show progress in place of “Launch cargo”. Separate “Move truck clear” from load instructions. Show how to release a dragged or hooked body. Keep server validation authoritative.

### Role checks for the next packaged run

| Role | Current behavior and check |
|---|---|
| Walking, host and remote | The fallback uses IsAtBase and x > 3, including locations far from the pad. Check red switch aim, remapped Use and Release, empty pad, held body, loose root inside versus tail only, truck corner over the edge, then a successful launch and immediate retry. Check warnings on a second player and the operator standing inside. |
| Driving | Use exits the truck and the HUD correctly suppresses switch aim. Release always says “Unload” even with an empty winch or active hook. Check empty, hooked, secured and mixed loads, then move fully clear and exit to operate the switch. |
| Pod crew | Seated players get the overhead hold instead of cargo controls. Compare solo immediate departure and a missing survivor countdown with unpaid and already credited cargo. |
| Waiting, following or dead | Early HUD returns remove cargo actions and CmdAction rejects nonliving players. Spectators do not count toward pad casualties or boarding. Verify a spectator following the operator gets no actionable hazard or switch hint. |

**Boundary evidence.** PrototypeDeliveryBay uses root coordinates within ±5 m in X and Z around (11, 0.16, 0), with Y relative to center in [−0.5, 5). Truck clearance instead tests non-trigger collider overlap using half-extents (5, 2.6, 5) at center + 2.5 m up. Attached, secured, living or previously delivered bodies cannot pay. The server can launch loose eligible bodies while a truck outside the box retains other cargo. Lead confirmed that only the specimens being launched must be unloaded onto the pad. There is no empty-truck requirement after clearance. Retained cargo remains unpaid and is lost at expedition end unless separately unloaded and launched.

RecoveryPlayValidation directly exercises truck blocking, delivery credit, repeat rejection and a pad casualty. Those calls bypass the actual red-switch input and HUD. This audit did not run those tests.

## CrewPreview cargo HUD review · 2026-12-14 00:57:25 UTC

**PASS at 1920×1080.** Reviewed the four original PNG prompt areas and result.txt in `Builds/CrewPreview/CargoHudChecks`. All filenames start with `2026-12-14_00-57-25-556_UTC_`. The isolated local host reported listen=false and restored its deployed pose.

| PNG suffix | Observed warning and action |
|---|---|
| 01-operator.png | Off pad, aimed at switch. “Cargo launch kills everyone on the pad. Check it first.” appears above “E Launch cargo”. |
| 02-occupant.png | On pad, looking away. “Leave the cargo pad now. Launch kills everyone on it.” appears above the amber base hint. |
| 03-clear.png | Off pad, looking away. Warning disappears and the ordinary hint stays visible. |
| 04-reentry.png | Back on pad, looking away. Occupant warning returns. |

All warning text fits without clipping or overlap. The general “G Unload / Clear pad / E Red switch” hint remains in frames 02–04. These images establish the local warning transitions only. No switch activation, seated forfeiture reminder, remote latency or 720p coverage in this run.

## Grass fit audit · six dinosaur profiles and player comparison

Checked the serialized LoggingForestBlockout scene, target prefabs, linked scale profiles and PrototypeGrass.Fits. Counted 49 active 3 × 1.48 × 3 m pockets and 38 active 6 × 2.48 × 6 m beds. A separate active “Grass concealment test” box at (−10, 0.6, 16) measures 6 × 1.2 × 5 m. Ten inactive fern volumes were excluded. These are trigger volumes, not measurements of blade coverage.

Offline arithmetic used unrounded prefab dimensions, upright forward along +Z, root centered horizontally and feet at the trigger floor. Results indicate geometric eligibility to wait in cover. They do not establish a hidden mesh or an actual AI decision.

| Profile | Width × height × length (m) | Pocket | Bed | Test box |
|---|---|---|---|---|
| Compsognathus | 0.292 × 0.432 × 1 | Fits | Fits | Fits |
| Raptor | 1.051 × 1.497 × 3 | Too tall by 0.017 m | Fits | Too tall |
| Pachycephalosaurus | 1.920 × 1.708 × 3 | Too tall | Fits | Too tall |
| Iguanodon | 2.955 × 4.364 × 10 | Exception | Exception | Exception |
| Parasaurolophus | 2.272 × 3.575 × 9 | No | No | No |
| TRex | 5.002 × 5.659 × 12 | No | No | No |

- **Exception scope.** At 0.1 m inside the X edge, only Iguanodon qualified in each volume. At 0.1 m outside, all six failed. The feet must remain inside X/Z and between 0.3 m below the floor and the top. Iguanodon then skips both height and footprint checks in every patch. No other linked profile bypassed fit. PrototypeHuntTarget.StalkInCover uses the same patch for turning, planned stride and collision-adjusted position. This code leaves exposed anatomy visible.
- **Player mismatch.** PrototypeGrass counts server trigger overlaps without requiring the whole capsule inside. A 0.3 m radius player can overlap an edge with their root outside. The 0.8 m crouched controller fits a centered pocket, while a standing 1.8 m controller protrudes. PrototypeCrewVisual drives MoveSpeed only, so the lowered controller and eye do not establish a crouched remote mesh. Check a second client's view at center and edge before accepting actual concealment.
- **Animal fit limits.** FittedDimensionsMetres is an authored standing box, independent of animated limbs and foliage density. WaitingInCover cannot certify visual occlusion. The inspector's “In cover” status describes behavior. Check protruding Iguanodon anatomy and a turning Raptor at a bed edge visually. All six prefab profiles resolve. A future missing large profile would fall back to “Iguanodon” in PrototypeCarcass.SpeciesKey and inherit the exception. Validate profile links when adding species.

Source and scene review only. No launches or gameplay changes.
