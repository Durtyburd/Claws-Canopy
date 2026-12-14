"""Run extracted visibility, footstep, sight and host reactions without a game."""
from pathlib import Path
import subprocess
import shutil
import unittest
from test_defensive_gaze import source, SCRIPTS


def matrix():
    player = (SCRIPTS/"Prototype/PrototypePlayer.cs").read_text(encoding="utf-8-sig")
    hearing = player.split("internal float FootstepReach",1)[1].split("\n        }",1)[0]
    visibility = player.split("public float Visibility =>",1)[1].split(";",1)[0]
    host = source().replace("ExposedOnFoot=>false","ExposedOnFoot=>IsAlive")
    hook = 'if (!Wall && !(HiddenFrom?.Invoke(eye) ?? false)) return 0;'
    assert host.count(hook)==1
    host = host.replace(hook, """if (SightPanel(eye,d,range)) { hits[0]=new RaycastHit { collider=Ground }; return 1; }
            """+hook)
    host += (Path(__file__).with_name("NightSightTests.cs")).read_text().replace(
        "// HEARING", "internal float ActualReach"+hearing+"\n        }").replace(
        "// VISIBILITY", "internal float ActualVisibility =>"+visibility+";")
    return host


class NightSight(unittest.TestCase):
    def test_matrix(self):
        shell=shutil.which("pwsh")
        self.assertIsNotNone(shell)
        script="""$ErrorActionPreference='Stop'
        Add-Type -TypeDefinition ([Console]::In.ReadToEnd()) -CompilerOptions '/nowarn:0649,0414'
        [ClawCanopy.Prototype.GazeTests]::NightSight()"""
        result=subprocess.run([shell,"-NoProfile","-NonInteractive","-Command",script],
                              input=matrix(),text=True,capture_output=True,timeout=60)
        self.assertEqual(result.returncode,0,result.stderr+result.stdout)
        self.assertIn("PASS night",result.stdout)
        print(result.stdout.strip())


if __name__=="__main__":
    unittest.main()
