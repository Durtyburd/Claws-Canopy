"""Synthetic sidecars and barriers only. Never creates or starts a player."""
from contextlib import contextmanager
from copy import deepcopy
import json
from pathlib import Path
import tempfile
import unittest
import uuid

import same_host_rejoin as pair


class Rejoin(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.token = uuid.uuid4().hex
        self.root = Path(temp.name) / ("same-host-rejoin-" + self.token)
        self.root.mkdir()
        self.roles = {}
        for name in ("run.txt", "listening", "leave1", "leave2", "rejected1", "rejected2", "neutral"):
            (self.root / name).write_text(self.token)
        for role in pair.ROLES:
            host = role == "host"
            for name in (*pair.BARRIERS, "done"):
                (self.root / (role + "." + name)).write_text(self.token)
            (self.root / (role + ".log")).write_text("synthetic")
            rows = []
            for i, phase in enumerate(pair.PHASES):
                guest = 4 if i < 2 else 10 if i < 6 else 11
                leaving = phase.startswith("offline")
                offline = leaving and not host
                playing = phase in ("deployed", "active", "walk")
                waiting = not leaving and not playing
                target = 3 if not host and phase in ("follow1", "blocked1", "follow2", "blocked2", "seated") else 0
                endpoint = "127.0.0.1:" + ("17985" if host else str(50000 + guest))
                rows.append(dict(phase=phase, frame=i+1, realtime=i/2, host=3, guest=guest,
                                 endpoint="" if offline else endpoint, owner=0 if offline else 3 if host else guest,
                                 roster=0 if offline else 1 if leaving else 2, seat=int(phase=="seated"),
                                 target=target, view=not offline, listener=not offline, controller=host and playing,
                                 waiting=waiting, alive=playing, rig=playing, day=1+int(i>=10),
                                 night=phase!="shop", remaining=0 if phase=="shop" else 999,
                                 hostFeet=dict(x=-9.75, y=.1, z=-8.95),
                                 guestFeet=dict(x=-8.25, y=.1, z=-6 if phase=="walk" else -8.95)))
            self.roles[role] = dict(run=self.token, role=role, scope="crew-save-"+uuid.uuid4().hex,
                                    pid=20 if host else 21, complete=True, error="", slotless=True,
                                    blocked=2 if host else 0, forward=20 if host else 0, neutral=int(host),
                                    restored=not host, stableSeconds=.38, samples=rows)
        self.seal()

    def seal(self):
        for role, data in self.roles.items():
            (self.root / (role + ".json")).write_text(json.dumps(data))
        report = dict(run=self.token, files=pair.hashes(self.root), pids=dict(host=20,guest=21),
                      exit=dict(host=0,guest=0))
        (self.root / "report.json").write_text(json.dumps(report))

    def test_ok(self):
        self.assertIn("PASS", pair.verify(self.root))

    @contextmanager
    def rejected(self, reason, **case):
        with self.subTest(**case):
            saved = deepcopy(self.roles)
            try:
                yield
                self.seal()  # Require semantic rejection even with matching hashes.
                with self.assertRaisesRegex(ValueError, reason):
                    pair.verify(self.root)
            finally:
                self.roles = saved

    def test_coherent_identity_reuse(self):
        for previous in (3, 4, 10):
            with self.rejected("reused identity", previous=previous):
                for peer in self.roles.values():
                    for row in peer["samples"][pair.PHASES.index("ready2"):]:
                        row["guest"] = previous
                        if peer["role"] == "guest":
                            row["owner"] = previous

    def test_old_view_cleanup(self):
        for phase in ("offline1", "offline2"):
            for field in ("view", "listener"):
                for value in (True, None, "missing"):
                    with self.rejected("retained guest session", phase=phase, field=field, value=value):
                        row = self.roles["guest"]["samples"][pair.PHASES.index(phase)]
                        if value == "missing":
                            del row[field]
                        else:
                            row[field] = value

    def test_stale_waiting_activation(self):
        for role in pair.ROLES:
            for phase in ("offline2", "ready2", "follow2", "blocked2", "seated", "shop"):
                for field in ("rig", "controller", "alive"):
                    with self.rejected("activation|retained guest state", role=role, phase=phase, field=field):
                        self.roles[role]["samples"][pair.PHASES.index(phase)][field] = True
        with self.rejected("stale subject", phase="ready2"):
            self.roles["guest"]["samples"][pair.PHASES.index("ready2")]["target"] = 10

    def test_false_walk(self):
        for count in (0, True, .5):
            with self.rejected("command evidence", forward=count):
                self.roles["host"]["forward"] = count
        for role in pair.ROLES:
            for field in ("guestFeet", "frame", "realtime", "hostFeet"):
                with self.rejected("walk or host drift", role=role, field=field):
                    active, walk = self.roles[role]["samples"][-2:]
                    if field == "hostFeet":
                        walk[field]["y"] += .25
                    else:
                        walk[field] = active[field]
            with self.rejected("invalid pose", role=role):
                self.roles[role]["samples"][-1]["guestFeet"]["z"] = True

    def test_timeline(self):
        for role, phase, changes in [
            ("guest","offline1",dict(owner=4)), ("host","offline2",dict(roster=2)),
            ("guest","ready1",dict(alive=True)), ("guest","ready2",dict(guest=10)),
            ("host","ready1",dict(controller=True)), ("guest","follow1",dict(target=0)),
            ("guest","follow2",dict(listener=False)), ("host","blocked1",dict(day=2)),
            ("guest","blocked2",dict(endpoint="0.0.0.0:50500")), ("host","seated",dict(seat=0)),
            ("guest","shop",dict(waiting=False)), ("guest","shop",dict(target=3)),
            ("host","active",dict(rig=False)), ("guest","active",dict(owner=10)),
            ("guest","active",dict(controller=True)), ("host","walk",dict(guestFeet=dict(x=-8.25,y=0,z=-8.95))),
        ]:
            with self.subTest(role=role, phase=phase):
                data = self.roles[role]
                row = data["samples"][pair.PHASES.index(phase)]
                saved = row.copy()
                row.update(changes)
                with self.assertRaises(ValueError):
                    pair.validate(data, self.token, role, data["pid"])
                row.update(saved)

    def test_incomplete_or_mixed(self):
        for role, change in (("host",dict(blocked=1)), ("host",dict(forward=0)),
                             ("host",dict(neutral=0)), ("guest",dict(restored=False)),
                             ("guest",dict(slotless=False)), ("guest",dict(stableSeconds=.1)),
                             ("guest",dict(scope=self.roles["host"]["scope"]))):
            saved = self.roles[role].copy()
            self.roles[role].update(change)
            self.seal()
            with self.assertRaises(ValueError):
                pair.verify(self.root)
            self.roles[role] = saved

    def test_teardown(self):
        (self.root / "guest.log").write_text("NullReferenceException: cleanup")
        self.seal()
        with self.assertRaisesRegex(ValueError, "unclean"):
            pair.verify(self.root)

    def test_stale_barrier(self):
        (self.root / "leave2").write_text(uuid.uuid4().hex)
        self.seal()
        with self.assertRaisesRegex(ValueError, "stale"):
            pair.verify(self.root)


if __name__ == "__main__":
    unittest.main()
