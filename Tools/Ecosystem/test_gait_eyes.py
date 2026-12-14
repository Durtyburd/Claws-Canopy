import csv
import io
import unittest
from pathlib import Path
from analyze_gait_eyes import analyze, FIELDS, SPECIES, PHASES


def capture():
    rows = []
    for species in SPECIES:
        for phase in PHASES:
            for frame in range(3):
                key = [species, phase, frame, frame/10, "clip,quoted"]
                rows.append(key+["head", "/Head_M[0]", 1, 1, 0, frame+.2, 2])
                if species=="Raptor":
                    rows.append(key+["eye_candidate", '/Eye,"L"[1]', 0, 0, -.2, frame, 1])
    return rows


def read(rows):
    data = io.StringIO()
    csv.writer(data).writerows([FIELDS]+rows)
    data.seek(0)
    return analyze(data)


class GaitEyes(unittest.TestCase):
    def test_contract(self):
        source = (Path(__file__).resolve().parents[2]/"Assets/Scripts/Prototype/GaitCheck.cs").read_text()
        self.assertIn(",".join(FIELDS), source)
        self.assertIn('"-cs-eye-sample"', source)

    def test_all_phases_and_optional_helpers(self):
        lines, issues = read(capture())
        self.assertFalse(issues)
        self.assertEqual(sum("eye_candidates=0" in line for line in lines),15)
        self.assertEqual(sum("delta_y_vs_1.2=+0.0000" in line for line in lines),18)
        self.assertIn('/Eye,"L"[1]', "\n".join(lines))

    def test_incomplete(self):
        self.assertTrue(read(capture()[:-3])[1])
        self.assertTrue(read(capture()[:-2])[1])

    def test_corrupt(self):
        rows = capture()
        for bad in (rows[1:], rows[:1]+rows[2:], rows+rows[:1]):
            with self.assertRaises(ValueError):
                read(bad)
        rows[0][-1] = "nan"
        with self.assertRaises(ValueError):
            read(rows)


if __name__=="__main__":
    unittest.main()
