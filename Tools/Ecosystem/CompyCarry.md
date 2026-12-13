# Compy carrying feasibility | offline handoff

Run `python -B -m unittest discover -s Tools/Ecosystem -p test_compy_carry.py -v` from the project root. Five tests passed including 816 claim orderings. All 17 Python tests passed. Only Tools/Ecosystem changed. The model exercises serialized state decisions. It cannot prove safe physical placement, animation, routing or network agreement.

## Outcome and assumptions

Three distinct attached Compys lift a living player or dead small dinosaur. Five lift a dead giant. Removing a spare retains the lift. Falling below threshold ends the lift once, clears all remaining attachments and requires a fresh assembly. A delayed detach cannot dismantle a newer lift. Test membership is prevalidated and an interrupted carrier stays unavailable until independently cleared.

Proposed contest policy for lead approval: assembling groups hold no exclusive claim. The first completed lift or external reservation wins. External victory cancels partial membership. No stealing secured loads. Player seating and a potential Pteranodon grab are modeled competitors only. Confirm whether PrototypeCarcass.IsLarge maps exactly to giant. It currently includes Iguanodon, Parasaurolophus and TRex. PrototypeSessionManager seeds up to five Compys, so a single unavailable carrier can make giant lifts impossible for that night.

## Minimum host integration

1. One server coordinator records membership per carrier netId, target netId and attachment generation. Check living Compy, contact, line of sight, valid night and target eligibility at join and again at lift. Reject duplicate membership across all groups. Revalidate on damage, death, lost contact, disconnect, despawn and settlement. Invalidate pending groups with a timeout.
2. On a carcass lift use PrototypeCarcass.TryClaim with a unique server claimant distinct from drag and winch IDs. Guard release with IsClaimedBy. Reject living, delivered, attached or secured cargo. Existing Edible and pad logic exclude attached cargo. Audit direct TryDeliver entry points. Preserve cargo identity and avoid overloading truck secure state for carrying.
3. For players, arbitrate seat, truck, drag and other grabs centrally before lifting. Add a server carried state to PrototypePlayer movement and preserve rescue and carrier-hit counterplay. Ensure only one motor drives the target. On threshold loss stop lift movement immediately, find supported unoccupied ground and restore the original controller or dynamic body once. Destroyed targets require cleanup only.
4. Send replicated phase, target, generation and carrier membership for late observers. Hosts own destination choice away from crew, collision, movement and release. Clients present the poses. Test host and remote interruption with three and five carriers, duplicate messages, disconnect and safe lowering near banks before gameplay acceptance.
