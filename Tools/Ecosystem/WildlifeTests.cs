using System;
using UnityEngine;
using static ClawCanopy.Prototype.Wildlife.Activity;

namespace ClawCanopy.Prototype
{
    // Compile outside Assets via run_wildlife.py. Real decision ticks, no Unity physics.
    static class WildlifeTests
    {
        static float dt;
        static int checks;
        static void Expect(bool ok, string note)
        {
            if (!ok)
                throw new Exception($"{note} at {Time.time:F2}s, dt={dt}");
            checks++;
        }

        static void Reset()
        {
            Wildlife.BeginNight(19);
            Time.time = 0;
            CharacterController.pinned = true;
            Physics.blocked = Physics.noGround = Physics.blockPositive = false;
            Physics.occupiedX = float.NaN;
        }

        // Populate the real spatial buckets without adding a gameplay test hook.
        internal static void Site(string name,float x,float z=69)
        {
            if (!float.IsFinite(x)) return;
            const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.Static |
                System.Reflection.BindingFlags.NonPublic;
            var habitat=typeof(ForestHabitat);
            var map=habitat.GetField(name,flags).GetValue(null);
            habitat.GetMethod("Index",flags).Invoke(null,new object[]{map,new Vector3(x,0,z)});
        }

        static PrototypeHuntTarget Grazer(float hunger, float thirst, float food, float water)
        {
            Reset();
            Site("Plants",food);
            Site("Banks",water);
            var actor = new PrototypeHuntTarget(false, 0, hunger, "Parasaurolophus");
            actor.transform.position=new Vector3(0,0,69);
            actor.animal.ProbeNeeds(hunger, thirst);
            return actor;
        }

        static void Advance(PrototypeHuntTarget actor, float seconds)
        {
            int count = (int)Math.Round(seconds / dt);
            for (int i = 0; i < count; i++)
            {
                Time.time += dt;
                Time.frameCount++;
                actor.Step(dt);
            }
        }

        static void Needs()
        {
            foreach (bool blocked in new[]
            {
                false,
                true
            }

            )
            {
                // A clear probe with a pinned motor and repeated failed probes must
                // both release the commitment. The alternate site is at the feet.
                var actor = Grazer(.78f, 1, 0, 8);
                Physics.noGround = blocked;
                Advance(actor, 6);
                Expect(actor.animal.Meal == Graze && actor.animal.Hunger > .75f, "early relief or no fallback");
                Advance(actor, 3);
                Expect(actor.animal.Hunger < .2f && actor.animal.Thirst == 1, "blocked bank");
                Physics.noGround = false;
                Advance(actor, 6);
                Expect(actor.animal.State != Drink, "bank retried too early");
                Advance(actor, 4);
                Expect(actor.animal.State == Drink, "bank cooldown never expired");
                actor = Grazer(1, .8f, 8, 0);
                Physics.noGround = blocked;
                Advance(actor, 1);
                Expect(actor.animal.State == Graze, "hunger priority");
                Advance(actor, 8);
                Expect(actor.animal.Thirst < .2f && actor.animal.Hunger == 1, "blocked plant");
            }

            foreach (var pair in new[]
            {
                (2, 8, Graze),
                (8, 2, Drink),
                (2, 2, Drink)
            }

            )
            {
                var actor = Grazer(1, 1, pair.Item1, pair.Item2);
                Advance(actor, 1);
                Expect(actor.animal.State == pair.Item3, "saturated tie");
            }

            var pinned = Grazer(1, 1, 7, 8);
            Advance(pinned, 12);
            Expect(pinned.animal.Hunger == 1 && pinned.animal.Thirst == 1 && pinned.animal.State != Drink && pinned.animal.State != Graze, "both sites unavailable");
            Site("Banks",0);
            Advance(pinned, 4);
            Expect(pinned.animal.Thirst < .2f, "different bank incorrectly excluded");
            var walker = Grazer(.1f, 1, float.NaN, 15);
            CharacterController.pinned = false;
            Advance(walker, 15);
            Expect(walker.animal.Thirst < .2f, "progress mistaken for stall");
        }

        static void Alternatives()
        {
            foreach (bool water in new[]{true,false})
            {
                string map=water ? "Banks" : "Plants";
                var actor=water ? Grazer(.1f,1,float.NaN,2) : Grazer(1,.1f,2,float.NaN);
                Site(map,2.4f);   // Same blocked patch.
                Site(map,0,71);   // Closer across river.
                Site(map,4);      // No ground on first stride.
                Site(map,-5);     // Occupied endpoint.
                Site(map,-7);     // First usable alternative.
                Site(map,-12);
                Physics.blockPositive=true;
                Physics.occupiedX=-5;
                Advance(actor,5.5f);
                Vector3 nearest;
                bool available=water ? ForestHabitat.TryWater(actor.transform.position,out nearest)
                    : ForestHabitat.TryPlants(actor.transform.position,out nearest);
                Expect(available && nearest.x==2,map+" failure leaked to another animal");
                CharacterController.pinned=false;
                Advance(actor,9);
                Expect(actor.transform.position.x < -6 && actor.transform.position.x > -8,
                    map+" chose wrong fallback");
                Expect((water ? actor.animal.Thirst : actor.animal.Hunger)<.2f,map+" alternate consumption");
            }

            var alone=Grazer(1,.1f,2,float.NaN);
            Site("Plants",0,71);
            Site("Plants",2.5f);
            Advance(alone,8);
            Expect(alone.animal.State!=Graze && alone.animal.Hunger==1,"invalid fallback without valid site");
            var pinned=Grazer(1,.1f,2,float.NaN);
            Site("Plants",-5);
            Advance(pinned,12);
            Expect(pinned.animal.State!=Graze && pinned.animal.Hunger==1,"two failures bounced");
            Advance(pinned,7);
            Expect(pinned.animal.State==Graze,"first failed site did not reopen");
        }

        // Characterization: which observed animal can cause a flight or follow?
        // Record current behavior without promoting the heuristics to design rules.
        static void Social()
        {
            PrototypeHuntTarget Peer(float x,uint id,string species="Compsognathus") =>
                new(species=="TRex",x,.1f,species,id);

            Reset();
            var follower=Peer(0,3);
            var leader=Peer(14,1);
            Advance(follower,.2f);
            Expect(follower.animal.State==Follow,"visible lower ID");
            Advance(leader,.2f);
            Expect(leader.animal.State!=Follow,"cyclic following");
            leader.WildBite(60);
            Advance(follower,4.5f);
            Expect(follower.animal.State!=Follow,"expired leader sample");

            Reset();
            follower=Peer(0,3);
            Peer(14,1);
            Peer(4,2);
            Advance(follower,.2f);
            Expect(follower.animal.State!=Follow,"closer peer masks distant leader");
            Reset();
            follower=Peer(0,3);
            Peer(14,1);
            Physics.blocked=true;
            Advance(follower,.2f);
            Expect(follower.animal.State!=Follow,"hidden leader");
            Reset();
            follower=Peer(0,3,"TRex");
            Peer(14,1,"TRex");
            Advance(follower,.2f);
            Expect(follower.animal.State!=Follow,"solitary rex");

            Reset();
            var prey=Peer(0,5);
            var first=Peer(4,1,"TRex");
            Advance(prey,4);
            Expect(prey.animal.State!=Flee,"first predator habituation");
            Peer(5,2,"TRex");
            Advance(prey,1);
            Expect(prey.animal.State==Flee,"second predator mistaken for first");
            Advance(prey,4);
            Expect(prey.animal.State!=Flee,"two passive threats kept refreshing");
            first.transform.position=new Vector3(-4,0,30);
            Advance(prey,1);
            Expect(prey.animal.State!=Flee,"continuous close sight changed identity");

            Reset();
            var hunter=new PrototypeHuntTarget(true,0,1,"TRex",1);
            Peer(5,2);
            var witness=Peer(10,3);
            witness.transform.rotation=Quaternion.LookRotation(new Vector3(-1,0,0));
            Advance(hunter,.2f);
            Advance(witness,.2f);
            Expect(witness.animal.State==Flee,"visible hunt also alarms nearby witness");

            Reset();
            var raptor=new PrototypeHuntTarget(false,0,1,"Raptor",1,3);
            new PrototypeHuntTarget(true,4,.1f,"Iguanodon",2,10);
            new PrototypeHuntTarget(true,6,.1f,"Parasaurolophus",3,9);
            Advance(raptor,10);
            Expect(raptor.animal.Hunger==1 && raptor.animal.State!=Wildlife.Activity.Hunt,"raptor size rule");
            var target=Peer(1,4);
            Advance(raptor,10);
            Expect(target.IsDead && target.cargo.meals==1,"accumulated raptor damage and one meal");
            for (int i=0;i<3;i++) Expect(target.cargo.TryFeed(),"unused meal");
            Expect(!target.cargo.TryFeed(),"fifth meal on depleted carcass");
        }

        // Test the production CanStep loop at measured first-probe planes. The
        // Python counterpart reconstructs those planes from the actual mesh data.
        static void StalledPoses()
        {
            Reset();
            var bank=new Vector3(-16.436f,-.956f,65.193f);
            var inland=new Vector3(-43.856f,.603f,20.287f);
            var tree=new Vector3(-45.11671f,4.082296f,18.16353f);
            var compy=new CharacterController { radius=.11f,height=.43246284f,skinWidth=.015f };
            bool CanMove(Vector3 start,Vector3 end) => ForestHabitat.CanStep(start,end,compy);
            int ClearBearings(Vector3 start,float stride)
            {
                int free=0;
                for(int angle=0;angle<360;angle++)
                {
                    var direction=Quaternion.Euler(0,angle,0)*Vector3.forward;
                    if (CanMove(start,start+direction*stride)) free++;
                }
                return free;
            }
            try
            {
                Physics.groundPoint=p=>new Vector3(p.x,-.979332f+.032256f*(p.x-bank.x)-.397657f*(p.z-bank.z),p.z);
                Physics.groundNormal=new Vector3(-.032256f,1,.397657f).normalized;
                foreach (float length in new[]{.82f,1.45f})
                {
                    Expect(CanMove(bank,bank+Vector3.forward*(-length)),"uphill exit rejected");
                    Expect(!CanMove(bank,bank+Vector3.forward*length),"deeper step accepted");
                    for (int deg=0;deg<360;deg++)
                    {
                        var end=bank+(Quaternion.Euler(0,deg,0)*Vector3.forward)*length;
                        if (CanMove(bank,end))
                            Expect(Physics.groundPoint(end).y>Physics.groundPoint(bank).y,"non-uphill bearing accepted");
                    }
                }
                Physics.overhead=(high,r)=>true;
                Expect(!CanMove(bank,bank+Vector3.forward*(-.82f)),"escape crossed obstacle");
                Physics.overhead=null;
                Physics.noGround=true;
                Expect(!CanMove(bank,bank+Vector3.forward*(-.82f)),"escape skipped missing ground");
                Physics.noGround=false;
                Physics.groundPoint=p=>new Vector3(p.x,-.98f,p.z);
                Expect(!CanMove(bank,bank+Vector3.forward*(-.82f)),"flat submerged step accepted");
                Physics.groundPoint=p=>new Vector3(p.x,-.98f+Math.Abs(bank.z-p.z-.25f)*(-.4f)+.1f,p.z);
                Expect(!CanMove(bank,bank+Vector3.forward*(-.82f)),"mid-stride descent accepted");
                Physics.groundPoint=p=>new Vector3(p.x,-.61f-(p.z-bank.z)*.5f,p.z);
                Expect(!CanMove(bank,bank+Vector3.forward*.82f),"new deep entry accepted");
                Physics.groundPoint=p=>new Vector3(p.x,.586929f+.118567f*(p.x-inland.x)-.082521f*(p.z-inland.z),p.z);
                Physics.groundNormal=new Vector3(-.118567f,1,.082521f).normalized;
                Expect(ClearBearings(inland,.82f)==360,"inland ground alone");
                Physics.overhead=(point,radius)=>Vector3.Distance(point,tree)<=radius+3.432068f;
                Expect(CanMove(inland,inland+Vector3.forward*.82f),"body-sized redwood exit");
                Expect(CanMove(inland,inland+Vector3.forward*(-.82f)),"short stride has clearance");
                Expect(!CanMove(inland,inland+Vector3.forward*(-1.45f)),"body enters trunk");
                var tall=new CharacterController {radius=.11f,height=1.5f};
                Expect(!ForestHabitat.CanStep(inland,inland+Vector3.forward*.82f,tall),"tall capsule ignored overhead");
                Physics.overhead=(high,r)=>true;
                Expect(ClearBearings(inland,.82f)==0,"actual obstacle ignored");
            }
            finally
            {
                Physics.groundPoint=null;
                Physics.groundNormal=Vector3.up;
                Physics.overhead=null;
            }
        }

        // Exercise normal decision and turning updates at the two recorded poses.
        // Fixtures use the local supporting plane and a controller-height surrogate.
        static void EscapeMotion()
        {
            void CheckPose(bool bank)
            {
                Reset();
                CharacterController.pinned=false;
                Vector3 start=bank ? new Vector3(-16.436f,-.956f,65.193f) :
                    new Vector3(-43.856f,.603f,20.287f);
                var actor=new PrototypeHuntTarget(false,start.x,.1f,"Compsognathus",23,1,.11f,.43246284f);
                actor.transform.position=start;
                actor.transform.rotation=Quaternion.LookRotation(Vector3.forward);
                if (bank)
                {
                    Site("Banks",-16,63.875f);
                    actor.animal.ProbeNeeds(.1f,.95f);
                    Physics.groundPoint=p=>new Vector3(p.x,-.979332f+.032256f*(p.x-start.x)-.397657f*(p.z-start.z),p.z);
                    Physics.groundNormal=new Vector3(-.032256f,1,.397657f).normalized;
                }
                else
                {
                    Site("Plants",-44.404f,22.938f);
                    actor.animal.ProbeNeeds(.95f,.1f);
                    Physics.groundPoint=p=>new Vector3(p.x,.586929f+.118567f*(p.x-start.x)-.082521f*(p.z-start.z),p.z);
                    Physics.groundNormal=new Vector3(-.118567f,1,.082521f).normalized;
                    var tree=new Vector3(-45.11671f,4.082296f,18.16353f);
                    Physics.overhead=(point,radius)=>Vector3.Distance(point,tree)<=radius+3.432068f;
                }
                float last=Physics.groundPoint(start).y;
                bool deeper=false;
                for(int frame=0;frame<10/dt;frame++)
                {
                    Advance(actor,dt);
                    float y=Physics.groundPoint(actor.transform.position).y;
                    deeper|=y<last-.00001f;
                    last=y;
                    if ((bank ? actor.animal.Thirst : actor.animal.Hunger)<.2f) break;
                }
                Expect(!bank || !deeper,"bank turn moved downhill");
                Expect(Vector3.Distance(start,actor.transform.position)>.8f,"recorded pose stayed pinned");
                Expect((bank ? actor.animal.Thirst : actor.animal.Hunger)<.2f,"no completed consumption after recovery");
            }
            try
            {
                CheckPose(true);
                CheckPose(false);
            }
            finally
            {
                Physics.groundPoint=null;
                Physics.groundNormal=Vector3.up;
                Physics.overhead=null;
            }
        }

        static void Trace()
        {
            var grazer=Grazer(.2f,1,float.NaN,9);
            Expect(!grazer.animal.SampleGoal.HasValue && !grazer.animal.SampleHeading.HasValue,"idle trace");
            Physics.noGround=true;
            Advance(grazer,.2f);
            Expect(grazer.animal.SampleGoal==new Vector3(9,0,69) &&
                grazer.animal.SampleHeading==Vector3.zero,"blocked trace");
            Reset();
            var rex=new PrototypeHuntTarget(true,0,1);
            var prey=new PrototypeHuntTarget(false,5,.1f);
            Advance(rex,.2f);
            Expect(rex.animal.SampleTargetId==prey.netId && rex.animal.SampleHeading.HasValue,"pursuit trace");
            var seen=prey.transform.position;
            Physics.blocked=true;
            prey.transform.position=new Vector3(15,0,30);
            Advance(rex,.5f);
            Expect(rex.animal.SampleGoal==seen && !rex.animal.SampleTargetId.HasValue,"hidden target trace");
            rex.WildBite(60);
            Expect(!rex.animal.SampleGoal.HasValue && !rex.animal.SampleHeading.HasValue,"dead trace");
        }

        static void Danger()
        {
            var grazer = Grazer(.9f, .1f, 0, float.NaN);
            var rex = new PrototypeHuntTarget(true, -4, .1f);
            rex.transform.position=new Vector3(-4,0,69);
            Advance(grazer, 1);
            Expect(grazer.animal.State == Flee, "initial approach");
            Advance(grazer, 7);
            Expect(grazer.animal.Hunger < .2f, "passive threat kept renewing");
            Physics.blocked = true;
            Advance(grazer, .4f);
            Physics.blocked = false;
            Advance(grazer, 1);
            Expect(grazer.animal.State != Flee, "brief lost sight renewed flight");
            rex.animal.ProbeNeeds(1, .1f);
            rex.Step(dt);
            Advance(grazer, 1);
            Expect(grazer.animal.State == Flee, "hunt must override familiarity");
            rex.animal.ProbeNeeds(.1f, .1f);
            rex.transform.position = new Vector3(-12, 0, 69);
            Advance(grazer, 4);
            rex.transform.position = new Vector3(-4, 0, 69);
            Advance(grazer, 1);
            Expect(grazer.animal.State == Flee, "return after separation");
        }

        static void Hunt(bool reverse)
        {
            Reset();
            CharacterController.pinned = false;
            var rex = new PrototypeHuntTarget(true, -4, .95f);
            var compy = new PrototypeHuntTarget(false, 1.4f, .1f);
            float feeding = 0;
            bool fled = false;
            while (Time.time < 20 && compy.cargo.meals == 0)
            {
                Time.frameCount++;
                Time.time += dt;
                if (reverse)
                    compy.Step(dt);
                rex.Step(dt);
                if (!reverse)
                    compy.Step(dt);
                fled |= compy.animal.State == Flee;
                if (rex.animal.Meal == Feed && feeding == 0)
                    feeding = Time.time;
            }

            Expect(fled && compy.IsDead && compy.cargo.meals == 1 && rex.animal.Hunger < .2f, "hunt");
            Expect(feeding > 0 && Math.Abs(Time.time - feeding - 2.4f) < dt * 1.1f, "meal timing");
        }

        static int Main(string[] args)
        {
            try
            {
                RunAll();
                if (Array.IndexOf(args,"--night")>=0) NightBenchmark.Run();
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                return 1;
            }
        }

        static void Descent()
        {
            Reset();
            CharacterController.pinned=false;
            var actor=new PrototypeHuntTarget(false,0,.1f,"Compsognathus",25,1,.11f,.43246284f);
            var motor=actor.motor;
            bool Search(Vector3 pos)
            {
                var d=Vector3.zero;
                return ForestHabitat.TryDescent(pos,motor,.82f,ref d,out _);
            }
            try
            {
                // Adjacent triangle planes at the two observed seams.
                foreach(bool west in new[]{true,false})
                {
                    var start=west ? new Vector3(-34.454f,4.955f,20.973f) : new Vector3(-24.274f,1.524f,24.290f);
                    float First(Vector3 p)=>west ? 4.909925f+.383645f*(p.x-start.x)-.690015f*(p.z-start.z)
                        : 1.472078f-.113404f*(p.x-start.x)-.880356f*(p.z-start.z);
                    float Second(Vector3 p)=>west ? 4.959183f+.671520f*(p.x-start.x)-.322516f*(p.z-start.z)
                        : 1.447041f-.113404f*(p.x-start.x)-.652746f*(p.z-start.z);
                    bool Steep(Vector3 p)=>west ? First(p)<Second(p) : First(p)>Second(p);
                    Physics.groundPoint=p=>new Vector3(p.x,Steep(p) ? First(p) : Second(p),p.z);
                    Physics.normalAt=p=>(west ? (Steep(p) ? new Vector3(-.383645f,1,.690015f) : new Vector3(-.671520f,1,.322516f))
                        : new Vector3(.113404f,1,Steep(p) ? .880356f : .652746f)).normalized;
                    Expect(Search(start),"recorded slope has no recovery");
                    Expect(!ForestHabitat.CanStep(start,start+Vector3.forward*.82f,motor),"ordinary slope relaxed");
                }
                // NightAfterOutcrop #25. SouthTerrain triangles share a seam
                // at z=17.35. Mirror X to exercise the opposite fallback too.
                var stranded=new Vector3(-37.105f,2.976f,17.217f);
                foreach(int sign in new[]{1,-1})
                {
                    const float seam=17.349998f;
                    float Slope(float z)=>z<seam ? .7363294f : .0879167f;
                    Physics.groundPoint=p=>new Vector3(p.x,2.9239144f+
                        sign*.49343284f*(p.x-stranded.x)+.7363294f*(seam-stranded.z)+
                        Slope(p.z)*(p.z-seam),p.z);
                    Physics.normalAt=p=>new Vector3(-sign*.49343284f,1,-Slope(p.z)).normalized;
                    var downhill=new Vector3(-sign*.49343284f,0,-.7363294f).normalized;
                    foreach(int angle in new[]{0,32,-32,64,-64,90,-90})
                    {
                        var old=Quaternion.Euler(0,angle,0)*downhill;
                        Expect(!ForestHabitat.TryDescent(stranded,motor,.82f,ref old,out _),"unexpected old #25 exit");
                    }
                    var direction=Vector3.zero;
                    Expect(ForestHabitat.TryDescent(stranded,motor,.82f,ref direction,out _),"missing #25 exit");
                    Expect(Vector3.Dot(direction,Quaternion.Euler(0,77*sign,0)*downhill)>.99999f,"wrong diagonal");
                    var pos=stranded;
                    for(int j=0;j<8;j++)
                    {
                        long before=Physics.rays;
                        Expect(ForestHabitat.TryDescent(pos,motor,.82f-j*.05f,ref direction,out float drop)
                            && drop>0,"#25 revalidation failed");
                        Expect(Physics.rays-before<=18,"revalidation repeated fan");
                        pos=Physics.groundPoint(pos+direction*.05f)+Vector3.up*motor.skinWidth;
                    }
                    Expect(Physics.normalAt(pos).y>=.788f && !Search(pos),"continued past legal #25 landing");
                    Physics.overhead=(p,r)=>p.z>seam;
                    Expect(!Search(stranded),"blocked #25 landing accepted");
                    Physics.overhead=null;
                }
                var origin=new Vector3(0,0,20);
                Physics.groundPoint=p=>new Vector3(p.x,0,p.z);
                Physics.normalAt=p=>Vector3.up;
                Expect(!Search(origin),"flat recovery");
                Physics.normalAt=p=>p.z<22.25f ? new Vector3(0,1,1.05f).normalized : Vector3.up;
                Physics.groundPoint=p=>new Vector3(p.x,3.7574f-1.05f*(p.z-20),p.z);
                long rays=Physics.rays;
                Expect(!Search(new Vector3(0,3.812f,20)),"long #26 path");
                Expect(Physics.rays-rays<=1+9*17,"unbounded search");
                Physics.normalAt=p=>p.z<20.75f ? new Vector3(0,1,.8f).normalized : Vector3.up;
                Physics.groundPoint=p=>new Vector3(p.x,-.8f*Mathf.Min(.75f,p.z-20),p.z);
                Expect(!Search(origin),"landing without radius");
                Physics.normalAt=p=>p.z<20.23f ? new Vector3(0,1,.9f).normalized : Vector3.up;
                Physics.groundPoint=p=>new Vector3(p.x,p.z<20.23f ? -.9f*(p.z-20) : -.45f,p.z);
                Expect(!Search(origin),"cliff accepted");
                Physics.groundPoint=p=>new Vector3(p.x,-.56f-.9f*Mathf.Min(.23f,p.z-20),p.z);
                Expect(!Search(new Vector3(0,-.56f,20)),"water accepted");
                Physics.groundPoint=p=>new Vector3(p.x,-.9f*Mathf.Min(.23f,p.z-20),p.z);
                Physics.noGround=true;
                Expect(!Search(origin),"missing support accepted");
                Physics.noGround=false;
                actor.transform.position=origin;
                actor.transform.rotation=Quaternion.LookRotation(Vector3.forward);
                Site("Plants",0,25);
                actor.animal.ProbeNeeds(.95f,.1f);
                Advance(actor,.2f);
                float reached=actor.transform.position.z;
                Expect(Math.Abs(reached-20.20f)<.0001f,"descent speed");
                Physics.overhead=(p,r)=>p.z>20.28f;
                Advance(actor,dt*6);
                Expect(actor.transform.position.z==reached,"moving obstacle ignored");
                Physics.overhead=null;
                Advance(actor,2);
                Expect(actor.transform.position.z>20.23f,"did not resume");
                Reset();
                actor=new PrototypeHuntTarget(false,0,.1f,"Compsognathus",25,1,.11f,.43246284f);
                actor.transform.position=origin;
                Site("Plants",0,25);
                actor.animal.ProbeNeeds(.95f,.1f);
                int searches=0;
                Physics.normalAt=p=>new Vector3(0,1,.9f).normalized;
                Physics.overhead=(p,r)=>{
                    if (p.x==0 && p.z==20) searches++;
                    return false;
                };
                Advance(actor,1);
                Expect(searches==1,"failed fan retried too early");
            }
            finally
            {
                Physics.groundPoint=null;
                Physics.normalAt=null;
                Physics.overhead=null;
                Physics.noGround=false;
            }
        }

        // Synthetic upper faces within the measured high-ray ranges. The log
        // tangent uses the measured XY-section clearance change toward +X.
        static void Overhang(bool log)
        {
            Reset();
            CharacterController.pinned=false;
            var start=log ? new Vector3(-68.951f,-.05f,42.651f) : new Vector3(-56.576f,-.035f,48.471f);
            var east=new Vector3(1,0,0);
            const float height=.43246284f;
            var actor=new PrototypeHuntTarget(false,start.x,.95f,"Compsognathus",log ? 27u : 26u,1,.11f,height);
            actor.transform.position=start;
            var motor=actor.motor;
            float Roof(Vector3 p)=>log ? 1.22159f-1.59f*(p.x-start.x) : 1.125f-2.95f*(p.x-start.x);
            bool High(Vector3 p)=>Math.Abs(p.x-start.x)<.11f && p.y>=Roof(p);
            Physics.normalAt=p=>High(p) ? new Vector3(2,1,0).normalized : Vector3.up;
            Physics.groundPoint=p=>new Vector3(p.x,High(p) ? Roof(p) : -.05f,p.z);
            Physics.overhead=(p,r)=>log && .101642f+.84655f*(p.x-start.x)<r;
            try
            {
                Expect(ForestHabitat.UnderOverhang(start,motor),"overhang undetected");
                for(int i=0;i<360;i++)
                {
                    var to=start+Quaternion.Euler(0,i,0)*east*.82f;
                    Expect(!ForestHabitat.CanStep(start,to,motor),"ordinary probe skipped roof");
                }
                Expect(ForestHabitat.CanStep(start,start+east*.82f,motor,true),"clear outward path lost");
                if (log) Expect(!ForestHabitat.CanStep(start,start-east*.82f,motor,true),"entered log");
                Site("Plants",start.x+4,start.z);
                Advance(actor,.5f);
                Expect(actor.transform.position.x>start.x+.15f,"ordinary AI failed under overhang");
                Expect(motor.radius==.11f && motor.skinWidth==.015f,"changed body dimensions");
                Reset();
                CharacterController.pinned=false;
                var large=new PrototypeHuntTarget(false,start.x,.95f,"Parasaurolophus",21,4,.11f,height);
                large.transform.position=start;
                Site("Plants",start.x+4,start.z);
                // Even a non-Compy artificially given the same small capsule
                // must not enter the low support branch.
                Advance(large,.5f);
                Expect(large.transform.position.x==start.x,"other species used low support");
                Physics.overhead=(p,r)=>p.x>start.x+.45f;
                Expect(!ForestHabitat.CanStep(start,start+east*.82f,motor,true),"later collision ignored");
                Physics.overhead=null;
                Physics.normalAt=p=>new Vector3(2,1,0).normalized;
                Expect(!ForestHabitat.UnderOverhang(start,motor),"steep floor accepted");
                Expect(!ForestHabitat.CanStep(start,start+east*.82f,motor,true),"slope bypassed");
                Physics.normalAt=p=>Vector3.up;
                Physics.groundPoint=p=>new Vector3(p.x,-.65f,p.z);
                var shore=new Vector3(start.x,-.59f,start.z);
                Expect(!ForestHabitat.CanStep(shore,shore+east*.82f,motor,true),"water bypassed");
                Physics.noGround=true;
                Expect(!ForestHabitat.CanStep(start,start+east*.82f,motor,true),"no support accepted");
            }
            finally
            {
                Physics.noGround=false;
                Physics.normalAt=null;
                Physics.overhead=null;
                Physics.groundPoint=null;
            }
        }

        static void FailedMeals()
        {
            var shore=new Vector3(-59.613f,-.528f,65.008f);
            var remains=new Vector3(-59.352f,-2.291f,68.958f);
            PrototypeHuntTarget Raptor(uint id=19)
            {
                var animal=new PrototypeHuntTarget(false,shore.x,.95f,"Raptor",id,3,.42f);
                animal.transform.position=shore;
                animal.transform.rotation=Quaternion.LookRotation(Vector3.forward);
                return animal;
            }
            PrototypeHuntTarget Body(uint id,Vector3 position)
            {
                var food=new PrototypeHuntTarget(false,position.x,.1f,"Compsognathus",id);
                food.transform.position=position;
                food.WildBite(60);
                return food;
            }
            Reset();
            var actor=Raptor();
            var meat=Body(23,remains);
            Advance(actor,4.8f);
            Expect(actor.animal.SampleTargetId==23,"early failed meal");
            Advance(actor,.5f);
            Expect(actor.animal.SampleTargetId!=23 && meat.cargo.meals==0,"#19 never deferred #23");
            var other=Raptor(17);
            Advance(other,.3f);
            Expect(other.animal.SampleTargetId==23,"shared meal cooldown");
            var alternative=Body(24,remains);
            Advance(actor,1);
            Expect(actor.animal.SampleTargetId==24,"adjacent alternative excluded");
            Advance(actor,5.5f);
            Expect(actor.animal.SampleTargetId==null,"second failure forgot first");
            Advance(actor,6.5f);
            Expect(actor.animal.SampleTargetId==23 && alternative.cargo.meals==0,"first retry did not expire");

            // Same XZ but out of reach vertically. Each retry used to discard effort.
            Reset();
            actor=Raptor();
            meat=Body(23,shore+Vector3.down*3);
            Advance(actor,5.3f);
            alternative=Body(24,shore+Vector3.forward*4);
            Advance(actor,1);
            Expect(actor.animal.SampleTargetId==24 && meat.cargo.meals==0,"3D retry kept winning");
            meat.transform.position=shore+Vector3.forward*.5f;
            Advance(actor,1);
            Expect(actor.animal.Meal==Feed,"moved meal still deferred");
            Advance(actor,2.5f);
            Expect(meat.cargo.meals==1 && actor.animal.Hunger<.2f,"nearshore meal failed");

            // A blocked steering probe retries every 1.2 seconds.
            Reset();
            actor=Raptor();
            meat=Body(23,remains);
            Physics.noGround=true;
            Advance(actor,5.4f);
            Expect(actor.animal.SampleTargetId!=23,"steering resets lost effort");
            Physics.noGround=false;

            Reset();
            actor=Raptor();
            meat=Body(23,remains);
            Advance(actor,4);
            meat.cargo.Edible=false;
            Advance(actor,.2f);
            Expect(actor.animal.SampleTargetId==null,"carried remains selected");
            meat.cargo.Edible=true;
            Advance(actor,3);
            Expect(actor.animal.SampleTargetId==23,"carry retained stale effort");
            actor.animal.Interrupt();
            Advance(actor,3);
            Expect(actor.animal.SampleTargetId==23,"external interruption retained effort");
            meat.transform.position=shore+Vector3.forward*.5f;
            Advance(actor,1.2f);
            Expect(actor.animal.Meal==Feed && meat.cargo.meals==0,"meal timing changed");
            actor.animal.Interrupt();
            Advance(actor,2);
            Expect(meat.cargo.meals==0,"interrupted meal time carried over");
            Advance(actor,.6f);
            Expect(meat.cargo.meals==1,"fresh uninterrupted feed failed");

            Reset();
            actor=Raptor();
            actor.transform.position=new Vector3(0,0,30);
            meat=Body(23,actor.transform.position+Vector3.forward*14);
            CharacterController.pinned=false;
            Advance(actor,7);
            Expect(actor.animal.SampleTargetId==23,"normal travel deferred");
            Advance(actor,8);
            Expect(meat.cargo.meals==1,"long approach never fed");
        }

        // Offline experiment only. No connection to Wildlife's live memory.
        struct RetryFixture
        {
            struct Entry
            {
                internal uint id;
                internal Vector3 site;
                internal float failed, delay;

                internal bool Matches(uint target,Vector3 at,float now)
                {
                    if (delay==0 || id!=target) return false;
                    if (now-failed<120 && (site-at).sqrMagnitude<=1) return true;
                    this=default;
                    return false;
                }
            }
            Entry latest, previous;

            internal bool Eligible(uint target,Vector3 at,float now,bool edible=true)
            {
                if (latest.Matches(target,at,now)) return edible && now>=latest.failed+latest.delay;
                if (previous.Matches(target,at,now)) return edible && now>=previous.failed+previous.delay;
                return edible;
            }

            internal float Fail(uint target,Vector3 at,float now)
            {
                float delay=12;
                if (latest.Matches(target,at,now))
                    delay=Mathf.Min(48,latest.delay*2);
                else
                {
                    if (previous.Matches(target,at,now))
                        delay=Mathf.Min(48,previous.delay*2);
                    if (latest.delay>0) previous=latest;
                    else if (previous.id==target) previous=default;
                }
                latest=new Entry {id=target,site=at,failed=now,delay=delay};
                return delay;
            }

            internal void Consumed(uint target)
            {
                if (latest.id==target) latest=default;
                if (previous.id==target) previous=default;
            }
        }

        static void RetryExperiment()
        {
            var model=new RetryFixture();
            var site=new Vector3(53.552f,-2.476f,69.592f);
            Expect(model.Fail(27,site,436.13f)==12,"initial deferral");
            Expect(model.Fail(27,site,571.41f)==12,"idle history survived");
            Expect(model.Fail(23,site,580)==12,"same-site alternative inherited delay");
            Expect(model.Fail(27,site,588.41f)==24,"previous slot retry lost history");
            Expect(!model.Eligible(23,site,589),"retry evicted other active slot");
            Expect(model.Eligible(23,site,592),"retry extended other expiry");
            Expect(model.Fail(27,site,617.41f)==48,"second escalation");
            Expect(model.Fail(27,site,670.41f)==48,"delay exceeded cap");
            Expect(model.Fail(23,site,676)==24,"consecutive retries evicted other slot");
            Expect(!model.Eligible(27,site+Vector3.up,677),"one metre cleared memory");
            var moved=site+Vector3.up*1.01f;
            Expect(!model.Eligible(27,moved,677,false),"carried body eligible");
            Expect(model.Eligible(27,moved,677),"relocated body still blocked");
            Expect(model.Eligible(27,site,677),"relocation resurrected old exclusion");
            Expect(model.Fail(27,moved,682)==12,"relocation kept escalation");
            Expect(!model.Eligible(23,site,683),"relocation erased other slot");
            Expect(!model.Eligible(27,moved,693.99f) && model.Eligible(27,moved,694),"deadline");
            model.Consumed(27);
            Expect(!model.Eligible(23,site,697),"consumption erased unrelated failure");
            Expect(model.Fail(27,moved,702)==12,"consumption kept failure");
            Expect(model.Fail(23,site,709)==48,"empty slot insertion lost other history");
            Expect(model.Fail(29,site,715)==12 && model.Fail(27,moved,721)==12,"oldest not evicted");
            Expect(model.Eligible(23,site,722),"evicted target unavailable");
            var fresh=new RetryFixture();
            fresh.Fail(27,site,0);
            Expect(fresh.Eligible(27,moved,1),"active cooldown survived relocation");
            fresh=new RetryFixture();
            fresh.Fail(27,site,0);
            Expect(fresh.Fail(27,site,119.99f)==24,"early idle reset");
            Expect(fresh.Eligible(27,site,240) && fresh.Fail(27,site,245)==12,"late idle reset");
            fresh=new RetryFixture();
            fresh.Fail(27,site,0);
            Expect(fresh.Fail(27,site,120)==12,"exact idle deadline");
            fresh=new RetryFixture();
            int attempts=0;
            for(int now=0;now<1200;)
            {
                if (!fresh.Eligible(27,site,now)) { now++; continue; }
                attempts++;
                now+=5;
                fresh.Fail(27,site,now);
            }
            Expect(attempts==24,"continuous retry count");
        }

        static void RunAll()
        {
            foreach (int fps in new[]
            {
                15,
                30,
                60,
                120
            }

            )
            {
                dt = 1f / fps;
                Needs();
                Alternatives();
                Danger();
                Social();
                Trace();
                EscapeMotion();
                Descent();
                Overhang(true);
                Overhang(false);
                FailedMeals();
                Hunt(false);
                Hunt(true);
            }

            StalledPoses();
            RetryExperiment();
            Console.WriteLine($"PASS {checks} offline assertions across four frame rates");
        }
    }
}
