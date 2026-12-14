// Flat stage with analytic upright capsules. Cover rays see the same trunk
// as player perception. Ground and motor obstructions are independently injected.
namespace UnityEngine
{
    public partial class Mathf
    {
        public const float PI=MathF.PI;
        public static float Sin(float x)=>MathF.Sin(x);
        public static float Sqrt(float x)=>MathF.Sqrt(x);
    }
    public partial class Physics
    {
        public static List<CapsuleCollider> Trees=new();
        public static int treeQueries;
        public static Collider edge;
        public static int TerrainHit(RaycastHit[] hits)
        {
            if (!edge) return 0;
            hits[0]=new RaycastHit {collider=edge};
            return 1;
        }
    }
    public partial class Collider
    {
        public string name="Approved playable redwood 001";
        public virtual bool Raycast(Ray ray,out RaycastHit hit,float length) { hit=default; return false; }
    }
    public class CapsuleCollider:Collider
    {
        public int direction=1;
        public bool enabled=true;
        public Bounds bounds;
        public override bool Raycast(Ray ray,out RaycastHit hit,float length)
        {
            hit=default;
            if (!enabled || isTrigger) return false;
            var p=ray.origin-bounds.center;
            var d=ray.direction;
            float r=bounds.extents.x, h=bounds.extents.y-r;
            // Closest points to the axis and both spherical caps.
            float horizontal=d.x*d.x+d.z*d.z;
            float t=horizontal>0 ? Math.Clamp(-(p.x*d.x+p.z*d.z)/horizontal,0,length) : 0;
            var q=p+d*t;
            bool inside=MathF.Abs(q.y)<=h && q.x*q.x+q.z*q.z<=r*r;
            bool Cap(float y)
            {
                var v=p-Vector3.up*y;
                return (v+d*Math.Clamp(-Vector3.Dot(v,d),0,length)).sqrMagnitude<=r*r;
            }
            if (!inside && !Cap(h) && !Cap(-h)) return false;
            hit.collider=this;
            return true;
        }
    }
}

namespace ClawCanopy.Prototype
{
    public static partial class GazeTests
    {
        static PrototypeHuntTarget TreeStage(float radius=3,int sign=1,string species="Iguanodon")
        {
            var a=Leader(species,1);
            a.motor.radius=.75f;
            a.motor.height=4.3640556f;
            a.motor.skinWidth=.08f;
            a.cargo.BodyLengthMetres=10;
            a.transform.position=new Vector3(sign*9,0,39);
            person.transform.position=new Vector3(0,0,21);
            person.EyeHeight=1.65f;
            a.transform.rotation=Quaternion.LookRotation(person.transform.position-a.transform.position);
            person.LookDirection=a.transform.forward*(-1);
            Physics.Trees.Add(new CapsuleCollider {bounds=new Bounds {
                center=new Vector3(0,40,30), extents=new Vector3(radius,40,radius)}});
            return a;
        }

        static void Arrive(PrototypeHuntTarget a)
        {
            a.Tick();
            Check(a.CoverTrunk==Physics.Trees[0] && a.TreeGoal.HasValue && !a.TreeHiding &&
                !a.Watching && a.Mode=="TreeApproach","no screened approach");
            while (!a.TreeHiding && Time.time<9.1f) a.Tick();
            Check(a.TreeHiding && a.Concealing && a.TreePeek==0 && a.Mode=="TreeHide","arrival failed");
        }

        static void Hide(float radius,int sign)
        {
            var a=TreeStage(radius,sign);
            Arrive(a);
            var feet=a.transform.position;
            var toward=(person.transform.position-feet).normalized;
            Check(MathF.Abs(Vector3.SignedAngle(toward,a.transform.forward,Vector3.up)+10*sign)<.01f &&
                feet.z>=30+radius+4.97f,
                "wrong facing or head clearance");
            Check(Vector3.Distance(a.TreeGoal.Value,feet)<.101f && Physics.treeQueries==1,"plan churn");
            person.transform.position+=Vector3.forward*(-1);
            Advance(a,2);
            Check(a.TreePeek*sign<-.95f && a.transform.position==feet,"wrong peek side or unplanted");
            Advance(a,1);
            Check(MathF.Abs(a.TreePeek)<.00001f && a.TreeHiding,"peek did not settle");
            Advance(a,1.2f);
            Check(!a.TreeHiding && !a.CoverTrunk && !a.Concealing && Physics.treeQueries==1,
                "hiding persisted or immediately restarted");
        }

        static void TreeControls()
        {
            var a=TreeStage();
            Arrive(a);
            person.transform.position=new Vector3(10,0,25);
            Advance(a,.35f);
            Check(!a.CoverTrunk && !a.TreeHiding,"fresh visible player did not cancel");
            a=TreeStage();
            a.Tick();
            Physics.noGround=true;
            Advance(a,2);
            Physics.noGround=false;
            Check(!a.CoverTrunk,"missing support on approach");
            a=TreeStage();
            Physics.occupiedX=float.NaN;
            Physics.overhead=(p,r)=>true;
            a.Tick();
            Physics.overhead=null;
            Check(!a.CoverTrunk,"blocked corridor");
            a=TreeStage();
            a.Tick();
            a.ReceiveShot(1,person);
            a.Tick();
            Check(!a.CoverTrunk && a.Pursuing,"provocation did not override tree");
            a=TreeStage();
            a.animal.ProbeNeeds(.95f,.1f);
            a.Tick();
            Check(!a.CoverTrunk && Physics.treeQueries==0,"ignored urgent need");
            a=TreeStage();
            person.transform.position=a.transform.position+a.transform.forward*6;
            person.LookDirection=a.transform.forward;
            a.Tick();
            Check(!a.CoverTrunk && a.Mode=="Sneak" && Physics.treeQueries==0,"rear approach lost priority");
            a=TreeStage();
            Physics.Trees[0].name="Stacked redwood";
            Advance(a,1);
            Check(!a.CoverTrunk && Physics.treeQueries==1,"non-trunk or retry cadence");
            a=TreeStage();
            while (Physics.Trees.Count<64) Physics.Trees.Add(Physics.Trees[0]);
            a.Tick();
            Check(!a.CoverTrunk,"saturated overlap did not fail closed");
            a=TreeStage();
            a.motor.immobilized=true;
            Advance(a,9.5f);
            Check(!a.CoverTrunk && !a.TreeHiding,"blocked approach did not expire");
        }

        static PrototypeHuntTarget LargeTree(string species,float radius)
        {
            Physics.edge=null;
            var a=TreeStage(radius,1,species);
            bool rex=species=="TRex";
            var size=rex ? new Vector3(5.0017757f,5.6593394f,12) : new Vector3(2.2720118f,3.5752115f,9);
            a.cargo.FittedDimensionsMetres=size;
            a.cargo.BodyLengthMetres=size.z;
            a.motor.height=size.y;
            a.motor.radius=rex ? 1.2f : .75f;
            a.transform.position=new Vector3(7.8f,.08f,39);
            return a;
        }

        static void LargerCover()
        {
            foreach(string species in new[]{Para,"TRex"})
            {
                var a=LargeTree(species,3.45f);
                Arrive(a);
                Advance(a,2);
                Check(a.TreeHiding && a.TreePeek==0 && MathF.Abs(a.transform.position.x)<.1f,
                    species+" large cover must stay centred");
                a=LargeTree(species,3.45f);
                a.animal.ProbeNeeds(.1f,.95f);
                a.Tick();
                Check(!a.CoverTrunk && Physics.treeQueries==0,"large need priority");
                a=LargeTree(species,3.45f);
                a.Tick();
                Check(a.CoverTrunk,"missing initial full fit");
                a.cargo.FittedDimensionsMetres=new Vector3(18,5,12);
                Advance(a,9);
                Check(!a.TreeHiding && !a.CoverTrunk,"arrival did not recheck fit");
            }
            var small=LargeTree("TRex",2.85f);
            small.Tick();
            Check(!small.CoverTrunk,"exposed Rex lower edge accepted");
            small=LargeTree("TRex",2.85f);
            Physics.edge=new MeshCollider {name="Nearby debris"};
            small.Tick();
            Check(!small.CoverTrunk,"unrelated mesh treated as terrain");
            small=LargeTree("TRex",2.85f);
            Physics.edge=new MeshCollider {name="North shaped forest terrain"};
            small.Tick();
            Check(small.CoverTrunk,"terrain supplement rejected");
            Physics.edge=null;
            var herd=LargeTree(Para,3.45f);
            person.transform.position=herd.transform.position+herd.transform.forward*7;
            herd.Tick();
            Check(herd.HerdFleeing && !herd.CoverTrunk && Physics.treeQueries==0,"herd flight lost priority");
        }

        static PrototypeHuntTarget SmallTree(string species,float viewerZ=21)
        {
            var a=TreeStage(2.85f,1,species);
            bool compy=species==Compy, raptor=species=="Raptor";
            var size=compy ? new Vector3(.29156017f,.43246284f,1) :
                raptor ? new Vector3(1.050879f,1.4970057f,3) : new Vector3(1.9197755f,1.7084844f,3);
            a.cargo.FittedDimensionsMetres=size;
            a.cargo.BodyLengthMetres=size.z;
            a.motor.height=size.y;
            a.motor.radius=compy ? .11f : raptor ? .4203516f : .45f;
            a.motor.skinWidth=compy ? .015f : raptor ? .08f : .045f;
            a.transform.position=new Vector3(4.6f,a.motor.skinWidth,33.9f);
            person.transform.position=new Vector3(0,0,viewerZ);
            a.transform.rotation=Quaternion.LookRotation(new Vector3(-4.6f,0,viewerZ-33.9f));
            person.LookDirection=a.transform.forward; // looking away
            return a;
        }

        static void SmallCover()
        {
            foreach (var species in new[]{Compy,"Pachycephalosaurus","Raptor"})
            {
                var a=SmallTree(species);
                ForestFog.shelter=a.transform.position+Vector3.forward;
                Arrive(a);
                Advance(a,2);
                Check(a.TreeHiding && !a.FogHiding && a.TreePeek==0 && ForestFog.searches==0,
                    species+" tree must win over fog");
                Check(a.animal.SampleInterrupts==2,species+" cover restarted"); // initial needs + one approach
                a=SmallTree(species);
                a.animal.ProbeNeeds(.95f,.1f);
                a.Tick();
                Check(!a.TreeGoal.HasValue && Physics.treeQueries==0,species+" ignored urgent needs");
                a=SmallTree(species);
                a.cargo.FittedDimensionsMetres=new Vector3(10,2,3);
                a.Tick();
                Check(!a.TreeGoal.HasValue,species+" exposed edge accepted");
            }
            var r=SmallTree("Raptor",23.35f);
            r.Tick();
            Check(r.Mode=="TreeApproach","initial off-axis stalk did not choose tree");
            person.LookDirection=r.transform.forward*(-1);
            Advance(r,.35f);
            Check(!r.TreeGoal.HasValue && r.Mode=="RaptorFreeze","spotted approach failed to freeze");
            r=SmallTree("Raptor",23.35f);
            person.LookDirection=r.transform.forward*(-1);
            r.Tick();
            Check(r.Mode=="RaptorFreeze" && Physics.treeQueries==0,"tree interrupted freeze");
            var c=Leader(Compy,8);
            var peer=Member(Compy,1);
            ForestFog.shelter=c.transform.position+Vector3.forward;
            PrototypeHuntTarget.TickTogether(c,peer);
            Check(c.Pursuing && peer.Pursuing && Physics.treeQueries==0 && ForestFog.searches==0,
                "cover interrupted group recruitment");
        }

        static void FogCover()
        {
            foreach(var species in new[]{Compy,"Raptor","Pachycephalosaurus","Iguanodon",Para,"TRex"})
            {
                var a=Leader(species,15);
                ForestFog.shelter=new Vector3(species=="Raptor" ? 7.5f : 3.5f,0,30);
                ForestFog.sample=(p,q)=>MathF.Max(p.x,q.x)>3 ? .35f : 1;
                a.Tick();
                Check(a.Mode=="FogApproach" && !a.CoverTrunk && a.TreeGoal.HasValue,species+" missing fallback");
                var goal=a.TreeGoal.Value;
                if (species=="Raptor") Check(goal.x==4.5f,"stalking distance budget");
                while(!a.FogHiding && Time.time<9.1f) a.Tick();
                Check(a.FogHiding && a.Concealing && !a.TreeHiding && a.TreePeek==0 &&
                    Vector3.Distance(a.transform.position,goal)<.101f,species+" missing fog hold");
                person.transform.position+=new Vector3(1,0,0);
                Advance(a,.35f);
                Check(a.FogHiding && a.TreeGoal==goal && ForestFog.searches==1,"tracked hidden observer");
                ForestFog.sample=null;
                a.Tick();
                Check(!a.FogHiding && !a.TreeGoal.HasValue,"cleared fog left stale cover");
            }
            var b=Leader("Pachycephalosaurus",10);
            ForestFog.shelter=new Vector3(4,0,30);
            ForestFog.sample=(p,q)=>.351f;
            b.Tick();
            Check(!b.TreeGoal.HasValue,"clear air treated as shelter");
            b=Leader("Raptor",15);
            ForestFog.shelter=new Vector3(7.5f,0,30);
            ForestFog.sample=(p,q)=>q.x>5 ? .2f : 1;
            b.Tick();
            Check(!b.TreeGoal.HasValue,"clipped point lost fog");
            foreach(bool grounded in new[]{true,false})
            {
                b=Leader("Pachycephalosaurus",10);
                b.motor.isGrounded=grounded;
                ForestFog.shelter=b.transform.position;
                // Eye reaches the head but the observer's reverse ray is screened.
                ForestFog.sample=(p,q)=>p.z>35 ? .25f : 1;
                b.Tick();
                Check(b.FogHiding==grounded,"in-place support gate");
            }
            var r=Stalker(2);
            ForestFog.sample=(p,q)=>p.z>31 ? .35f : 1;
            r.Tick();
            Check(r.Mode=="RaptorStalk" && !r.Pursuing,"noticed through reverse fog");
            r=Stalker(2);
            r.Provoke();
            r.Tick();
            Check(r.attacks==1 && person.impacts==0,"missing wind-up");
            ForestFog.sample=(p,q)=>.35f;
            Advance(r,.4f);
            Check(person.impacts==0,"strike landed through dense fog");
        }

        public static void RunTrees()
        {
            int before=checks;
            foreach(int fps in new[]{15,30,60,120})
            {
                Time.deltaTime=1f/fps;
                Hide(2.85f,1);
                Hide(3.83f,-1);
                TreeControls();
                LargerCover();
                SmallCover();
                FogCover();
            }
            Console.WriteLine($"PASS {checks-before} tree assertions");
        }
    }
}
