"""Compare four in-memory Compy steering variants. No Unity assets are written."""
import csv
from collections import Counter
from pathlib import Path
import shutil
import subprocess
import unittest

from test_maroon import case, program
from night_opportunities import trees

STARTS = {
    "29": (128.758224,4.288677,54.8303452),  # frame 33339
    "28": (129.587173,4.47134161,54.89778), # frame 50324
}
# XZ from both seed 180158199 compys.csv captures up to first steep support.
# First seven (#29) and three (#28) stationary frames included.
ROUTES = {
    "29": [(128.758224,54.8303452)]*7 + [
        (128.758347,54.8317261),(128.758453,54.83471),(128.758392,54.8393),
        (128.758011,54.84547),(128.757126,54.8532066),(128.755585,54.8624649),
        (128.753235,54.8732),(128.749939,54.88534),(128.745514,54.8988266),
        (128.739868,54.9135246),(128.7329,54.92924),(128.725861,54.94316),
        (128.718918,54.9553146)],
    "28": [(129.587173,54.89778)]*3 + [
        (129.58725,54.8989563),(129.58757,54.9017143),(129.588318,54.90603),
        (129.589615,54.91186),(129.591629,54.9191628),(129.594528,54.92787),
        (129.598434,54.9379158),(129.6035,54.9492073),(129.609863,54.96165)],
}
FIELDS = "name checked fine fps side yaw outcome first last maxZ dist gain path rays overlaps holds changes maxError".split()


def experiment(turn_guard=False):
    src = program()
    src = src[:src.index("            var n=At(start).n;")]
    tests = Path(__file__).with_name("EdgeTurns.cs").read_text()
    src += tests.replace("// CASES","\n".join(case(k,p,trees) for k,p in STARTS.items()))
    def patch(old,new):
        nonlocal src
        assert src.count(old)==1,old
        src=src.replace(old,new)
    if not turn_guard:
        # Preserve the four historical alternatives as negative controls.
        patch('bool checkTurn = _species=="Compsognathus";','bool checkTurn = false;')
    else:
        patch("foreach(bool check in new[]{false,true})","foreach(bool check in new[]{false})")
        patch("foreach(bool fine in new[]{false,true})","foreach(bool fine in new[]{false})")
    # Only the synthetic Compy is stepped. Keep the production steering clock,
    # avoidance bearings, needs stall timer, and controller integration.
    patch("Choose(Activity.Roam,goal,15);","Choose(Activity.Drink,goal,15);")
    patch("internal void StageRoam(", "internal void Redirect(Vector3 p)=>Choose(Activity.Drink,p,15); internal void StageRoam(")
    patch("bool nearWater=ForestHabitat.RequiresCheckedHeading(Feet);",
          "bool nearWater=Maroon.checkedTurn || ForestHabitat.RequiresCheckedHeading(Feet);")
    patch("climbing ? .05f : Mathf.Min(radius,.8f)", "(climbing || Maroon.precise) ? .05f : Mathf.Min(radius,.8f)")
    patch("Margin(low,high,r)<=0", "(Physics.groundPoint==Support && Margin(low,high,r)<=0)")
    arrays=""
    for k,route in ROUTES.items():
        points=",".join(f"new Vector3({x}f,0,{z}f)" for x,z in route)
        arrays+=f"static readonly Vector3[] Route{k}=new[]{{{points}}};\n"
    patch("public static bool precise,",arrays+"public static bool precise,")
    cmd="""$ErrorActionPreference='Stop'
    Add-Type -TypeDefinition ([Console]::In.ReadToEnd()) -CompilerOptions '/nowarn:0649,0414'
    [ClawCanopy.Prototype.Maroon]::Run()"""
    result=subprocess.run([shutil.which("pwsh"),"-NoProfile","-NonInteractive","-Command",cmd],
                          input=src,text=True,capture_output=True,timeout=60)
    if result.returncode:
        raise RuntimeError(result.stderr[:1200])
    return list(csv.DictReader(result.stdout.splitlines(),fieldnames=FIELDS))


class EdgeTurns(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.data=experiment()

    def test_approaches(self):
        for k,route in ROUTES.items():
            case_rows=[r for r in self.data if r["name"]==k and r["fps"]=="50"
                       and r["side"]=="1" and "." in r["yaw"]]
            self.assertEqual(len(case_rows),4)
            for r in case_rows:
                if r["checked"]=="False":
                    self.assertEqual(r["outcome"],"edge")
                    self.assertEqual(int(r["last"]),len(route)-1)
                    self.assertLess(float(r["maxError"]),.001)
                elif k=="29":
                    self.assertEqual(r["outcome"],"reset")
                    self.assertLess(float(r["gain"]),.5)
                else:
                    self.assertEqual(r["outcome"],"displaced")
                    self.assertLess(float(r["gain"]),0)

    def test_actual_step_guard(self):
        guarded=experiment(turn_guard=True)
        slopes=[r for r in guarded if r["name"] in STARTS]
        self.assertEqual(len(slopes),208)
        self.assertFalse(any(r["outcome"]=="edge" for r in slopes))
        self.assertGreaterEqual(sum(r["outcome"]=="displaced" for r in slopes),192)
        flat=[r for r in guarded if r["name"] not in STARTS]
        self.assertEqual(len(flat),12)
        original={(r["name"],r["fps"]):r for r in self.data
                  if r["checked"]==r["fine"]=="False" and r["name"] not in STARTS}
        for r in flat:
            before=original[r["name"],r["fps"]]
            for field in ("outcome","first","last","dist","path"):
                self.assertEqual(before[field],r[field])

    def test_spacing(self):
        for checked in ("False","True"):
            normal,fine=([r for r in self.data if r["fine"]==flag and r["checked"]==checked
                          and r["name"] in STARTS] for flag in ("False","True"))
            self.assertEqual(len(normal),208)
            self.assertEqual(len(fine),208)
            self.assertEqual(Counter(r["outcome"] for r in normal)["edge"],80 if checked=="False" else 0)
            for a,b in zip(normal,fine):
                self.assertEqual([a[k] for k in ("name","fps","side","yaw","outcome")],
                                 [b[k] for k in ("name","fps","side","yaw","outcome")])
                # A different rejected bearing can alter the path before a reset.
                if a["outcome"]!="reset":
                    self.assertEqual(a["gain"],b["gain"])
            self.assertGreater(sum(int(r["rays"]) for r in fine),sum(int(r["rays"]) for r in normal))

    def test_turn_controls(self):
        controls=[r for r in self.data if r["name"] not in STARTS]
        self.assertEqual(len(controls),48)
        for r in controls:
            if r["name"]=="flip" and r["checked"]=="True":
                self.assertEqual(r["outcome"],"timeout")
                self.assertEqual(float(r["path"]),0)
            else:
                self.assertEqual(r["outcome"],"displaced")
                if r["name"]=="straight":
                    self.assertEqual(int(r["first"]),0)


if __name__=="__main__":
    unittest.main()
