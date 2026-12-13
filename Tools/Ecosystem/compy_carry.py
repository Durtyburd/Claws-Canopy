"""Offline model of serialized host decisions. No Unity physics or network transport.

Target IDs and carrier IDs represent distinct live network identities. A ticket is
an attachment generation so an old detach cannot cancel a subsequent grab.
"""
from dataclasses import dataclass, field


REQUIRED = {"player": 3, "small": 3, "giant": 5}


@dataclass
class Target:
    kind: str
    owner: str = ""
    eligible: bool = True
    members: dict = field(default_factory=dict)
    lifts: int = 0
    drops: int = 0


class CarryHost:
    def __init__(self, targets, carriers):
        self.targets = {key: Target(kind) for key, kind in targets.items()}
        self.available = set(carriers)
        self.attached = {}
        self.generation = 0

    def attach(self, carrier, target_id, *, contact=True):
        """Host already verified the carrier species and physical contact."""
        target = self.targets.get(target_id)
        if (not contact or carrier not in self.available or carrier in self.attached
                or target is None or not target.eligible or target.owner not in ("", "compys")):
            return None
        self.generation += 1
        ticket = (target_id, self.generation)
        target.members[carrier] = ticket
        self.attached[carrier] = ticket
        if not target.owner and len(target.members) >= REQUIRED[target.kind]:
            target.owner = "compys"
            target.lifts += 1
        return ticket

    def detach(self, carrier, ticket):
        if carrier not in self.attached or self.attached[carrier] != ticket:
            return False
        target = self.targets[ticket[0]]
        del self.attached[carrier]
        del target.members[carrier]
        if target.owner == "compys" and len(target.members) < REQUIRED[target.kind]:
            self._clear(target)
        return True

    def interrupt_carrier(self, carrier):
        """Damage, death or loss of contact. Re-entry needs renewed eligibility."""
        self.available.discard(carrier)
        return self.detach(carrier, self.attached.get(carrier))

    def invalidate(self, target_id):
        """Disconnect, death, despawn or reset. Release only our own reservation."""
        target = self.targets[target_id]
        target.eligible = False
        self._clear(target)

    def external_claim(self, target_id, owner):
        """First lift or external reservation wins. Partial groups do not lock cargo."""
        target = self.targets[target_id]
        if not target.eligible or target.owner or owner in ("", "compys"):
            return False
        self._clear(target)
        target.owner = owner
        return True

    def _clear(self, target):
        for carrier in target.members:
            del self.attached[carrier]
        target.members.clear()
        if target.owner == "compys":
            target.owner = ""
            target.drops += 1
