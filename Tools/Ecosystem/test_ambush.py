"""Run actual server encounter decisions with flat ground and a simulated crew victim."""
import shutil
import subprocess
import unittest
from test_defensive_gaze import source


class Ambush(unittest.TestCase):
    def test_turn_or_grab(self):
        code = source().replace("ExposedOnFoot=>false", "ExposedOnFoot=>IsAlive")
        code = code.replace("LethalImpact(float damage)=>false", "LethalImpact(float damage)=>damage>=100")
        code = code.replace("actor,double until)=>false", "actor,double until)=>true")
        code += """
namespace ClawCanopy.Prototype {
 public static partial class GazeTests {
  public static void Rear() {
   foreach(int rate in new[]{15,30,60,120}) {
    Time.deltaTime=1f/rate;
    foreach(string scenario in new[]{"turn","miss","wall","leave"}) {
     var a=Spawn("Iguanodon");
     person.transform.position=a.transform.position+Vector3.forward*2.4f;
     person.LookDirection=Vector3.forward;
     Advance(a,.8f);
     Check(a.Mode=="RearWarning" && person.impacts==0,"silent reaction window");
     if(scenario=="turn") person.LookDirection=Vector3.forward*(-1f);
     if(scenario=="wall") Physics.Wall=true;
     if(scenario=="leave") person.transform.position+=Vector3.forward*4;
     Advance(a,.8f);
     Check(person.impacts==0,scenario+" premature contact");
     Advance(a,.5f);
     if(scenario=="miss")
      Check(person.damage==150 && person.impacts==1 && a.attacks==1,"one grab");
     else Check(person.impacts==0 && a.attacks==0,scenario+" should escape");
    }
   }
  }
 }
}"""
        result = subprocess.run([shutil.which("pwsh"), "-NoProfile", "-NonInteractive", "-Command",
            "$ErrorActionPreference='Stop'; Add-Type -TypeDefinition ([Console]::In.ReadToEnd()); [ClawCanopy.Prototype.GazeTests]::Rear()"],
            input=code, capture_output=True, encoding="utf-8", timeout=60)
        self.assertEqual(result.returncode, 0, result.stderr[:1200])


if __name__ == "__main__":
    unittest.main()
