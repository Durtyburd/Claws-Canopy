"""Run the production forest fog math and host cover decisions over a flat floor."""
import shutil
import subprocess
import unittest

from test_defensive_gaze import SCRIPTS, source


def shelter_source():
    fog = (SCRIPTS / "Prototype/ForestFog.cs").read_text(encoding="utf-8-sig")
    # Import only the CPU visibility class. Keep the renderer and Unity out of
    # this run and leave synthetic overrides available to the other fixtures.
    fog = fog[fog.index("namespace ClawCanopy.Prototype"):fog.index("    /// <summary>One local camera")]
    fog = fog.replace("class ForestFog", "class ActualFog") + "}\n"
    host = source().replace("ForestFog.Transmission(", "ActualFog.Transmission(")
    host = host.replace("ForestFog.TryShelter(", "ActualFog.TryShelter(")
    return host + "\n" + fog + """
namespace UnityEngine
{
    public record struct Vector4(float x,float y,float z,float w)
    {
        public static explicit operator Vector3(Vector4 v)=>new Vector3(v.x,v.y,v.z);
    }
    public partial class Mathf { public static float Exp(float x)=>MathF.Exp(x); }
}
namespace ClawCanopy.Prototype
{
    public static partial class GazeTests
    {
        public static void RealFog()
        {
            int runs=0;
            foreach (int fps in new[]{15,30,60,120})
            foreach (string species in new[]{Compy,"Pachycephalosaurus","Raptor","Iguanodon",Para,"TRex"})
            {
                Time.deltaTime=1f/fps;
                var a=Leader(species,15);
                var start=new Vector3(-109,0,101);
                a.transform.position=start;
                person.transform.position=start-Vector3.forward*15;
                person.LookDirection=Vector3.forward*(-1);
                a.transform.rotation=Quaternion.Euler(0,180,0);
                var eye=person.ViewPosition;
                float before=ActualFog.Transmission(eye,start+Vector3.up*a.SightHeight);
                Check(before>.35f,"expected initial sight");
                a.Tick();
                Check(a.Mode=="FogApproach" && a.TreeGoal.HasValue,species+" did not select fog");
                while(!a.FogHiding && Time.time<9) a.Tick();
                float after=ActualFog.Transmission(eye,a.transform.position+Vector3.up*a.SightHeight);
                Check(a.FogHiding && after<=.35f && !a.TreeHiding && a.Concealing,
                    $"{species} did not reach shelter, mode={a.Mode} transmission={after}");
                Advance(a,.45f);
                Check(a.FogHiding && person.impacts==0,species+" lost shelter after perception");
                if (runs++==0) Console.WriteLine($"Transmission {before:F4} -> {after:F4}");
                Advance(a,4);
                Check(!a.FogHiding && !a.TreeGoal.HasValue,species+" unbounded shelter");
            }
            // Isolate shelter from Rex close pursuit using the existing non-exposed
            // player stub. Real bank math, synthetic unblocked support and motor.
            Time.deltaTime=1f/60;
            foreach(string species in new[]{"Iguanodon","TRex"})
            {
                var a=Leader(species,7);
                person.EyeHeight=1.65f;
                person.transform.position=new Vector3(-105,.8261f,94);
                var eye=person.ViewPosition;
                var start=new Vector3(-105,.6f,100.8f);
                a.motor.skinWidth=.05f;
                Physics.groundPoint=p=>new Vector3(p.x,.55f,p.z);
                a.transform.position=start;
                a.transform.rotation=Quaternion.LookRotation(Vector3.forward*(-1));
                Check(ActualFog.TryShelter(start,eye,a.motor,1.2f,out var oldGoal) &&
                      MathF.Abs((oldGoal-start).magnitude-3.5f)<.001f,"legacy fog control");
                float exposed=ActualFog.Transmission(eye,oldGoal+Vector3.up*a.SightHeight);
                Check(exposed>.35f,"old route already screens "+species);
                a.Tick();
                Check(a.Mode=="FogApproach" && a.TreeGoal.HasValue &&
                      MathF.Abs((a.TreeGoal.Value-start).magnitude-4.5f)<.001f,"wrong fog route "+species);
                while(!a.FogHiding && Time.time<9) a.Tick();
                float hidden=ActualFog.Transmission(eye,a.transform.position+Vector3.up*a.SightHeight);
                Check(a.FogHiding && hidden<=.35f,"arrival exposed "+species);
                Advance(a,.45f);
                Check(a.FogHiding,"failed revalidation "+species);
                Physics.groundPoint=null;
                Console.WriteLine($"{species} 4.5m fog route {exposed:F4} -> {hidden:F4}");
            }
            Console.WriteLine($"PASS {runs} production fog trials + 2 boundary cases");
        }
    }
}
"""


class Shelter(unittest.TestCase):
    def test_visibility_and_shelter(self):
        shell = shutil.which("pwsh")
        if not shell:
            self.skipTest("PowerShell 7 required for C# host fixture")
        cmd = """$ErrorActionPreference='Stop'
        Add-Type -TypeDefinition ([Console]::In.ReadToEnd()) -CompilerOptions '/nowarn:0649,0414'
        [ClawCanopy.Prototype.GazeTests]::RealFog()"""
        result = subprocess.run([shell, "-NoProfile", "-NonInteractive", "-Command", cmd],
                                input=shelter_source(), capture_output=True, encoding="utf-8", timeout=60)
        self.assertEqual(result.returncode, 0, result.stderr + result.stdout)
        self.assertIn("PASS 24 production fog trials", result.stdout)
        print(result.stdout.strip())
