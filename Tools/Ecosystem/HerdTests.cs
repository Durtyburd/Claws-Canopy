// Multi-actor host ticks in the defensive gaze fixture. One shared clock and
// player, separate sight probes, memories and movement for each server actor.
namespace ClawCanopy.Prototype
{
    partial class PrototypeHuntTarget
    {
        // Only roster scenarios enroll a server group.
        public bool isServer, isActiveAndEnabled=true;
        public void Enroll() { isServer=true; OnEnable(); }
        public void Leave()=>OnDisable();
        public static void ClearActors()=>GroupActors.Clear();
        public bool Pursuing=>_provoked && _target!=null;
        public Vector3 Evidence=>_memory.LastKnownPosition;
    }

    public static partial class GazeTests
    {
        static PrototypeHuntTarget Peer(string species,float x,uint id=10)
        {
            var peer=new PrototypeHuntTarget(species is "Parasaurolophus" or "Iguanodon" or "TRex",
                x,.1f,species,id);
            peer.transform.rotation=Quaternion.LookRotation(Vector3.forward);
            return peer;
        }

        static void IndependentSight()
        {
            var first=Spawn("Iguanodon");
            var second=Peer("Iguanodon",2);
            Physics.HiddenFrom=eye=>eye.x>1;
            PrototypeHuntTarget.TickTogether(first,second);
            Check(first.Watching && !second.Watching,"peer wall must only block the second observer");
            Check(Time.time==Time.deltaTime,"one perception frame aged twice");
        }

        const string Para="Parasaurolophus", Compy="Compsognathus";

        static PrototypeHuntTarget Leader(string species,float range)
        {
            PrototypeHuntTarget.ClearActors();
            var a=Spawn(species);
            a.Enroll();
            person.transform.position=a.transform.position+Vector3.forward*range;
            return a;
        }

        static PrototypeHuntTarget Member(string species,float x,uint id=10)
        {
            var b=Peer(species,x,id);
            b.Enroll();
            return b;
        }

        static void Recruitment()
        {
            var lead=Leader(Compy,1.8f);
            var left=Member(Compy,-.8f);
            var right=Member(Compy,.8f,11);
            var screened=Member(Compy,1.2f,12);
            Physics.HiddenFrom=eye=>eye.x>1;
            PrototypeHuntTarget.TickTogether(lead,left,right,screened);
            Check(lead.Pursuing && left.Pursuing && right.Pursuing && !screened.Pursuing,
                "host perception did not recruit the visible group");
            Check(lead.attacks==1 && left.attacks==1 && right.attacks==1 && screened.attacks==0 &&
                person.impacts==0,"scratch wind-up skipped or wrong attackers");
            for(int i=0;i<MathF.Ceiling(.3f/Time.deltaTime);i++)
                PrototypeHuntTarget.TickTogether(lead,left,right,screened);
            Check(person.impacts==3 && person.damage==15,"visible Compys must each deliver a scratch");
            PrototypeHuntTarget.TickTogether(lead,left,right,screened);
            Check(person.impacts==3,"shared alert bypassed scratch cooldown");

            var a=Leader(Compy,8);
            var hidden=Member(Compy,2);
            var far=Member(Compy,16,11);
            var dead=Member(Compy,3,12);
            dead.IsDead=true;
            var other=Member(Para,-2,13);
            var removed=Member(Compy,1,14);
            removed.Leave();
            var beyondSight=Member(Compy,14,15);
            var unavailable=Member(Compy,-1,17);
            unavailable.motor.enabled=false;
            var urgent=Member(Compy,-2,18);
            urgent.animal.ProbeNeeds(.1f,.95f);
            Physics.HiddenFrom=eye=>eye.x==2;
            a.AlertGroup(person,8);
            Check(!a.Pursuing && !hidden.Pursuing && !dead.Pursuing && !other.Pursuing &&
                !removed.Pursuing && !far.Pursuing && !beyondSight.Pursuing && !unavailable.Pursuing &&
                !urgent.Pursuing,"invalid group recruitment");
            var b=Member(Compy,-1,16);
            a.AlertGroup(person,8);
            Check(person.impacts==0,"recruitment dealt free damage");
            Check(a.Pursuing && b.Pursuing && !a.Stampeding && !hidden.Pursuing,"visible Compy pair");
            var snapshot=person.transform.position;
            person.transform.position+=Vector3.forward*2;
            Physics.Wall=true;
            PrototypeHuntTarget.TickTogether(a,b);
            Check(a.Evidence==snapshot && b.Evidence==snapshot && person.impacts==0,"hidden position leaked");
            b.MarkGroupProvoked();
            b.Provoke();
            Time.time=3.01f;
            a.RefreshGroup();
            b.RefreshGroup();
            Check(!a.Pursuing && b.Pursuing,"temporary expiry erased real provocation");

            a=Leader(Compy,8);
            b=Member(Compy,1);
            a.transform.position=new Vector3(0,0,69);
            b.transform.position=new Vector3(1,0,71);
            person.transform.position=new Vector3(0,0,77);
            a.AlertGroup(person,8);
            Check(!a.Pursuing && !b.Pursuing,"cross-bank recruitment");
        }

        // Exercise the integrated host branches without calling any herd helper directly.
        static void HostUpdates()
        {
            var a=Leader(Para,4);
            var b=Member(Para,2);
            Vector3 point=person.transform.position;
            PrototypeHuntTarget.TickTogether(a,b);
            Check(a.Stampeding && b.Stampeding && !a.Watching && !b.Watching &&
                a.Mode=="CrewPursuit" && b.Mode=="CrewPursuit","stampede lost to watch");
            Check(MathF.Abs(a.transform.position.z-30-4.5f*Time.deltaTime)<.00001f &&
                MathF.Abs(Vector3.Distance(b.transform.position,new Vector3(2,0,30))-4.5f*Time.deltaTime)<.00001f,
                "stampede speed did not reach both animals");
            Physics.Wall=true;
            person.transform.position+=new Vector3(5,0,0);
            int frames=(int)MathF.Round(2.8f/Time.deltaTime);
            for(int i=0;i<frames;i++) PrototypeHuntTarget.TickTogether(b,a);
            Check(a.Stampeding && b.Stampeding && a.Evidence==point && b.Evidence==point &&
                person.impacts==0,"occluded stampede retargeted or hit");
            for(int i=0;i<MathF.Ceiling(.4f/Time.deltaTime);i++) PrototypeHuntTarget.TickTogether(a,b);
            Check(!a.Pursuing && !b.Pursuing && a.Mode=="Ecology" && b.Mode=="Ecology",
                "group did not expire without sight");

            a=Leader(Para,2);
            a.Tick();
            Check(a.HerdFleeing && !a.Watching && a.Mode=="HerdFlight" && !a.Pursuing &&
                person.impacts==0,"solo flight lost to close defense");
            a=Leader(Para,8);
            b=Member(Para,2);
            Physics.HiddenFrom=eye=>eye.x>1;
            PrototypeHuntTarget.TickTogether(a,b);
            Check(a.HerdFleeing && b.HerdFleeing && b.Mode=="HerdFlight" && !b.Pursuing,
                "shared flight missing on hidden peer");
            Physics.Wall=true;
            for(int i=0;i<frames;i++) PrototypeHuntTarget.TickTogether(a,b);
            Check(a.transform.position.z<29 && b.transform.position.z<29 && person.impacts==0,
                "flight did not move both animals away");
            for(int i=0;i<MathF.Ceiling(.4f/Time.deltaTime);i++) PrototypeHuntTarget.TickTogether(a,b);
            Check(!a.HerdFleeing && !b.HerdFleeing && a.Mode=="Ecology" && b.Mode=="Ecology",
                "flight expiry did not restore ecology");
        }

        static void Stampede()
        {
            var a=Leader(Para,5);
            var b=Member(Para,2);
            a.AlertGroup(person,5);
            Check(a.Stampeding && b.Stampeding && a.Pursuing && b.Pursuing,"stampede pair");
            Time.time=2.9f;
            a.AlertGroup(person,5);
            Time.time=3.01f;
            a.RefreshGroup();
            b.RefreshGroup();
            a.AlertGroup(person,5);
            Check(!a.Pursuing && !b.Pursuing && !a.HerdFleeing,"commitment extended or cooldown skipped");
            Time.time=8.99f;
            a.AlertGroup(person,5);
            Check(!a.Stampeding && !a.HerdFleeing,"short cooldown");
            Time.time=9.01f;
            a.AlertGroup(person,5);
            Check(a.Stampeding && b.Stampeding,"no re-entry after cooldown");
            a=Leader(Para,4);
            a.AlertGroup(person,4);
            Check(a.HerdFleeing && !a.Pursuing,"lone Para attack");
            a=Leader(Para,8);
            b=Member(Para,2);
            Physics.HiddenFrom=eye=>eye.x==2;
            a.AlertGroup(person,8);
            Check(a.HerdFleeing && b.HerdFleeing && !b.Pursuing && b.Evidence==Vector3.zero,
                "retreat warning became pursuit");
            var start=a.transform.position;
            person.transform.position=start-Vector3.forward*8;
            for(int i=0;i<MathF.Round(2.9f/Time.deltaTime);i++)
            {
                Time.time+=Time.deltaTime;
                a.MoveHerdFlight(Time.deltaTime);
            }
            Check(a.transform.position.z<start.z-1 && person.impacts==0,"retreat tracked moving player");
            Physics.noGround=true;
            start=a.transform.position;
            a.MoveHerdFlight(Time.deltaTime);
            Physics.noGround=false;
            Check(a.transform.position==start,"unsupported retreat");
            a=Leader(Para,8);
            a.animal.ProbeNeeds(.95f,.1f);
            a.AlertGroup(person,8);
            Check(!a.HerdFleeing && !a.Pursuing,"urgent need interrupted");
        }

        public static void RunHerd()
        {
            int before=checks;
            foreach(int fps in new[]{15,30,60,120})
            {
                Time.deltaTime=1f/fps;
                Recruitment();
                HostUpdates();
                Stampede();
            }
            Console.WriteLine($"PASS {checks-before} herd assertions");
        }
    }
}
