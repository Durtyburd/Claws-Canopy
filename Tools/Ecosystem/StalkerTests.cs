// Use the full host sight/encounter tick, actual leap and strike timing, and
// synthetic flat movement. No client camera, network replication or rear grab.
namespace ClawCanopy.Prototype
{
    public static partial class GazeTests
    {
        static PrototypeHuntTarget Stalker(float range=8)
        {
            var a=Leader("Raptor",range);
            a.motor.simulateFlight=true;
            a.motor.radius=.4203516f;
            a.motor.height=1.4970057f;
            a.motor.skinWidth=.08f;
            person.LookDirection=(a.transform.position+Vector3.up*a.SightHeight-person.ViewPosition).normalized;
            return a;
        }

        static void Notice()
        {
            var a=Stalker();
            var start=a.transform.position;
            a.Tick();
            float first=Time.time;
            Check(a.Mode=="RaptorFreeze" && !a.Pursuing,"noticed Raptor failed to freeze");
            while(a.Mode=="RaptorFreeze" && Time.time-first<2) a.Tick();
            Check(Time.time-first>=1.199f && Time.time-first<1.65f &&
                a.Mode=="RaptorRetreat" && a.transform.position==start,"freeze duration or distant choice");
            Physics.Wall=true;
            person.transform.position=start-Vector3.forward*8;
            Advance(a,2.7f);
            Check(a.transform.position.z<start.z-4 && person.impacts==0 && !a.Pursuing,
                "retreat tracked a hidden player or failed to move");
            Advance(a,.5f);
            Check(a.Mode=="Ecology" && a.animal.Thirst>.11f,"retreat did not expire or needs paused");

            a=Stalker();
            Physics.HiddenFrom=eye=>eye.z>35; // Only the reverse eye segment is blocked.
            a.Tick();
            Check(a.Mode=="RaptorStalk","reverse wall allowed notice");
            a=Stalker();
            Physics.Wall=true;
            a.Tick();
            Check(a.Mode=="Ecology","acquisition through a wall");
            a=Stalker();
            a.Tick();
            Physics.Wall=true;
            Advance(a,.35f);
            Check(a.Mode=="Ecology" && !a.Pursuing,"missed sample retained freeze");
            a=Stalker(12.1f);
            a.Tick();
            Check(a.Mode=="Ecology","outer range ignored");
            a=Stalker();
            person.LookDirection=new Vector3(0,.7f,-.7f);
            a.Tick();
            Check(a.Mode=="RaptorStalk","vertical look treated as flat");
            a=Stalker();
            person.LookDirection=Quaternion.Euler(0,24,0)*person.LookDirection;
            a.Tick();
            Check(a.Mode=="RaptorFreeze","inside view cone");
            a=Stalker();
            person.LookDirection=Quaternion.Euler(0,26,0)*person.LookDirection;
            a.Tick();
            Check(a.Mode=="RaptorStalk","outside view cone");
        }

        static void Stalk()
        {
            var a=Stalker();
            person.LookDirection=Vector3.forward;
            Advance(a,1);
            Check(a.Mode=="RaptorStalk" && MathF.Abs(a.transform.position.z-30-.65f*Time.time)<.001f,
                "stalk speed");
            Physics.noGround=true;
            var start=a.transform.position;
            Advance(a,.4f);
            Physics.noGround=false;
            Check(a.transform.position==start,"stalk crossed unsupported ground");
            person.LookDirection=Vector3.forward*(-1);
            Advance(a,.35f);
            Check(a.Mode=="RaptorFreeze","turning toward stalker did not freeze it");
            person.LookDirection=Vector3.forward;
            Advance(a,.35f);
            Check(a.Mode=="RaptorStalk" && !a.Pursuing,"brief glance forced attack");
            Advance(a,1.4f);
            Check(a.Mode=="Ecology","glances extended stalking");
            Advance(a,4);
            Check(a.Mode=="Ecology","cooldown lost");
            a=Stalker();
            a.animal.ProbeNeeds(.95f,.1f);
            a.Tick();
            Check(a.Mode=="Ecology","urgent need preempted");
            a=Stalker();
            person.LookDirection=Vector3.forward;
            a.Tick();
            Physics.Wall=true;
            Advance(a,.35f);
            Check(a.Mode=="Ecology","missed sample retained stalk");
            a=Stalker();
            a.Tick();
            var closer=new PrototypePlayer { LookDirection=Vector3.forward };
            closer.transform.position=a.transform.position+Vector3.forward*3;
            PrototypePlayer.Active.Add(closer);
            Advance(a,.35f);
            Check(a.Mode=="Ecology" && !a.Pursuing,"transferred freeze to different observer");
        }

        static void StalkerStrike()
        {
            var a=Stalker(2);
            Advance(a,1);
            Check(a.Mode=="RaptorFreeze" && a.attacks==0,"premature close strike");
            while(a.attacks==0 && Time.time<2) a.Tick();
            Check(a.attacks==1 && a.Pursuing && person.impacts==0,"ordinary wind-up missing");
            Physics.Wall=true;
            Advance(a,.35f);
            Check(person.impacts==0,"wall did not stop contact");
            Advance(a,3);
            Check(!a.Pursuing && a.Mode=="Ecology","temporary pursuit did not expire");
            a=Stalker(5);
            Advance(a,1.7f);
            Check(a.Leaping && person.impacts==0,"5 m decision bypassed normal leap");
            Advance(a,1);
            Check(person.impacts==1 && person.damage==18,"ordinary post-leap strike missing");
            a=Stalker(5.1f);
            Advance(a,1.7f);
            Check(a.Mode=="RaptorRetreat" && !a.Pursuing,"attack beyond 5 m");
            a=Stalker(2);
            Advance(a,1.7f);
            a.ReceiveShot(1,person);
            Advance(a,3.5f);
            Check(a.Pursuing && a.attacks>=2,"expiry erased genuine provocation");
            a=Stalker();
            a.Tick();
            a.ReceiveShot(1,person);
            a.Tick();
            Check(a.Pursuing && a.Mode=="CrewPursuit","damage did not break freeze");
        }

        public static void RunStalker()
        {
            int before=checks;
            foreach(int fps in new[]{15,30,60,120})
            {
                Time.deltaTime=1f/fps;
                Notice();
                Stalk();
                StalkerStrike();
            }
            Console.WriteLine($"PASS {checks-before} stalker assertions");
        }
    }
}
