"""Descent range/heading probes using the serialized SouthTerrain and live source."""
import csv
import math
from pathlib import Path
import shutil
import subprocess
import unittest

from SpawnReview.review import terrain, ROOT
from test_escape_stride import SLOPES, OUTCROP_25, STEEP
from test_defensive_gaze import source

CASES = {
    "origin-1719103292": STEEP,
    "shelf180158199": (-125.315,1.673,55.057),
    "origin647226642": (-128.681,2.493,55.069),
    "origin726492957": (-133.054,4.002,55.060),
    "control24": SLOPES[24],
    "control25": SLOPES[25],
    "controlOutcrop": OUTCROP_25,
}


def case(name,point,trees):
    def values(numbers):
        return ",".join(str(n)+"f" for n in numbers)
    def vector(v):
        return "new Vector3("+values(v)+")"
    x,_,z=point
    local={}
    for i in range(math.floor(x)-3,math.floor(x)+4):
        for j in range(math.floor(z)-3,math.floor(z)+4):
            for a,u,v,det,up in terrain[i,j]:
                n=((u[1]*v[2]-u[2]*v[1])*up/-det,up,(u[0]*v[1]-u[1]*v[0])*up/-det)
                local[a,tuple(u),tuple(v)]="new Face("+",".join(map(vector,[a,u,v,n]))+")"
    trunks=["("+values(t)+")" for t in trees if math.hypot(t[0]-x,t[1]-z)<t[2]+3]
    return (f'Pose("{name}",{vector(point)},new List<Face>{{'+",\n".join(local.values())+
            "},new List<(float,float,float,float,float)>{"+",".join(trunks)+"});")


def program():
    from night_opportunities import trees
    host=source()
    def patch(old,new):
        nonlocal host
        assert host.count(old)==1,old
        host=host.replace(old,new)
    # Keep the original range check for a separate baseline below.
    patch("if (low.x!=occupiedX", "if (!ClawCanopy.Prototype.Maroon.Block(low,high,radius) && low.x!=occupiedX")
    patch("|| noGround ||","|| ClawCanopy.Prototype.Maroon.Missing(p) || noGround ||")
    tests=Path(__file__).with_name("Maroon.cs").read_text()
    return host+"\n"+tests.replace("// CASES","\n".join(case(k,p,trees) for k,p in CASES.items()))


class Descent(unittest.TestCase):
    def test_terrain(self):
        code=program()
        self.assertIn("DescentRange=.82f",code)
        cmd="""$ErrorActionPreference='Stop'
        Add-Type -TypeDefinition ([Console]::In.ReadToEnd()) -CompilerOptions '/nowarn:0649,0414'
        [ClawCanopy.Prototype.Maroon]::Run()"""
        def run(text):
            result=subprocess.run([shutil.which("pwsh"),"-NoProfile","-NonInteractive","-Command",cmd],
                                  input=text,text=True,capture_output=True,timeout=60)
            self.assertEqual(result.returncode,0,result.stdout+result.stderr[:1000])
            return result.stdout.splitlines()
        baseline=run(code.replace("new[]{.82f,1.64f,2.46f}","new[]{.82f}"))
        extended=run(code.replace("DescentRange=.82f","DescentRange=2.46f"))
        self.assertEqual(baseline,[r for r in extended if not r.startswith(("  1.64","  2.46"))])
        print("\n".join(extended))

    def test_archived_starts(self):
        for key,point in CASES.items():
            if key.startswith("control"):
                continue
            seed=key.removeprefix("origin").removeprefix("shelf")
            path=ROOT/"prototype-validation/nights"/seed/"night.csv"
            if not path.exists():
                continue
            with path.open(encoding="utf-8-sig") as f:
                self.assertTrue(any(r["id"]=="26" and r["alive"]=="True" and
                    r["species"]=="Compsognathus" and tuple(float(r[k]) for k in "xyz")==point
                    for r in csv.DictReader(f)),key)


if __name__=="__main__":
    unittest.main()
