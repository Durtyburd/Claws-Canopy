"""Windows dev probe and paired CSV checks on synthetic actors and saved terrain."""
import shutil
import subprocess
import unittest
import contextlib
import io
import re
import tempfile
from pathlib import Path
from compare_maroon import compare
from test_defensive_gaze import SCRIPTS
from test_maroon_perf import fixture


def cohort():
    src = fixture().replace("new MaroonCheck().Execute(start);", "WildlifeCheck.Replay(start);")
    src = src.replace("Wildlife Animal=>animal;", "public Wildlife Animal=>animal;")
    src = src.replace("T GetComponent<T>() where T:class => null;",
                      "public T GetComponent<T>() where T:class => (motor as T) ?? (cargo as T);")
    src = src.replace("public Quaternion rotation;", "public Vector3 eulerAngles; public Quaternion rotation;")
    src = src.replace("public const bool isDebugBuild", "public static void Log(string s) {} public const bool isDebugBuild")
    src = src.replace("public static bool active=>true;", "public static bool active=false;")
    check = (SCRIPTS/"Prototype/WildlifeCheck.cs").read_text()
    mode = check[check.index("        internal static int? ObservationSeed"):check.index("#endif", check.index("internal static int? ObservationSeed"))]
    series = check[check.index("        private sealed class CohortSeries"):check.index("#endif",check.index("private sealed class CohortSeries"))]
    series = series.replace("new StreamWriter(", "Sink(").replace("File.WriteAllText(", "Save(")
    return src + """
namespace ClawCanopy.Prototype
{
    static class NetworkClient { public static bool active=false; }
    static class WildlifeCheck
    {
        static Dictionary<string,StringWriter> files=new();
        static StringWriter Sink(string path,bool append)=>files[path]=new StringWriter();
        static void Save(string path,string summary)=>Sink(path,false).Write(summary);
        static void Check(bool ok,string why) { if(!ok) throw new InvalidOperationException(why); }
        static void Reject(Action action)
        {
            try { action(); }
            catch(InvalidOperationException) { return; }
            throw new Exception("accepted invalid request");
        }
        public static void Replay(Vector3 start)
        {
            string b="-cs-maroon-baseline",t="-cs-maroon-cohort";
            string[] Cmd(params string[] flags)
            {
                var values=new List<string>{"-csdev","-cs-wildlife-check","-cs-wildlife-night"};
                values.AddRange(flags);
                return values.ToArray();
            }
            Check(CohortArm(Cmd())==null,"ordinary night");
            Reject(()=>CohortArm(Cmd(b,t)));
            Reject(()=>CohortArm(Cmd(t,t)));
            Reject(()=>CohortArm(Cmd(b,"-cs-paired")));
            Reject(()=>CohortArm(Cmd(t,"-cs-maroon-perf")));
            Reject(()=>CohortArm(new[]{b}));
            PrototypePlayer.Active.Add(new PrototypePlayer());
            foreach(bool extended in new[]{false,true})
            {
                _cohortStarted=false;
                NetworkServer.listen=true;
                var args=Cmd(extended?t:b);
                Check(CohortArm(args)==extended && !NetworkServer.listen,"mode or listener");
                Reject(()=>CohortArm(args));
                Wildlife.BeginNight(180158199);
                Time.deltaTime=.02f;
                var actors=new PrototypeHuntTarget[4];
                for(int j=0;j<actors.Length;j++)
                {
                    var a=actors[j]=new PrototypeHuntTarget(false,start.x,.1f,j==3?"Raptor":"Compsognathus",
                        (uint)(26+j),1,.11f,.43246284f);
                    a.isServer=true;
                    a.transform.position=start;
                    a.transform.rotation=Quaternion.LookRotation(Vector3.back);
                    a.animal.StageRoam(start+Vector3.forward*5,1,true);
                }
                var other=actors[3].animal;
                Reject(()=>other.SetNightProbe(new Wildlife.CohortProbe(true)));
                using(var series=new CohortSeries("probe",extended))
                {
                    series.Attach(actors);
                    Check(other.NightProbe==null,"non-Compy enrolled");
                    series.Start();
                    series.Collect();
                    for(int i=0;i<130;i++)
                    {
                        Time.frameCount++;
                        Time.time+=Time.deltaTime;
                        if(i==53) actors[2].animal.StageStepRest();
                        foreach(var a in actors)
                        {
                            a.Step(.02f);
                            Check(Wildlife.QueryScope==null,"scope leaked");
                        }
                        if(i==0)
                        {
                            foreach(var a in actors)
                            {
                                var probe=a.animal.NightProbe;
                                if(probe==null) continue;
                                Check(probe.tick.rays==(extended?163:132) && probe.tick.overlaps==(extended?153:122),
                                      "cross-actor counter leakage");
                            }
                        }
                        if(i==53 && extended)
                            Check(actors[2].animal.NightProbe.tick.cancels==1 && actors[2].animal.TrialCredit==0,
                                  "interrupt outside Move");
                        series.Collect();
                    }
                    Time.frameCount++;
                    series.Complete(2.62f);
                }
                foreach(var a in actors) Check(a.animal.NightProbe==null,"probe leaked");
                Check(actors[0].animal.TrialSteps==(extended?27:0) && actors[1].animal.TrialSteps==(extended?27:0)
                    && actors[2].animal.TrialSteps==(extended?4:0) && other.TrialSteps==0,"cohort eligibility");
                Check(MaroonCheck.TrialActor==null && MaroonCheck.Rays==0 && MaroonCheck.Overlaps==0,"legacy counters");
                foreach(var file in files)
                {
                    Console.WriteLine("BEGIN "+Path.GetFileName(file.Key));
                    Console.WriteLine(file.Value.ToString().Trim());
                    Console.WriteLine("END");
                }
            }
        }
    """ + mode + series + "}}"


class Cohort(unittest.TestCase):
    def test_scoping(self):
        cmd = """$ErrorActionPreference='Stop'
        Add-Type -TypeDefinition ([Console]::In.ReadToEnd()) -CompilerOptions '/nowarn:0649,0414'
        [ClawCanopy.Prototype.Maroon]::Run()"""
        r = subprocess.run([shutil.which("pwsh"),"-NoProfile","-NonInteractive","-Command",cmd],
                           input=cohort(),text=True,capture_output=True,timeout=60)
        self.assertEqual(r.returncode,0,r.stderr[:1100])
        self.assertEqual(r.stdout.count("BEGIN compys.csv"),2)
        self.assertEqual(r.stdout.count("observedFrames=130"),2)
        with tempfile.TemporaryDirectory() as temp, contextlib.redirect_stdout(io.StringIO()):
            dirs=[Path(temp)/arm for arm in ("baseline","trial")]
            for d in dirs:
                d.mkdir()
            outputs=re.findall(r"BEGIN (\S+)\n(.*?)\nEND\n",r.stdout,re.S)
            self.assertEqual(len(outputs),8)
            for i,(name,data) in enumerate(outputs):
                (dirs[i//4]/name).write_text(data+"\n",encoding="utf-8")
            compare(*dirs)
            # A baseline must not silently pass as a guarded trial.
            with self.assertRaisesRegex(ValueError,"guard never evaluated"):
                compare(dirs[0],dirs[0],turn=True)
            log=dirs[0]/"compys.csv"
            raw=log.read_text()
            lines=raw.splitlines()
            self.assertTrue(lines[0].endswith("turnChecks,turnStops"))
            index=next(i for i,row in enumerate(lines[1:],1) if int(row.split(",")[4])>0)
            base=lines[index].rsplit(",",2)[0]
            lines[index]=base+",1,2"
            log.write_text("\n".join(lines)+"\n")
            with self.assertRaisesRegex(ValueError,"unexpected turn check"):
                compare(*dirs)
            lines[index]=base+",1,1"
            log.write_text("\n".join(lines)+"\n")
            with self.assertRaisesRegex(ValueError,"unexpected turn check"):
                compare(*dirs)
            log.write_text(raw)
            for directory in dirs:
                path=directory/"frames.csv"
                path.write_text(path.read_text().replace(",0.02,",",0.0199999921,"))
            compare(*dirs)
            path=dirs[1]/"frames.csv"
            original=path.read_text()
            self.assertIn(",0.0199999921,",original)
            for dt in ("NaN","Infinity","-Infinity","0.020011"):
                path.write_text(original.replace(",0.0199999921,",f",{dt},",1))
                with self.assertRaisesRegex(ValueError,"frame timing mismatch"):
                    compare(*dirs)
            path.write_text(original.replace(",0.0199999921,",",0.02,",1))
            with self.assertRaisesRegex(ValueError,"Unmatched pair"):
                compare(*dirs)
            path.write_text(original)
            for name,col,reason in (("frames.csv",2,"invalid wall time"),("compys.csv",5,"invalid move time")):
                log=dirs[1]/name
                raw=log.read_text()
                lines=raw.splitlines()
                values=lines[1].split(",")
                values[col]="NaN"
                lines[1]=",".join(values)
                log.write_text("\n".join(lines))
                with self.assertRaisesRegex(ValueError,reason):
                    compare(*dirs)
                log.write_text(raw)
            expiry=dirs[1]/"expiry.txt"
            good=expiry.read_text()
            expiry.write_text(good.replace("seconds=2.62","seconds=2.64"))
            with self.assertRaisesRegex(ValueError,"Unmatched pair"):
                compare(*dirs)
            expiry.write_text(good)
            roster=dirs[1]/"roster.csv"
            roster.write_text(roster.read_text().replace("Raptor","TRex"))
            with self.assertRaisesRegex(ValueError,"Unmatched pair"):
                compare(*dirs)


if __name__=="__main__":
    unittest.main()
