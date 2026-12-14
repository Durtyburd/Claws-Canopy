using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>Explicit development-only host check. Runs on an alternate port.
    /// First observe spontaneous movement. Then isolate fixtures for controlled
    /// animal interactions, death handoffs, and the next night's player reset.</summary>
    internal static class WildlifeCheck
    {
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
        internal static int? ObservationSeed { get; private set; }
        private const int PairedSeed=180158199;
        private static bool _cohortStarted, _turnCheck;
        private static bool? CohortArm(string[] args)
        {
            bool baseline=Array.IndexOf(args,"-cs-maroon-baseline")>=0;
            bool trial=Array.IndexOf(args,"-cs-maroon-cohort")>=0;
            bool turn=Array.IndexOf(args,"-cs-maroon-turn")>=0;
            if(!baseline && !trial && !turn) return null;
            Check(!turn || (!baseline && !trial),"Turn check must run alone");
            baseline |= turn;
            Check(!_cohortStarted && baseline!=trial && Debug.isDebugBuild &&
                PrototypePlayer.DevelopmentCheatsEnabled && Array.IndexOf(args,"-csdev")>=0 &&
                Array.IndexOf(args,"-cs-wildlife-check")>=0 && Array.IndexOf(args,"-cs-wildlife-night")>=0 &&
                !NetworkServer.active && !NetworkClient.active && MaroonCheck.TrialActor==null &&
                ObservationSeed==null,"Expected a fresh solo development night");
            foreach(var arg in args)
                if(arg.StartsWith("-cs-",StringComparison.OrdinalIgnoreCase))
                    Check((arg=="-cs-wildlife-check" || arg=="-cs-wildlife-night" ||
                        arg==(turn?"-cs-maroon-turn":trial?"-cs-maroon-cohort":"-cs-maroon-baseline")) &&
                        Array.IndexOf(args,arg)==Array.LastIndexOf(args,arg),"Conflicting cohort argument "+arg);
            _turnCheck=turn;
            _cohortStarted=true;
            NetworkServer.listen=false;
            return trial;
        }
#endif
        private static void Check(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        // Exercise the actual spawned rig without advancing the host or leaving an offset.
        private static void CheckMealPose(PrototypeHuntTarget target, string species)
        {
            var animator = target.GetComponentInChildren<Animator>();
            var pose = new WildlifeMealPose(animator, target.transform);
            var jaw = Array.Find(animator.GetComponentsInChildren<Transform>(), t => t.name == "JawEnd_M");
            Check(jaw, "Missing jaw on " + species);
            var start = jaw.position;
            foreach (var action in new[] { Wildlife.Activity.Drink, Wildlife.Activity.Graze, Wildlife.Activity.Feed })
            {
                pose.Sample(action, .95f);
                float drop = start.y - jaw.position.y;
                pose.Restore();
                Check(drop > .02f && Vector3.Distance(start, jaw.position) < .001f,
                    species + " " + action + " pose or release failed, drop " + drop);
                Debug.Log($"Meal pose {species} {action} lowered jaw by {drop:F3} m");
            }
        }

        // Replay actual foot positions from night -1719103292 against this scene's
        // collision geometry. Test local clearance separately from goal selection.
        internal static bool StrideOnly => Array.Exists(Environment.GetCommandLineArgs(),a=>a=="-cs-stride-check");

        // Only allow fixed output names and isolated Windows development hosts.
        internal static string MealCase
        {
            get
            {
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
                var args=Environment.GetCommandLineArgs();
                if(Array.IndexOf(args,"-cs-meal-check")<0) return null;
                int i=Array.IndexOf(args,"-cs-meal-case");
                if(i<0 || i+1>=args.Length || Array.LastIndexOf(args,"-cs-meal-case")!=i) return "invalid";
                switch(args[i+1])
                {
                    case "submerged": case "reachable": case "sated": case "relocated": return args[i+1];
                    default: return "invalid";
                }
#else
                return null;
#endif
            }
        }

        private static void CheckStrides(PrototypeHuntTarget compy)
        {
            var motor=compy.GetComponent<CharacterController>();
            void Replay(int id,Vector3 start,Vector3 away,bool bank)
            {
                motor.enabled=false;
                compy.transform.position=start;
                motor.enabled=true;
                Physics.SyncTransforms();
                int open=0;
                Vector3 best=Vector3.zero;
                float score=-1;
                for(int angle=0;angle<360;angle+=5)
                {
                    var direction=Quaternion.Euler(0,angle,0)*Vector3.forward;
                    if (!ForestHabitat.CanStep(start,start+direction*.82f,motor)) continue;
                    open++;
                    float dot=Vector3.Dot(direction,away);
                    if(dot>score) { best=direction; score=dot; }
                }
                Debug.Log($"Stride #{id} open={open}/72 best={best} alignment={score}");
                Check(score>.5f,$"No usable escape at #{id}");
                if(bank) Check(!ForestHabitat.CanStep(start,start+Vector3.forward*.82f,motor),
                    $"Riverward stride accepted at #{id}");
                // Apply one checked stride in 20 ms increments with normal walking gravity.
                for(int frame=0;frame<24;frame++) motor.Move((best*1.65f+Vector3.down*7)*.02f);
                Vector3 travel=compy.transform.position-start;
                Debug.Log($"Stride #{id} travel={travel:F4}");
                Check(Vector3.Dot(travel,best)>.5f && (!bank || travel.y>0),
                    $"Controller could not leave #{id}, displaced {travel:F4}");
            }
            Replay(23,new Vector3(-16.436f,-.956f,65.193f),Vector3.back,true);
            Replay(24,new Vector3(-43.856f,.603f,20.287f),new Vector3(1.261f,0,2.123f).normalized,false);
            Replay(27,new Vector3(-112.383f,-.977f,65.698f),Vector3.back,true);
        }

        // Only the isolated stride process calls this. Keep real server Update,
        // habitat selection and controller collision. Never force a destination.
        private static IEnumerator CheckAiEscape(PrototypeHuntTarget compy,int id,Vector3 start,bool bank)
        {
            var motor=compy.GetComponent<CharacterController>();
            var brain=compy.Animal;
            var expected=bank ? Wildlife.Activity.Drink : Wildlife.Activity.Graze;
            motor.enabled=false;
            compy.transform.SetPositionAndRotation(start,Quaternion.identity);
            motor.enabled=true;
            Physics.SyncTransforms();
            brain.ProbeNeeds(bank ? .1f : .95f,bank ? .95f : .1f);
            // Compare the real supporting mesh rather than root Y, which includes
            // controller skin. Face +Z initially, downhill on the south bank.
            var surface=bank ? GameObject.Find("South sloping riverbank")?.GetComponent<MeshCollider>() : null;
            float Support(Vector3 feet)
            {
                if (!surface || !surface.Raycast(new Ray(feet+Vector3.up*2,Vector3.down),out var hit,4))
                    throw new InvalidOperationException($"Stride AI #{id} lost bank support at {feet:F4}");
                return hit.point.y;
            }
            float origin=bank ? Support(start) : 0;
            float highest=origin;
            float deadline=Time.time+12;
            bool chose=false,stationary=false;
            Vector3? goal=null;
            compy.enabled=true;
            while(Time.time<deadline)
            {
                yield return null;
                var feet=compy.transform.position;
                var offset=feet-start;
                offset.y=0;
                if (bank)
                {
                    float level=Support(feet);
                    Check(level>=highest-.002f,$"Stride AI #{id} went deeper {highest:F4} to {level:F4} at {feet:F4}");
                    highest=Mathf.Max(highest,level);
                }
                if (!chose || goal!=brain.SampleGoal)
                {
                    goal=brain.SampleGoal;
                    Debug.Log($"Stride AI #{id} state={brain.State} goal={goal:F4} at={feet:F4} travel={offset.magnitude:F3}");
                }
                if (!chose)
                {
                    Check(brain.State==expected && goal.HasValue,$"Stride AI #{id} expected {expected}, got {brain.State} goal={goal}");
                    chose=true;
                }
                stationary|=brain.Meal==expected;
                if (stationary && (bank ? brain.Thirst : brain.Hunger)<.2f)
                {
                    Check(offset.magnitude>.5f && (!bank || highest>origin+.1f),
                        $"Stride AI #{id} insufficient escape {offset:F4} support={origin:F4}->{highest:F4}");
                    Debug.Log($"Stride AI #{id} completed {expected} state={brain.State} displacement={offset:F4} supportGain={highest-origin:F4}");
                    compy.enabled=false;
                    yield break;
                }
            }
            throw new InvalidOperationException($"Stride AI #{id} timeout state={brain.State} goal={goal:F4} position={compy.transform.position:F4} heading={brain.SampleHeading:F3}");
        }

        // Recorded starts from -1539486963. Demand real AI travel from steep
        // support to a legal triangle. No test movement or target override.
        private static IEnumerator CheckSlopeExit(PrototypeHuntTarget actor,int id,Vector3 start)
        {
            var ground=GameObject.Find("South shaped forest terrain")?.GetComponent<MeshCollider>();
            var motor=actor.GetComponent<CharacterController>();
            RaycastHit Support(Vector3 feet)
            {
                if(!ground || !ground.Raycast(new Ray(feet+Vector3.up*2,Vector3.down),out var hit,4))
                    throw new InvalidOperationException($"Slope #{id} missing terrain at {feet:F4}");
                return hit;
            }
            motor.enabled=false;
            actor.transform.SetPositionAndRotation(start,Quaternion.identity);
            motor.enabled=true;
            Physics.SyncTransforms();
            actor.Animal.ProbeNeeds(.1f,.95f);
            var origin=Support(start);
            Check(origin.normal.y<.788f,$"Slope #{id} no longer starts on steep support");
            float lowest=origin.point.y;
            float until=Time.time+8;
            actor.enabled=true;
            while(Time.time<until)
            {
                yield return null;
                var feet=actor.transform.position;
                var hit=Support(feet);
                float travel=Vector2.Distance(new Vector2(start.x,start.z),new Vector2(feet.x,feet.z));
                Check(hit.point.y<=lowest+.002f && travel<=.82f+.002f,
                    $"Slope #{id} rose or exceeded corridor at {feet:F4}");
                lowest=Mathf.Min(lowest,hit.point.y);
                if(hit.normal.y<.788f) continue;
                Check(lowest<origin.point.y && travel>.05f,$"Slope #{id} missing downhill motion");
                Debug.Log($"Slope #{id} reached walkable ground at {feet:F4} travel={travel:F3} descent={origin.point.y-lowest:F3}");
                actor.enabled=false;
                yield break;
            }
            throw new InvalidOperationException($"Slope #{id} still stuck at {actor.transform.position:F4} state={actor.Animal.State}");
        }

        // The terrain here is flat. The standard high-origin ground ray strikes
        // the overhang. Use normal AI updates and require a physically clear exit.
        private static IEnumerator CheckOverhangExit(PrototypeHuntTarget actor,int id,Vector3 start)
        {
            var motor=actor.GetComponent<CharacterController>();
            motor.enabled=false;
            actor.transform.SetPositionAndRotation(start,Quaternion.identity);
            motor.enabled=true;
            Physics.SyncTransforms();
            bool TouchesLog(Vector3 feet)
            {
                var bottom=feet+Vector3.up*(motor.radius+motor.skinWidth);
                var top=feet+Vector3.up*(motor.height-motor.radius+motor.skinWidth);
                return Array.Exists(Physics.OverlapCapsule(bottom,top,motor.radius,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore),
                    c=>c.name=="Pocket west upper log");
            }
            if(id==27)
            {
                Check(TouchesLog(start+Vector3.left*.1025f) && !TouchesLog(start+Vector3.right*.1025f),
                    "West log no longer bounds the recorded Compy exit");
                Check(!ForestHabitat.CanStep(start,start+Vector3.left*.82f,motor,true) &&
                    ForestHabitat.CanStep(start,start+Vector3.right*.82f,motor,true),
                    "Low support probe must reject the west log and allow the clear east stride");
            }
            actor.Animal.ProbeNeeds(.1f,.95f);
            actor.enabled=true;
            var deadline=Time.time+10;
            bool steered=false;
            while(Time.time<deadline)
            {
                yield return null;
                var feet=actor.transform.position;
                var delta=feet-start;
                var heading=actor.Animal.SampleHeading;
                if(heading.HasValue && heading.Value.sqrMagnitude>.01f) steered=true;
                Check(Mathf.Abs(delta.y)<.2f,$"Overhang #{id} lost flat support at {feet:F4}");
                if(id==27) Check(delta.x>-.05f,$"Compy entered west log at {feet:F4}");
                delta.y=0;
                if(delta.magnitude<.5f) continue;
                Check(steered && !TouchesLog(feet),$"Overhang #{id} exit lacks steering or clearance");
                Debug.Log($"Overhang #{id} cleared at {feet:F4}, travel={delta.magnitude:F3}, state={actor.Animal.State}");
                actor.enabled=false;
                yield break;
            }
            throw new InvalidOperationException($"Overhang #{id} stalled at {actor.transform.position:F4} heading={actor.Animal.SampleHeading:F3}");
        }

        // Repeated north-bank stall. Test the live shaped bank and outcrops,
        // which are not all present in the editor's serialized scene.
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
        // Local-only diagnostic on a flat strip. Isolate skin and joint behaviour
        // from foliage, random spawn terrain, input routing and cable obstruction.
        private static IEnumerator<object> CheckTraction(Dictionary<string,PrototypeHuntTarget> roster,
            PrototypePlayer viewer,string folder)
        {
            Check(!NetworkServer.listen && viewer.ApplyDevelopmentAction(0),"Expected isolated flight camera");
            viewer.SetDevelopmentFlashlight(false,false);
            RenderSettings.fog=false;
            RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight=new Color(.62f,.65f,.70f);
            var light=new GameObject("Haul key light").AddComponent<Light>();
            light.type=LightType.Directional;
            light.intensity=1.2f;
            light.transform.rotation=Quaternion.Euler(48,24,0);
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.GetComponent<Renderer>().sharedMaterial=new Material(Shader.Find("Universal Render Pipeline/Lit"))
            { color=new Color(.24f,.28f,.31f) };
            floor.transform.position=new Vector3(0,149.5f,0);
            floor.transform.localScale=new Vector3(180,1,100);
            int lane=0;
            foreach(var pair in roster)
            {
                var actor=pair.Value;
                var cargo=actor.GetComponent<PrototypeCarcass>();
                var motor=actor.GetComponent<CharacterController>();
                motor.enabled=false;
                var origin=new Vector3(-62+lane++*24,150.07f,0);
                actor.transform.SetPositionAndRotation(origin,Quaternion.Euler(0,90,0));
                Physics.SyncTransforms();
                motor.enabled=true;
                float length=cargo.BodyLengthMetres;
                void Frame(Vector3 focus)
                {
                    Check(viewer.StageDevelopmentView(focus+new Vector3(.1f,.58f,-1.05f)*length-Vector3.up*viewer.EyeHeight,focus),"View");
                }
                Frame(origin+Vector3.up*cargo.FittedDimensionsMetres.y*.5f);
                yield return new WaitForSeconds(.45f);
                ScreenCapture.CaptureScreenshot(Path.Combine(folder,pair.Key+"-standing.png"));
                yield return new WaitForSeconds(.15f);
                if(pair.Key=="Pachycephalosaurus")
                {
                    // Force a side-on encounter while the player is in clear sight.
                    // The neck must turn first, then release behind a solid wall.
                    var gaze=Quaternion.Euler(0,-34,0)*Vector3.right;
                    var aim=origin+Vector3.up*1.25f;
                    Check(viewer.StageDevelopmentView(origin+gaze*6,aim),"Watch viewer");
                    var head=Array.Find(actor.GetComponentsInChildren<Transform>(),b=>b.name=="Head_M");
                    yield return new WaitForEndOfFrame();
                    Quaternion neutral=head.rotation;
                    actor.Animal.ProbeNeeds(.1f,.1f);
                    actor.enabled=true;
                    float watchDeadline=Time.time+.75f;
                    while(!actor.Watching && Time.time<watchDeadline) yield return null;
                    Check(actor.Watching,"No watch response in clear sight");
                    var baseYaw=actor.transform.rotation;
                    var planted=actor.transform.position;
                    yield return new WaitForSeconds(.6f);
                    // Update restores the clean clip; sample the final rendered pose
                    // after LateUpdate has distributed gaze across the neck.
                    yield return new WaitForEndOfFrame();
                    Debug.Log($"Watch fixture active={actor.Watching} yaw={Quaternion.Angle(baseYaw,actor.transform.rotation)} head={Quaternion.Angle(neutral,head.rotation)}");
                    Check(actor.Watching && Vector3.Distance(planted,actor.transform.position)<.01f && Quaternion.Angle(baseYaw,actor.transform.rotation)<.5f &&
                        Quaternion.Angle(neutral,head.rotation)>10,"Head turn without body rotation");
                    ScreenCapture.CaptureScreenshot(Path.Combine(folder,"Pachy-watch.png"));
                    yield return new WaitForSeconds(.15f);
                    var wall=new GameObject("Watch occluder");
                    wall.transform.position=aim+gaze*3;
                    wall.AddComponent<BoxCollider>().size=Vector3.one*2;
                    Physics.SyncTransforms();
                    yield return new WaitForSeconds(.35f);
                    Check(!actor.Watching,"Stare leaked through cover");
                    actor.enabled=false;
                    UnityEngine.Object.Destroy(wall);
                    Frame(aim);
                    yield return new WaitForSeconds(.35f);
                }
                var skin=Array.Find(actor.GetComponentsInChildren<SkinnedMeshRenderer>(),s=>s.enabled);
                var baked=new Mesh();
                skin.BakeMesh(baked);
                var reference=baked.vertices;
                var indices=baked.triangles;
                actor.TakeDamage(10000);
                yield return new WaitForSeconds(1.8f);
                var joints=actor.GetComponentsInChildren<ConfigurableJoint>();
                Check(joints.Length>=8 && cargo.TryClaim(viewer.netId),"No claimed articulation "+pair.Key);
                for(int phase=0;phase<2;phase++)
                {
                    bool reel=phase==1;
                    var start=cargo.Body.worldCenterOfMass;
                    var end=start+(reel ? Vector3.forward : Vector3.right)*6;
                    float gap=0;
                    for(int i=0;i<70;i++)
                    {
                        cargo.PullTowards(end,reel ? .7f : 1.15f,reel ? 4 : cargo.IsLarge ? .95f : 1.8f,
                            reel || cargo.IsLarge ? 12 : 17,reel);
                        yield return new WaitForFixedUpdate();
                        foreach(var joint in joints)
                            gap=Mathf.Max(gap,Vector3.Distance(joint.transform.TransformPoint(joint.anchor),
                                joint.connectedBody.transform.TransformPoint(joint.connectedAnchor)));
                    }
                    var center=cargo.Body.worldCenterOfMass;
                    float travel=Vector3.Dot(center-start,(end-start).normalized);
                    Debug.Log($"Traction {pair.Key} reel={reel} travel={travel:F3} maxGap={gap:F4}");
                    Frame(center);
                    yield return new WaitForSeconds(.1f);
                    skin.BakeMesh(baked);
                    var vertices=baked.vertices;
                    float worst=0;
                    int left=0,right=0;
                    foreach(var vertex in vertices) Check(float.IsFinite(vertex.sqrMagnitude),"Invalid skin");
                    for(int j=0;j<indices.Length;j++)
                    {
                        int l=indices[j], r=indices[j%3==2 ? j-2 : j+1];
                        float error=Vector3.Distance(vertices[l],vertices[r])-Vector3.Distance(reference[l],reference[r]);
                        if(error>worst) { worst=error; left=l; right=r; }
                    }
                    Check(worst<length*.10f,"Excessive skin stretch "+pair.Key+" "+worst);
                    Debug.Log($"SkinEdge {pair.Key} {skin.name} {skin.rootBone.name} max={worst:F4} at={left},{right} start={reference[left]:F3},{reference[right]:F3} end={vertices[left]:F3},{vertices[right]:F3} bounds={baked.bounds.size:F3}");
                    ScreenCapture.CaptureScreenshot(Path.Combine(folder,pair.Key+(reel ? "-reel.png" : "-drag.png")));
                    yield return new WaitForSeconds(.22f);
                    Check(travel>.1f && gap<.08f,"Traction failed "+pair.Key+" travel="+travel+" gap="+gap);
                }
                UnityEngine.Object.Destroy(baked);
            }
        }

        // Translate the recorded outward facing to the last supported strip.
        // This tests prevention, not recovery from an already unsupported pose.
        private static void CheckBridgeTurn(PrototypeHuntTarget actor)
        {
            var motor=actor.GetComponent<CharacterController>();
            var root=actor.transform;
            var previous=root.position;
            var facing=root.rotation;
            var outward=new Vector3(-.0183221f,0,.01855439f);
            var safe=new Vector3(.110656f,0,-.993859f).normalized;
            try
            {
                foreach(int hz in new[]{30,60,120,200})
                foreach(int side in new[]{-1,1})
                {
                    motor.enabled=false;
                    var start=new Vector3(57.01f,1,70.16512f);
                    Check(Physics.Raycast(start,Vector3.down,out var floor,2,Physics.DefaultRaycastLayers,
                        QueryTriggerInteraction.Ignore),"Missing east bridge shoulder");
                    start.y=floor.point.y+motor.skinWidth;
                    root.SetPositionAndRotation(start,Quaternion.LookRotation(outward));
                    motor.enabled=true;
                    Physics.SyncTransforms();
                    Check(!ForestHabitat.CanStep(start,start+outward,motor) &&
                        ForestHabitat.CanStep(start,start+safe*outward.magnitude,motor),"Bridge hazard control");
                    for(int i=0;i<hz+hz/2;i++)
                    {
                        actor.Animal.ReplayBridgeTurn(safe*3,side,1f/hz,i==0);
                        Check(root.position.x>=57 && root.position.y>-.17f,
                            $"Bridge drift at {hz} Hz frame {i}: {root.position:F4}");
                    }
                    Check(start.z-root.position.z>.35f,$"Bridge turn did not advance at {hz} Hz: {root.position:F4}");
                    Debug.Log($"Bridge turn {hz} Hz side={side} final={root.position:F4}");
                }
            }
            finally
            {
                motor.enabled=false;
                root.SetPositionAndRotation(previous,facing);
                Physics.SyncTransforms();
            }
        }

#endif
        private static void InspectOutcrop(PrototypeHuntTarget actor,Vector3 feet)
        {
            var motor=actor.GetComponent<CharacterController>();
            int clear=0;
            var counts=new Dictionary<string,int>();
            for(int angle=0;angle<360;angle++)
            {
                var dir=Quaternion.Euler(0,angle,0)*Vector3.forward;
                if(ForestHabitat.CanStep(feet,feet+dir*.82f,motor)) clear++;
                string reason="clear";
                float y=feet.y;
                for(int step=1;step<=2;step++)
                {
                    var p=feet+dir*(.41f*step);
                    p.y=y+1.5f;
                    if(!Physics.Raycast(p,Vector3.down,out var hit,3,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                    { reason="no support"; break; }
                    if(hit.normal.y<.788f) { reason="steep "+hit.collider.name; break; }
                    if(hit.point.y<-.92f || Mathf.Abs(hit.point.y-y)>.35f+.79f*.41f)
                    { reason="height "+hit.collider.name; break; }
                    y=hit.point.y;
                    var low=hit.point+Vector3.up*(motor.radius*1.28f+motor.skinWidth);
                    var high=hit.point+Vector3.up*(motor.height-motor.radius+motor.skinWidth);
                    var overlaps=Physics.OverlapCapsule(low,high,motor.radius,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                    if(overlaps.Length>0) { reason="overlap "+overlaps[0].name; break; }
                }
                counts.TryGetValue(reason,out var n);
                counts[reason]=n+1;
            }
            Debug.Log($"River support {actor.name} at {feet:F3} accepted={clear}/360 probes={string.Join(", ",counts)}");
        }

        // Replay the recorded approach and subsequent sampled goal changes.
        // Heading at entry is estimated from consecutive positions. Exercise
        // both avoidance preferences because the old recording lacked that bit.
        private static void ReplayOutcrop(PrototypeHuntTarget actor,bool large,Vector3 shift,bool verify=false)
        {
            var motor=actor.GetComponent<CharacterController>();
            var root=actor.transform;
            var previous=root.position;
            var facing=root.rotation;
            var a=large ? new Vector3(12.480f,.573f,77.922f) : new Vector3(12.489f,.574f,77.249f);
            var b=large ? new Vector3(12.544f,.544f,76.772f) : new Vector3(12.561f,.309f,76.157f);
            var trapped=large ? new Vector3(12.316f,.121f,75.665f) : new Vector3(12.314f,.121f,75.693f);
            var goals=large ? new[]{new Vector2(13.187f,73.736f),new Vector2(13.615f,63.147f),
                new Vector2(11.940f,60.514f),new Vector2(11.529f,62.858f),new Vector2(24.026f,62.524f),
                new Vector2(23.863f,63.646f),new Vector2(17.344f,61.459f),new Vector2(10.904f,68.544f),
                new Vector2(-3.253f,77.360f)} :
                new[]{new Vector2(21.289f,63.130f),new Vector2(-4.759f,72.638f),new Vector2(-2.327f,89.999f),
                new Vector2(1.141f,72.614f),new Vector2(15.218f,60.831f),new Vector2(19.428f,61.690f),
                new Vector2(-.051f,62.052f),new Vector2(11.862f,81.916f)};
            int[] seconds=large ? new[]{0,4,5,6,7,8,10,11,12} : new[]{0,3,5,6,7,8,9,11};
            try
            {
                foreach(int side in new[]{-1,1})
                for(int entry=0;entry<3;entry++)
                {
                    Vector3 start=entry==0 ? a : entry==1 ? b : trapped;
                    var direction=entry==0 ? b-a : trapped-b;
                    direction.y=0;
                    if(shift!=Vector3.zero)
                    {
                        Check(Physics.Raycast(start+Vector3.up*1.5f,Vector3.down,out var floor,3,
                            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore),"Missing replay support");
                        start.y=floor.point.y+motor.skinWidth;
                    }
                    root.SetPositionAndRotation(start,Quaternion.LookRotation(direction));
                    motor.enabled=true;
                    Physics.SyncTransforms();
                    int goal=0;
                    float nearest=float.PositiveInfinity,exit=0;
                    for(int frame=entry*50;frame<15*50;frame++)
                    {
                        if(goal<goals.Length && (goal==0 || frame==seconds[goal]*50))
                        {
                            var g=goals[goal];
                            actor.Animal.StageRoam(new Vector3(g.x,0,g.y),side,goal==0);
                            goal++;
                        }
                        if(actor.Animal.State==Wildlife.Activity.Roam) actor.Animal.Move(.02f);
                        var delta=root.position-trapped;
                        delta.y=0;
                        nearest=Mathf.Min(nearest,delta.magnitude);
                        if(frame>=150) exit=Mathf.Max(exit,delta.magnitude);
                    }
                    if(verify)
                    {
                        var final=root.position-trapped;
                        final.y=0;
                        Check(final.magnitude>1f,$"Outcrop regression {actor.name} entry={entry} side={side} final={root.position:F3}");
                    }
                    Debug.Log($"Rock steering {actor.name} shift={shift:F3} entry={entry} side={side} nearest={nearest:F3} maxAfter3s={exit:F3} final={root.position:F3}");
                    motor.enabled=false;
                }
            }
            finally
            {
                motor.enabled=false;
                root.SetPositionAndRotation(previous,facing);
                Physics.SyncTransforms();
            }
        }

        // Compare local rock offsets only in the disposable host. Re-sample
        // support under each shifted pose and restore the original transform.
        private static void CompareOutcrop(PrototypeHuntTarget para,PrototypeHuntTarget raptor)
        {
            var center=new Vector3(12.187619f,-.45485753f,75.49556f);
            var rocks=Physics.OverlapSphere(center,1f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            var rock=Array.Find(rocks,c=>c.name=="River outcrop" && (c.transform.position-center).sqrMagnitude<.03f);
            Check(rock,"Missing original north outcrop");
            var initial=rock.transform.position;
            // Exercise the real motor along the accepted stride nearest north.
            // This measures physical clearance only, not an AI decision.
            void WalkOut(PrototypeHuntTarget actor,float x,float z)
            {
                var motor=actor.GetComponent<CharacterController>();
                var previous=actor.transform.position;
                Check(!motor.enabled,"Expected isolated outcrop controller");
                Check(Physics.Raycast(new Vector3(x,2,z),Vector3.down,out var support,5,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore),"Missing north support");
                var feet=support.point+Vector3.up*motor.skinWidth;
                Vector3 direction=Vector3.zero;
                int open=0;
                for(int a=0;a<360;a++)
                {
                    var trial=Quaternion.Euler(0,a,0)*Vector3.forward;
                    if(!ForestHabitat.CanStep(feet,feet+trial*.82f,motor)) continue;
                    if(open++==0 || trial.z>direction.z) direction=trial;
                }
                try
                {
                    actor.transform.position=feet;
                    motor.enabled=true;
                    Physics.SyncTransforms();
                    if(open>0)
                        for(int n=0;n<34;n++) motor.Move((direction*1.2f+Vector3.down*7)*.02f);
                    var travel=actor.transform.position-feet;
                    Debug.Log($"Rock motor {actor.name} start={feet:F3} open={open} direction={direction:F3} travel={travel:F3} progress={Vector3.Dot(travel,direction):F3}");
                }
                finally
                {
                    motor.enabled=false;
                    actor.transform.position=previous;
                    Physics.SyncTransforms();
                }
            }
            void Measure(PrototypeHuntTarget actor,Vector3 pose,Vector3 offset)
            {
                var motor=actor.GetComponent<CharacterController>();
                var feet=pose+offset;
                Check(Physics.Raycast(feet+Vector3.up*1.5f,Vector3.down,out var hit,3,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore),"Missing candidate support");
                feet.y=hit.point.y+motor.skinWidth;
                var low=feet+Vector3.up*motor.radius;
                var high=feet+Vector3.up*(motor.height-motor.radius);
                var overlaps=Physics.OverlapCapsule(low,high,motor.radius,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                int accepted=0;
                for(int a=0;a<360;a++)
                {
                    var dir=Quaternion.Euler(0,a,0)*Vector3.forward;
                    if(ForestHabitat.CanStep(feet,feet+dir*.82f,motor)) accepted++;
                }
                Debug.Log($"Rock trial {actor.name} offset={offset:F3} feet={feet:F3} sameSupport={hit.collider==rock} overlap={overlaps.Length} open={accepted}");
            }
            try
            {
                var offsets=new List<Vector3>{Vector3.zero};
                for(int x=-4;x<=4;x++)
                    foreach(float z in new[]{.14f,.15f,.155f,.16f})
                        offsets.Add(new Vector3(x*.01f,0,z));
                foreach(var offset in offsets)
                {
                    rock.transform.position=center+offset;
                    Physics.SyncTransforms();
                    Measure(para,new Vector3(12.316f,.121f,75.665f),offset);
                    Measure(raptor,new Vector3(12.314f,.121f,75.693f),offset);
                    if(offset==Vector3.zero || (offset.z>=.12f && offset.z<=.22f))
                    {
                        ReplayOutcrop(para,true,offset);
                        ReplayOutcrop(raptor,false,offset);
                    }
                    if(offset.z>=.12f && offset.z<=.22f)
                    {
                        WalkOut(para,12.316f,75.665f);
                        WalkOut(para,12.316f+offset.x,75.665f+offset.z);
                        WalkOut(raptor,12.314f,75.693f);
                        WalkOut(raptor,12.314f+offset.x,75.693f+offset.z);
                    }
                }
            }
            finally
            {
                rock.transform.position=initial;
                Physics.SyncTransforms();
            }
        }

        internal static IEnumerator Run(string folder)
        {
            var launchArgs=Environment.GetCommandLineArgs();
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
            bool? cohortArm=CohortArm(launchArgs);
#endif
            string mealCase=MealCase;
            if(mealCase!=null)
            {
                Check(mealCase!="invalid" && !Array.Exists(launchArgs,a=>a.StartsWith("-cs-",
                    StringComparison.Ordinal) && a!="-cs-wildlife-check" && a!="-cs-meal-check" &&
                    a!="-cs-meal-case"),"Expected a single isolated meal check and valid case");
                NetworkServer.listen=false;
            }
            var evidence=WildlifePairEvidence.Current;
            var manager=UnityEngine.Object.FindAnyObjectByType<PrototypeSessionManager>();
            if (manager.transport is PortTransport transport) transport.Port=17984;
            // Optional second Windows process uses only replicated observations.
            if (Array.Exists(launchArgs,arg=>arg=="-cs-observe"))
            {
                manager.networkAddress="127.0.0.1";
                manager.StartClient();
                var live=new HashSet<uint>();
                var killed=new HashSet<uint>();
                bool feeding=false;
                float timeout=Time.realtimeSinceStartup+95;
                while(Time.realtimeSinceStartup<timeout)
                {
                    yield return new WaitForSecondsRealtime(.05f);
                    if (!NetworkClient.ready) continue;
                    bool paid=false, released=false;
                    foreach(var entry in NetworkClient.spawned)
                    {
                        if(!entry.Value || !entry.Value.TryGetComponent<PrototypeHuntTarget>(out var target)) continue;
                        Check(target.Animal==null,"Client created a wildlife brain");
                        var body=target.GetComponent<PrototypeCarcass>();
                        if(target.IsDead) Check(target.Meal==Wildlife.Activity.Rest,"Dead actor still eating");
                        if(body.SpeciesKey=="Compsognathus")
                        {
                            if(!target.IsDead && body.Value==90) live.Add(entry.Key);
                            if(target.IsDead && live.Contains(entry.Key) && body.Value==68) killed.Add(entry.Key);
                            paid|=killed.Contains(entry.Key) && body.Value==54;
                        }
                        if(body.SpeciesKey=="TRex")
                        {
                            feeding|=killed.Count>0 && target.Meal==Wildlife.Activity.Feed;
                            released|=feeding && target.Meal==Wildlife.Activity.Rest;
                        }
                    }
                    bool linked=evidence==null || evidence.Poll();
                    if(paid && released && linked) { manager.StopClient(); yield break; }
                }
                throw new InvalidOperationException($"Observer timeout live={live.Count} kills={killed.Count} feed={feeding}");
            }
            bool observeNight=Array.IndexOf(launchArgs,"-cs-wildlife-night")>=0;
            bool captureContacts=observeNight && Array.IndexOf(launchArgs,"-cs-wildlife-contacts")>=0;
            // A standalone trace never needs a public socket. Preserve the separate paired fixture.
            if(StrideOnly || (captureContacts && Array.IndexOf(launchArgs,"-cs-paired")<0)) NetworkServer.listen=false;
            manager.StartHost();
            float end=Time.realtimeSinceStartup+20;
            while (PrototypePlayer.Active.Count==0 && Time.realtimeSinceStartup<end) yield return null;
            Check(PrototypePlayer.Active.Count==1,"Host spawn");
            var viewer=PrototypePlayer.Active[0];
            bool paired=Array.Exists(launchArgs,arg=>arg=="-cs-paired");
            if(paired)
            {
                File.WriteAllText(Path.Combine(folder,"ready.txt"),"Waiting for observer");
                while(PrototypePlayer.Active.Count<2 && Time.realtimeSinceStartup<end+25) yield return null;
                Check(PrototypePlayer.Active.Count==2,"Missing observer");
            }
            manager.BeginOrEndNight(viewer);
            yield return new WaitForSeconds(.65f);
            var animals=UnityEngine.Object.FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None);
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
            if(mealCase!=null)
            {
                Check(!NetworkServer.listen && PrototypePlayer.Active.Count==1 &&
                    viewer.ApplyDevelopmentAction(0) && viewer.SetDevelopmentFlashlight(false,false) &&
                    viewer.StageDevelopmentView(new Vector3(90,120,-60),Vector3.zero),
                    "Meal fixture requires an isolated local viewer");
                using var meal=WildlifeMealCheck.Run(animals,mealCase);
                while(meal.MoveNext()) yield return meal.Current;
                yield break;
            }
#endif
            var starts=new Dictionary<PrototypeHuntTarget,Vector3>();
            var roster=new Dictionary<string,PrototypeHuntTarget>();
            foreach (var a in animals)
            {
                var body=a.GetComponent<PrototypeCarcass>();
                Check(a.Animal!=null && !a.IsDead && a.GetComponentInChildren<Animator>().isInitialized,"No living rig "+body.SpeciesKey);
                CheckMealPose(a, body.SpeciesKey);
                roster[body.SpeciesKey]=a;
                starts[a]=a.transform.position;
            }
            Check(roster.Count==6,"Spawned "+string.Join(", ",roster.Keys));
            Check(manager.Run.Offers.Count==3,"Missing sightings");
            foreach(string offer in manager.Run.Offers) Check(roster.ContainsKey(offer.Split('|')[0]),"Invalid flyer");
            if(StrideOnly)
            {
                foreach(var actor in animals) actor.enabled=false;
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
                if(Array.IndexOf(launchArgs,"-cs-haul-check")>=0)
                {
                    using var hauling=CheckTraction(roster,viewer,folder);
                    while(hauling.MoveNext()) yield return hauling.Current;
                    yield break;
                }
#endif
                var strideActor=roster["Compsognathus"];
                CheckStrides(strideActor);
                // Disabled targets remain in the host index. Remove other animals
                // for this terminal fixture only, including their solid controllers.
                foreach(var other in animals)
                {
                    if (other==strideActor) continue;
                    other.Animal.Remove();
                    other.GetComponent<CharacterController>().enabled=false;
                }
                if(Array.IndexOf(launchArgs,"-cs-outcrop-check")>=0)
                {
                    InspectOutcrop(roster["Parasaurolophus"],new Vector3(12.316f,.121f,75.665f));
                    InspectOutcrop(roster["Raptor"],new Vector3(12.314f,.121f,75.693f));
                    // East bridge run 647226642. A perch without valid support
                    // under the root cannot be diagnosed by endpoint counts alone.
                    var edge=new Vector3(56.628f,-.187f,70.221f);
                    foreach(var hit in Physics.RaycastAll(edge+Vector3.up*2,Vector3.down,6,
                        Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                        Debug.Log($"East support {hit.collider.name} y={hit.point.y:F4} normal={hit.normal:F3} bounds={hit.collider.bounds}");
                    foreach(var c in Physics.OverlapSphere(edge,.6f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                        Debug.Log($"East contact candidate {c.name} bounds={c.bounds}");
                    InspectOutcrop(roster["Pachycephalosaurus"],edge);
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
                    CheckBridgeTurn(roster["Pachycephalosaurus"]);
#endif
                    if(Array.IndexOf(launchArgs,"-cs-rock-verify")>=0)
                    {
                        var correction=new Vector3(.04f,0,.14f);
                        ReplayOutcrop(roster["Parasaurolophus"],true,correction,true);
                        ReplayOutcrop(roster["Raptor"],false,correction,true);
                    }
                    if(Array.IndexOf(launchArgs,"-cs-rock-trials")>=0)
                        CompareOutcrop(roster["Parasaurolophus"],roster["Raptor"]);
                }
                var bankCheck=CheckAiEscape(strideActor,23,new Vector3(-16.436f,-.956f,65.193f),true);
                while(bankCheck.MoveNext()) yield return bankCheck.Current;
                var treeCheck=CheckAiEscape(strideActor,24,new Vector3(-43.856f,.603f,20.287f),false);
                while(treeCheck.MoveNext()) yield return treeCheck.Current;
                if(Array.IndexOf(launchArgs,"-cs-overhang-check")>=0)
                {
                    var rock=CheckOverhangExit(strideActor,26,new Vector3(-56.576f,-.035f,48.471f));
                    while(rock.MoveNext()) yield return rock.Current;
                    var log=CheckOverhangExit(strideActor,27,new Vector3(-68.951f,-.05f,42.651f));
                    while(log.MoveNext()) yield return log.Current;
                }
                if(Array.IndexOf(launchArgs,"-cs-slope-check")>=0)
                {
                    var first=CheckSlopeExit(strideActor,24,new Vector3(-34.454f,4.955f,20.973f));
                    while(first.MoveNext()) yield return first.Current;
                    var second=CheckSlopeExit(strideActor,25,new Vector3(-24.274f,1.524f,24.290f));
                    while(second.MoveNext()) yield return second.Current;
                    // A different night exposed a narrow descent between the original bearings.
                    var narrow=CheckSlopeExit(strideActor,25,new Vector3(-37.105f,2.976f,17.217f));
                    while(narrow.MoveNext()) yield return narrow.Current;
                }
                yield break;
            }
            viewer.CmdPickOffer(1);
            yield return new WaitForSeconds(.3f);
            Check(manager.Run.SelectedOffer==1,"Cannot take optional flyer");
            Check(ForestHabitat.TryPlants(new Vector3(-58,0,108),out var plant),"No real feeding sites");
            Check(ForestHabitat.TryWater(new Vector3(-75,0,50),out var water),"No real drinking sites");
            yield return new WaitForSeconds(9);
            int movers=0;
            foreach(var a in animals)
            {
                Debug.Log("Ecology "+a.name+" "+a.Animal.State+" travel "+Vector3.Distance(starts[a],a.transform.position));
                if (Vector3.Distance(starts[a],a.transform.position)>.6f) movers++;
            }
            Check(movers>=3,"Only "+movers+" animals moved");
            Debug.Log("Wildlife: "+movers+"/"+animals.Length+" moved, food "+plant+" water "+water);
            // Stage the two additions under neutral inspection light without redirecting production AI.
            RenderSettings.ambientLight=new Color(.55f,.58f,.62f);
            foreach(var lamp in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if(lamp.type==LightType.Directional) lamp.intensity=1;
            Check(viewer.ApplyDevelopmentAction(0),"Inspection flight unavailable");
            viewer.SetDevelopmentFlashlight(true,false);
            foreach (var a in animals) a.enabled=false;
            foreach (string species in new[]{"Compsognathus","Pachycephalosaurus"})
            {
                var a=roster[species];
                var body=a.GetComponent<PrototypeCarcass>();
                float length=body.BodyLengthMetres;
                var aim=a.transform.position+Vector3.up*body.FittedDimensionsMetres.y*.54f;
                var eye=aim+a.transform.right*length*1.08f+Vector3.up*length*.18f;
                Check(viewer.StageDevelopmentView(eye-Vector3.up*viewer.EyeHeight,aim),"Cannot stage "+species);
                yield return new WaitForSeconds(.45f);
                ScreenCapture.CaptureScreenshot(Path.Combine(folder,species+".png"));
                yield return new WaitForSeconds(.4f);
            }
            // Exercise actual food/water destinations with the ordinary locomotion code.
            var grazer=roster["Parasaurolophus"];
            void Place(PrototypeHuntTarget animal, Vector3 point)
            {
                var c=animal.GetComponent<CharacterController>();
                c.enabled=false;
                animal.transform.position=point+Vector3.up*.08f;
                c.enabled=true;
                Physics.SyncTransforms();
            }
            Place(grazer,water+Vector3.back*2);
            grazer.Animal.ProbeNeeds(.1f,.1f);
            grazer.Animal.Move(.016f);
            Check(grazer.Animal.State!=Wildlife.Activity.Drink && grazer.Animal.State!=Wildlife.Activity.Graze,"Unneeded meal");
            grazer.Animal.ProbeNeeds(.1f,.9f);
            grazer.Animal.Move(.016f);
            Check(grazer.Animal.State==Wildlife.Activity.Drink,"No drinking decision: "+grazer.Animal.State);
            for(int i=0;i<180 && grazer.Animal.Thirst>.2f;i++) grazer.Animal.Move(.05f);
            Check(grazer.Animal.Thirst<.2f,"Could not drink at "+grazer.transform.position+" site "+water);
            Check(ForestHabitat.TryPlants(new Vector3(-91,0,28),out plant),"No herbivore patch");
            Place(grazer,plant);
            grazer.Animal.ProbeNeeds(.92f,.1f);
            grazer.Animal.Move(.016f);
            Check(grazer.Animal.State==Wildlife.Activity.Graze,"No grazing decision: "+grazer.Animal.State);
            for(int i=0;i<320 && grazer.Animal.Hunger>.2f;i++) grazer.Animal.Move(.05f);
            Check(grazer.Animal.Hunger<.2f,"Could not graze near "+plant);
            // An elevated runway keeps real controllers, sight, physics and server
            // updates active without unrelated forest encounters or hidden terrain.
            var rex=roster["TRex"];
            var compy=roster["Compsognathus"];
            var remains=compy.GetComponent<PrototypeCarcass>();
            var origin=new Vector3(-44,150,32);
            var runway=new GameObject("Wildlife check runway");
            runway.transform.position=origin+Vector3.down*.5f;
            runway.AddComponent<BoxCollider>().size=new Vector3(160,1,60);
            var wall=new GameObject("Wildlife check obstruction");
            wall.transform.position=origin+new Vector3(1.7f,4,0);
            wall.AddComponent<BoxCollider>().size=new Vector3(.2f,8,50);
            Check(!rex.IsDead && !compy.IsDead && compy.CurrentHealth==compy.MaxHealth,
                "Hunt fixtures injured before staging, seed "+Wildlife.NightSeed);
            int before=remains.Value;
            string identity=remains.CargoId;
            float health=compy.CurrentHealth;
            void Stage(float hunger,float gap,bool blocked)
            {
                wall.SetActive(blocked);
                rex.transform.forward=compy.transform.forward=Vector3.right;
                Place(rex,origin);
                Place(compy,origin+Vector3.right*gap);
                rex.Animal.ProbeNeeds(hunger,.1f);
                compy.Animal.ProbeNeeds(.1f,.1f);
                rex.enabled=compy.enabled=true;
            }
            string Snapshot() => $"rex={rex.Animal.State} meal={rex.Meal} prey={compy.Animal.State} " +
                $"gap={Vector3.Distance(rex.transform.position,compy.transform.position):F2} " +
                $"health={compy.CurrentHealth} hunger={rex.Animal.Hunger:F2} value={remains.Value}";
            Stage(.1f,2.6f,false);
            float deadline=Time.time+1.4f;
            do
            {
                yield return null;
                Check(rex.Animal.State!=Wildlife.Activity.Hunt && rex.Animal.State!=Wildlife.Activity.Feed &&
                    compy.CurrentHealth==health,"Satiated predator attacked "+Snapshot());
            } while(Time.time<deadline);
            Stage(.95f,2.6f,true);
            deadline=Time.time+1.4f;
            do
            {
                yield return null;
                Check(rex.Animal.State!=Wildlife.Activity.Hunt && compy.Animal.State!=Wildlife.Activity.Flee &&
                    compy.CurrentHealth==health,"Detected through cover "+Snapshot());
            } while(Time.time<deadline);

            Stage(.95f,5.4f,false);
            yield return null;
            Check(rex.Animal.State==Wildlife.Activity.Hunt && compy.Animal.State==Wildlife.Activity.Flee,
                "Missing initial sight "+Snapshot());
            wall.SetActive(true);
            Physics.SyncTransforms();
            bool searched=false;
            deadline=Time.time+4;
            do
            {
                yield return null;
                searched|=rex.Animal.State==Wildlife.Activity.Search;
                Check(compy.CurrentHealth==health,"Bite through cover "+Snapshot());
            } while(Time.time<deadline);
            Check(searched && rex.Animal.State!=Wildlife.Activity.Search && rex.Animal.State!=Wildlife.Activity.Hunt &&
                compy.Animal.State!=Wildlife.Activity.Flee,"Stale sight or fear "+Snapshot());
            Debug.Log("Wildlife controls passed: satiation, obstruction, search and escape expiry");

            if (evidence != null) foreach (var tick in evidence.Sync("live", rex, compy)) yield return tick;
            Stage(.95f,5.4f,false);
            float start=Time.time;
            bool pursued=false,escaped=false,ate=false;
            int deaths=0,after=0;
            bool wasDead=false;
            var lastMeal=Wildlife.Activity.Rest;
            var previous=Wildlife.Activity.Rest;
            var lastPrey=Wildlife.Activity.Rest;
            do
            {
                yield return null;
                var state=rex.Animal.State;
                if (previous!=state || lastMeal!=rex.Meal || lastPrey!=compy.Animal.State || wasDead!=compy.IsDead)
                    Debug.Log($"Hunt +{Time.time-start:F2}s "+Snapshot());
                lastMeal=rex.Meal;
                previous=state;
                lastPrey=compy.Animal.State;
                pursued|=state==Wildlife.Activity.Hunt && rex.transform.position.x>origin.x+.5f;
                escaped|=lastPrey==Wildlife.Activity.Flee && compy.transform.position.x>origin.x+5.6f;
                if (!wasDead && compy.IsDead)
                {
                    deaths++;
                    after=remains.Value;
                    Check(pursued && escaped && after==Mathf.RoundToInt(before*.75f) && remains.Edible,"Invalid kill "+Snapshot());
                    if (evidence != null) foreach (var tick in evidence.Sync("death", rex, compy)) yield return tick;
                }
                wasDead=compy.IsDead;
                if (evidence != null && !ate && wasDead && rex.Meal==Wildlife.Activity.Feed) foreach (var tick in evidence.Sync("feed", rex, compy)) yield return tick;
                ate|=wasDead && rex.Meal==Wildlife.Activity.Feed;
                if (ate && rex.Animal.Hunger<.2f) break;
            } while(Time.time-start<20);
            Check(deaths==1 && ate && rex.Animal.Hunger<.2f && rex.Meal==Wildlife.Activity.Rest &&
                remains.Value==Mathf.RoundToInt(before*(.75f-.15f)) && remains.Value>0 && remains.Edible && !string.IsNullOrEmpty(identity) &&
                identity==remains.CargoId && !remains.Body.isKinematic,"Hunt incomplete "+Snapshot());
            Debug.Log($"Hunt passed: salvage {before} -> {after} -> {remains.Value}, "+Snapshot());
            if (evidence != null) foreach (var tick in evidence.Sync("release", rex, compy)) yield return tick;
            if(paired && evidence==null)
            {
                // Let the client see the last value before crew wipe and reset.
                float until=Time.realtimeSinceStartup+8;
                while(PrototypePlayer.Active.Count>1 && Time.realtimeSinceStartup<until) yield return null;
                Check(PrototypePlayer.Active.Count==1,"Observer did not acknowledge feeding");
            }
            // Reopen the meal to exercise interruption before any additional serving.
            for(int attempt=0;attempt<2;attempt++)
            {
                rex.Animal.ProbeNeeds(.95f,.1f);
                float wait=Time.time+5;
                while(rex.Meal!=Wildlife.Activity.Feed && Time.time<wait) yield return null;
                Check(rex.Meal==Wildlife.Activity.Feed,"Missing interruption fixture "+Snapshot());
                if (evidence != null) foreach (var tick in evidence.Sync(attempt==0 ? "refeed" : "finalfeed", rex, compy)) yield return tick;
                rex.TakeDamage(attempt==0 ? 1 : 10000);
                Check(rex.IsDead==(attempt==1) && rex.Meal==Wildlife.Activity.Rest &&
                    rex.Animal.Meal==Wildlife.Activity.Rest && remains.Value==54,"Meal interruption "+Snapshot());
                if (evidence != null) foreach (var tick in evidence.Sync(attempt==0 ? "interrupted" : "fatal", rex, compy)) yield return tick;
            }
            if(evidence!=null)
            {
                // Let the client see the last value before crew wipe and reset.
                float until=Time.realtimeSinceStartup+8;
                while(PrototypePlayer.Active.Count>1 && Time.realtimeSinceStartup<until) yield return null;
                Check(PrototypePlayer.Active.Count==1,"Observer did not acknowledge feeding");
            }
            rex.enabled=compy.enabled=false;
            UnityEngine.Object.Destroy(wall);
            // Keep the floor under both ragdolls until the existing rig checks finish.
            foreach(var pair in roster)
            {
                var a=pair.Value;
                if(!a.IsDead) a.TakeDamage(10000);
            }
            yield return new WaitForSeconds(1.7f);
            foreach (var pair in roster)
            {
                var fall=pair.Value.GetComponent<PrototypeCreatureRagdoll>();
                Check(fall && fall.IsActive && fall.ArticulatedBodyCount>=8,"Ragdoll missing: "+pair.Key);
                foreach (var part in pair.Value.GetComponentsInChildren<Rigidbody>())
                    Check(!part.isKinematic && Vector3.Distance(part.position,pair.Value.transform.position)<16,"Detached "+pair.Key+"/"+part.name);
            }
            UnityEngine.Object.Destroy(runway);
            Check(viewer.StageDevelopmentView(new Vector3(0,.25f,12),new Vector3(0,1,18)),"Player setup");
            viewer.ApplyDevelopmentAction(0);
            yield return new WaitForSeconds(.4f);
            viewer.ReceiveImpact(999,new Vector3(1,0,2));
            yield return new WaitForSeconds(1.55f);
            Check(viewer.Fall!=null && viewer.Fall.Active && viewer.Fall.BodyCount==11,"No player ragdoll");
            Check(viewer.Fall.MaxJointError<.25f && Vector3.Distance(viewer.Fall.PelvisPosition,viewer.transform.position)<6,
                "Player joint separation "+viewer.Fall.MaxJointError);
            // The first-person view stays at eye height after death. Frame the actual
            // pelvis after player LateUpdate for this inspection frame only.
            var camera = Camera.main;
            void FrameFall(UnityEngine.Rendering.ScriptableRenderContext context, Camera current)
            {
                if (current != camera) return;
                var centre = viewer.Fall.PelvisPosition;
                current.transform.position = centre + new Vector3(1.6f, 2.1f, -.9f);
                current.transform.LookAt(centre);
            }
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += FrameFall;
            try
            {
                ScreenCapture.CaptureScreenshot(Path.Combine(folder,"crew-fall.png"));
                yield return new WaitForEndOfFrame();
            }
            finally { UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= FrameFall; }
            yield return new WaitForSeconds(2.2f);
            Check(viewer.IsAlive && viewer.InShip && !viewer.Fall.Active,"Crew reset");
            if (observeNight)
            {
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
                if(cohortArm.HasValue)
                {
                    Check(!NetworkServer.listen && PrototypePlayer.Active.Count==1 &&
                        !manager.Run.IsNightActive,"Expected isolated new observation");
                    string armFolder=Path.Combine(folder,"MaroonNight-"+PairedSeed,
                        _turnCheck?"turn":cohortArm.Value?"trial":"baseline",DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")+"-UTC");
                    Directory.CreateDirectory(armFolder);
                    Debug.Log("Compy observation "+armFolder);
                    float previousDelta=Time.captureDeltaTime;
                    try
                    {
                        Time.captureDeltaTime=.02f;
                        yield return null;
                        var run=ObserveNight(manager,viewer,armFolder,false,false,cohortArm);
                        using var job=(IDisposable)run;
                        while(run.MoveNext()) yield return run.Current;
                    }
                    finally { Time.captureDeltaTime=previousDelta; }
                    yield break;
                }
#endif
                // Forward each wait so the outer packaged check catches exceptions.
                bool captureMoves=captureContacts && Array.IndexOf(launchArgs,"-cs-wildlife-moves")>=0;
                var observation=ObserveNight(manager,viewer,folder,captureContacts,captureMoves);
                while (observation.MoveNext()) yield return observation.Current;
            }
        }

        // Test-only world coordinates in metres. Bank uses the same z split as
        // ForestHabitat, not a claim that the animal is standing on the shoreline.
        private static string SpatialSample(PrototypeHuntTarget actor)
        {
            var position=actor.transform.position;
            bool active=!actor.IsDead && actor.enabled && !actor.WaitingInCover;
            var goal=active ? actor.Animal.SampleGoal : null;
            var target=active ? actor.Animal.SampleTargetId : null;
            var heading=active ? actor.Animal.SampleHeading : null;
            string bank=position.z<70 ? "South" : "North";
            return FormattableString.Invariant($"{position.x:F3},{position.y:F3},{position.z:F3},{target},{goal?.x:F3},{goal?.y:F3},{goal?.z:F3},{bank},{heading?.x:F3},{heading?.z:F3}");
        }

#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
        // Observation only. Buffer until expiry so no per-frame CSV formatting
        // enters the sampled interval. A release is not proof of a safe landing.
        private sealed class CohortSeries : IDisposable
        {
            private readonly string folder;
            private readonly bool extended;
            private readonly List<(uint id,Wildlife brain,PrototypeHuntTarget actor,CharacterController motor)> group=new();
            private readonly List<(int frame,float dt,long wall)> frames=new(60100);
            private readonly List<(Wildlife.CohortTick tick,Vector3 feet,float remaining,float credit,
                Wildlife.Activity state,bool grounded,bool alive)> samples=new();
            private long previous;
            private int startFrame;
            private static double Us(long ticks) => ticks*(1000000.0/System.Diagnostics.Stopwatch.Frequency);
            internal CohortSeries(string path,bool trial) { folder=path; extended=trial; }

            internal void Attach(PrototypeHuntTarget[] animals)
            {
                using var roster=new StreamWriter(Path.Combine(folder,"roster.csv"),false);
                roster.WriteLine("id,species,x,y,z,yaw,hunger,thirst");
                foreach(var a in animals)
                {
                    string key=a.GetComponent<PrototypeCarcass>().SpeciesKey;
                    var brain=a.Animal;
                    var p=a.transform.position;
                    Check(a.isServer && !a.IsDead && brain!=null,"Invalid cohort roster");
                    roster.WriteLine(FormattableString.Invariant($"{a.netId},{key},{p.x:R},{p.y:R},{p.z:R},{a.transform.eulerAngles.y:R},{brain.Hunger:R},{brain.Thirst:R}"));
                    if(key!="Compsognathus") continue;
                    var motor=a.GetComponent<CharacterController>();
                    Check(motor && motor.enabled && motor.detectCollisions && brain.NightProbe==null,"Invalid cohort motor or duplicate");
                    group.Add((a.netId,brain,a,motor));
                    brain.SetNightProbe(new Wildlife.CohortProbe(extended) { checkTurn=_turnCheck });
                }
                Check(group.Count>=2,"Need multiple spawned Compys");
                samples.Capacity=60100*group.Count;
            }

            internal void Start()
            {
                startFrame=Time.frameCount;
                previous=System.Diagnostics.Stopwatch.GetTimestamp();
            }

            internal void Collect()
            {
                if(Time.frameCount==startFrame) return;
                long now=System.Diagnostics.Stopwatch.GetTimestamp();
                Check(Time.frameCount-startFrame==frames.Count+1 && Mathf.Abs(Time.deltaTime-.02f)<.00001f,
                    "Cohort frame gap or simulation timing mismatch");
                Check(!NetworkServer.listen && PrototypePlayer.Active.Count==1 && Wildlife.QueryScope==null,
                    "Lost local isolation or leaked query scope");
                frames.Add((Time.frameCount-startFrame,Time.deltaTime,now-previous));
                previous=now;
                foreach(var member in group)
                {
                    var a=member.actor;
                    var b=member.brain;
                    Check(a && a.Animal==b && b.NightProbe!=null,"Lost cohort actor");
                    var tick=b.NightProbe.tick;
                    Check(tick.moves<=1 && tick.longSearch==(extended ? tick.shortSearch-tick.shortAccepted : 0),
                        "Duplicate movement or incorrect fallback order");
                    samples.Add((tick,a.transform.position,b.TrialRemaining,b.TrialCredit,b.State,member.motor.isGrounded,!a.IsDead));
                    b.NightProbe.tick=default;
                }
            }

            internal void Complete(float duration)
            {
                int expiry=Time.frameCount-startFrame;
                Check(expiry==frames.Count+1 && Mathf.Abs(Time.deltaTime-.02f)<.00001f,"Unexpected expiry frame");
                using var clock=new StreamWriter(Path.Combine(folder,"frames.csv"),false);
                using var rows=new StreamWriter(Path.Combine(folder,"compys.csv"),false);
                clock.WriteLine("frame,dt,wallUs");
                rows.WriteLine("frame,id,alive,state,moves,moveUs,rays,overlaps,shortSearch,shortAccepted,longSearch,longAccepted,steps,releases,cancels,remaining,credit,grounded,x,y,z,turnChecks,turnStops");
                int index=0;
                foreach(var f in frames)
                {
                    clock.WriteLine(FormattableString.Invariant($"{f.frame},{f.dt:R},{Us(f.wall):F3}"));
                    foreach(var member in group)
                    {
                        var s=samples[index++];
                        var t=s.tick;
                        rows.WriteLine(FormattableString.Invariant($"{f.frame},{member.id},{s.alive},{s.state},{t.moves},{Us(t.elapsed):F3},{t.rays},{t.overlaps},{t.shortSearch},{t.shortAccepted},{t.longSearch},{t.longAccepted},{t.steps},{t.releases},{t.cancels},{s.remaining:R},{s.credit:R},{s.grounded},{s.feet.x:R},{s.feet.y:R},{s.feet.z:R},{t.turnChecks},{t.turnStops}"));
                    }
                }
                clock.Flush();
                rows.Flush();
                string summary=FormattableString.Invariant($"seed={PairedSeed} extended={extended} compys={group.Count} seconds={duration:R} expiryFrame={expiry} observedFrames={frames.Count} interval=.02");
                File.WriteAllText(Path.Combine(folder,"expiry.txt"),summary);
                Debug.Log(summary);
            }

            public void Dispose()
            {
                foreach(var member in group) member.brain.SetNightProbe(null);
            }
        }
#endif

        // Run only after the normal development host fixtures. Start a fresh night
        // so no staged needs, disabled brains, walls or test kills enter the sample.
        private static IEnumerator ObserveNight(PrototypeSessionManager manager,PrototypePlayer viewer,string folder,bool captureContacts,bool captureMoves,bool? arm=null)
        {
            Check(NetworkServer.active && Debug.isDebugBuild && PrototypePlayer.DevelopmentCheatsEnabled,"Host probe only");
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
            if(arm.HasValue)
            {
                Check(ObservationSeed==null && !NetworkServer.listen && !manager.Run.IsNightActive,
                    "Unexpected seed override or live session");
                try
                {
                    ObservationSeed=PairedSeed;
                    manager.BeginOrEndNight(viewer);
                }
                finally { ObservationSeed=null; }
                Check(Wildlife.NightSeed==PairedSeed && manager.Run.SecondsRemaining==1200f,"Unexpected seed or duration");
            }
            else
#endif
                manager.BeginOrEndNight(viewer);
            Check(manager.Run.IsNightActive,"Unable to begin observation night");
            bool expired=false;
            void RecordExpiry() => expired=true;
            var animals=UnityEngine.Object.FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None);
            Check(animals.Length>0,"Empty observation roster");
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
            using var series=arm.HasValue ? new CohortSeries(folder,arm.Value) : null;
            series?.Attach(animals);
#endif
            var killed=new HashSet<Wildlife>();
            void RecordKill(Wildlife victim) => killed.Add(victim);
            var anchors=new Vector3[animals.Length];
            var since=new float[animals.Length];
            var keys=new string[animals.Length];
            var survivors=new Dictionary<string,int>();
            float start=Time.time;
            using var contacts=captureContacts ? WildlifeContactRecorder.Attach(animals,folder,start,traceMoves:captureMoves) : null;
            for(int i=0;i<animals.Length;i++)
            {
                keys[i]=animals[i].GetComponent<PrototypeCarcass>().SpeciesKey;
                anchors[i]=animals[i].transform.position;
                since[i]=start;
            }
            using var writer=new StreamWriter(Path.Combine(folder,"night.csv"),false);
            writer.WriteLine("seed,seconds,species,id,alive,predation,hunger,thirst,state,walkingStuckSeconds,x,y,z,targetId,goalX,goalY,goalZ,bank,intendedX,intendedZ,movementMode,interrupts");
            Wildlife.Predation+=RecordKill;
            manager.Run.NightExpired+=RecordExpiry;
            try
            {
                float next=start;
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
                series?.Start();
#endif
                while (manager.Run.IsNightActive)
                {
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
                    series?.Collect();
#endif
                    if (Time.time<next) { yield return null; continue; }
                    next=Time.time+1;
                    survivors.Clear();
                    for (int i=0;i<animals.Length;i++)
                    {
                        var actor=animals[i];
                        Check(actor && actor.Animal!=null,"Unexplained despawn "+keys[i]);
                        var brain=actor.Animal;
                        bool alive=!actor.IsDead;
                        survivors.TryGetValue(keys[i],out int count);
                        survivors[keys[i]]=count+(alive ? 1 : 0);
                        // Flag five seconds of attempted locomotion within half a
                        // metre. Exclude intentional stops, cover and vertical falls.
                        var moved=actor.transform.position-anchors[i];
                        moved.y=0;
                        if (!alive || !brain.Walking || actor.WaitingInCover || moved.sqrMagnitude>=.25f)
                        {
                            anchors[i]=actor.transform.position;
                            since[i]=Time.time;
                        }
                        float stalled=Time.time-since[i];
                        writer.WriteLine(FormattableString.Invariant($"{Wildlife.NightSeed},{Time.time-start:F2},{keys[i]},{actor.netId},{alive},{killed.Contains(brain)},{brain.Hunger:F3},{brain.Thirst:F3},{brain.State},{(stalled>=5 ? stalled : 0):F1},{SpatialSample(actor)},{actor.SampleMovementMode},{brain.SampleInterrupts}"));
                    }
                    writer.Flush();
                    contacts?.Flush();
                    yield return null;
                }
                foreach (var pair in survivors)
                    Debug.Log($"Last night sample {pair.Key}: {pair.Value} alive");
                Debug.Log($"Night seed {Wildlife.NightSeed}, {Time.time-start:F1}s, {killed.Count} predation deaths");
                Check(expired,"Observation ended before the night deadline");
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
                series?.Complete(Time.time-start);
#endif
            }
            finally
            {
                Wildlife.Predation-=RecordKill;
                manager.Run.NightExpired-=RecordExpiry;
            }
        }
    }
}
