"""Synthetic driver sidecars only. No player or socket."""
import copy
import json
from pathlib import Path
import tempfile
import unittest
import uuid

import driver_pair as pair


class DriverEvidence(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.token = uuid.uuid4().hex
        self.root = Path(temp.name) / ("driver-pair-" + self.token)
        self.root.mkdir()
        self.peers = {}
        for key in pair.SIGNALS:
            (self.root / key).write_text(self.token)
        for role in pair.ROLES:
            host = role == "host"
            for key in pair.BARRIERS:
                (self.root / (role + "." + key)).write_text(self.token)
            (self.root / (role + ".log")).write_text("synthetic")
            rows = []
            for i, phase in enumerate(pair.PHASES):
                driver = i in (1, 2, 5, 6, 7)
                denied = not host and i in (2, 6, 7)
                rows.append(dict(phase=phase, frame=10+i, time=i*.4, expiry=(3 if i==2 else 4) if denied else 0,
                                 vehicle=5 if driver else 0, driven=driver, controller=host and not driver,
                                 listeners=1, fov=70 if driver and not host else 60, viewError=0,
                                 denials=0 if host or i<2 else 1 if i<6 else 2, notice=denied,
                                 feet=dict(x=-.5 if driver else -3.4, y=151 if driver else 150, z=-.5 if i==4 else 1),
                                 truck=dict(x=0,y=150.5,z=0), brake=True, steer=.625 if i==7 else 0,
                                 throttle=.375 if i==7 else 0))
            self.peers[role] = dict(run=self.token, role=role, pid=10 if host else 11, day=1,
                                    scope="crew-save-"+uuid.uuid4().hex, host=3, guest=4, truck=5,
                                    endpoint="127.0.0.1:" + ("17985" if host else "53000"),
                                    complete=True, slotless=True, cleaned=True, error="", oldViewGone=not host,
                                    finalListeners=1, finalSteer=0, finalThrottle=0, finalWheel=0, finalBrake=host,
                                    footFov=60, exit=dict(x=-3.4,y=150.1,z=1), forward=5 if host else 0,
                                    neutral=int(host), steering=int(host), denials=0 if host else 2, samples=rows)
        self.seal()

    def seal(self):
        for role, peer in self.peers.items():
            (self.root / (role + ".json")).write_text(json.dumps(peer))
        meta = dict(run=self.token, pids=dict(host=10, guest=11), exit=dict(host=0, guest=0),
                    files=pair.hashes(self.root))
        (self.root / "report.json").write_text(json.dumps(meta))

    def test_ok(self):
        self.assertIn("PASS", pair.verify(self.root))

    def test_false_success(self):
        for role, phase, changes in [
            ("host", None, dict(denials=1)), ("guest", None, dict(denials=1)),
            ("guest", None, dict(endpoint="0.0.0.0:53000")), ("guest", None, dict(guest=31)),
            ("guest", None, dict(scope=self.peers["host"]["scope"])), ("host", None, dict(slotless=False)),
            ("guest", "denied1", dict(notice=False)), ("host", "denied2", dict(notice=True)),
            ("guest", "denied2", dict(denials=1)), ("guest", "denied1", dict(expiry=1)),
            ("guest", "foot", dict(expiry=3)), ("guest", "cab2", dict(notice=True)),
            ("host", "foot", dict(controller=False)), ("guest", "cab1", dict(fov=60)),
            ("guest", "foot", dict(fov=70)), ("host", "cab2", dict(viewError=.2)),
            ("guest", "steering", dict(listeners=2)), ("host", "steering", dict(steer=0)),
            ("guest", "walk", dict(feet=dict(x=-3.4,y=150,z=1))),
            ("host", None, dict(forward=0)), ("host", None, dict(neutral=0)),
            ("host", None, dict(steering=0)), ("host", None, dict(finalThrottle=.375)),
            ("host", None, dict(finalBrake=False)), ("guest", None, dict(oldViewGone=False)),
            ("host", None, dict(finalListeners=2)), ("guest", None, dict(cleaned=False)),
        ]:
            with self.subTest(role=role, phase=phase, changes=changes):
                saved = copy.deepcopy(self.peers[role])
                target = self.peers[role]
                if phase:
                    target = target["samples"][pair.PHASES.index(phase)]
                target.update(changes)
                self.seal()
                with self.assertRaises(ValueError):
                    pair.verify(self.root)
                self.peers[role] = saved

    def test_teardown(self):
        (self.root / "guest.log").write_text("NullReferenceException: cleanup")
        self.seal()
        with self.assertRaisesRegex(ValueError, "unclean"):
            pair.verify(self.root)

    def test_stale(self):
        (self.root / "notice2").write_text(uuid.uuid4().hex)
        self.seal()
        with self.assertRaisesRegex(ValueError, "stale"):
            pair.verify(self.root)


if __name__ == "__main__":
    unittest.main()
