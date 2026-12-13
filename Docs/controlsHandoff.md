# Controls handoff to Lead and HUD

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

**Conflicts.** Duplicate gameplay keys swap. Escape and F5 are reserved. Fixed developer Space and left Ctrl may overlap remaps. The orbital sign still reads N even after remapping. G can both stop a drag and affect a nearby winch on one press. Ordinary CmdAction requests share a 0.12 s cooldown, so rapid presses can be ignored. Seated stand bypasses that cooldown.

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

FieldKeys.cs and its meta, FieldMenu.cs and PrototypePlayer.Update are ready for Lead review. CODE_GUIDE.md and PROTOTYPE_GUIDE.md describe ownership and use. The HUD partial now consumes local labels. OrbitalArt.cs still has a static N deploy sign. Lead or HUD should remove the key from that sign.

Roslyn diagnostics on 86 runtime sources using the Unity editor response file returned zero errors. A temporary isolated C# harness with in-memory preferences exercised 272 assignments with save/load, reserved keys, reset and malformed values. Source checks covered all action references, stand retry and the seated flight guard. No Unity build or live input test here.

Lead QA should swap Use and Brake, check prompt changes, board and stand immediately, then relaunch and verify the swap. Check movement with no mouse, Esc during capture, restore defaults, and confirm a second client retains its own layout. In developer launches Space and left Ctrl still control flight, so remaps to those keys can overlap.
