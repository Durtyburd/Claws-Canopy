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
                Hunt(false);
                Hunt(true);
            }

            StalledPoses();
            Console.WriteLine($"PASS {checks} offline assertions across four frame rates");
        }
    }
}
