"""Offline verifier controls. No players, network, save folders or generated files."""
import json
from pathlib import Path
import sys
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "Multiplayer"))
import guest_step
from verify_driver_steps import FOREST, PHASES, verify_driver, verify_isolation


TOKEN = "c" * 32


def example(host):
    rows = []
    for phase, z, count in zip(PHASES, (96, 101, 101, 100.83, 101, 96, 96), (0, 2, 2, 2, 2, 4, 4)):
        cab = phase == "cab"
        rows.append(dict(phase=phase, frame=len(rows)+1, z=z, x=-102.08 if cab else -105,
                         support="" if cab else FOREST, vehicle=int(cab), driven=cab,
                         played=0 if host else count, listeners=1, viewError=0, ray=2 if phase == "parked" else 0))
    contacts = [dict(phase="approach" if i < 2 else "return", time=10+i, support=FOREST,
                     clip=f"leaves_walk_0{i+1}", z=z, playing=True)
                for i, z in enumerate((98, 100, 99, 97))]
    return dict(role="host" if host else "client", run=TOKEN, passed=True, driver=True,
                scope="crew-save-" + ("a" if host else "b") * 32, slotless=True,
                endpoint="127.0.0.1:17985" if host else "127.0.0.1:60000",
                host=3, client=4, truck=1, motorEnabled=host, remoteSilent=True,
                checks=["idle", "parked", "exited", "stop"], points=rows,
                idlePlays=0, stopPlays=0, hostPlays=0, airPlays=0, contacts=[] if host else contacts)


class PairTests(unittest.TestCase):
    def setUp(self):
        self.reports = {"host": example(True), "client": example(False)}
        mocks = (patch.object(Path, "read_text", return_value=TOKEN),
                 patch.object(Path, "read_bytes", autospec=True,
                              side_effect=lambda path: json.dumps(self.reports[path.stem]).encode()))
        for mock in mocks:
            mock.start()
            self.addCleanup(mock.stop)

    def test_valid(self):
        self.assertEqual(verify_driver(Path("."), TOKEN), (3, 4, 1))

    def test_invalid(self):
        for path, bad in [
            (("host", "endpoint"), "0.0.0.0:17985"), (("client", "endpoint"), "192.0.2.1:50100"),
            (("client", "slotless"), False), (("client", "scope"), self.reports["host"]["scope"]),
            (("host", "driver"), False), (("client", "truck"), 2),
            (("host", "points", 1, "played"), 1), (("client", "remoteSilent"), False),
            (("client", "points", 2, "ray"), 4.1), (("client", "points", 3, "vehicle"), 0),
            (("client", "points", 3, "played"), 3), (("client", "points", 4, "listeners"), 2),
            (("client", "points", 4, "support"), "Driver pair deck"),
            (("client", "points", 5, "played"), 2), (("client", "points", 5, "z"), 99.7),
            (("client", "contacts", 2, "clip"), "leaves_sprint_01"),
            (("client", "contacts", 3, "z"), 100), (("client", "contacts", 2, "time"), float("nan")),
        ]:
            with self.subTest(path=path):
                row = self.reports
                for key in path[:-1]:
                    row = row[key]
                with patch.dict(row, {path[-1]: bad}), self.assertRaises(ValueError):
                    verify_driver(Path("."), TOKEN)

    def test_no_resumption(self):
        c = self.reports["client"]
        c["contacts"] = c["contacts"][:2]
        for row in c["points"][-2:]:
            row["played"] = 2
        with self.assertRaises(ValueError):
            verify_driver(Path("."), TOKEN)

    def test_jump_separation(self):
        for r in self.reports.values():
            r["driver"] = False
        verify_isolation(Path("."), TOKEN, False)
        with self.assertRaises(ValueError):
            verify_driver(Path("."), TOKEN)

    def test_old_binary_refused(self):
        with (patch.object(Path, "read_bytes", return_value="-cs-guest-step-check".encode("utf-16le")),
              patch.object(Path, "is_file", return_value=True),
              patch.object(guest_step.subprocess, "Popen") as launch):
            for flag in (False, True):
                with self.assertRaises(RuntimeError):
                    guest_step.run_pair(".", flag)
            launch.assert_not_called()


if __name__ == "__main__":
    unittest.main()
