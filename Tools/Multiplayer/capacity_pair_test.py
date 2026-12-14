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


if __name__ == "__main__":
    unittest.main()
