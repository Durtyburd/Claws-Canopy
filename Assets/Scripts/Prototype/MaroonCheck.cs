#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    // Terminal local diagnostic. Invoke alone with -csdev -cs-maroon-check.
    // PASS means all observations completed. A rejected origin is valid evidence.
    public sealed class MaroonCheck : MonoBehaviour
    {
        private static readonly (int seed, Vector3 feet, Vector3 prior)[] Poses =
        {
            (-1719103292, new(-26.171f,3.812f,22.195f), new(-25.854f,3.909f,21.572f)),
            (180158199, new(-125.315f,1.673f,55.057f), new(-125.565f,1.768f,54.822f)),
            (647226642, new(-128.681f,2.493f,55.069f), new(-129.114f,2.709f,54.567f)),
            (726492957, new(-133.054f,4.002f,55.060f), new(-133.153f,4.113f,54.898f))
        };
        private const float Extended = 1.64f;
        private const BindingFlags PrivateStatic = BindingFlags.NonPublic | BindingFlags.Static;
        private delegate bool Ground(Vector3 p, Transform self, out RaycastHit hit, bool steep, float lift);
        private delegate bool Room(Vector3 p, float radius, Transform self, CharacterController motor);
        private delegate bool Corridor(RaycastHit start, CharacterController motor, float remaining,
            Vector3 d, out float firstDrop);
        private Ground _ground;
        private Room _room;
        private Corridor _corridor;
        private float _minUp, _water, _deadline;
        private CharacterController _motor;
        private string _result, _trace;
        private bool _done;
        private int _observed, _landed;
        internal static Wildlife TrialActor { get; private set; }
        internal static int Rays, Overlaps;
        private bool _trial, _perf;
        private float _previousDelta;
        private GameObject _blocker;
        private int _failures;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Requested()
        {
            string[] args = Environment.GetCommandLineArgs();
            bool perf=Array.IndexOf(args,"-cs-maroon-perf")>=0;
            bool trial=perf || Array.IndexOf(args,"-cs-maroon-trial")>=0;
            if (!Debug.isDebugBuild || Array.IndexOf(args,"-csdev")<0 ||
                (!trial && Array.IndexOf(args,"-cs-maroon-check")<0)) return;
            foreach (var arg in args)
                if (arg.StartsWith("-cs-",StringComparison.OrdinalIgnoreCase) &&
                    arg!=(perf?"-cs-maroon-perf":trial?"-cs-maroon-trial":"-cs-maroon-check"))
                {
                    Debug.LogError("Run one maroon mode without other -cs- flags.");
                    Application.Quit(2);
                    return;
                }
            var check = new GameObject("Archived Compy descent diagnostic").AddComponent<MaroonCheck>();
            check._trial=trial;
            check._perf=perf;
            check._previousDelta=Time.captureDeltaTime;
            Application.runInBackground = true;
            check._deadline = Time.realtimeSinceStartup+(perf?300:60);
            check.StartCoroutine(check.Guard());
        }

        private static void Require(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        private void Update()
        {
            if (!_done && Time.realtimeSinceStartup>_deadline) Finish(false,_perf?"300 second timeout":"60 second timeout");
        }

        private IEnumerator Guard()
        {
            var job=Run();
            while (!_done)
            {
                try { if (!job.MoveNext()) break; }
                catch (Exception e) { Finish(false,e.ToString()); yield break; }
                yield return job.Current;
            }
            if (_perf) Finish(_observed==Expected && _failures==0,$"paired performance failures={_failures}");
            else if (_trial) Finish(_observed==9 && _failures==0,$"AI trial failures={_failures}");
            else Finish(_observed==Poses.Length*2,"Diagnostic observations only");
        }

        private void Log(string line) => File.AppendAllText(_trace,line+"\n");

        private void Finish(bool success,string detail)
        {
            if (_done) return;
            _done=true;
            if (_trial)
            {
                TrialActor=null;
                Time.captureDeltaTime=_previousDelta;
                if (_blocker) Destroy(_blocker);
            }
            string line=$"{(success?"PASS":"FAIL")} observations={_observed}/{Expected} landed={_landed} trace={_trace} {detail}";
            try { if (_result!=null) File.WriteAllText(_result,line); }
            catch (Exception e) { Debug.LogError(e); success=false; }
            if (success) Debug.Log(line); else Debug.LogError(line);
            Application.Quit(success?0:1);
        }

        private static T Bind<T>(string name) where T:Delegate
        {
            var method=typeof(ForestHabitat).GetMethod(name,PrivateStatic);
            if (method==null) throw new MissingMethodException(name);
            return (T)method.CreateDelegate(typeof(T));
        }

        private IEnumerator Run()
        {
            string folder=Path.Combine(Directory.GetParent(Application.dataPath).FullName,
                _perf?"MaroonPerf":_trial?"MaroonTrials":"MaroonChecks");
            Directory.CreateDirectory(folder);
            _result=Path.Combine(folder,"result.txt");
            _trace=Path.Combine(folder,DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")+"-UTC.txt");
            File.WriteAllText(_result,"RUNNING "+_trace);
            _ground=Bind<Ground>("TryGround");
            _room=Bind<Room>("StandingRoom");
            _corridor=Bind<Corridor>("ClearDescent");
            _minUp=(float)typeof(ForestHabitat).GetField("MinimumUp",PrivateStatic).GetRawConstantValue();
            _water=(float)typeof(ForestHabitat).GetField("WaterLevel",PrivateStatic).GetRawConstantValue();
            Require(ForestHabitat.DescentRange==.82f && ForestHabitat.DescentStep==.05f &&
                _minUp==.788f && _water==-.62f,"Review changed descent gates before replay");
            yield return null;
            var manager=FindAnyObjectByType<PrototypeSessionManager>();
            Require(manager && manager.mode==NetworkManagerMode.Offline &&
                !NetworkServer.active && !NetworkClient.active,"Expected offline forest");
            NetworkServer.listen=false;
            manager.StartHost();
            while (!NetworkClient.ready || !NetworkClient.localPlayer || !manager.Run) yield return null;
            var player=NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            Require(player && player.isServer && player.isLocalPlayer && !NetworkServer.listen &&
                PrototypePlayer.Active.Count==1 && !manager.Run.IsNightActive,"Expected one isolated local host");
            manager.BeginOrEndNight(player);
            while (!manager.Run.IsNightActive) yield return null;
            PrototypeHuntTarget actor=null;
            var animals=FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None);
            foreach (var a in animals)
            {
                a.enabled=false;
                if (a.isServer && !a.IsDead && a.GetComponent<PrototypeCarcass>().SpeciesKey=="Compsognathus" &&
                    (!actor || a.netId<actor.netId)) actor=a;
            }
            Require(actor,"Missing live Compy");
            Wildlife token=null;
            foreach (var a in animals)
                if (a!=actor)
                {
                    a.Animal?.Remove();
                    if(_perf && token==null && !a.enabled) token=a.Animal;
                    foreach (var c in a.GetComponentsInChildren<Collider>()) c.enabled=false;
                }
            _motor=actor.GetComponent<CharacterController>();
            Require(_motor && _motor.enabled && _motor.detectCollisions,"Missing solid Compy motor");
            Log($"Compy netId={actor.netId} others={animals.Length-1} radius={_motor.radius:R} height={_motor.height:R} skin={_motor.skinWidth:R} center={_motor.center:F5} slopeLimit={_motor.slopeLimit} stepOffset={_motor.stepOffset} minMoveDistance={_motor.minMoveDistance} listener={NetworkServer.listen}");
            if (_trial)
            {
                Require(actor.Animal!=null && PrototypePlayer.DevelopmentCheatsEnabled,"Need development staging");
                Time.captureDeltaTime=.02f;
                yield return null;
                var trials=_perf ? Performance(actor.Animal,token) : TrialCases(actor.Animal);
                while(trials.MoveNext()) yield return trials.Current;
                yield break;
            }
            Log("All #26 positions are rounded CSV roots. Prior is a nearby walkable sample, not a continuous replay. No AI, live herd or scene edits.");
            foreach (var pose in Poses)
            {
                foreach (bool settle in new[]{false,true})
                {
                    Require(!NetworkServer.listen && PrototypePlayer.Active.Count==1 && !actor.IsDead,"Lost isolation");
                    _motor.enabled=false;
                    actor.transform.SetPositionAndRotation(pose.feet,Quaternion.identity);
                    _motor.enabled=true;
                    Physics.SyncTransforms();
                    Log($"seed={pose.seed} start={(settle?"grounded":"original")} archived={pose.feet:F6}");
                    if (settle)
                    {
                        // Independent vertical contact control, never a recovery step.
                        var flags=_motor.Move(Vector3.down*.2f);
                        Physics.SyncTransforms();
                        Log($"settle flags={flags} grounded={_motor.isGrounded} delta={actor.transform.position-pose.feet:F6}");
                    }
                    Observe(pose.prior);
                    _observed++;
                    yield return null;
                }
            }
        }

        // -csdev -cs-maroon-perf. Keep timing and physics instrumentation identical
        // between arms. No disk I/O or sample formatting until the series ends.
        private const int Warm=2, Pairs=20, Frames=130;
        private int Expected => _perf ? 2*(Warm+Pairs) : _trial ? 9 : 8;
        private struct Sample
        {
            internal long duration;
            internal int rays, overlaps, steps;
            internal string phase;
            internal Wildlife.Activity state;
        }

        private static double Micros(long duration) =>
            duration*(1000000.0/System.Diagnostics.Stopwatch.Frequency);

        private static long P95(List<long> times)
        {
            times.Sort();
            return times[(95*times.Count-1)/100];
        }

        private void Summary(Sample[,,] data,int arm,int count,string phase)
        {
            var times=new List<long>();
            long max=-1;
            int pair=-1,tick=-1,rays=0,overlaps=0;
            // Sliding groups of distinct measured replays aligned at the same tick.
            // No extra actors are spawned. Overlapping groups are correlated.
            for(int p=Warm;p<=Warm+Pairs-count;p++)
                for(int i=0;i<Frames;i++)
                {
                    if(phase!=null && data[p,arm,i].phase!=phase) continue;
                    long sum=0;
                    int r=0,o=0;
                    for(int j=0;j<count;j++)
                    {
                        var sample=data[p+j,arm,i];
                        sum+=sample.duration;
                        r+=sample.rays;
                        o+=sample.overlaps;
                    }
                    times.Add(sum);
                    if(sum<=max) continue;
                    max=sum; pair=p; tick=i; rays=r; overlaps=o;
                }
            if(times.Count==0) return;
            Log(FormattableString.Invariant($"{(count==1?"measured":"simulatedEstimate")} arm={arm} actors={count} phase={phase??"all"} n={times.Count} p95Us={Micros(P95(times)):F3} maxUs={Micros(max):F3} maxStartPair={pair} maxTick={tick} maxPhase={data[pair,arm,tick].phase} maxTickQueries={rays}/{overlaps}"));
        }

        private void WritePerformance(Sample[,,] data,string[,] results)
        {
            string csv=Path.ChangeExtension(_trace,"csv");
            Log($"ticks={csv} arm0=.82 arm1=1.64 warmPairs={Warm} measuredPairs={Pairs} frames={Frames} pair IDs zero based. Nearest-rank p95. Simulated estimates sum distinct adjacent replays at matching ticks, excluding warmup. No contention modeled.");
            using(var writer=new StreamWriter(csv,false))
            {
                writer.WriteLine("pair,warmup,order,arm,tick,phase,state,steps,rays,overlaps,elapsedUs");
                for(int p=0;p<Warm+Pairs;p++)
                    for(int order=0;order<2;order++)
                    {
                        int arm=(p+order)%2;
                        Log(results[p,arm]);
                        for(int i=0;i<Frames;i++)
                        {
                            var s=data[p,arm,i];
                            writer.WriteLine(FormattableString.Invariant($"{p},{p<Warm},{order},{arm},{i},{s.phase},{s.state},{s.steps},{s.rays},{s.overlaps},{Micros(s.duration):F3}"));
                        }
                    }
            }
            for(int arm=0;arm<2;arm++)
            {
                foreach(int count in new[]{1,2,4,8})
                {
                    Summary(data,arm,count,null);
                    Summary(data,arm,count,"search");
                }
                foreach(string phase in new[]{"turn","credit","step","release","ordinary","blocked","retry","wait"})
                    Summary(data,arm,1,phase);
            }
        }

        private bool ClearLanding(Vector3 p) => _motor.isGrounded &&
            _ground(p,_motor.transform,out var hit,true,1.5f) && hit.normal.y>=_minUp &&
            hit.point.y>_water && Mathf.Abs(hit.point.y-p.y)<=_motor.radius &&
            _room(hit.point,_motor.radius,_motor.transform,_motor);

        private IEnumerator Performance(Wildlife brain,Wildlife token)
        {
            // ForestHabitat counts whenever TrialActor is non-null. Wildlife enables
            // the extension by identity. The removed token is never stepped.
            Require(token!=null && token!=brain,"Missing distinct inactive counter token");
            var data=new Sample[Warm+Pairs,2,Frames];
            var results=new string[Warm+Pairs,2];
            var start=Poses[1].feet;
            var root=_motor.transform;
            Log($"Seed {Poses[1].seed} pose={start:F6} facing -Z. Fixed dt=.02. Stopwatch covers Age and Move only. Baseline resumes ordinary decisions after stall reset.");
            for(int p=0;p<Warm+Pairs;p++)
                for(int order=0;order<2;order++)
                {
                    int arm=(p+order)%2;
                    bool extended=arm==1;
                    Require(!NetworkServer.listen && PrototypePlayer.Active.Count==1 && _motor.detectCollisions,"Lost isolation or motor");
                    _motor.enabled=false;
                    root.SetPositionAndRotation(start,Quaternion.LookRotation(Vector3.back));
                    _motor.enabled=true;
                    Physics.SyncTransforms();
                    Require(Origin(start,out _),"Changed start support");
                    TrialActor=extended ? brain : token;
                    brain.ProbeNeeds(.1f,.1f);
                    brain.StageRoam(start+Vector3.forward*5,1,true);
                    Require(brain.State==Wildlife.Activity.Roam && brain.TrialRemaining==0 && brain.TrialCredit==0,"Invalid initial state");
                    int searches=brain.TrialSearches,steps=brain.TrialSteps;
                    int first=-1,release=-1;
                    Vector3 landing=start;
                    bool valid=true;
                    for(int i=0;i<Frames;i++)
                    {
                        float dt=Time.deltaTime;
                        Require(Mathf.Abs(dt-.02f)<.0001f,"Changed simulation step");
                        int before=brain.TrialSteps;
                        float left=brain.TrialRemaining;
                        Rays=Overlaps=0;
                        long begin=System.Diagnostics.Stopwatch.GetTimestamp();
                        brain.Age(dt);
                        brain.Move(dt);
                        long duration=System.Diagnostics.Stopwatch.GetTimestamp()-begin;
                        bool moved=brain.TrialSteps!=before;
                        bool ended=left>0 && brain.TrialRemaining==0;
                        string phase=i==0 ? "search" : ended ? "release" : moved ? "step" :
                            extended ? (release>=0 ? "ordinary" : brain.TrialCredit>0 ? "credit" : "turn") :
                            Rays==0 ? "wait" : Overlaps>0 ? "retry" : "blocked";
                        data[p,arm,i]=new Sample { duration=duration,phase=phase,rays=Rays,
                            overlaps=Overlaps,state=brain.State,steps=brain.TrialSteps-steps };
                        if(i==0) valid &= Rays>0 && Overlaps>0 && brain.TrialRemaining==(extended?Extended:0);
                        if(!extended) valid &= root.position==start && brain.TrialRemaining==0;
                        if(moved && first<0) first=i;
                        if(ended)
                        {
                            valid &= release<0 && ClearLanding(root.position);
                            release=i;
                            landing=root.position;
                        }
                        if(i+1<Frames) yield return null;
                    }
                    TrialActor=null;
                    int taken=brain.TrialSteps-steps,extra=brain.TrialSearches-searches;
                    float post=release<0 ? 0 : Vector3.ProjectOnPlane(root.position-landing,Vector3.up).magnitude;
                    valid &= extended ? first>0 && release>first && taken==27 && extra==1 && post>.5f &&
                        brain.State==Wildlife.Activity.Roam && brain.TrialRemaining==0 && ClearLanding(root.position)
                        : taken==0 && extra==0 && release<0;
                    if(valid && extended) _landed++;
                    if(!valid) _failures++;
                    _observed++;
                    results[p,arm]=FormattableString.Invariant($"{(valid?"PASS":"FAIL")} pair={p} warm={p<Warm} order={order} arm={arm} first={first} release={release} steps={taken} extraSearches={extra} postLanding={post:F4} delta={root.position-start:F5}");
                    yield return null;
                }
            WritePerformance(data,results);
        }

        private IEnumerator TrialCases(Wildlife brain)
        {
            Log("Experimental Compy only. StageRoam once, then Age and Move with 20ms simulation frames. Times include AI and motor, exclude fixture logging.");
            _blocker=GameObject.CreatePrimitive(PrimitiveType.Cube);
            _blocker.name="Moving descent obstruction";
            _blocker.transform.localScale=new Vector3(.24f,1,.24f);
            _blocker.SetActive(false);
            foreach(var c in new (string name,Vector3 feet)[] {
                ("extended",Poses[1].feet),("interrupt",Poses[1].feet),("blocker",Poses[1].feet),
                ("invalid-a",Poses[0].feet),("invalid-b",Poses[2].feet),("invalid-c",Poses[3].feet),
                ("short24",new(-34.454f,4.955f,20.973f)),("short25",new(-24.274f,1.524f,24.290f)),
                ("short77",new(-37.105f,2.976f,17.217f))
            })
            {
                var job=TrialCase(brain,c.name,c.feet);
                while(job.MoveNext()) yield return job.Current;
                TrialActor=null;
                _blocker.SetActive(false);
                _observed++;
                yield return null;
            }
        }

        private IEnumerator TrialCase(Wildlife brain,string name,Vector3 start)
        {
            Require(!NetworkServer.listen && PrototypePlayer.Active.Count==1,"Lost isolation");
            bool invalid=name.StartsWith("invalid",StringComparison.Ordinal);
            bool previous=name.StartsWith("short",StringComparison.Ordinal);
            var root=_motor.transform;
            _motor.enabled=false;
            root.SetPositionAndRotation(start,Quaternion.LookRotation(Vector3.back));
            _motor.enabled=true;
            if(name=="blocker")
            {
                _blocker.transform.position=start+Vector3.right*8;
                _blocker.SetActive(true);
            }
            Physics.SyncTransforms();
            Log($"case={name}");
            Inspect("before",start);
            TrialActor=brain;
            brain.StageRoam(start+Vector3.forward*5,1,true);
            Require(brain.State==Wildlife.Activity.Roam,"StageRoam was not accepted");
            int searches=brain.TrialSearches, steps=brain.TrialSteps;
            int first=-1,landFrame=-1,signal=-1;
            Vector3 landing=start,stop=start;
            bool success=false;
            int rays=0,overlaps=0,peak=0,ticks=0;
            long total=0,worst=0;
            for(int i=0;i<250;i++)
            {
                float dt=Time.deltaTime;
                Require(Mathf.Abs(dt-.02f)<.0001f,"Expected fixed trial timing");
                Vector3 from=root.position;
                int before=brain.TrialSteps;
                float left=brain.TrialRemaining;
                if(signal<0 && before-steps>=4 && (name=="interrupt" || name=="blocker"))
                {
                    signal=i;
                    stop=from;
                    if(name=="interrupt")
                    {
                        Log($"interrupt remaining={left:F3} credit={brain.TrialCredit:F5}");
                        brain.Interrupt();
                        success=left>0 && brain.TrialRemaining==0 && brain.TrialCredit==0 &&
                            brain.State==Wildlife.Activity.Rest && !brain.Walking && root.position==stop;
                        // Resume normal decisions with no new staged destination.
                    }
                    else
                    {
                        Require(brain.SampleHeading.HasValue,"Missing active direction");
                        _blocker.transform.position=from+brain.SampleHeading.Value*.45f;
                        Physics.SyncTransforms();
                        Log($"blocker inserted at {_blocker.transform.position:F5}");
                    }
                }
                Rays=Overlaps=0;
                long begin=System.Diagnostics.Stopwatch.GetTimestamp();
                brain.Age(dt);
                brain.Move(dt);
                long elapsed=System.Diagnostics.Stopwatch.GetTimestamp()-begin;
                total+=elapsed;
                worst=Math.Max(worst,elapsed);
                ticks++;
                int r=Rays,o=Overlaps;
                rays+=r; overlaps+=o; peak=Math.Max(peak,r+o);
                var end=root.position;
                int taken=brain.TrialSteps-steps;
                if(i==0 || brain.TrialSteps!=before || (left>0 && brain.TrialRemaining==0) || i%25==0)
                    Log($"tick={i} state={brain.State} pos={end:F6} forward={root.forward:F4} remaining={brain.TrialRemaining:F3} credit={brain.TrialCredit:F4} steps={taken} grounded={_motor.isGrounded} queries={r}/{o}");
                if(signal>=0)
                {
                    if(name=="interrupt")
                    {
                        success &= taken==before-steps && brain.TrialRemaining==0 && brain.TrialCredit==0;
                        if(i-signal>=5) break;
                    }
                    else
                    {
                        if(brain.TrialSteps!=before || end!=stop || i-signal>5) break;
                        if(brain.TrialRemaining==0) { success=brain.TrialCredit==0; break; }
                    }
                }
                else if(invalid)
                {
                    if(i>=55)
                    {
                        success=taken==0 && brain.TrialRemaining==0 && end==start && brain.TrialSearches-searches==1;
                        break;
                    }
                }
                else
                {
                    if(brain.TrialSteps!=before && first<0) first=i;
                    if(first>=0 && landFrame<0 && brain.TrialRemaining==0)
                    {
                        Inspect("landing",end);
                        if(!_motor.isGrounded || !_ground(end,root,out var hit,true,1.5f) ||
                            hit.normal.y<_minUp || hit.point.y<=_water || Mathf.Abs(hit.point.y-end.y)>_motor.radius ||
                            !_room(hit.point,_motor.radius,root,_motor)) break;
                        landFrame=i;
                        landing=end;
                        _landed++;
                        if(previous)
                        {
                            success=brain.TrialSearches==searches && taken>0;
                            break;
                        }
                    }
                    if(landFrame>=0 && name=="extended" &&
                        Vector3.ProjectOnPlane(end-landing,Vector3.up).magnitude>.5f)
                    {
                        success=first>0 && taken==27 && brain.TrialRemaining==0 &&
                            brain.TrialSearches-searches==1 && brain.State==Wildlife.Activity.Roam &&
                            _motor.isGrounded && _ground(end,root,out var after,true,1.5f) && after.normal.y>=_minUp;
                        break;
                    }
                    if(i>125 && first<0) break;
                }
                yield return null;
            }
            if(!success) _failures++;
            double us=1000000.0/System.Diagnostics.Stopwatch.Frequency;
            Log($"{(success?"PASS":"FAIL")} {name} ticks={ticks} extraSearches={brain.TrialSearches-searches} first={first} landing={landFrame} steps={brain.TrialSteps-steps} delta={root.position-start:F5} postLanding={(landFrame<0?0:Vector3.ProjectOnPlane(root.position-landing,Vector3.up).magnitude):F4} queries={rays}/{overlaps} peakCalls={peak} totalUs={total*us:F1} maxTickUs={worst*us:F1}");
        }

        private bool Origin(Vector3 feet,out RaycastHit hit)
        {
            return _ground(feet,_motor.transform,out hit,true,1.5f) &&
                hit.normal.y<_minUp && hit.point.y>_water &&
                Mathf.Abs(hit.point.y-feet.y)<=_motor.radius &&
                _room(hit.point,_motor.radius,_motor.transform,_motor);
        }

        private void Inspect(string label,Vector3 feet)
        {
            if (!_ground(feet,_motor.transform,out var hit,true,1.5f))
            {
                Log($"{label} feet={feet:F6} missing or rejected support");
                return;
            }
            float r=_motor.radius;
            float top=_motor.height-r+_motor.skinWidth;
            float bottom=Mathf.Min(top,r*1.28f+_motor.skinWidth);
            string Contacts(Vector3 basePoint)
            {
                var names=new List<string>();
                foreach(var c in Physics.OverlapCapsule(basePoint+Vector3.up*bottom,basePoint+Vector3.up*top,
                    r,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                    if (!c.transform.IsChildOf(_motor.transform)) names.Add(c.name);
                return names.Count==0 ? "clear" : string.Join("|",names);
            }
            Log($"{label} feet={feet:F6} support={hit.collider.name} triangle={hit.triangleIndex} y={hit.point.y:F6} gap={feet.y-hit.point.y:F6} slope={Vector3.Angle(hit.normal,Vector3.up):F4} up={hit.normal.y:F6} room={_room(hit.point,r,_motor.transform,_motor)} supportContacts={Contacts(hit.point)} feetContacts={Contacts(feet)}");
        }

        private void Observe(Vector3 prior)
        {
            Vector3 feet=_motor.transform.position;
            Inspect("origin",feet);
            Inspect("prior",prior);
            foreach(var axis in new[]{Vector3.forward,Vector3.back,Vector3.right,Vector3.left})
                foreach(float offset in new[]{.11f,.22f}) Inspect("near",feet+axis*offset);
            int walk=0,run=0;
            for(int angle=0;angle<360;angle++)
            {
                var dir=Quaternion.Euler(0,angle,0)*Vector3.forward;
                if(ForestHabitat.CanStep(feet,feet+dir*.82f,_motor)) walk++;
                if(ForestHabitat.CanStep(feet,feet+dir*1.45f,_motor)) run++;
            }
            Vector3 heading=Vector3.zero;
            bool current=ForestHabitat.TryDescent(feet,_motor,ForestHabitat.DescentRange,ref heading,out float drop);
            bool valid=Origin(feet,out var start);
            Log($"production .82 walk={walk}/360 run={run}/360 originEligible={valid} descent={current} direction={heading:F6} drop={drop:F6}");
            if (walk!=0 || run!=0 || !valid)
            {
                Log("No descent movement. Ordinary stride available or origin rejected.");
                return;
            }
            if (current)
            {
                Travel(heading,ForestHabitat.DescentRange,"production .82");
                return;
            }
            Vector3 downhill=new Vector3(start.normal.x,0,start.normal.z).normalized;
            Vector3 first=Vector3.zero;
            foreach(float angle in new[]{32f,-32f})
            {
                var d=Quaternion.Euler(0,angle,0)*downhill;
                bool ok=_corridor(start,_motor,Extended,d,out float descent);
                Log($"experimental 1.64 angle={angle} safe={ok} direction={d:F6} firstDrop={descent:F6}");
                if(ok && first==Vector3.zero) first=d;
            }
            if(first!=Vector3.zero) Travel(first,Extended,"experimental 1.64");
            else Log("No descent movement. Both extended corridors rejected.");
        }

        private void Travel(Vector3 heading,float remaining,string mode)
        {
            var root=_motor.transform;
            Vector3 initial=root.position;
            root.rotation=Quaternion.LookRotation(heading);
            Physics.SyncTransforms();
            int steps=0;
            const float step=ForestHabitat.DescentStep;
            while(remaining>_motor.radius && remaining>=step)
            {
                Vector3 from=root.position;
                if(!Origin(from,out var support)) break;
                float drop;
                bool safe=remaining<=ForestHabitat.DescentRange
                    ? ForestHabitat.TryDescent(from,_motor,remaining,ref heading,out drop)
                    : _corridor(support,_motor,remaining,heading,out drop);
                if(!safe || !(drop>0)) break;
                var request=heading*step+Vector3.down*(drop+_motor.skinWidth);
                var flags=_motor.Move(request);
                Physics.SyncTransforms();
                var delta=root.position-from;
                steps++;
                Log($"{mode} step={steps} from={from:F6} requested={request:F6} actual={delta:F6} flags={flags} grounded={_motor.isGrounded}");
                remaining-=step;
                if(Vector3.Dot(delta,heading)<=0) break;
            }
            var end=root.position;
            Inspect("end",end);
            bool landed=steps>0 && _motor.isGrounded && _ground(end,root,out var final,true,1.5f) &&
                final.normal.y>=_minUp && final.point.y>_water && Mathf.Abs(end.y-final.point.y)<=_motor.radius &&
                _room(final.point,_motor.radius,root,_motor);
            if(landed) _landed++;
            Log($"{mode} steps={steps} displacement={end-initial:F6} remaining={remaining:F4} landed={landed}");
        }
    }
}
#endif
