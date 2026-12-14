// Appended to the complete current PrototypeWinch by winch_motion_test.ps1.
// These doubles exercise decisions only. No physical simulation, transport or GUI.
namespace UnityEngine
{
    public class RequireComponent : System.Attribute { public RequireComponent(System.Type t) {} }
    public class Header : System.Attribute { public Header(string text) {} }
    public class SerializeField : System.Attribute {}
    public static class Time { public static float time; }
    public class Object
    {
        public static implicit operator bool(Object o) => o != null;
        public static void Destroy(Object o) {}
        public int GetInstanceID() => 3;
    }
    public struct Vector3
    {
        public float x,y,z;
        public Vector3(float a,float b=0,float c=0) { x=a; y=b; z=c; }
        public static Vector3 zero => default;
        public static Vector3 up => new Vector3(0,1);
        public float sqrMagnitude => x*x + y*y + z*z;
        public float magnitude => (float)System.Math.Sqrt(sqrMagnitude);
        public Vector3 normalized => magnitude==0 ? zero : new Vector3(x/magnitude,y/magnitude,z/magnitude);
        public static Vector3 operator +(Vector3 a,Vector3 b) => new Vector3(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b) => new Vector3(a.x-b.x,a.y-b.y,a.z-b.z);
        public static float Distance(Vector3 a, Vector3 b) => (a-b).magnitude;
    }
    public struct Quaternion
    {
        public static Quaternion Inverse(Quaternion q) => q;
        public static Quaternion operator *(Quaternion q, Quaternion r) => q;
        public static Vector3 operator *(Quaternion q, Vector3 v) => v;
    }
    public static class Mathf { public static float Max(float a,float b) => System.Math.Max(a,b); }
    public class Transform
    {
        public Vector3 position;
        public Quaternion rotation;
        public void SetParent(Transform parent,bool world) {}
        public bool IsChildOf(Transform t) => false;
        public Vector3 TransformPoint(Vector3 v) => v+position;
    }
    public class Rigidbody : Object
    {
        public Vector3 linearVelocity, angularVelocity, position, centerOfMass, worldCenterOfMass;
        public Quaternion rotation;
        public bool isKinematic;
        public void MovePosition(Vector3 v) {}
        public void MoveRotation(Quaternion q) {}
    }
    public class Component : Object
    {
        public Transform transform = new Transform();
        public Component sibling;
        public T GetComponent<T>() where T:class => sibling as T;
        public T[] GetComponentsInChildren<T>() => System.Array.Empty<T>();
    }
    public class GameObject
    {
        public GameObject(string name) {}
        public Transform transform = new Transform();
        public T AddComponent<T>() where T:new() => new T();
    }
    public class Shader : Object { public static Shader Find(string key) => null; }
    public struct Color { public Color(float r,float g,float b) {} }
    public class Material : Object { public Material(Shader shader) {} public Color color; }
    public class LineRenderer : Object
    {
        public int positionCount;
        public float startWidth,endWidth;
        public bool enabled,useWorldSpace;
        public Material sharedMaterial;
        public void SetPosition(int i,Vector3 p) {}
    }
    public class Collider : Component {}
    public struct RaycastHit { public Collider collider; }
    public enum QueryTriggerInteraction { Ignore }
    public static class Physics
    {
        public static int RaycastNonAlloc(Vector3 a, Vector3 b, RaycastHit[] hits, float d,
            int mask, QueryTriggerInteraction q) => 0;
        public static void IgnoreCollision(Collider a,Collider b,bool ignore) {}
    }
}

namespace Mirror
{
    public class SyncVar : System.Attribute {}
    public class NetworkBehaviour : Component
    {
        public uint netId;
        public virtual void OnStartServer() {}
    }
    public class NetworkIdentity : Component {}
    public static class NetworkServer { public static bool active; }
    public static class NetworkClient
    {
        public static bool active = true;
        public static Dictionary<uint, NetworkIdentity> spawned = new Dictionary<uint, NetworkIdentity>();
    }
}

namespace ClawCanopy.Prototype
{
    using System.Reflection;
    public class PrototypeTruck : Component
    {
        private Rigidbody _body = new Rigidbody();
        public Rigidbody Body => _body;
        public Transform WinchPoint => transform;
        /*speed*/
    }
    public class PrototypeCreatureRagdoll : Component
    {
        public void Relocate(Vector3 v,Quaternion q) {}
    }
    public class PrototypeCarcass : NetworkBehaviour
    {
        public bool IsLarge, IsAttached, IsSecured, IsDelivered;
        public float BodyLengthMetres = 12;
        public Rigidbody Body = new Rigidbody();
        internal Vector3 RecoveryCenter => Body.worldCenterOfMass;
        // The motion fixture never acquires a hand claim. The race fixture
        // separately extracts the production transfer and ownership methods.
        private uint owner;
        public bool IsClaimedBy(uint id) => IsAttached && owner == id;
        public bool TryClaim(uint id)
        {
            if (IsDelivered || IsAttached || IsSecured) return false;
            owner = id;
            return IsAttached = true;
        }
        public bool TryTransferClaim(uint from,uint to)
        {
            if (from==0 || to==0 || from==to || IsDelivered || IsSecured || !IsClaimedBy(from)) return false;
            owner=to;
            return true;
        }
        public void ReleaseClaim() { owner=0; IsAttached = IsSecured = false; }
        public void SetSecured(bool state) => IsSecured = state;
        public void PullTowards(Vector3 p,float slack,float speed,float force,bool tow) {}
    }

    public class Operator
    {
        public bool isServer, IsDragging, GripLatched, _reel;
        public string DragStatus = "";
        public bool ExitBlockedNotice;
        public PrototypeTruck _truck;
        public PrototypeWinch _winch;
        public uint truckId;
        public float _lastInput;
        public Transform transform = new Transform();
        public string status;
        private enum FieldAction { Use, Drag, Secure, Release, Reel }
        private string KeyName(FieldAction action) => "[" + action + "]";
        private void Prompt(int y,string text) => status=text;
        /*hint*/
        /*block*/
        internal void Tick()
        {
            /*fresh*/
            /*refresh*/
        }
        internal string Read()
        {
            status = "";
            return RecoveryHint(_winch,false) ?? "";
        }
        internal string Block(PrototypeCarcass body) => HookBlockReason(body,true,2,_winch);
    }

    public sealed class MotionReview
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly PrototypeTruck truck = new PrototypeTruck();
        private readonly PrototypeWinch host = new PrototypeWinch { netId=40 };
        private readonly Operator driver, guest;
        private readonly PrototypeCarcass small = Load(41,false), large = Load(42,true);
        private static PrototypeCarcass Load(uint id,bool big) =>
            new PrototypeCarcass {netId=id,IsLarge=big,Body=new Rigidbody {worldCenterOfMass=new Vector3(2)}};

        private static void Check(bool ok,string label)
        {
            if (!ok) throw new System.InvalidOperationException(label);
        }
        private static void Invoke(PrototypeWinch obj,string name) =>
            typeof(PrototypeWinch).GetMethod(name,Private).Invoke(obj,null);

        private static Operator Init(PrototypeWinch w,PrototypeTruck t,bool server)
        {
            w.sibling=t;
            Invoke(w,"Awake");
            return new Operator { _winch=w, isServer=server };
        }
        private MotionReview()
        {
            NetworkServer.active=true;
            Time.time=0;
            driver=Init(host,truck,true);
            host.OnStartServer();
            guest=Init(new PrototypeWinch {netId=40},new PrototypeTruck(),false);
            Check(host.TryAttach(small,driver.transform),"initial hook");
        }

        // Full synthetic observer snapshot. Only annotated winch fields cross.
        // Guest target availability + COM are independent controls for spawn delay.
        private sealed class Packet
        {
            internal readonly Dictionary<FieldInfo,object> fields = new Dictionary<FieldInfo,object>();
            internal bool motion;
        }
        private Packet Capture()
        {
            var packet=new Packet {motion=host.MotionBlocked};
            foreach(var f in typeof(PrototypeWinch).GetFields(Private))
                if(f.IsDefined(typeof(SyncVar),false)) packet.fields.Add(f,f.GetValue(host));
            Check(packet.fields.ContainsKey(typeof(PrototypeWinch).GetField("_motionBlocked",Private)),
                "motion must be an observer SyncVar");
            return packet;
        }
        private string Deliver(Packet packet,bool spawned=true,float com=2)
        {
            NetworkServer.active=false;
            try
            {
                NetworkClient.spawned.Clear();
                if(spawned)
                {
                    var copy=Load(41,false);
                    copy.Body.worldCenterOfMass=new Vector3(com);
                    NetworkClient.spawned.Add(41,new NetworkIdentity {sibling=copy});
                    NetworkClient.spawned.Add(42,new NetworkIdentity {sibling=Load(42,true)});
                }
                foreach(var entry in packet.fields) entry.Key.SetValue(guest._winch,entry.Value);
                Invoke(guest._winch,"FixedUpdate");
                Check(guest._winch.MotionBlocked==packet.motion,"guest overwrote received sample");
                return guest.Read();
            }
            finally { NetworkServer.active=true; }
        }
        private void Tick(float now,float speed)
        {
            Time.time=now;
            truck.Body.linearVelocity=new Vector3(speed);
            Invoke(host,"FixedUpdate");
        }
        private void ObserveMoving(string label)
        {
            var p=Capture();
            var line=Deliver(p);
            Check(driver.Read().Contains("Stop truck") && guest.status=="" && p.motion &&
                line.Contains("Stop truck") && line.Contains("Release hook") &&
                !line.Contains("Secure when stopped") && !line.Contains("Reel when stopped"),label);
            System.Console.WriteLine($"{label} t={Time.time:F3} | {host.Status} | {line} | MotionBlocked={p.motion}");
        }
        private void StartAndBoundary()
        {
            host.Release();
            foreach(float speed in new[]{-2f,1f,1.0001f,0f})
            {
                truck.Body.linearVelocity=new Vector3(speed);
                host.OnStartServer();
                bool block=System.Math.Abs(speed)>1;
                Check(host.MotionBlocked==block && Deliver(Capture())=="","server start/reset with no hook");
                NetworkServer.active=false;
                Check((guest.Block(small)=="Stop truck to hook")==block,"initial empty hook");
                NetworkServer.active=true;
            }
            truck.Body.linearVelocity=new Vector3(1.0001f);
            Check(!host.MotionBlocked && driver.Block(small)=="Stop truck to hook" &&
                !host.TryAttach(small,driver.transform),"live hook check before next tick");
            Tick(.02f,2);
            truck.Body.linearVelocity=new Vector3(1);
            Check(host.MotionBlocked && driver.Block(small)==null &&
                host.TryAttach(small,driver.transform),"live attach at exact limit");
            Tick(.04f,1);
            truck.Body.linearVelocity=new Vector3(1.0001f);
            Check(!host.MotionBlocked && driver.Read().Contains("Stop truck") &&
                !host.TrySecure(),"live secure rejection before next tick");
            Tick(.06f,2);
            truck.Body.linearVelocity=new Vector3(-1);
            Check(host.MotionBlocked && driver.Read().Contains("Secure when stopped") && driver.status=="" &&
                host.TrySecure(),"live secure at exact limit with stale block");
        }
        private void Threshold()
        {
            Tick(0,0);
            var stopped=Capture();
            Tick(.02f,1.01f);
            var moving=Capture();
            Check(!stopped.motion && moving.motion && host.Status=="Stop truck to operate winch","bit transition");
            ObserveMoving("idle crossing");
            Check(!host.TrySecure() && host.Status=="Stop the truck to secure","motion rejection");
            ObserveMoving("immediate rejection");
            Tick(.04f,1.01f);
            Check(host.Status=="Stop truck to operate winch","idle overwrote moving status");
            ObserveMoving("idle after rejection");
            Tick(.06f,0);
            truck.Body.linearVelocity = new Vector3(.8f,.8f,0);
            Invoke(host,"FixedUpdate");
            ObserveMoving("combined axes");
            Check(!host.TrySecure(),"combined axes motion");
            foreach(float v in new[] {-.999f,.999f,1f,-1f,1.0001f,-1.0001f})
            {
                var sample=new MotionReview();
                sample.Tick(.02f,v);
                bool expected=System.Math.Abs(v)<=1f;
                var line=sample.Deliver(sample.Capture());
                Check(line.Contains("Secure when stopped")==expected && sample.driver.Read().Contains("Secure when stopped")==expected &&
                    sample.guest.status.Contains("Ready to secure")==expected && sample.host.TrySecure()==expected &&
                    sample.Capture().motion!=expected,"boundary " + v);
            }
        }
        private void RoundingProbe()
        {
            truck.Body.linearVelocity=new Vector3(1f,.0004f,0);
            Invoke(host,"FixedUpdate");
            string local=driver.Read();
            string remote=Deliver(Capture());
            Check(host.MotionBlocked && remote.Contains("Stop truck") && local==remote &&
                driver.status=="" && guest.status=="" && !host.TrySecure(),
                "squared threshold immediately above one");
            host.Release();
            Check(driver.Block(small)=="Stop truck to hook","rounded speed must not permit hook");
            System.Console.WriteLine($"Float probe: v²={truck.Body.linearVelocity.sqrMagnitude:R}, " +
                $"speed={truck.SpeedMetresPerSecond:R}, host action={local}, guest action={remote}");
        }
        private void Timeout(bool disconnect)
        {
            driver._lastInput=0;
            driver._reel=true;
            driver.Tick();
            Tick(.1f,2);
            ObserveMoving("active moving reel");
            // No more operator ticks after disconnect. A normal release still ticks,
            // but the actual refresh predicate no longer calls Reel(true).
            if(!disconnect)
            {
                driver._lastInput=.1f;
                driver._reel=false;
                driver.Tick();
            }
            small.Body.worldCenterOfMass=new Vector3(4);
            Tick(.499f,0);
            Check(host.Status=="Reeling","early expiry");
            Tick(.5f,0);
            Check(host.Status=="Hooked","request did not expire");
            small.Body.worldCenterOfMass=new Vector3(2);
            Tick(.5f,2);
            ObserveMoving(disconnect ? "disconnect expiry" : "release expiry");
            Check(!host.TrySecure(),"expired request cannot bypass speed");
            host.Reel(true);
            host.Reel(false);
            Tick(.51f,2);
            ObserveMoving("explicit false control");
        }
        private void PauseAndDelay()
        {
            driver._reel=true;
            driver.Tick();
            Tick(.28f,2);
            driver.Tick();
            // No FixedUpdate during scaled pause. A new observer gets the old
            // snapshot even after the simulated physical state has changed.
            var blocked=Capture();
            truck.Body.linearVelocity=Vector3.zero;
            Check(Capture().motion && blocked.motion && host.Status=="Stop truck to operate winch",
                  "frozen status control");
            Check(Deliver(blocked).Contains("Stop truck") && guest.status=="","old packet");
            Tick(.31f,2);
            driver.Tick(); // stale movement cannot renew the request
            small.Body.worldCenterOfMass=new Vector3(4);
            Tick(.76f,0);
            Check(host.Status=="Reeling","late refresh expired early");
            Tick(.80f,0);
            Check(host.Status=="Hooked","stale input renewed request");
            small.Body.worldCenterOfMass=new Vector3(2);
            Tick(.80f,2);
            ObserveMoving("missing input expiry");
            var old=Capture();
            Tick(.82f,0);
            Check(old.motion && !Capture().motion && Deliver(old).Contains("Stop truck"),
                "old motion signal is advisory");
            Check(host.TrySecure(),"stopped secure after stale block");
        }
        private void LossAndJoin()
        {
            Tick(.02f,2);
            Check(Deliver(Capture(),false)=="" && guest.status=="","missing target");
            ObserveMoving("late join moving");
            Check(Deliver(Capture(),true,4).Contains("Stop truck"),"motion overrides guest range");
            Tick(.03f,0);
            Check(Deliver(Capture(),true,4).Contains("Reel when stopped") && guest.status.Contains("Ready to secure"),
                "different COM estimates");
            small.Body.worldCenterOfMass = new Vector3(35);
            Tick(.04f,2);
            Check(!host.Target && !small.IsAttached && Deliver(Capture())=="" && guest.status=="","cable loss");
            small.Body.worldCenterOfMass=new Vector3(2);
            NetworkServer.active=false;
            Check(guest.Block(small)=="Stop truck to hook","guest hook hint");
            NetworkServer.active=true;
            Check(driver.Block(small)=="Stop truck to hook" && !host.TryAttach(small,driver.transform),
                "motion still blocks new hook");
            Tick(.06f,0);
            Check(host.TryAttach(small,driver.transform),"rehook");
            Tick(.08f,0);
            small.IsDelivered=true;
            Tick(.1f,2);
            Check(!host.Target && Deliver(Capture())=="" && guest.status=="","delivered target cleared");
            System.Console.WriteLine("After delivered target clears, raw status=" + host.Status + ", no visible action");
        }
        // Compare held vs newly delivered snapshots of the actual SyncVars.
        private void SignalDelay()
        {
            Tick(0,0);
            var initial=Capture();
            Tick(.02f,2);
            var start=Capture();
            Tick(.08f,2);
            Check(!initial.motion && start.motion && Capture().motion &&
                Deliver(initial).Contains("Secure when stopped"),"stale permission before delayed start");
            Check(Deliver(start).Contains("Stop truck") && guest.status=="" && start.motion,"moving snapshot");
            Tick(.10f,0);
            var stop=Capture();
            Tick(.16f,0);
            Check(start.motion && !stop.motion && !Capture().motion && Deliver(start).Contains("Stop truck"),
                "stale block before delayed stop");
            Check(Deliver(stop).Contains("Secure when stopped"),"stopped permission");
            // Both speed edges can fall between observer publications.
            Tick(.18f,2);
            Check(!host.TrySecure(),"short motion still rejects");
            Tick(.20f,0);
            var next=Capture();
            Check(!next.motion && !stop.motion && host.TrySecure(),"coalesced start/stop");
            System.Console.WriteLine("Synthetic 60 ms hold per edge: stale allow then stale block. Between-send pulse missed.");
        }
        private void Swap()
        {
            Tick(.02f,0);
            Check(host.TrySecure(),"first small");
            foreach(var c in new[]{small,large,small})
            {
                if(!c.IsSecured)
                {
                    host.Release();
                    Check(host.TryAttach(c,driver.transform) && host.TrySecure(),"same-tick swap");
                }
                var packet=Capture();
                Check(Deliver(packet).Contains("Unload one") && guest.status=="" &&
                    guest._winch.SecuredCount==1 && guest._winch.CanFit(false)!=c.IsLarge &&
                    !guest._winch.CanFit(true),"guest capacity");
            }
            Tick(.04f,2);
            Check(Deliver(Capture()).Contains("Unload one") && Capture().motion,"motion must leave unload visible");
            host.Release();
            Check(Deliver(Capture())=="","final unload");
        }
        public static void Run()
        {
            new MotionReview().Threshold();
            new MotionReview().RoundingProbe();
            new MotionReview().StartAndBoundary();
            new MotionReview().Timeout(false);
            new MotionReview().Timeout(true);
            new MotionReview().PauseAndDelay();
            new MotionReview().LossAndJoin();
            new MotionReview().SignalDelay();
            new MotionReview().Swap();
            System.Console.WriteLine("PASS #5 | extracted winch and HUD with synthetic observer delivery");
        }
    }
}
