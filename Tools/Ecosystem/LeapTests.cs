// Compiled in memory by test_defensive_gaze.py with the production Update and leap partial.
// Flat floor with injected contact flags. No simulation of PhysX sweeps or network latency.
namespace UnityEngine
{
    [Flags] public enum CollisionFlags { None=0, Sides=1, Above=2, Below=4 }
    public partial class CharacterController
    {
        public bool isGrounded=true, simulateFlight, bottomless;
        public CollisionFlags contact;
        public CollisionFlags Move(Vector3 request)
        {
            if (!simulateFlight) { GroundMove(request); return CollisionFlags.None; }
            var hit=contact;
            contact=CollisionFlags.None;
            if ((hit&CollisionFlags.Sides)!=0) request.x=request.z=0;
            if ((hit&CollisionFlags.Above)!=0) request.y=MathF.Min(0,request.y);
            var next=transform.position+request;
            isGrounded=!bottomless && next.y<=0;
            if (isGrounded) { next.y=0; hit|=CollisionFlags.Below; }
            transform.position=next;
            return hit;
        }
    }
}

namespace ClawCanopy.Prototype
{
    static class NetworkTime { public static double time=>Time.time; }
    static class NetworkServer { public static bool active=>true; }
    class PrototypeDinosaurVisual { public void PlayAttack(bool finish) {} }
    public partial class PrototypePlayer
    {
        public int impacts;
        public float damage;
        public void ReceiveImpact(float amount,Vector3 impulse) { impacts++; damage+=amount; }
    }
    partial class PrototypeHuntTarget
    {
        public int attacks;
        void RpcCrewStrike(bool finish)=>attacks++;
        T GetComponent<T>() where T:class => null;
    }

    public static partial class GazeTests
    {
        static PrototypeHuntTarget Pursuer(string species,float distance=3.5f)
        {
            var a=Spawn(species);
            a.Provoke();
            a.motor.simulateFlight=true;
            if (species=="Raptor")
            {
                a.motor.radius=.4203516f;
                a.motor.height=1.4970057f;
                a.motor.skinWidth=.08f;
            }
            if (species=="Compsognathus") a.motor.height=.43246284f;
            person.transform.position=a.transform.position+Vector3.forward*distance;
            return a;
        }

        static void Gates(string species)
        {
            void Reject(string why,Action<PrototypeHuntTarget> stage,float distance=3.5f)
            {
                var a=Pursuer(species,distance);
                stage(a);
                a.Tick();
                Check(!a.Leaping && person.impacts==0,species+" unexpected leap or impact: "+why);
            }
            Reject("not grounded",a=>a.motor.isGrounded=false);
            Reject("range low",a=>{},2.7f);
            Reject("range high",a=>{},species=="Raptor" ? 5.41f : 3.91f);
            Reject("facing",a=>a.transform.rotation=Quaternion.Euler(0,45,0));
            Reject("wall",a=>Physics.Wall=true);
            Reject("dead target",a=>person.IsAlive=false);
            Reject("dead actor",a=>a.IsDead=true);
            Reject("no authority",a=>a.CanMutate=false);
            Reject("missing support",a=>Physics.noGround=true);
            Physics.noGround=false;
            Reject("blocked corridor",a=>Physics.overhead=(p,r)=>p.z>30.7f && p.z<31.4f);
            Physics.overhead=null;
            Reject("deep landing",a=>Physics.groundPoint=p=>new Vector3(p.x,p.z>31 ? -2 : 0,p.z));
            Physics.groundPoint=null;
            Reject("near water",a=>{
                a.transform.position=new Vector3(0,-.3f,68);
                person.transform.position=a.transform.position+Vector3.forward*3.5f;
            });

            var stale=Pursuer(species);
            stale.motor.isGrounded=false;
            stale.Tick();
            stale.motor.isGrounded=true;
            Physics.Wall=true;
            stale.Tick(); // Still within the 0.2 s perception interval.
            Check(stale.Mode=="CrewPursuit" && !stale.Leaping,"stale sight allowed launch");
            var close=Pursuer(species,2);
            close.Tick();
            Check(close.attacks==1 && person.impacts==0,"close impact skipped wind-up");
            Advance(close,.3f);
            Check(person.impacts==1 && !close.Leaping,"ordinary close impact lost");
            person.transform.position=close.transform.position+Vector3.forward*3.5f;
            Advance(close,.35f);
            Check(!close.Leaping && person.impacts==1,"attack cooldown bypass");
            var ordinary=Spawn(species);
            person.transform.position=ordinary.transform.position+Vector3.forward*3.5f;
            ordinary.Tick();
            Check(ordinary.Mode=="Ecology" && !ordinary.Leaping,"unprovoked leap");
        }

        static void Retry(string species)
        {
            var a=Pursuer(species);
            Physics.noGround=true;
            a.Tick();
            Physics.noGround=false;
            float rejected=Time.time;
            while (!a.Leaping && Time.time-rejected<.5f)
            {
                person.transform.position=a.transform.position+Vector3.forward*3.5f;
                a.Tick();
            }
            Check(a.Leaping && Time.time-rejected>=.2499f,"failed launch retry interval");
            float launch=Time.time;
            float cooldown=species=="Raptor" ? 4.5f : 3.5f;
            while (a.Leaping && Time.time-launch<2) a.Tick();
            Check(!a.Leaping,"cooldown trial did not land");
            // Keep a visible player ahead so the normal pursuit remains eligible.
            while (!a.Leaping && Time.time-launch<cooldown+.3f)
            {
                person.transform.position=a.transform.position+Vector3.forward*3.5f;
                a.Tick();
            }
            Check(a.Leaping && Time.time-launch>=cooldown-.0001f && person.impacts==0,
                "successful launch cooldown or re-entry");
        }

        static void LandingRange(string species)
        {
            var a=Pursuer(species);
            a.Tick();
            person.transform.position+=Vector3.up*3;
            Advance(a,1);
            Check(!a.Leaping && a.Mode=="CrewPursuit" && a.attacks==0 && person.impacts==0,
                "vertical separation bypassed 3D impact range");
            a=Pursuer(species);
            a.Tick();
            person.IsAlive=false;
            Advance(a,1);
            Check(!a.Leaping && a.Mode=="Ecology" && person.impacts==0,"lost target retained after landing");
        }

        static void Flight(string species,bool hidden)
        {
            var a=Pursuer(species);
            var start=a.transform.position;
            float thirst=a.animal.Thirst;
            a.Tick();
            Check(a.Leaping && a.transform.position==start,"launch did not consume pursuit tick");
            float launch=Time.time, peak=0;
            if (hidden) { Physics.Wall=true; person.transform.position+=new Vector3(1,0,0); }
            while (a.Leaping && Time.time-launch<2)
            {
                a.Tick();
                peak=MathF.Max(peak,a.transform.position.y);
                Check(a.Mode=="Leap" && a.attacks==0 && person.impacts==0,"airborne impact");
            }
            var delta=a.transform.position-start;
            float travel=3.5f-(species=="Raptor" ? 1.55f : 1.1f);
            Check(!a.Leaping && a.motor.isGrounded && peak>.4f && MathF.Abs(delta.x)<.0001f,
                "missing landing, arc or fixed heading");
            Check(MathF.Abs(a.animal.Thirst-thirst-Time.time/300)<.00001f,"age lost or doubled");
            Check(MathF.Abs(delta.z-travel)<.001f,"flat landing missed checked endpoint by >=1 mm");
            if (!hidden) Console.WriteLine(FormattableString.Invariant(
                $"{species} {1/Time.deltaTime:F0}Hz travel={delta.z:F4} excess={delta.z-travel:F4} peak={peak:F4}"));
            a.Tick();
            int expected=hidden ? 0 : 1;
            Check(a.attacks==expected && person.impacts==0,"landing sight or normal wind-up gate");
            Advance(a,.3f);
            Check(person.impacts==expected,"repeated impact");
        }

        static void UnevenFrames(string species)
        {
            float distance=species=="Raptor" ? 5.39f : 3.89f;
            var a=Pursuer(species,distance);
            float start=a.transform.position.z;
            float limit=distance-(species=="Raptor" ? 1.55f : 1.1f);
            a.Tick();
            Check(a.Leaping,"near-maximum launch rejected");
            a.motor.bottomless=true; // Continue falling after horizontal time expires.
            foreach(float dt in new[]{.017f,.061f,.1f,.125f,.09f,.115f,.16f,.2f})
            {
                Time.deltaTime=dt;
                a.Tick();
                Check(a.Leaping && a.transform.position.z-start<=limit+.001f && person.impacts==0,
                    "uneven frame exceeded checked corridor");
            }
            Check(MathF.Abs(a.transform.position.z-start-limit)<.001f,"horizontal budget lost during fall");
        }

        static void Contacts(string species)
        {
            var a=Pursuer(species);
            a.Tick();
            a.motor.contact=CollisionFlags.Sides;
            Advance(a,.25f);
            Check(a.Leaping && a.transform.position.z==30,"side contact failed to stop travel");
            a=Pursuer(species);
            a.Tick();
            a.Tick();
            float y=a.transform.position.y;
            a.motor.contact=CollisionFlags.Above;
            a.Tick();
            a.Tick();
            Check(a.transform.position.y<y,"ceiling failed to stop ascent");
            a=Pursuer(species);
            a.motor.bottomless=true;
            a.Tick();
            Advance(a,1.4f);
            Check(a.Leaping && person.impacts==0,"premature midair exit");
            Advance(a,.25f);
            Check(!a.Leaping && person.impacts==0,"missing landing timeout");
        }

        public static void RunLeaps()
        {
            int before=checks;
            foreach (int fps in new[]{15,30,60,120})
            {
                Time.deltaTime=1f/fps;
                foreach (var species in new[]{"Iguanodon","Pachycephalosaurus","Parasaurolophus","TRex"})
                {
                    var a=Pursuer(species);
                    a.Tick();
                    Check(!a.Leaping && a.Mode=="CrewPursuit" &&
                        MathF.Abs(a.transform.position.z-30-3*Time.deltaTime)<.00001f,species+" pursuit changed");
                    Advance(a,1);
                    Check(!a.Leaping && person.impacts==1,species+" normal impact changed");
                }
                foreach (var species in new[]{"Raptor","Compsognathus"})
                {
                    Gates(species);
                    Retry(species);
                    LandingRange(species);
                    Flight(species,false);
                    Flight(species,true);
                    Contacts(species);
                }
            }
            UnevenFrames("Raptor");
            UnevenFrames("Compsognathus");
            Console.WriteLine($"PASS {checks-before} leap assertions");
        }
    }
}
