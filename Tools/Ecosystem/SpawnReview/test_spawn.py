"""Execute the host placement loop with synthetic physics in memory via PowerShell 7."""
from pathlib import Path
import shutil
import subprocess
import unittest

HERE = Path(__file__).resolve().parent
SOURCE = HERE.parents[2]/"Assets/Scripts/Prototype/PrototypeSessionManager.cs"


def trial(method):
    def change(old,new):
        nonlocal method
        if method.count(old)!=1:
            raise ValueError(f"Expected one occurrence of {old!r}")
        method=method.replace(old,new)
    change("void SpawnForest(", "void Relocate(")
    change("attempt<120", "attempt<120+offsets.Length")
    change("float x,z;\n                    if(member==0)", """float x,z;
                    bool rescue=attempt>=120;
                    if(rescue)
                    {
                        probes++;
                        var step=offsets[attempt-120];
                        x=home.x+step.x;
                        z=home.z+step.z;
                        if((home.z-70)*(z-70)<=0 ||
                            (member==0 && (Mathf.Abs(x)>118 || !(z>=3 && z<=55 || z>=85 && z<=134)))) continue;
                    }
                    else if(member==0)""")
    change("_nightRandom.Next(360)", "rescue ? (attempt-120)*137%360 : _nightRandom.Next(360)")
    change("if(!placed && member==0) SpawnTarget(prefab,fallback);", """if(!placed)
                {
                    if(member==0) { lostHomes++; skipped+=count-1; return; }
                    omitted++;
                }
                else if(attemptedRescue) recovered++;""")
    change("bool placed=false;", "bool placed=false, attemptedRescue=false;")
    change("probes++;", "attemptedRescue=true; probes++;")
    return method


def source():
    text = SOURCE.read_text(encoding="utf-8-sig")
    method = text[text.index("        private void SpawnForest("):text.index("        private void SpawnAdditionalHunts(")]
    assert method.count("SpawnTarget(") == 2 and "attempt<120" in method
    fixture = (HERE/"SpawnFixture.cs").read_text()
    return fixture.replace("// PRODUCTION",method+trial(method))


class SpawnReview(unittest.TestCase):
    def test_extracted_method(self):
        shell = shutil.which("pwsh")
        self.assertIsNotNone(shell,"PowerShell 7 required")
        run = subprocess.run([shell, "-NoProfile", "-NonInteractive", "-Command",
            """$ErrorActionPreference='Stop'
            Add-Type -TypeDefinition ([Console]::In.ReadToEnd())
            [SpawnFixture]::Run()"""], input=source(), text=True, capture_output=True,timeout=45)
        self.assertEqual(run.returncode,0,run.stderr+run.stdout)
        self.assertIn("PASS relocation",run.stdout)
        print(run.stdout.strip())


if __name__=="__main__":
    unittest.main()
