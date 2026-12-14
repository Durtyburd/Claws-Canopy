# Controls handoff to Lead and HUD

## Rapid pod exit — offline results, December 13

**A tap released before the client learns it is seated is lost.** Holding Stand through that update or pressing again works. Seth's decision on buffering a released tap is pending. Gameplay remains unchanged.

All 11 scenarios in [SeatChecks.cs](../Tools/Controls/SeatChecks.cs) passed against current behavior. Run `python -B Tools/Controls/test_controls.py ControlsTests.test_rapid_stand` from the project root. Times below are scripted milliseconds after the client issued Use (`CmdAction(0)`). The harness sets the client's seated flag at a chosen time and records calls to Stand (`CmdAction(8)`) before simulated delivery.

| Scenario | Observed client behavior |
| --- | --- |
| Already seated | Pressing Stand at +20 ms issued Stand immediately. |
| Held across the seated update | Holding Space or remapped X from +20 ms issued Stand on the +80 ms update. |
| Released before the update | Press at +20 ms and release at +40 ms issued nothing at +80 ms. A fresh press at +95 ms issued Stand. |
| Remapped to X | Holding the old Space binding through +65 ms did nothing. X issued Stand at +85 ms. |
| F5 or Escape | The menu opened at +35 ms. Stand stayed suppressed through the seated update at +55 ms and menu close at +75 ms. The held key issued Stand at +90 ms. |
| Delayed exit update | After Stand at +80 ms, no retry occurred at +279 ms. One retry occurred at +281 ms. After the client received the exit update there was no further request at +490 ms. |
| Double Space | With developer controls enabled, taps at +20 and +55 ms before the seated update issued a flight request at +55 ms. Holding through +80 ms then issued Stand. Ordinary mode issued only Stand. With the seated update between taps, the second tap issued Stand at +55 ms and the next Space at +95 ms did not trigger flight. |

**What the simulated host proves.** The harness replays recorded commands in order through the production seat and cooldown guards. It assumes a living player, a valid chair, immediate host acceptance of Use and an eligible local host for developer actions. The host accepted Stand once inside the ordinary 120 ms action cooldown, ignored the duplicate after standing and rejected the flight request while already seated.

**Limits.** The timings are test inputs. The harness substitutes seat state changes for raycasts, physical exit placement and flight. It does not measure Mirror replication delays, packet delivery, native input sampling or the result if the host has yet to accept Use. Live host and remote-client timing remain unverified.

## Native label rerun — December 13, 23:40 UTC

**PASS at 1920×1080.** Reviewed the four `20261213-234005-147-` PNGs at native scale in `Builds/WildlifePreview/ControlsChecks/` against the matching `result.txt`. Both pairs reported camera differences of 0.0000 m and 0.000°. The fixture observed the FaceConsole pose before framing the pod and confirmed the original bindings and stored preference were unchanged.

| Frame | Visual evidence |
| --- | --- |
| `shop-long.png` | Right Shift for deploy, Right Ctrl for health and Num Enter for recharge matched the HUD. All three signs, the $40 price and both prompt lines were readable. |
| `shop-reset.png` | N, B and J appeared on the corresponding signs and HUD. No stale keys or overlapping prompts. |
| `pod-long.png` | The reactivated sign showed HOLD Application and the full word LAUNCH, including the final H. RETURN TO ORBIT cleared the timer. The lower prompt showed Application and Scroll Lock without clipping. |
| `pod-reset.png` | The sign and HUD returned to E for launch. The HUD showed Space for standing. Both lines on the sign remained fully visible from the same angle. |

This closes the 23:37 framing issue for these capture poses. The check simulated reset in memory. Physical key presses, persistence after restart and other resolutions remain separate checks.

## Native label review — December 13, 23:37 UTC

Reviewed all four 1920×1080 PNGs at native scale in `Builds/WildlifePreview/ControlsChecks/`. The filenames below share the prefix `20261213-233735-986-`. The matching `result.txt` reported PASS and confirmed restoration of the original bindings and stored preference.

| Frame | Visible evidence |
| --- | --- |
| `shop-long.png` | Right Shift deploy, Right Ctrl health and Num Enter recharge matched across signs and HUD. All labels fit. The price and bottom prompts were clear. |
| `shop-reset.png` | N, B and J returned on the corresponding signs and prompts. No stale labels or overlap. |
| `pod-long.png` | After the hidden pod came back into view, the sign and HUD both showed Application for launch. Scroll Lock to stand was fully readable in the HUD. The right screen edge cut across the final H of LAUNCH. The hunt timer covered part of ORBIT in the heading. |
| `pod-reset.png` | E returned on the sign and HUD. Space returned for standing. The whole heading and launch instruction were visible and clear of the timer. |

**Resolved in the 23:40 rerun.** The original pair used different viewing angles. The earlier frustum intersection check allowed a partially visible sign. The rerun checked all text corners and matched the camera poses.

## Keyboard-only regression procedure

Run `python -B Tools/Controls/test_controls.py` from the Unity project root after package resolution. All ten groups should pass. The device test supplies a null mouse, checks forward movement and interaction, removes the keyboard, then reconnects it. This exercises the input methods offline. The native sign capture below does not simulate physical keys.

### Windows player check

Use a separate solo session in a development player. Record the build UTC from `BUILD_INFO.txt`, resolution, keyboard layout and current bindings. Use the mapped equivalents for the defaults below. Keep existing settings. Launch normally without developer or capture flags, with a fresh log path such as `ClawCanopyPrototype.exe -logFile keyboard-only.log`.

1. Start with the keyboard connected and no mouse or trackpad exposed to the game. Select **Host Game** with the arrow keys and Enter. Check the log for `Prototype local input:` with a named keyboard and `mouse=missing`. A connected but idle mouse exercises a different path. If Windows still reports a pointer, record that limitation.
2. On the ship, tap F twice about one second apart. The light indicator should switch off and return to its starting state. Hold W for one second, release, then press S to return. Repeat with A and D. Check that motion stops on release and the view stays level. Hold C and release in open space to check eye height. Hold Left Shift with W briefly and check stamina.
3. Open Esc and use the arrow keys to highlight Settings. Press Enter, tap F and the movement keys, then press Esc to return to the main field menu and Esc again to resume. The player should stay put, the light mode should be unchanged and the closing key should not reopen the menu. Resume movement to verify input returned.
4. Press N once in the shop. Confirm a single active hunt and walk forward out of the hatch. Repeat F and movement after deployment. If a mouse is available, reconnect it and check that looking resumes. Close the solo session with Alt+F4.
5. Repeat in a fresh session with the mouse attached at startup. Remove it after spawning and repeat steps 2–3. Record this separately as a hot-unplug check. The startup log alone cannot prove removal mid-session.

Report each step as pass, fail or unverified with the log path, device state, observed HUD change and any exceptions. Mouse aiming, clicking a binding row and cycling spectators are separate checks. This procedure does not establish keyboard-only completion of a hunt.

### Local label capture

Lead runs `ClawCanopyPrototype.exe -csdev -cs-controls-check -screen-fullscreen 0 -screen-width 1280 -screen-height 720` alone in a Windows development player. Leave input idle. Use the four PNG names in the same completed `ControlsChecks/result.txt` beside the executable. Compare shop deploy, health and recharge signs with the HUD, then pod launch and stand prompts. Check clipped labels, overlap, stale keys after reset, and the preference restoration result. Reset here is an in-memory simulation.

## Current controls review — December 13

Seth deferred the wheel. No binding or policy changes. These are the 16 rebindable keyboard defaults plus fixed inputs, verified in source only. Local settings may differ.

| Context | Current controls |
| --- | --- |
| On foot | WASD moves, mouse looks, hold Left Shift to sprint or C to crouch. F toggles the light, middle click changes lens, scroll adjusts focus. Left click is the hunt action during an active night. E interacts with the aimed station, truck, chair or carcass. Hold V to drag, release to drop. |
| Truck and recovery | E enters or exits. W/S drive, A/D steer, Space brakes. On foot, E hooks a carcass and holding R reels. T secures. G cancels dragging and releases a nearby hook, or unloads the last secured cargo if no hook is active. |
| Shop and base | Aboard ship between hunts, N deploys or restarts a failed run. B spends $40 for up to 25 health, capped at 150. J recharges the light at base or aboard ship and services trucks within 12 m. |
| Pod seat | Aim at the overhead screen and hold E for two seconds to request departure. Looking away or releasing resets progress. Space stands. Ordinary action presses are skipped while seated. |
| Fixed shortcuts | Esc opens or backs out of menus. W/S or arrows navigate the main field menu, Enter or numpad Enter selects. Mouse controls are fixed. In the editor or with -csdev, F5 opens developer tools. Host flight uses double Space on foot, Space up, left Ctrl down and the sprint binding for speed. |
| Spectator | Left/right click cycles forward/back during an active night, including without a keyboard. SpectatorInput checks cursor lock, menus, mouse and session state. Gameplay still requires a keyboard. |

**Conflicts.** Duplicate gameplay keys swap. Escape and F5 are reserved. Fixed developer Space and left Ctrl may overlap remaps. G can both stop a drag and affect a nearby winch on one press. Ordinary CmdAction requests share a 0.12 s cooldown, so rapid presses can be ignored. Seated stand bypasses that cooldown.

Checked FieldKeys, FieldMenu, PrototypePlayer and its partials, PrototypeWinch, PrototypeSessionManager and OrbitalArt. The mouse-only test reproduced the missing click before the fix. All six offline groups passed afterward with `python -B Tools/Controls/test_controls.py`. Live Unity input remains unverified.

## Deferred wheel input audit for HUD and Lead — December 13

Archived proposal only. No wheel implementation is planned for this pass.

### Minimum interface for HUD

- Controls supplies a read-only local `WheelView` with `Open`, ordered `Items` (stable action ID, label and enabled flag), `HoveredIndex` (−1 for none) and `Hint` for the approved gesture. Reuse the list while open. The hover index is presentation only. Controls commits by stable ID after rechecking context.
- HUD provides one pure `HitTest(Vector2 screenPoint, Vector2 screenSize, int count)` returning a sector index or −1 for the center or outside. Use bottom-left screen pixels from Input System, convert once to the same reference space and orientation as drawing. Test sector boundaries at both 720p and 1080p. Controls calls this in Update with its pointer position, including a virtual pointer if cursor lock is retained.
- HUD draws the view in the existing local repaint path, suppresses conflicting action prompts and preserves the timer and inspection gate. No input polling, cursor changes, GUI buttons or command dispatch in wheel rendering. Controls owns gestures, enabled checks, cancellation, cursor restoration and dispatch.

### Input isolation

1. PrototypePlayer.Update currently checks for a keyboard before handling menus. Handle lost focus, missing required devices, death and session teardown before early returns. Invalidate the selection on context changes. Existing menus block opening. Resolve an active wheel and cancellation before developer shortcuts, Escape, look, scrolling, seat retry and action presses. Cancellation wins over simultaneous confirmation. Reset the developer double-tap history at transitions.
2. Consume opening, open and closing frames. Never confirm from the opening press. On entry force an immediate neutral CmdInput and continue at the current 0.05 s cadence while modal, retaining yaw/pitch, applying truck brake, clearing interact, drag and reel, and zeroing developer lift where applicable. Returning without sending leaves previous input fresh on the server for up to 0.3 s. Cancel locally even if the connection has gone away.
3. Neutral input releases cargo in ReceiveDragInput, clears pod launch progress in TickChair and can uncrouch in ReceiveMovement. A fresh reel edge reacquires a nearby winch. Lead should confirm whether opening during active recovery or boarding is allowed to interrupt it. Blocking opening during a protected hold avoids accidental drops. Do not assume the server can retract a command already sent.
4. On exit discard that frame's mouse delta, wheel ticks and button edges. Re-arm held actions individually only after observing physical release, including activation, confirm, use, drag, reel and stand. Do not treat synthetic neutral packets as physical releases. Preserve ordinary seat acknowledgement retries outside wheel transitions. Restore cursor only for the current owner. Never execute a choice twice across Update and OnGUI.

### Pending play checks

Try opening on a click, cancelling on a confirm frame, holding use across close, holding stand during a seat acknowledgement, dragging and reeling through cancellation, losing focus, unplugging input, and switching to menus. Check for zero unintended actions, no leftover look or focus change, a single command for a valid choice, and matching host and client behavior. These are source findings and proposed tests only.

Read the current local key name with `FieldKeys.Label(FieldAction.Use)` in ClawCanopy.Prototype. For example, use `$"Hold {FieldKeys.Label(FieldAction.Use)} to launch"`. Read on HUD repaint so swaps and resets appear immediately. Keep network messages action-based. Fixed menu Escape and developer flight shortcuts remain separate.

| FieldAction | Default | Use |
| --- | --- | --- |
| Forward | W | Forward / throttle |
| Back | S | Back / reverse |
| Left | A | Left / steer left |
| Right | D | Right / steer right |
| Sprint | LeftShift | Sprint |
| Crouch | C | Crouch |
| Brake | Space | Brake / stand |
| Use | E | Interact / board / launch |
| Light | F | Flashlight |
| Drag | V | Drag body |
| Reel | R | Reel winch |
| Secure | T | Secure cargo |
| Release | G | Release / unload |
| Deploy | N | Deploy / restart |
| Service | J | Recharge / repair |
| Buy | B | Buy health |

HUD owns prompt edits. Check the orbital deploy sign and delivery unload warning too. Lead owns staging, Unity verification and packaging.

## December 13 verification

FieldKeys.cs and its meta, FieldMenu.cs and PrototypePlayer.Update are ready for Lead review. CODE_GUIDE.md and PROTOTYPE_GUIDE.md describe ownership and use. The HUD partial and OrbitalArt.cs now consume local labels.

Roslyn diagnostics on 86 runtime sources using the Unity editor response file returned zero errors. A temporary isolated C# harness with in-memory preferences exercised 272 assignments with save/load, reserved keys, reset and malformed values. Source checks covered all action references, stand retry and the seated flight guard. No Unity build or live input test here.

Lead QA should swap Use and Brake, check prompt changes, board and stand immediately, then relaunch and verify the swap. Check movement with no mouse, Esc during capture, restore defaults, and confirm a second client retains its own layout. In developer launches Space and left Ctrl still control flight, so remaps to those keys can overlap.
