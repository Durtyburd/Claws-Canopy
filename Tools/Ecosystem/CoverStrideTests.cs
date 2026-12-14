namespace UnityEngine
{
    public partial class CharacterController
    {
        public int requests, dropped;
        public Vector3 lastRequest;
        public float distance;
        void CoverMotor(Vector3 v)
        {
            requests++;
            lastRequest=v;
            float horizontal=MathF.Sqrt(v.x*v.x+v.z*v.z);
            if(horizontal<.004999f) { dropped++; return; }
            distance+=horizontal;
            GroundMove(v);
        }
    }
}

namespace ClawCanopy.Prototype
{
    partial class PrototypeHuntTarget
    {
        public bool StepCover()=>TickTreeCover(Time.deltaTime);
        public void ObserveCover(PrototypePlayer p)=>ObserveTreeCover(p,Vector3.Distance(transform.position,p.transform.position));
        public float Pending=>_coverStride;
        public float Deadline=>_approachDeadline;
        public void Threat(bool active)=>_provoked=active;
    }

    public static partial class GazeTests
    {
        static PrototypeHuntTarget Aligned()
        {
            var a=TreeStage();
            a.ObserveCover(person);
            Check(a.TreeGoal.HasValue,"missing approach");
            a.transform.rotation=Quaternion.LookRotation(a.TreeGoal.Value-a.transform.position);
            return a;
        }

        static bool Frame(PrototypeHuntTarget a)
        {
            Time.time+=Time.deltaTime;
            Time.frameCount++;
            return a.StepCover();
        }

        static void Interrupted(int fps)
        {
            var a=Aligned();
            var motor=a.motor;
            var start=a.transform.position;
            int frames=(int)Math.Ceiling(.005f/(1.2f*Time.deltaTime));
            for(int i=1;i<frames;i++)
                Check(Frame(a) && a.Pending>0 && motor.requests==0,"early motor call");
            // Low frame rates emit a complete stride each tick. High rates
            // cancel with a partially accumulated stride before the first Move.
            if(frames==1) Check(Frame(a) && motor.requests==1,"missing ordinary stride");
            var at=a.transform.position;
            int calls=motor.requests;
            a.Threat(true);
            Check(!Frame(a) && !a.TreeGoal.HasValue && a.Pending==0 &&
                  a.transform.position==at && motor.requests==calls,"interruption left distance");
            a.Threat(false);
            a.ObserveCover(person);
            Check(!a.TreeGoal.HasValue,"cooldown bypass");
            Time.time+=6.1f;
            a.ObserveCover(person);
            Check(a.TreeGoal.HasValue && a.transform.position==at,"reacquire failed");
            a.transform.rotation=Quaternion.LookRotation(a.TreeGoal.Value-at);
            for(int i=1;i<frames;i++)
                Check(Frame(a) && motor.requests==calls && a.transform.position==at,"residual motion");
            Check(Frame(a) && motor.requests==calls+1 && a.Pending==0,"reacquired stride cadence");
            Check(MathF.Abs(Vector3.Distance(at,a.transform.position)-frames*1.2f/fps)<.00001f &&
                  MathF.Abs(motor.lastRequest.y+7f*frames/fps)<.00001f,"elapsed time not conserved");
            Check(frames==1 || start==at,"moved before interruption");
        }

        public static void RunCoverStride()
        {
            foreach(int fps in new[]{30,60,360,1000})
            {
                Time.deltaTime=1f/fps;
                var a=TreeStage();
                Arrive(a); // full host Update and LateUpdate, including turn and perception
                var m=a.motor;
                Check(m.requests>0 && m.dropped==0 && a.Pending==0,"small request or unspent distance");
                Check(Vector3.Distance(a.TreeGoal.Value,a.transform.position)<.1f,"arrival tolerance");
                Console.WriteLine($"{fps}fps arrival={Time.time:F3}s distance={m.distance:F4}m calls={m.requests} dropped={m.dropped}");

                a=Aligned();
                var start=a.transform.position;
                a.motor.immobilized=true;
                while(Time.time+Time.deltaTime<a.Deadline)
                    Check(Frame(a) && a.TreeGoal.HasValue && !a.TreeHiding,"premature timeout");
                Check(!Frame(a) && a.Pending==0 && !a.TreeGoal.HasValue && a.motor.requests>0 &&
                      a.transform.position==start && Time.time>=9 && Time.time<=9+Time.deltaTime+.001f,
                      "pinned motor did not expire");

                a=Aligned();
                start=a.transform.position;
                Physics.overhead=(p,r)=>true;
                try
                {
                    for(int n=0;n<10 && a.TreeGoal.HasValue;n++) Frame(a);
                    Check(!a.TreeGoal.HasValue && a.Pending==0 && a.motor.requests==0 &&
                          a.transform.position==start,"obstruction reached motor");
                }
                finally { Physics.overhead=null; }
                Interrupted(fps);
            }
            Console.WriteLine("PASS cover stride");
        }
    }
}
