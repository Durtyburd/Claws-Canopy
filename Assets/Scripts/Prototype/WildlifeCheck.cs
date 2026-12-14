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

        internal static IEnumerator Run(string folder)
        {
            var launchArgs=Environment.GetCommandLineArgs();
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
                // Forward each wait so the outer packaged check catches exceptions.
                var observation=ObserveNight(manager,viewer,folder,captureContacts);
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

        // Run only after the normal development host fixtures. Start a fresh night
        // so no staged needs, disabled brains, walls or test kills enter the sample.
        private static IEnumerator ObserveNight(PrototypeSessionManager manager,PrototypePlayer viewer,string folder,bool captureContacts)
        {
            Check(NetworkServer.active && Debug.isDebugBuild && PrototypePlayer.DevelopmentCheatsEnabled,"Host probe only");
            manager.BeginOrEndNight(viewer);
            Check(manager.Run.IsNightActive,"Unable to begin observation night");
            bool expired=false;
            void RecordExpiry() => expired=true;
            var animals=UnityEngine.Object.FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None);
            Check(animals.Length>0,"Empty observation roster");
            var killed=new HashSet<Wildlife>();
            void RecordKill(Wildlife victim) => killed.Add(victim);
            var anchors=new Vector3[animals.Length];
            var since=new float[animals.Length];
            var keys=new string[animals.Length];
            var survivors=new Dictionary<string,int>();
            float start=Time.time;
            using var contacts=captureContacts ? WildlifeContactRecorder.Attach(animals,folder,start) : null;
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
                while (manager.Run.IsNightActive)
                {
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
            }
            finally
            {
                Wildlife.Predation-=RecordKill;
                manager.Run.NightExpired-=RecordExpiry;
            }
        }
    }
}
