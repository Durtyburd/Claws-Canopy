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

Current sheet has three archival references. The staged trail uses the prior HUD, the Escape menu is separate from F5 and the pod inspection suppresses gameplay UI. All eight requested gameplay captures remain unconfirmed.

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
Start-Process -FilePath .\ClawCanopyPrototype.exe -ArgumentList '-csdev -cs-menu-check -screen-fullscreen 0 -screen-width 1280 -screen-height 720' -Wait -PassThru
```

Repeat at 1920 by 1080 after exit. The menu run writes MenuChecks/result.txt and four timestamped PNGs ending in menu-start, menu-join, menu-back and menu-escape. The existing -cs-hud-check paths and images stay separate. Supplying both flags disables the fixture.

The first three frames require an offline manager, unchanged address and unlocked visible pointer. The fixture sets the existing private lobby selection, page and focus request by reflection. It checks that Join consumes the focus request and Back displays the original list with Join selected. No address is submitted. It starts one local host, deploys, opens the actual field menu during the active hunt and checks cursor restoration after closing. A failure after four PNGs still counts as failure. Read the result before using captures.

Roslyn returned 0 for editor, Windows development and development-define-removed compiles. Both fixture paths appeared only in the development DLL. No live player run or UI changes. Physical Back and Escape inputs, actual text caret behavior, network joins and image readability still need manual checks. Renaming private lobby fields requires updating this development fixture.
