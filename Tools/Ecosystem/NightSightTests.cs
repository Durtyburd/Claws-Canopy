namespace UnityEngine
{
    public partial class Physics
    {
        public static float panelZ, panelTop;
        static bool SightPanel(Vector3 eye,Vector3 direction,float range)
        {
            if(panelTop<=0 || direction.z<=0) return false;
            float t=(panelZ-eye.z)/direction.z;
            return t>0 && t<range && eye.y+t*direction.y<=panelTop;
        }
    }
}
namespace UnityEngine
{
    public partial class CharacterController { public Vector3 velocity; }
}
namespace ClawCanopy.Prototype
{
    public partial class PrototypePlayer
    {
        class PrototypeTruck { public bool HeadlightsOn; }
        object ViewedTruck=>null;
        CharacterController _controller=new();
        bool BeamActive,whiteLight,low;
        int grassZones;
        // HEARING
        // VISIBILITY
        public void ConfigureNight(int lamp,float speed,bool grass)
        {
            EyeHeight=1.65f;
            BeamActive=lamp!=0;
            whiteLight=lamp==2;
            grassZones=grass?1:0;
            _controller.velocity=Vector3.forward*speed;
            FootstepReach=ActualReach;
            Visibility=ActualVisibility;
        }
    }
    partial class PrototypeHuntTarget
    {
        public bool Sees(PrototypePlayer p)=>HasSight(p);
        public bool Acquired=>_target!=null && _seesTarget;
    }
    public static partial class GazeTests
    {
        public static void NightSight()
        {
            Time.deltaTime=1f/60;
            int trials=0, redMisses=0, redHits=0;
            foreach(var species in new[]{"Raptor","TRex","Compsognathus","Iguanodon","Parasaurolophus","Pachycephalosaurus"})
            {
                var modes=new List<string>();
                float height=species switch {
                    "Raptor"=>1.2f, "TRex"=>4f, "Compsognathus"=>.4f,
                    "Iguanodon"=>3.7f, "Parasaurolophus"=>3.9f, "Pachycephalosaurus"=>1.35f,
                    _=>throw new ArgumentException(species)
                };
                foreach(int lamp in new[]{0,1,2})
                foreach(int speed in new[]{0,6})
                foreach(float range in new[]{2f,5,8,11,11.5f,12,12.1f,15,18,19,25,32,34})
                foreach(string scene in new[]{"clear","wall","rear","fog","grass"})
                {
                    var a=Leader(species,range);
                    person.ConfigureNight(lamp,speed,scene=="grass");
                    person.LookDirection=Vector3.forward*(-1f);
                    Physics.Wall=scene=="wall";
                    if(scene=="rear") a.transform.rotation=Quaternion.LookRotation(Vector3.forward*(-1));
                    if(scene=="fog") ForestFog.sample=(p,q)=>.35f;
                    // Both sight segments have the same horizontal extent. Use the
                    // closer vertical endpoint for the independent level-floor bound.
                    float dy=MathF.Min(MathF.Abs(height-1.65f),MathF.Abs(height-.9075f));
                    float limit=new[]{11.44f,18.04f,33f}[lamp]*(scene=="grass"?.6f:1f);
                    bool visible=(scene=="clear" || scene=="grass") &&
                        range*range+dy*dy<=limit*limit;
                    string id=$"{species} {scene} {lamp} {speed} {range}";
                    Check(a.SightHeight==height,"wrong sight origin "+id);
                    Check(a.Sees(person)==visible,"sight "+id);
                    Check(person.FootstepReach==(speed==0?0:12),"reach "+id);
                    a.Tick();
                    if(scene=="clear" && lamp==1 && range==18)
                    {
                        bool tall=species is "TRex" or "Iguanodon" or "Parasaurolophus";
                        Check(visible!=tall && !a.Acquired,"18m red boundary "+id);
                        if(tall) redMisses++; else redHits++;
                    }
                    if(!visible)
                    {
                        Check((a.Mode=="Listen")== (speed==6 && range<=12),"listen "+id+" "+a.Mode);
                        Check(!a.Acquired && a.attacks==0 && person.impacts==0,"unseen attack "+id);
                    }
                    if(visible && scene=="clear")
                    {
                        bool chase=species=="TRex" ||
                            (range<=2.5f && (species=="Iguanodon" || species=="Pachycephalosaurus"));
                        Check(a.Acquired==chase,"unexpected solo acquisition "+id);
                        Check(person.impacts==0,"wind-up bypass "+id);
                    }
                    if(scene=="clear" && lamp==2 && speed==0 &&
                        (range==2 || range==8 || range==15 || range==25))
                        modes.Add($"{range}m={a.Mode}/{a.Acquired}");
                    trials++;
                }
                Console.WriteLine(species+" "+string.Join(" ",modes));
            }
            Check(redMisses==6 && redHits==6,"incomplete red boundary cases");
            // Same XZ and panel. Contrast species height against the old shared origin.
            foreach(string species in new[]{"Iguanodon","Compsognathus"})
            {
                var a=Leader(species,8);
                person.ConfigureNight(2,0,false);
                Vector3 root=a.transform.position;
                Physics.panelZ=root.z+1;
                bool compy=species=="Compsognathus";
                Physics.panelTop=root.y+(compy?.8f:1.6f);
                try
                {
                    Check(a.Sees(person)!=compy,species+" wrong panel visibility");
                    Check(PrototypeSight.CanSee(a.transform,root+Vector3.up*1.2f,person,22,80)==compy,
                         species+" legacy panel control did not diverge");
                    a.Tick();
                    Check(compy ? !a.Acquired : a.Watching,"unexpected panel response");
                }
                finally { Physics.panelTop=0; }
            }
            foreach(string species in new[]{"TRex","Pachycephalosaurus","Iguanodon"})
            {
                var close=Leader(species,2);
                person.ConfigureNight(0,0,false);
                person.LookDirection=Vector3.forward*(-1);
                close.Tick();
                Check(close.attacks==1 && person.impacts==0,"expected close wind-up "+species);
                Physics.Wall=true;
                Advance(close,.32f);
                Check(person.impacts==0,"impact through wall "+species);
            }
            var rex=Leader("TRex",8);
            person.ConfigureNight(0,6,false);
            Physics.Wall=true;
            Advance(rex,.6f);
            Check(rex.Mode=="Listen" && !rex.Acquired && rex.attacks==0,"noise became pursuit");
            Physics.Wall=false;
            Advance(rex,.25f);
            Check(rex.Acquired && rex.Mode=="CrewPursuit","fresh sight after sound");
            Console.WriteLine($"PASS night {trials} cases");
        }
    }
}
