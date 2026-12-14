"""In-memory replay of the perf coroutine. Fake timestamps test aggregation, not CPU speed."""
import csv
import io
import shutil
import subprocess
import unittest

from test_defensive_gaze import SCRIPTS
from test_maroon import program


def fixture():
    source = program()
    pos = source.index("class ForestHabitat")
    source = "#define UNITY_STANDALONE_WIN\n" + source[:pos].replace(
        "#if UNITY_STANDALONE_WIN", "#if false") + source[pos:]
    script = (SCRIPTS / "Prototype/MaroonCheck.cs").read_text()
    methods = script[script.index("        private const int Warm="):script.index("        private IEnumerator TrialCases")]
    methods = methods.replace("new StreamWriter(csv,false)", "new StringWriter(buffer)")
    methods = methods.replace("System.Diagnostics.Stopwatch", "Clock")
    methods = methods.replace("Physics.SyncTransforms();", "")
    # Grounding and collision are modelled by the synthetic motor and terrain.
    # No local network, Unity controller contact flags or engine time.
    source = source.replace("public Quaternion rotation;", """public Quaternion rotation;
        public void SetPositionAndRotation(Vector3 p,Quaternion q) { position=p; rotation=q; }""")
    source = source.replace("public bool enabled = true;", "public bool detectCollisions=true; public bool enabled = true;")
    source = source.replace("public static Vector3 forward =>", "public static Vector3 back=>forward*(-1); public static Vector3 forward =>")
    source = source.replace("class NetworkServer {", "class NetworkServer { public static bool listen=false;")
    begin = source.index("            foreach(float range in new[]{.82f,1.64f,2.46f})")
    end = source.index("        public static void Run()", begin)
    harness = """
            if(name.StartsWith("shelf")) new MaroonCheck().Execute(start);
        }
    """
    stub = """
    static class WildlifeContactRecorder
    {
        public static void Move(CharacterController motor,Vector3 v,Vector3? heading)=>motor.Move(v);
    }
    class MaroonCheck
    {
        public static Wildlife TrialActor;
        public static int Rays,Overlaps;
        static class Clock
        {
            public static long Frequency=1000000;
            static long calls;
            public static long GetTimestamp()
            {
                long i=calls++/2;
                return calls%2==1 ? 0 : i<520 ? 999999 : 1+i;
            }
        }
        bool _perf=true,_trial=true;
        string _trace="sample.txt";
        CharacterController _motor;
        int _failures,_landed,_observed;
        float _minUp=.788f,_water=-.62f;
        const float Extended=1.64f;
        (int seed,Vector3 feet)[] Poses=new (int,Vector3)[2];
        System.Text.StringBuilder buffer=new();
        void Log(string s)=>Console.WriteLine(s);
        void Require(bool ok,string why) { if(!ok) throw new Exception(why); }
        bool Origin(Vector3 p,out int hit) { hit=0; return Physics.normalAt(p).y<_minUp; }
        bool _ground(Vector3 p,Transform t,out RaycastHit hit,bool steep,float lift)
        {
            hit=new RaycastHit { point=Physics.groundPoint(p),normal=Physics.normalAt(p) };
            return true;
        }
        bool _room(Vector3 p,float r,Transform t,CharacterController m)=>true;
        public void Execute(Vector3 start)
        {
            Poses[1]=(180158199,start);
            Wildlife.BeginNight(19);
            PrototypePlayer.Active.Add(new PrototypePlayer());
            var actor=new PrototypeHuntTarget(false,start.x,.1f,"Compsognathus",26,1,.11f,.43246284f);
            var token=new PrototypeHuntTarget(false,start.x,.1f,"Compsognathus",27).animal;
            token.Remove();
            _motor=actor.motor;
            Time.deltaTime=.02f;
            var job=Performance(actor.animal,token);
            while(job.MoveNext()) { Time.time+=Time.deltaTime; Time.frameCount++; }
            Require(_failures==0 && _landed==22 && _observed==Expected && TrialActor==null,"outcomes");
            Console.WriteLine("CSV");
            Console.Write(buffer.ToString());
            Console.WriteLine("END");
        }
    """
    source = source[:begin] + harness + source[end:]
    source = source.replace("using System;", "using System;\nusing System.IO;\nusing System.Collections;", 1)
    return source + "\nnamespace ClawCanopy.Prototype {" + stub + methods + "}}"


class Performance(unittest.TestCase):
    def test_paired_replay(self):
        cmd = """$ErrorActionPreference='Stop'
        Add-Type -TypeDefinition ([Console]::In.ReadToEnd()) -CompilerOptions '/nowarn:0649,0414'
        [ClawCanopy.Prototype.Maroon]::Run()"""
        result = subprocess.run([shutil.which("pwsh"), "-NoProfile", "-NonInteractive", "-Command", cmd],
                                input=fixture(), text=True, capture_output=True, timeout=60)
        self.assertEqual(result.returncode, 0, result.stderr[:1200]+result.stdout[:400])
        report, rows = result.stdout.split("\nCSV\n")
        self.assertEqual(report.count("PASS pair="), 44)
        ticks = list(csv.DictReader(io.StringIO(rows.split("\nEND\n")[0])))
        self.assertEqual(len(ticks), 44*130)
        for index, tick in enumerate(ticks):
            pair, frame = divmod(index, 260)
            order, i = divmod(frame, 130)
            arm = (pair+order)%2
            self.assertEqual([tick[k] for k in ("pair","warmup","order","arm","tick")],
                             list(map(str,[pair,pair<2,order,arm,i])))
            if i == 0:
                self.assertEqual(tick["phase"], "search")
                self.assertEqual((int(tick["rays"]),int(tick["overlaps"])),
                                 (163,153) if arm else (132,122))
            if i == 129:
                self.assertEqual(int(tick["steps"]), 27*arm)
        for count in (1,2,4,8):
            for arm in (0,1):
                label = "measured" if count == 1 else "simulatedEstimate"
                prefix = f"{label} arm={arm} actors={count} phase=search "
                line = next(s for s in report.splitlines() if s.startswith(prefix))
                values = [float(t["elapsedUs"]) for t in ticks if t["warmup"]=="False"
                          and int(t["arm"])==arm and t["tick"]=="0"]
                sums = sorted(sum(values[j:j+count]) for j in range(21-count))
                self.assertIn(f"n={len(sums)} p95Us={sums[(95*len(sums)-1)//100]:.3f} maxUs={max(sums):.3f}",line)


if __name__=="__main__":
    unittest.main()
