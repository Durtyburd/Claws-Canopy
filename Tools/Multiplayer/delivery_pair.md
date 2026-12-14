# Paired guest pad delivery

Use a Windows development preview with exclusive UDP port 17985. The launcher starts a rendered host then a rendered guest on literal IPv4 loopback. The guest needs focus for its virtual mapped Use key. The fixture does not take focus or change bindings. Each process pins a distinct empty temporary save root before networking and selects no slot.

```powershell
python -B Tools/Multiplayer/delivery_pair.py --build Builds/CrewPreview
python -B Tools/Multiplayer/delivery_pair.py --build Builds/CrewPreview --base
python -B Tools/Multiplayer/delivery_pair_test.py
```

Run the two arms serially. Replace `--build Builds/CrewPreview` with `--verify <closed-folder>` to verify existing records, retaining `--base` for the unselected arm. The offline tests use synthetic evidence. Pillow is required for PNG validation.

## Unclaimed Drag over the switch

Run this additional base trial separately from contention and road driving. Keep the guest focused. The preview must support `-cs-delivery-held-drag`. Supply the closed folder as `$folder` for both offline commands.

```powershell
python -B Tools/Multiplayer/delivery_pair.py --build Builds/CrewPreview --base --held-drag
python -B Tools/Multiplayer/delivery_pair.py --verify $folder --base --held-drag
python -B Tools/Build/CheckDeliveryFrames.py $folder --base --held-drag --self-test
```

The host records neutral aim and its before row first. The guest presses mapped Drag alone, keeps it down through a repaint and the before capture, then taps mapped Use once without releasing Drag. The host requires an independent Drag input followed by combined input immediately preceding the switch command. The guest must have no grip or pending body. Both peers record Drag through success. The guest then releases it, the host observes neutral input, and both empty retries proceed normally. The guest removes its test keyboard at cleanup.

Replay checks guest frame order, host message order, per-phase holds, keyboard removal and the selected mode on both peers and the manifest. Host message ordinals count observed field inputs and the first two switch dispatches. They are independent of guest frames. Ordinary runs and historical evidence cannot establish this hold.

Review the hazard and mapped Launch cargo prompt before Use, then Launched 1 specimen and Launch in progress with $190 cash and 90/500 quota credit. Check that the action returns after expiry and the empty retry gives the pad rejection without a second payout. No empty-drag guidance should replace the switch row. The pixel check supports 960×540 with Use bound to E and checks row shapes and balances. Read exact wording manually. Active grip, pending hold and crewmate priority remain separate offline cases in `Tools/Build/CheckPodHints.ps1`.

### Held Drag visual review

**PASS** for closed base run `867deb38c8444c299f35a64fcf268736`. All four guest PNGs at 960×540 show the crosshair on the switch and the full warning “Cargo launch kills everyone on the pad. Check it first.” The warning, result and action rows remain legible over the held gear without clipping or overlap. No Drag hint displaces the switch prompt.

| Guest frame | Visible result and action | Cash | Quota |
| --- | --- | --- | --- |
| 557 · before | Body on pad. E Launch cargo | $100 | $0 / $500 |
| 567 · success | Body gone. Launched 1 specimen. Launch in progress | $190 | $90 / $500 |
| 1386 · cleared | Receipt and busy message gone. E Launch cargo | $190 | $90 / $500 |
| 1396 · empty1 | Place a loose carcass or fallen crewmate on the pad. E Launch cargo | $190 | $90 / $500 |

The guest recorded V down at frame 556, E down/up at 561/562 and V up at 568, after the success capture. Host ordinals 52, 53, 54, 56 and 136 recorded Drag alone, combined input, first action, neutral and first retry respectively. Three presses produced three commands and one payout. Both peers reported cleanup and the guest removed its test keyboard. Offline replay passed all four frames and rejected 28 in-memory negative controls. Input timing comes from the peer records. The second empty retry has no screenshot.

## What the fixture stages

Both players deploy together. The host removes competing animals, spawns one real Raptor over the pad and suspends only that live target's updates until the selection barrier. A singleton RollOffers board makes the species deterministic. The contract guest uses CmdPickOffer at base. The base guest leaves the same offer unselected. The host restores the Raptor component immediately before normal lethal TakeDamage, stages the guest at the console and leaves the crew off the pad. These controls exclude natural offer frequency, pursuit, transport and unloading.

## What the evidence means

- The host checks reliable guest aim input and three owner-specific Use commands, each with an unobstructed first hit on OrbitalButton. The guest uses normal keyboard processing. Contract selection uses the real command directly.
- Both peers record the same cargo receipt before despawn. Only the host reads the private ledger, via a detached copy. Both peers check the cash and quota increase using the body's observed value plus integer percentage bonus when applicable. No new receipt message is sent to the guest.
- The guest player owns the count notice. The host's own player should have none. Both peers wait through the launch lock and the first empty rejection clears before the next press. The final duplicate is a direct host ledger request with the same ID, separate from the three switch interactions.
- Guest captures cover before, success, cleared and empty1. Check the actual switch prompt, operator notice, totals, warning and legibility visually. A readable nonuniform PNG alone does not establish any displayed text. Canopy source state is diagnostic only.
- The fixture checks guest return to lobby, old view removal and host balances after departure. It does not exercise player saves, late join, settlement, simultaneous launch or Steam connectivity.

## Legacy contract and base runs

Fresh captures require the exact notice `Launched 1 specimen` on both peers. For the two historical folders below, replay with `--verify <closed-folder> --legacy`, adding `--base` for the base run. This offline option requires the previous plural wording and unversioned peer reports. All original accounting checks still apply. Legacy captures cannot verify the singular wording.

**Both arms paid exactly once.** Offline replay passed setup, accounting and capture validation for both folders. Independent recomputation matched 46 SHA-256 entries per folder. Both processes in each run exited with code 0. The four temporary save scopes were distinct. Folder names below omit the common `%TEMP%/delivery-pair-` prefix.

| Evidence | Contract | Base |
| --- | --- | --- |
| Run | `a46fe5601b9146b78adf76be7c0707a2` | `d5d13dfb4c994aaca89a791e376cbbde` |
| Host ledger receipt | `ad4be07b5e564dd6a5b30dd222fd1290` | `5a7dfb12893043089d3da9e41512fb4c` |
| Selection and paid flag | One guest pick, offer 0, paid on delivery | No pick, index −1, unpaid throughout |
| Base value and bonus | $90 + $22 | $90 + $0 |
| Both peers' cash | $100 → $212 | $100 → $190 |
| Both peers' quota credit | $0 → $112 | $0 → $90 |
| Empty retries after launch, host seconds | 4.163 and 8.219 | 4.150 and 8.183 |
| Guest frames before / success / cleared / empty | 567 / 576 / 1433 / 1439 | 610 / 620 / 1521 / 1529 |

Both runs used host 3, guest 4 and Raptor 20. The receipt distinguishes the two sessions. Each guest and host agreed on the cargo ID before launch. The first successful sample on each peer showed the despawn and the same positive launch stamp. All subsequent samples retained that stamp and both balances. The host ledger went from empty to exactly the matching ID, retained it through both empty responses, and rejected the separate direct duplicate request. Guest rows contained no private ledger entries. The 25% bonus uses whole-unit division, so 90 × 25 / 100 contributed 22. All 28 peer checkpoints showed both players alive off the pad, one active listener per peer and no notice on the host player.

**Interaction and timing.** All 40 recorded ray checks hit OrbitalButton first. After settling, server and guest eye heights were 1.7974 and 1.8000 m, with applied direction Y −0.161838. Each guest issued three mapped E presses and the host recorded three corresponding commands. The success notice cleared before retry one. The first rejection also cleared before retry two. Each host expiry equalled its dispatch timestamp plus four seconds. For the first contract dispatch, subtracting four before subtracting the timestamp introduced a −1.78 × 10⁻¹⁵ s rounding residual. Comparing the stored expiry directly with dispatch plus four gives zero for all six commands. Guest timeline samples can trail the replicated launch stamp, so retry delays above use host time.

**Guest visual review.** All eight 960 × 540 captures were inspected. Both sequences show the red pad warning and E launch prompt with the Raptor visible before launch. The body disappears on success. The HUD shows the updated totals, “Launched 1 specimens” and “Launch in progress”. After expiry the E prompt returns with no count. The first empty press shows the instruction to place a loose carcass or fallen crewmate on the pad. The count has a singular/plural wording defect. The screen shows running totals without an itemized payout or bonus. The second empty rejection and host state were verified numerically. Neither has a screenshot in this fixture.
