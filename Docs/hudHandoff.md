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
