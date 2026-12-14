// Used by test_defensive_gaze.py. No scene, Mirror or Unity runtime.
namespace UnityEngine
{
    public struct Bounds
    {
        public Vector3 center,extents;
        public Vector3 size=>extents*2;
        public Vector3 min=>center-extents;
        public Vector3 max=>center+extents;
    }
    public partial class Collider { public bool isTrigger; }
    public partial class Physics
    {
        public static bool Wall;
        public static Func<Vector3,bool> HiddenFrom;
        public static int SightHits(Vector3 eye,Vector3 d,float range,RaycastHit[] hits)
        {
            foreach(var tree in Trees)
                if (tree.Raycast(new Ray(eye,d),out hits[0],range)) return 1;
            if (!Wall && !(HiddenFrom?.Invoke(eye) ?? false)) return 0;
            hits[0]=new RaycastHit { collider=Ground };
            return 1;
        }
        public static int OverlapSphereNonAlloc(Vector3 p,float r,Collider[] hits,int mask,int q)
        {
            if (r<1) return 0;
            treeQueries++;
            int count=0;
            foreach(var tree in Trees)
            {
                var diff=p-tree.bounds.center;
                diff.y=0;
                if (tree.enabled && diff.magnitude<=r+tree.bounds.extents.x) hits[count++]=tree;
                if (count==hits.Length) break;
            }
            return count;
        }
    }
    public partial class Mathf
    {
        public const float Deg2Rad=MathF.PI/180;
        public static float Cos(float angle)=>MathF.Cos(angle);
    }
    public partial struct Vector3
    {
        public void Normalize() => this=normalized;
        public static Vector3 operator /(Vector3 v,float n)=>v*(1/n);
        public static Vector3 ProjectOnPlane(Vector3 v,Vector3 n)=>v-n*Dot(v,n);
        public static float SignedAngle(Vector3 a,Vector3 b,Vector3 up)=>
            MathF.Atan2(a.z*b.x-a.x*b.z,Dot(a,b))/Mathf.Deg2Rad;
    }
    public partial struct Quaternion
    {
        public static Quaternion AngleAxis(float angle,Vector3 up)=>Euler(0,angle,0);
        public static Quaternion operator *(Quaternion a,Quaternion b)=>LookRotation(a*b.dir);
    }
}

namespace ClawCanopy.Prototype
{
    public partial class PrototypePlayer
    {
        public static List<PrototypePlayer> Active=new();
        public Transform transform=new();
        public bool IsAlive=true;
        public float EyeHeight=1.6f, Visibility=1;
        public Vector3 LookDirection;
        public Vector3 ViewPosition=>transform.position+Vector3.up*EyeHeight;
        // Isolate the rear grab and death system. The real nonlethal strike
        // still executes both the wind-up and contact revalidation.
        public bool ExposedOnFoot=>false;
        public float FootstepReach;
        public bool LethalImpact(float damage)=>false;
        internal bool WarnRear(PrototypeHuntTarget actor,double until)=>false;
        internal void ClearRear(PrototypeHuntTarget actor) {}
        public static implicit operator bool(PrototypePlayer p)=>p!=null;
    }

    class PrototypeGrass
    {
        public static PrototypeGrass Patch;
        public static Transform Resident;
        readonly Bounds bounds=new() { center=new Vector3(0,1,28), extents=new Vector3(2,1,2) };
        public static PrototypeGrass FindAmbushPatch(PrototypeCarcass body)=>
            Patch!=null && Patch.ContainsPose(body,Resident.position,Resident.forward) ? Patch : null;
        // Use a synthetic 1 m body at the patch edge. Production Fits ignores
        // dimensions for the Iguanodon exception, so it can stand at z=30.
        public bool ContainsPose(PrototypeCarcass body,Vector3 p,Vector3 forward)=>
            Fits(bounds,p,forward,new Vector3(1,1,1),body.SpeciesKey);
        // GRASS_FIT
    }

    partial class PrototypeHuntTarget
    {
        public bool CanMutate=true;
        bool dead=>IsDead;
        Wildlife Animal=>animal;
        PrototypeCarcass _cargo=>cargo;
        CharacterController _controller=>motor;
        Wildlife.Activity _meal;
        float _thinkTimer,_attackTimer,_breakCoverUntil,_coverUntil;
        Vector3 _watchPoint;
        Vector3? _stalkPoint;
        bool _watching,_provoked,_seesTarget,WaitingInCover;
        PrototypePlayer _target;
        PrototypeGrass _shelter,_previousPatch;
        public string Mode;
        public void Provoke()=>_provoked=true;
        void RecordMovementMode(string mode)=>Mode=mode;
        PerceptionMemory _memory;
        void TakeDamage(float amount) { if (amount>0) _provoked=true; }
        // HOST_DECISIONS
        public void Tick()=>TickTogether(this);
        public static void TickTogether(params PrototypeHuntTarget[] actors)
        {
            Time.time+=Time.deltaTime;
            Time.frameCount++;
            foreach(var actor in actors) actor.Update();
            foreach(var actor in actors) actor.LateUpdate();
        }
    }

    public static partial class GazeTests
    {
        static int checks;
        static void Check(bool ok,string message)
        {
            if (!ok) throw new Exception($"{message} at {Time.time:F3}s dt={Time.deltaTime}");
            checks++;
        }
        static PrototypePlayer person;
        static PrototypeHuntTarget Spawn(string species="Pachycephalosaurus")
        {
            Wildlife.BeginNight(19);
            Time.time=0;
            Physics.Wall=false;
            Physics.HiddenFrom=null;
            Physics.Trees.Clear();
            Physics.treeQueries=0;
            ForestFog.sample=null;
            ForestFog.shelter=null;
            ForestFog.searches=0;
            Physics.occupiedX=float.NaN;
            PrototypeGrass.Patch=null;
            person=new PrototypePlayer();
            person.transform.position=new Vector3(0,0,38);
            PrototypePlayer.Active.Clear();
            PrototypePlayer.Active.Add(person);
            var actor=new PrototypeHuntTarget(species is "Iguanodon" or "Parasaurolophus" or "TRex",
                0,.1f,species);
            actor.transform.rotation=Quaternion.LookRotation(Vector3.forward);
            return actor;
        }
        static void Advance(PrototypeHuntTarget actor,float seconds)
        {
            int frames=(int)Math.Ceiling(seconds/Time.deltaTime);
            for(int i=0;i<frames;i++) actor.Tick();
        }
        static void Sight()
        {
            foreach(string species in new[]{"Iguanodon","Parasaurolophus","Pachycephalosaurus",
                "Raptor","TRex","Compsognathus"})
            {
                var actor=Spawn(species);
                actor.Tick();
                bool defensive=species is "Iguanodon" or "Parasaurolophus" or "Pachycephalosaurus";
                Check(actor.Watching==defensive,species+" selection");
                if (!defensive) continue;
                var start=actor.transform.position;
                var first=actor.WatchPoint;
                Check(first==person.transform.position+Vector3.up*person.EyeHeight,"eye point");
                Physics.Wall=true;
                person.transform.position=new Vector3(2,0,37);
                actor.Tick();
                Check(actor.WatchPoint==first,"hidden position leaked before perception tick");
                Advance(actor,.3f);
                Check(!actor.Watching && actor.WatchPoint==first,"wall did not clear gaze");
                int interrupts=actor.animal.SampleInterrupts;
                Physics.Wall=false;
                Advance(actor,.3f);
                Check(actor.Watching && actor.WatchPoint!=first,"reacquisition failed");
                Check(actor.animal.SampleInterrupts==interrupts,"reacquisition restarted warning");
                Check(Vector3.Distance(start,actor.transform.position)<1,"unexpected movement during warning");
            }
            var a=Spawn();
            Physics.Wall=true;
            Advance(a,.5f);
            Check(!a.Watching && a.WatchPoint==Vector3.zero,"saw through wall");
            a=Spawn();
            person.transform.position=new Vector3(0,0,22);
            a.Tick();
            Check(!a.Watching,"behind observer");
            a=Spawn();
            person.Visibility=.1f;
            a.Tick();
            Check(!a.Watching,"visibility range");
            a=Spawn();
            person.transform.position=new Vector3(0,0,32.5f);
            a.Tick();
            Check(!a.Watching && a.Mode=="CrewPursuit","proximity defense");
            a=Spawn();
            a.CanMutate=false;
            a.Tick();
            Check(!a.Watching && a.Mode==null,"observer started warning");
            a=Spawn();
            typeof(Wildlife).GetMethod("Choose",System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Instance).Invoke(a.animal,new object[]{
                    Wildlife.Activity.Flee,new Vector3(0,0,45),2.7f,null});
            a.Tick();
            Check(!a.Watching && a.animal.State==Wildlife.Activity.Flee,"warning stopped flight");
        }

        static void Site(string name,float z=30)
        {
            const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Static;
            var habitat=typeof(ForestHabitat);
            var map=habitat.GetField(name,flags).GetValue(null);
            habitat.GetMethod("Index",flags).Invoke(null,new object[]{map,new Vector3(0,0,z)});
        }

        static void Needs(string species,bool water)
        {
            var a=Spawn(species);
            a.transform.position=new Vector3(0,0,69);
            person.transform.position=new Vector3(0,0,77);
            Site(water ? "Banks" : "Plants",69);
            a.animal.ProbeNeeds(water ? .1f : .95f,water ? .95f : .1f);
            a.Tick();
            float start=Time.time, duration=species=="Pachycephalosaurus" ? 2.4f : 3.6f;
            var pos=a.transform.position;
            while (a.Watching && Time.time-start<5) a.Tick();
            Check(Time.time-start>=duration-.001f && Time.time-start<=duration+.2f+Time.deltaTime,
                species+" warning duration");
            Check(a.transform.position==pos,"warning displaced feet");
            Advance(a,2.6f);
            Check(!a.Watching && (water ? a.animal.Thirst : a.animal.Hunger)<.2f,
                species+" failed to finish need between warnings");
            Advance(a,2.6f);
            Check(!a.Watching,"warning cooldown shortened");
            Advance(a,1.2f);
            Check(a.Watching,"warning did not become eligible again");
        }

        static PrototypeHuntTarget InCover(string species)
        {
            var a=Spawn(species);
            float z=species=="Iguanodon" ? 30 : 29.5f;
            a.transform.position=new Vector3(0,0,z);
            Site("Plants",z);
            a.animal.ProbeNeeds(.95f,.1f);
            PrototypeGrass.Patch=new PrototypeGrass();
            PrototypeGrass.Resident=a.transform;
            return a;
        }

        static void CoverControls()
        {
            foreach(string species in new[]{"Iguanodon","Parasaurolophus","Pachycephalosaurus",
                                            "Compsognathus","Raptor","TRex"})
            {
                var a=InCover(species);
                bool defensive=species is "Iguanodon" or "Parasaurolophus" or "Pachycephalosaurus";
                a.Tick();
                Check(a.Mode==(defensive ? "Watch" : "Stalk"),species+" initial cover");
                Advance(a,4.3f);
                Check(a.Mode=="Stalk",species+" lost cover grace");
                Advance(a,1.3f);
                Check(a.Mode==(defensive ? "Ecology" : "Stalk"),species+" after grace");
                person.transform.position=a.transform.position+Vector3.forward*(defensive ? 2.5f : 5f);
                Advance(a,.3f);
                // The 5 m cover flush is inside the Raptor's launch range.
                Check(a.Mode=="CrewPursuit" || (a.Mode=="Strike" && a.attacks==1) ||
                    (species=="Raptor" && a.Mode=="Leap" && a.Leaping),
                    species+" lost close defense");
            }
            var provoked=InCover("Iguanodon");
            provoked.Provoke();
            Advance(provoked,6);
            Check(provoked.Mode=="Stalk","provoked ambush lost");
            var sated=InCover("Iguanodon");
            sated.animal.ProbeNeeds(.1f,.1f);
            Advance(sated,6);
            Check(sated.Mode=="Stalk","sated ambush lost");
        }

        static void CoverDiagnostic()
        {
            var a=InCover("Iguanodon");
            int ecology=0, watch=0, stalk=0;
            for(int i=0;i<(int)Math.Round(60/Time.deltaTime);i++)
            {
                a.Tick();
                if (a.Mode=="Ecology") ecology++;
                if (a.Mode=="Watch") watch++;
                if (a.Mode=="Stalk") stalk++;
            }
            Console.WriteLine(FormattableString.Invariant($"60s cover at {1/Time.deltaTime:F0}fps: watch={watch}, stalk={stalk}, ecology={ecology}, hunger={a.animal.Hunger:F3}"));
            // Start a fresh need so the wall test measures a new meal rather
            // than the hunger accumulated since the early successful meal.
            a.animal.ProbeNeeds(.95f,.1f);
            Physics.Wall=true;
            Advance(a,3);
            Check(!a.Watching && a.animal.Hunger<.2f,"lost sight did not release needs");
        }

        public static void Run()
        {
            foreach(int fps in new[]{15,30,60,120})
            {
                Time.deltaTime=1f/fps;
                var rex=Spawn("TRex");
                rex.Tick();
                Check(rex.Mode=="CrewPursuit","unprovoked visible crew ignored");
                rex=Spawn("TRex");
                Physics.Wall=true;
                rex.Tick();
                Check(rex.Mode!="CrewPursuit","unseen crew acquired");
                var listener=Spawn("Pachycephalosaurus");
                person.transform.position=listener.transform.position-Vector3.forward*4;
                person.FootstepReach=6;
                listener.Tick();
                Check(listener.Mode=="Listen" && !listener.Watching,"footsteps gave sight or were ignored");
                person.FootstepReach=0;
                Advance(listener,1.7f);
                Check(listener.Mode!="Listen","footstep turn did not expire");
                listener=Spawn("Pachycephalosaurus");
                person.transform.position=listener.transform.position-Vector3.forward*4;
                listener.Tick();
                Check(listener.Mode!="Listen","silent player heard");
                IndependentSight();
                Sight();
                foreach(string species in new[]{"Iguanodon","Parasaurolophus","Pachycephalosaurus"})
                {
                    Needs(species,true);
                    Needs(species,false);
                }
                CoverControls();
                CoverDiagnostic();
            }
            Console.WriteLine($"PASS {checks} gaze assertions");
        }
    }
}
