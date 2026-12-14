"""Check published study WAVs against a fresh in-memory render without playback."""

from array import array
import hashlib
import math
import sys
import unittest
import wave

from steps import OUT, encode, render
from dirt import render_dirt


def clip_path(name):
    directory = OUT if name.endswith("_comparison") else (
        OUT.parents[3] / "Assets/Art/Audio/Resources/ForestSteps")
    return directory / (name + ".wav")


class FootstepTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.clips = render()

    def test_files(self):
        names = {f"{s}_{g}_{i:02}" for s in ("leaves", "timber")
                 for g in ("walk", "sprint", "crouch") for i in range(1, 5)}
        names.add("footstep_comparison")
        self.assertEqual(set(self.clips), names)
        digests = set()
        for name in sorted(names):
            path = clip_path(name)
            digest = hashlib.sha256(path.read_bytes()).digest()
            self.assertEqual(digest, hashlib.sha256(encode(self.clips[name])).digest(), name)
            self.assertNotIn(digest, digests)
            digests.add(digest)
            stereo = name == "footstep_comparison"
            channels = 2 if stereo else 1
            with wave.open(str(path), "rb") as w:
                self.assertEqual(w.getparams()[:4], (channels, 2, 24000, 576000 if stereo else 13200))
                pcm = array("h", w.readframes(w.getnframes()))
            if sys.byteorder != "little":
                pcm.byteswap()
            for i in range(channels):
                x = pcm[i::channels]
                self.assertEqual((x[0], x[-1]), (0, 0))
                self.assertLess(abs(sum(x)/len(x)), 1)
                peak = 20*math.log10(max(map(abs, x))/32768)
                self.assertTrue(-21 < peak <= -6, name)
                if stereo:
                    print("Comparison channel", i+1, "peak", round(peak, 2), "dBFS")
                    for start in range(0, len(x), 4*24000):
                        self.assertGreater(max(map(abs, x[start:start+4*24000])), 1500)

    def test_levels_and_surface_detail(self):
        ranges = {"leaves": [], "timber": []}
        for surface in ranges:
            previous = -math.inf
            for gait in ("crouch", "walk", "sprint"):
                levels = []
                for i in range(1, 5):
                    x = self.clips[f"{surface}_{gait}_{i:02}"][0]
                    energy = sum(v*v for v in x)
                    levels.append(10*math.log10(energy/len(x)))
                    # Relative first-difference energy tracks the fast leaf transients.
                    ranges[surface].append(sum((a-b)**2 for a,b in zip(x, x[1:]))/energy)
                self.assertGreater(min(levels), previous)
                previous = max(levels)
                print(surface, gait, "RMS", round(min(levels), 2), "to", round(previous, 2))
        self.assertGreater(min(ranges["leaves"]), 3*max(ranges["timber"]))

    def test_dirt(self):
        def energy(x):
            return sum(v*v for v in x)

        def texture(x):
            return sum((a-b)**2 for a,b in zip(x,x[1:])) / energy(x)

        changes = []
        for name, channels in render_dirt().items():
            self.assertTrue(clip_path(name).read_bytes() == encode(channels), name)
            road = channels[0]
            self.assertLess(max(map(abs, road)), .5)
            self.assertEqual((road[0],road[-1]), (0,0))
            if name == "dirt_comparison":
                continue
            leaves = self.clips[name.replace("dirt_", "leaves_")][0]
            self.assertLess(texture(road), texture(leaves))
            changes.append(10*math.log10(energy(road)/energy(leaves)))
        self.assertEqual(len(changes), 12)
        self.assertLess(max(changes), -2)
        print("Road vs leaves dB", round(min(changes),2), "to", round(max(changes),2))


if __name__ == "__main__":
    unittest.main()
