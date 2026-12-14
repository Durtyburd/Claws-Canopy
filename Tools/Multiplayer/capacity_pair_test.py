"""Synthetic evidence only. Never invokes the launcher."""
import json
from pathlib import Path
import tempfile
import unittest
import uuid

import capacity_pair as pair


class Capacity(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        token = uuid.uuid4().hex
        self.root = root = Path(temp.name) / ("capacity-pair-" + token)
        root.mkdir()
        (root / "run.txt").write_text(token)
        (root / "verified").write_text(token)
        ids = [21, 22, 23, 24]
        cargo = [uuid.uuid4().hex for _ in ids]
        self.report = dict(run=token, pids=dict(host=101, guest=102), exit=dict(host=0, guest=0))
        order = ["joined", "large", "small", "hook", "unhook", "two", "full", "pop", "last", "empty"]
        for role, pid in self.report["pids"].items():
            host = role == "host"
            (root / (role + ".started")).write_text(token)
            (root / (role + ".done")).write_text(token)
            (root / (role + ".log")).write_text("synthetic")
            for i, phase in enumerate(order):
                signal = "host-" + phase + ".ready" if host else "guest-" + phase + ".ok"
                (root / signal).write_text(token)
                mask = [1, 2, 1, 1, 1, 5, 13, 5, 1, 0][i]
                s = dict(run=token, pid=pid, role=role, phase=phase, truck=9, ids=ids, cargo=cargo,
                         endpoint="127.0.0.1:" + ("17985" if host else "41000"),
                         mask=mask, count=[1, 1, 1, 1, 1, 2, 3, 2, 1, 0][i],
                         smallFits=i not in (1, 6), largeFits=i == 9, hook=23 if i == 3 else 0,
                         frame=10+i, beginFrame=10+i if host else 9+i, clock=5+i,
                         scale=0 if host else 1, scaled=2 if host else 2+i, remote=0 if host else 6+i)
                (root / f"{role}-{phase}.json").write_text(json.dumps(s))
        self.seal()
        self.assertIn("PASS", pair.verify(root))

    def seal(self):
        self.report["files"] = pair.file_hashes(self.root)
        (self.root / "report.json").write_text(json.dumps(self.report))

    def edit(self, name, **changes):
        path = self.root / (name + ".json")
        data = json.loads(path.read_bytes())
        data.update(changes)
        path.write_text(json.dumps(data))

    def test_semantic_rejections(self):
        for phase, changes in [
            ("guest-joined", dict(count=0)), ("guest-large", dict(smallFits=True)),
            ("guest-small", dict(smallFits=False)), ("guest-hook", dict(hook=0)),
            ("guest-unhook", dict(hook=23)), ("host-large", dict(beginFrame=10)),
            ("host-small", dict(scaled=3)), ("host-full", dict(scale=1)),
            ("guest-empty", dict(largeFits=False)), ("guest-pop", dict(mask=1)),
            ("guest-last", dict(run=uuid.uuid4().hex)), ("guest-large", dict(truck=8)),
            ("guest-two", dict(cargo=[uuid.uuid4().hex for _ in range(4)])),
            ("host-joined", dict(endpoint="0.0.0.0:17985")), ("guest-small", dict(pid=101)),
        ]:
            with self.subTest(phase=phase, changes=changes):
                path = self.root / (phase + ".json")
                saved = path.read_bytes()
                self.edit(phase, **changes)
                self.seal()
                with self.assertRaises(ValueError):
                    pair.verify(self.root)
                path.write_bytes(saved)

    def test_no_mirror_progress(self):
        for phase in pair.MASKS:
            self.edit("guest-" + phase, remote=6)
        self.seal()
        with self.assertRaisesRegex(ValueError, "timestamp"):
            pair.verify(self.root)

    def test_stale_ack(self):
        (self.root / "guest-small.ok").write_text(uuid.uuid4().hex)
        self.seal()
        with self.assertRaisesRegex(ValueError, "marker"):
            pair.verify(self.root)

    def test_teardown(self):
        (self.root / "host.log").write_text("NullReferenceException: synthetic")
        self.seal()
        with self.assertRaisesRegex(ValueError, "exception"):
            pair.verify(self.root)

    def test_substituted_record(self):
        self.edit("guest-full", clock=11.1)
        with self.assertRaisesRegex(ValueError, "evidence changed"):
            pair.verify(self.root)

    def test_revision_required(self):
        with self.assertRaisesRegex(ValueError, "revision evidence"):
            pair.verify(self.root, require_revision=True)

    def test_guest_commands(self):
        self.report["revision"] = True
        for role in ("host", "guest"):
            host = role == "host"
            received = 0
            for i, phase in enumerate(pair.PROBES):
                j = i % 4
                template = ("empty", "last", "last")[i//4]
                row = json.loads((self.root / f"{role}-{template}.json").read_bytes())
                mask = (0, 0, 0, 0, 0, 0, 0, 4, 4, 1, 1, 0)[i]
                if host and j >= 2:
                    received += 1
                    (self.root / ("armed-" + phase)).write_text(self.report["run"])
                row.update(phase=phase, frame=30+i, beginFrame=30+i, remote=40+i, clock=50+i,
                           guest=88, distance=4, intent=(2, 1, 3)[i//4], received=received,
                           before=2 if host and j >= 2 else 0, after=2.12 if host and j >= 2 else 0,
                           revision=str((10, 12, 12, 13, 14, 16, 16, 18, 18, 22, 22, 23)[i]),
                           sent=str((0, 0, 10, 12, 0, 0, 14, 16, 0, 0, 18, 22)[i]),
                           hook=23 if i < 8 and j < 3 else 0, mask=mask, count=int(bool(mask)),
                           smallFits=True, largeFits=not mask)
                (self.root / f"{role}-{phase}.json").write_text(json.dumps(row))
                signal = "host-" + phase + ".ready" if host else "guest-" + phase + ".ok"
                (self.root / signal).write_text(self.report["run"])
        self.seal()
        self.assertIn("22 paired phases", pair.verify(self.root, require_revision=True))
        for phase, changes in [
            ("host-detach-stale", dict(received=0)), ("host-secure-retry", dict(after=2)),
            ("host-unload-stale", dict(mask=0)), ("guest-detach-stale", dict(hook=0)),
            ("guest-secure-replaced", dict(revision="14")), ("guest-secure-retry", dict(revision="16")),
            ("guest-unload-retry", dict(sent="18")), ("host-unload-stale", dict(sent="22")),
            ("guest-unload-stale", dict(guest=99)), ("host-detach-retry", dict(distance=5)),
            ("guest-secure-stale", dict(intent=2)), ("guest-detach-retry", dict(revision="15")),
        ]:
            with self.subTest(phase=phase, changes=changes):
                path = self.root / (phase + ".json")
                saved = path.read_bytes()
                self.edit(phase, **changes)
                self.seal()
                with self.assertRaises(ValueError):
                    pair.verify(self.root, require_revision=True)
                path.write_bytes(saved)

    def stage_motion(self):
        self.report["motion"] = True
        for role in ("host", "guest"):
            for index, phase in enumerate(("joined", "stopped", "large", "small", "hook", "fast",
                                           "limit", "edge", "idle", "unhook", "two", "full", "pop", "last", "empty")):
                template = "joined" if phase == "stopped" else (
                    "hook" if phase in ("fast", "limit", "edge", "idle") else phase)
                row = json.loads((self.root / f"{role}-{template}.json").read_bytes())
                x, y = {"joined": (2, 0), "fast": (1.01, 0), "limit": (-1, 0),
                        "edge": (1, .0004)}.get(phase, (0, 0))
                blocked = x*x + y*y > 1
                row.update(phase=phase, motion=True, motionBlocked=blocked, velocityX=x, velocityY=y,
                           velocityZ=0, squared=x*x+y*y, frame=index+5, beginFrame=index+5, clock=index+4,
                           remote=index+6 if role == "guest" else 0,
                           status="Stop truck to operate winch" if blocked else "Ready to secure",
                           reflectedTick=role == "host" and phase in
                           ("joined", "stopped", "hook", "fast", "limit", "edge", "idle"))
                (self.root / f"{role}-{phase}.json").write_text(json.dumps(row))
                signal = "host-" + phase + ".ready" if role == "host" else "guest-" + phase + ".ok"
                (self.root / signal).write_text(self.report["run"])
        self.seal()
        self.assertIn("15 paired phases", pair.verify(self.root, True))

    def test_baseline_is_not_motion_proof(self):
        with self.assertRaisesRegex(ValueError, "motion evidence"):
            pair.verify(self.root, True)

    def test_motion_gates(self):
        self.stage_motion()
        for phase, changes in [
            ("guest-joined", dict(motionBlocked=False)), ("guest-stopped", dict(motionBlocked=True)),
            ("guest-fast", dict(status="Ready to secure")), ("guest-fast", dict(hook=0)),
            ("guest-limit", dict(motionBlocked=True)), ("guest-edge", dict(motionBlocked=False)),
            ("guest-idle", dict(motionBlocked=True)), ("host-fast", dict(reflectedTick=False)),
            ("guest-fast", dict(reflectedTick=True)), ("host-limit", dict(velocityX=1)),
            ("host-edge", dict(squared=1)), ("host-idle", dict(velocityX=.2)),
        ]:
            with self.subTest(phase=phase, changes=changes):
                path = self.root / (phase + ".json")
                saved = path.read_bytes()
                self.edit(phase, **changes)
                self.seal()
                with self.assertRaises(ValueError):
                    pair.verify(self.root, True)
                path.write_bytes(saved)


if __name__ == "__main__":
    unittest.main()
