"""Read-only checks of the delivered WAVs and project references. No playback."""
from array import array
from hashlib import sha256
from math import cos, log10
from statistics import median
import re
import sys
import unittest
import wave

from footfalls import HERE, OUT, RATE, SPECIES, TAU, encode, render

ROOT = HERE.parents[2]
STEMS = ROOT/"Assets/Art/Audio/Resources/DinosaurSteps"
TRACE = ROOT/"Builds/CrewPreview/GaitChecks/20261214-044400-829-UTC/states.txt"


def read(path,channels=1,frames=None):
    with wave.open(str(path),"rb") as w:
        assert w.getparams()[:3]==(channels,2,RATE)
        if frames:
            assert w.getnframes()==frames
        x = array("h",w.readframes(w.getnframes()))
    if sys.byteorder!="little":
        x.byteswap()
    return x


def bass(x):
    """Share of the first quarter second's power in 20–160 Hz using 4 Hz DFT bins."""
    window = x[:RATE//4]
    power = sum(v*v for v in window)
    bins = {}
    for hz in range(20,161,4):
        coeff = 2*cos(TAU*hz/RATE)
        a = b = 0
        for v in window:
            a,b = v+coeff*a-b,a
        bins[hz] = a*a + b*b - coeff*a*b
    return 2*sum(bins.values())/(len(window)*power),max(bins,key=bins.get)


class Footfalls(unittest.TestCase):
    def test_sources(self):
        directory = ROOT/"Assets/Prefabs/Prototype"
        for name,(mass,length,*_) in SPECIES.items():
            key = {"Raptor":"Small","Iguanodon":"Large"}.get(name,name)
            prefab, = directory.rglob(key+"Target.prefab")
            masses = re.findall(r"^  m_Mass: ([\d.]+)",prefab.read_text(),re.M)
            self.assertAlmostEqual(sum(map(float,masses)),mass,places=3)
            profile = ROOT/f"Assets/Data/Creatures/ScaleProfiles/{name}ScaleProfile.asset"
            self.assertIn(f"  bodyLength: {length}\n",profile.read_text())

    @unittest.skipUnless(TRACE.exists(),"Local gait trace unavailable. Frozen timings still render.")
    def test_cycles(self):
        rows = TRACE.read_text().splitlines()
        for name,params in SPECIES.items():
            for i,gait in enumerate(("Walk","Run")):
                row, = [r for r in rows if r.startswith("PASS ") and f" {name} expected=" in r
                        and "_"+gait+" " in r]
                self.assertEqual(float(row.split(" length=")[1].split()[0]),params[2+i])

    def test_pcm(self):
        fresh = render()
        self.assertEqual(len(fresh),25)
        hashes = set()
        for name,channels in fresh.items():
            path = (OUT if name=="dinosaur_comparison" else STEMS)/(name+".wav")
            digest = sha256(path.read_bytes()).digest()
            self.assertEqual(digest,sha256(encode(channels)).digest(),name)
            self.assertNotIn(digest,hashes)
            hashes.add(digest)
            count = len(channels)
            x = read(path,count,30*RATE if count==2 else RATE//2)
            for side in range(count):
                c = x[side::count]
                self.assertEqual((c[0],c[-1]),(0,0))
                self.assertLess(abs(sum(c)/len(c)),1)
                peak = 20*log10(max(map(abs,c))/32768)
                self.assertTrue(-17<peak<=-6,(name,peak))
                if count==2:
                    print("Preview",side+1,"peak",round(peak,2),"dBFS")
                    for start in range(0,len(c),60000):
                        self.assertGreater(max(map(abs,c[start:start+60000])),3000)

    def test_weight_and_contrast(self):
        crew = [bass(read(p))[0] for p in (ROOT/"Assets/Art/Audio/Resources/ForestSteps").glob("*.wav")]
        self.assertEqual(len(crew),36)
        print("Crew median bass share",round(100*median(crew),1),"%")
        groups = {55:[],300:[]}
        for name,params in SPECIES.items():
            stats = []
            for gait in ("walk","run"):
                takes = [read(STEMS/f"{name}_{gait}_{i}.wav") for i in (1,2)]
                bands = [bass(t) for t in takes]
                groups[params[0]].extend(hz for share,hz in bands)
                stats.append((median(v for v,h in bands),median(h for v,h in bands),
                              10*log10(sum(v*v for t in takes for v in t)/(2*len(takes[0])*32768**2))))
                self.assertGreater(min(v for v,h in bands),median(crew),name)
            print(name,[(round(100*v,1),h,round(db,2)) for v,h,db in stats])
            self.assertGreater(stats[1][2],stats[0][2])
        self.assertLess(median(groups[300]),median(groups[55]))


if __name__=="__main__":
    unittest.main()
