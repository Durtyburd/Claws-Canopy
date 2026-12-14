"""In-memory close encounter controls. No gameplay, preview or save access."""
import csv
import io
import unittest
from contextlib import redirect_stdout
from pathlib import Path
from unittest.mock import patch

from player_delivery import audit_encounter


class EncounterTests(unittest.TestCase):
    def setUp(self):
        self.report = dict(netId=4, cargoId="cargo", observer=dict(x=0, y=0, z=0),
                           outcome="hook-timeout", detail="no attachment")
        self.rows = []
        for sample, tick, x in (("original", 0, 1), ("placed", 0, 6), ("roster", 1, 6),
                                ("roster", 2, 5), ("terminal", 2, 5)):
            self.rows.append(dict(sample=sample, tick=str(tick), time=str(tick), phase="hook",
                                  visitor="5", net="4", cargo="cargo", alive="True", active="True",
                                  mode="Ecology", x=str(x), y="0", z="0", px="0", py="0", pz="0",
                                  animalDelta=str(6-x), playerDelta="0", range=str(x), exposed="True",
                                  health="100", impact="0", target="0", revision="1",
                                  owned="False", secured="False"))
        self.crew = [dict(px=0, py=0, pz=0, revision=1, target=0) for _ in range(2)]
        self.motion = [dict(owned=False, secured=False) for _ in range(2)]

    def run_audit(self):
        stream = io.StringIO()
        writer = csv.DictWriter(stream, fieldnames=self.rows[0])
        writer.writeheader()
        writer.writerows(self.rows)
        stream.seek(0)
        exposure = [dict(a, invulnerable="False", inShip="False") for a in self.rows[2:]]
        roster = [dict(a, net="5", species="Raptor") for a in self.rows[2:-1]]
        with patch.object(Path, "open", return_value=stream), redirect_stdout(io.StringIO()):
            return audit_encounter(Path("."), self.report, self.motion, self.crew, exposure, roster)

    def test_close_even_when_hook_interrupted(self):
        self.assertTrue(self.run_audit())

    def test_player_closed_gap(self):
        self.rows[3].update(x="6", animalDelta="0", px="1", playerDelta="1")
        self.crew[1]["px"] = 1
        self.assertTrue(self.run_audit())

    def test_no_credit_for_placement_terminal_or_unexposed(self):
        for key in ("alive", "active", "exposed"):
            with self.subTest(key=key):
                self.rows[3][key] = "False"
                self.assertFalse(self.run_audit())
                self.rows[3][key] = "True"

    def test_outside_boundary(self):
        self.rows[3].update(x="5.0001", range="5.0001", animalDelta=".9999")
        self.assertFalse(self.run_audit())

    def test_tampered_trace(self):
        for key, value in (("visitor", "4"), ("range", "1"), ("animalDelta", "0"),
                           ("playerDelta", "2"), ("owned", "True"), ("revision", "2")):
            with self.subTest(key=key):
                old = self.rows[3][key]
                self.rows[3][key] = value
                with self.assertRaises(ValueError):
                    self.run_audit()
                self.rows[3][key] = old


if __name__ == "__main__":
    unittest.main()
