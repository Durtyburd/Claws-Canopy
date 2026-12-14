"""Synthetic CSV controls. No engine or playback."""
import csv
from pathlib import Path
import re
import tempfile
import unittest

from verify_return_audio import verify


def trace():
    for i in range(150):
        # Four simulated seconds per real second. Cursor crosses loop end
        # and is quantized to 512 output frames.
        steps = i // 24
        yield dict(event="sample", frame=100+i, tick=i, phase="walk", real=i*.005,
                   dsp=i*.005, sim=i*.02, actor=3, local=True, driver=0, alive=True,
                   exposed=True, ship=False, jump=False, night=True, x=i*.08, z=0,
                   floor="Dirt route - Return road", surface="Dirt", played=steps,
                   clip="dirt_walk_01" if steps else "", playing=steps > 0,
                   ear=-2, view=True, paused=False, master=1, bed=4, running=True,
                   cursor=(94000 + (i*240//512)*512) % 96000, samples=96000,
                   hz=48000, block=512, buffers=4, outputHz=48000)


class ReturnAudioTests(unittest.TestCase):
    def observe(self, rows, marker="end", outcome="player-delivered"):
        source = Path(__file__).resolve().parents[3] / "Assets/Scripts/Prototype/PlayerReturnAudioCheck.cs"
        fields = re.search(r'WriteLine\("(event,frame,[^"]+)"', source.read_text()).group(1).split(",")
        self.assertEqual(fields, list(rows[0]))
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / "wildlife.txt").write_text("outcome=" + outcome + "\nerror=\n")
            with (root / "audio.csv").open("w", newline="") as f:
                writer = csv.DictWriter(f, fields)
                writer.writeheader()
                writer.writerows(rows)
                if marker:
                    f.write(f"{marker},{rows[-1]['frame']+1},0,finish,1\n")
            return verify(root)

    def test_accelerated_wrap_and_repeated_blocks(self):
        result = self.observe(list(trace()))
        self.assertFalse(result["gaps"])
        self.assertFalse(result["review"])
        self.assertEqual(result["starts"], {"walk": 6})
        self.assertEqual(result["advancing"], 2)
        self.assertEqual(result["seconds"]["sim"], 4 * result["seconds"]["real"])

    def test_dsp_stall_distinct_from_stuck_bed(self):
        result = self.observe([dict(r, cursor=0) for r in trace()])
        self.assertEqual(result["review"]["canopy cursor mismatch"], 2)
        result = self.observe([dict(r, dsp=0, cursor=0) for r in trace()])
        self.assertTrue(result["gaps"]["DSP clock lag or stall"])
        self.assertFalse(result["review"])

    def test_counter_and_source_gaps(self):
        rows = list(trace())
        rows[24].update(playing=False, surface="Leaves")
        rows[30].update(played=0, ear=0, view=False, bed=0, running=False, paused=True)
        del rows[58]
        result = self.observe(rows)
        for label in ("step counter discontinuity", "frame discontinuity", "canopy unavailable",
                      "request without observed active source", "local listener unavailable",
                      "paused or muted", "source, listener or format changed"):
            self.assertTrue(result["gaps"][label])
        self.assertTrue(result["review"]["clip and support differ"])

    def test_seated_starts_and_idle_tails(self):
        rows = list(trace())
        rows[24].update(driver=1, phase="drive", exposed=False)
        rows[25].update(phase="wait", playing=True)
        rows[48].update(phase="wait")
        result = self.observe(rows)
        self.assertEqual(result["review"]["start while gated or relocated"], 1)
        self.assertEqual(result["review"]["start in expected idle phase"], 1)
        self.assertEqual(result["starts"]["wait"], 1)

    def test_missing_steps_and_unknown_surface(self):
        rows = [dict(r, played=0, playing=False, clip="") for r in trace()]
        self.assertTrue(self.observe(rows)["review"]["four mapped metres without start"])
        self.assertFalse(self.observe([dict(r, surface="Unknown") for r in rows])["review"])

    def test_exit_does_not_count_as_a_walk(self):
        rows = list(trace())
        rows[23].update(driver=1, exposed=False, phase="brake", x=-1)
        rows[24].update(phase="land")
        result = self.observe(rows)
        self.assertEqual(result["seated"], 1)
        self.assertEqual(result["exits"], [dict(frame=124, tick=24, metres=2.92)])
        self.assertEqual(result["review"]["start while gated or relocated"], 1)
        self.assertTrue(all(walk["metres"] < 10.1 for walk in result["walks"]))

    def test_adverse_and_truncated(self):
        for marker in ("end", "error", ""):
            result = self.observe(list(trace())[:31], marker, "operator-down")
            self.assertEqual(result["outcome"], "operator-down")
            self.assertEqual(result["starts"]["walk"], 1)
            self.assertEqual(result["gaps"]["no clean observer end"], int(marker != "end"))
            self.assertTrue(result["gaps"]["no usable canopy interval"])


if __name__ == "__main__":
    unittest.main()
