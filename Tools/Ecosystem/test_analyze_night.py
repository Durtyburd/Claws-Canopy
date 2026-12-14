"""Synthetic host samples for the offline wildlife report."""
import io
import unittest

from analyze_night import analyze

HEADER = "seed,seconds,species,id,alive,predation,hunger,thirst,state,walkingStuckSeconds\n"


def sample(t, key=1, dead=False, stall=0):
    species = "TRex" if key == 1 else "Compsognathus"
    return f"19,{t},{species},{key},{not dead},{dead},0.670,0.720,Roam,{stall}\n"


def report(*rows, duration=3):
    return analyze(io.StringIO(HEADER + "".join(rows)), duration)


def rest_trace(rows, extras="movementMode,interrupts", threshold=0):
    header = HEADER.strip() + ",x,y,z,targetId,goalX,goalY,goalZ,bank,intendedX,intendedZ"
    lines = [header + ("," + extras if extras else "")]
    for t, key, mode, count, x, state in rows:
        line = sample(t, key, state == "Dead").strip().replace("Roam", state)
        values = {"movementMode": mode, "interrupts": str(count)}
        lines.append(line + f",{x},0,30,,,,,South,," +
                     "".join("," + values[k] for k in extras.split(",") if k))
    return analyze(io.StringIO("\n".join(lines)), max(1, rows[-1][0]), threshold)


class NightTests(unittest.TestCase):
    def test_watch_rows_do_not_disappear_from_rest(self):
        rows = [(i, 1, mode, 1, 1, "Rest") for i, mode in enumerate(("Watch", "Watch", "Ecology"))]
        data = rest_trace(rows)
        self.assertEqual(data["issues"], {})
        span, = data["stationary_rest"]
        self.assertEqual(span["modes"], {"Watch": 2, "Ecology": 1})

    def test_rest_modes_counter_and_duplicate(self):
        rows = [(i, 1, mode, 3+i, 1, "Rest") for i, mode in
                enumerate(("Cover", "Stalk", "CrewPursuit", "Ecology", "Inactive"))]
        data = rest_trace(rows + rows[-1:])
        span, = data["stationary_rest"]
        self.assertEqual((span["samples"], span["seconds"], span["interrupt_delta"]), (5, 4, 4))
        self.assertEqual(len(span["modes"]), 5)
        self.assertEqual(rest_trace(rows, threshold=4.01)["stationary_rest"], [])
        for extras in ("", "interrupts", "movementMode"):
            span, = rest_trace(rows, extras)["stationary_rest"]
            self.assertEqual(span["interrupt_delta"], 4 if extras == "interrupts" else None)
        self.assertIsNone(report(sample(0))["stationary_rest"])

    def test_rest_breaks_and_sort_order(self):
        rows = [(t, 1, "Ecology", 0, int(t>=6), "Roam" if t==7 else "Dead" if t==10 else "Rest")
                for t in (0, 1, 3, 4, 5, 6, 7, 8, 9, 10)]
        rows.insert(2, (2, 2, "Inactive", 0, 0, "Roam"))
        data = rest_trace(rows)
        self.assertIn("missing actor rows", data["issues"])
        self.assertEqual([(s["start"], s["end"]) for s in data["stationary_rest"]],
                         [(3, 5), (0, 1), (8, 9), (6, 6)])
        rows.pop(2)
        self.assertEqual(len(rest_trace(rows)["stationary_rest"]), 4)

    def test_rest_counter_reset(self):
        rows = [(t, 1, "Ecology", n, 1, "Rest") for t, n in enumerate([5, 7, 0, 1])]
        data = rest_trace(rows)
        self.assertEqual(data["issues"], {"interrupt counter decreased": 1})
        self.assertEqual([s["interrupt_delta"] for s in data["stationary_rest"]], [2, 1])

    def test_rest_only_with_needs(self):
        header = HEADER.strip() + ",x,y,z,targetId,goalX,goalY,goalZ,bank,intendedX,intendedZ\n"
        def row(t):
            return sample(t).strip().replace("Roam", "Rest") + ",1,0,30,,,,,South,,\n"
        satisfied = row(0).replace("0.670,0.720", "0.100,0.100")
        self.assertEqual(analyze(io.StringIO(header + satisfied), 1)["stationary_rest"], [])
        span, = analyze(io.StringIO(header + satisfied + row(1)), 1)["stationary_rest"]
        self.assertEqual((span["start"], span["first_need"], span["hungry_samples"]), (0, 1, 1))

    def test_repeated_victim_and_duplicate_sample(self):
        rows = [sample(t, k, k == 2 and t >= 1) for t in range(4) for k in (1, 2)]
        data = report(*rows, rows[-1])
        self.assertEqual(data["issues"], {})
        self.assertEqual(data["unique_predation_deaths"], 1)
        self.assertEqual(data["actors"][2]["first_predation"], 1)
        self.assertEqual(data["actors"][2]["living_samples"], 1)
        self.assertEqual(data["actors"][1]["hungry_samples"], 4)
        prey = data["species"]["Compsognathus"]
        self.assertEqual(prey["predation_victims"], [2])
        self.assertEqual((prey["survivors"], prey["hungry"], prey["thirsty"]), (0, 0, 0))
        rex = data["species"]["TRex"]
        self.assertEqual((rex["survivors"], rex["hungry"], rex["thirsty"]), (1, 1, 1))

    def test_final_despawn_and_partial_last_frame(self):
        data = report(sample(0), sample(0, 2), sample(1), sample(1, 2), sample(2))
        self.assertEqual(data["coverage"], "incomplete")
        self.assertEqual(data["issues"]["missing actor rows"], 1)
        self.assertEqual(data["survivor_snapshot"], 1)
        self.assertEqual(data["species"]["Compsognathus"]["survivors"], 1)
        self.assertEqual(data["unique_predation_deaths"], 0)

    def test_no_common_frame(self):
        data = report(sample(0), sample(1, 2))
        self.assertIsNone(data["species"]["TRex"]["survivors"])

    def test_streak_resets_and_gaps(self):
        data = report(*(sample(t, stall=n) for t, n in
                        [(0, 0), (1, 5), (2, 6), (3, 0), (4, 5), (6, 7)]), duration=7)
        self.assertEqual(data["issues"], {"time gaps": 1})
        self.assertEqual(data["species"]["TRex"]["stall_episodes"], 3)
        self.assertEqual(data["species"]["TRex"]["longest_stall_seconds"], 7)

    def test_truncated_run(self):
        data = report(sample(0), sample(1), "19,2,TRex", duration=1200)
        self.assertEqual(data["issues"], {"invalid rows": 1, "duration mismatch": 1})

    def test_legacy_stall_preserves_actor_and_state_without_guessing_location(self):
        result = report(sample(0), sample(1, stall=5), sample(2, stall=6).replace("Roam", "Drink"))
        self.assertFalse(result["spatial_samples"])
        self.assertEqual(result["actors"][1]["stall_samples_by_bank"], {})
        self.assertEqual(result["actors"][1]["stall_samples_by_state"], {"Roam": 1, "Drink": 1})
        self.assertEqual(result["actors"][1]["stall_episodes"], 1)
        episode, = result["stalls"]
        self.assertEqual((episode["id"], episode["states"]), (1, ["Roam", "Drink"]))
        self.assertIsNone(episode["first_location"])

    def test_extended_trace(self):
        header = HEADER.strip() + ",x,y,z,targetId,goalX,goalY,goalZ,bank,intendedX,intendedZ\n"
        def at(t, duration, fields):
            return sample(t, stall=duration).strip() + "," + fields + "\n"
        rows = (at(0, 0, "-1,0,32,,,,,South,,") +
                at(1, 5, "-1,0,32,7,2,0,33,South,0,0") +
                at(2, 6, "-1,0,32,,3,0,33,South,1,0"))
        data = analyze(io.StringIO(header + rows), duration=3)
        self.assertEqual(data["issues"], {})
        self.assertTrue(data["spatial_samples"])
        self.assertEqual(data["actors"][1]["stall_samples_by_bank"], {"South": 2})
        episode, = data["stalls"]
        self.assertEqual(episode["first_location"]["target_id"], 7)
        self.assertEqual(episode["first_location"]["intended"], [0, 0])
        self.assertEqual(episode["last_location"]["goal"], [3, 0, 33])
        self.assertIsNone(episode["last_location"]["target_id"])
        self.assertEqual(episode["last_location"]["bank"], "South")
        for broken in ("1,2,NaN,,,,,North,,", "0,0,88,,0,,,North,,", "0,0,88,,,,,North,1,"):
            report = analyze(io.StringIO(header + rows + at(3, 0, broken)))
            self.assertEqual(report["issues"]["invalid rows"], 1)

    def test_mixed_runs(self):
        with self.assertRaisesRegex(ValueError, "Multiple night seeds"):
            report(sample(0), sample(1).replace("19,", "20,"))


if __name__ == "__main__":
    unittest.main()
