"""Synthetic offline checks only. No Unity launch or live evidence."""
import json
from pathlib import Path
import tempfile
import unittest
import uuid

import encounter_pair as encounter


class EncounterTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.folder = Path(temp.name)
        self.token = uuid.uuid4().hex
        (self.folder / f"{self.token}.start").touch()
        for side in encounter.ROLES:
            self.write(side)

    def write(self, side, **changes):
        data = dict(role=side, run=self.token, host=3, client=4, turnAnimal=32, missAnimal=33,
                    passed=True, checks=encounter.STEPS, warnings=2, downs=1,
                    turnWarning=10, turnClear=10.2, missWarning=17, missClear=18.21,
                    downAt=18.8, turnDegrees=180, initialHp=100, turnHp=100, finalHp=0,
                    deadFrame=300, cameraFrame=300, turnSight=True, missSight=True)
        data.update(changes)
        (self.folder / f"{side}.json").write_text(json.dumps(data), encoding="utf-8-sig")

    def test_valid_with_independent_client_observation_times(self):
        self.write("client", missWarning=17.1, missClear=18.18, downAt=18.71)
        self.assertEqual(encounter.verify(self.folder, self.token), (3, 4, 32, 33))

    def test_evidence_integrity(self):
        for side in encounter.ROLES:
            for changes in (dict(run=uuid.uuid4().hex), dict(passed=False), dict(host=9),
                            dict(turnAnimal=33), dict(missAnimal=34), dict(checks=encounter.STEPS[:-1]),
                            dict(turnHp=82), dict(turnDegrees=99), dict(downs=2), dict(warnings=1),
                            dict(finalHp=1), dict(turnWarning=float("nan")), dict(missClear=None)):
                with self.subTest(side=side, changes=changes):
                    self.write(side, **changes)
                    with self.assertRaises(ValueError):
                        encounter.verify(self.folder)
                    self.write(side)

    def test_host_sight_and_timing(self):
        for changes in (dict(turnSight=False), dict(missSight=False), dict(turnClear=11.2),
                        dict(missWarning=16.1), dict(missClear=18.19), dict(downAt=18.77)):
            with self.subTest(changes=changes):
                self.write("host", **changes)
                with self.assertRaises(ValueError):
                    encounter.verify(self.folder)

    def test_immediate_camera(self):
        for frame in (None, 0, 299, 301):
            with self.subTest(frame=frame):
                self.write("client", cameraFrame=frame)
                with self.assertRaises(ValueError):
                    encounter.verify(self.folder)


if __name__ == "__main__":
    unittest.main()
