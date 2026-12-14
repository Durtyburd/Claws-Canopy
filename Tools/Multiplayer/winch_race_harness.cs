// Appended to the complete current PrototypeWinch by winch_race_test.ps1.
// These doubles exercise decisions only. No physical simulation, transport or GUI.
namespace UnityEngine
{
    public class RequireComponent : System.Attribute { public RequireComponent(System.Type t) {} }
    public class Header : System.Attribute { public Header(string text) {} }
    public class SerializeField : System.Attribute {}
    public static class Time { public static float time; public static float unscaledTime => time; }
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
        public static Vector3 forward => new Vector3(0,0,1);
        public static Vector3 operator *(Vector3 v,float f) => new Vector3(v.x*f,v.y*f,v.z*f);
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
        public static Quaternion Euler(float x,float y,float z) => default;
        public static Quaternion Inverse(Quaternion q) => q;
        public static Quaternion operator *(Quaternion q, Quaternion r) => q;
        public static Vector3 operator *(Quaternion q, Vector3 v) => v;
    }
    public static class Mathf {
        public static float Abs(float v) => System.Math.Abs(v);
        public static float Clamp(float v,float lo,float hi) => System.Math.Clamp(v,lo,hi);
        public static float Clamp01(float v) => Clamp(v,0,1); public static float Max(float a,float b) => System.Math.Max(a,b); }
    public class Transform
    {
        public Vector3 position;
        public Quaternion rotation;
        public void SetParent(Transform parent,bool world) {}
        public bool IsChildOf(Transform t) => t==this;
        public Vector3 TransformPoint(Vector3 v) => v+position;
    }
    public class Rigidbody : Object
    {
        public Vector3 linearVelocity, angularVelocity, position, centerOfMass, worldCenterOfMass;
        public Quaternion rotation;
        public bool isKinematic;
        public Vector3? requestedPosition;
        public void MovePosition(Vector3 v) => requestedPosition=v;
        public void MoveRotation(Quaternion q) {}
    }
    public class Component : Object
    {
        public Transform transform = new Transform();
        public Component sibling;
        public T GetComponent<T>() where T:class => sibling as T;
        public T GetComponentInParent<T>() where T:class => sibling as T;
        public bool TryGetComponent<T>(out T t) where T:class { t=GetComponent<T>(); return t!=null; }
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
    public class Collider : Component { public Vector3 ClosestPoint(Vector3 p) => transform.position; }
    public struct RaycastHit { public Collider collider; }
    public enum QueryTriggerInteraction { Ignore }
    public static class Physics
    {
        public static Collider obstruction;
        public static int RaycastNonAlloc(Vector3 a, Vector3 b, RaycastHit[] hits, float d,
            int mask, QueryTriggerInteraction q)
        {
            if (!obstruction) return 0;
            hits[0].collider=obstruction;
            return 1;
        }
        public static void IgnoreCollision(Collider a,Collider b,bool ignore) {}
    }
}

namespace Mirror
{
    public class Command : System.Attribute {}
    public class SyncVar : System.Attribute {}
    public class NetworkBehaviour : Component
    {
        public uint netId;
        public bool isServer = true;
        public virtual void OnStartServer() {}
    }
    public class NetworkIdentity : Component {}
    public static partial class NetworkServer
    {
        public static bool active = true;
        public static Dictionary<uint, NetworkIdentity> spawned = new Dictionary<uint, NetworkIdentity>();
    }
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

    }
    public class PrototypeCreatureRagdoll : Component
    {
        public void RefreshTransportState() {}
        public void Relocate(Vector3 v,Quaternion q) {}
    }
    public class PrototypeHuntTarget : Component { public bool IsDead=true; }

    public partial class PrototypeCarcass : NetworkBehaviour
    {
        public bool delivered, attached, secured, IsLarge;
        private uint ownerId;
        private string cargoId;
        public bool IsDelivered => delivered;
        public bool IsAttached => attached;
        public bool IsSecured => secured;
        public float BodyLengthMetres = 3;
        public Rigidbody Body = new Rigidbody();
        internal Vector3 RecoveryCenter => Body.worldCenterOfMass;
        public int pulls;
        public void PullTowards(Vector3 p,float slack,float speed,float force,bool tow) => pulls++;
        /*authority*/
        /*ownership*/
        /*claims*/
    }

    public partial class Operator : NetworkBehaviour
    {
        public bool IsAlive=true, CarryingCrew, Seated, Jumping, debugFlight, _sprint, _brake, _reel;
        public uint truckId,winchId;
        public float _lastInput,_actionTime,_yaw,_pitch,_serverYaw,_serverPitch,EyeHeight=1.65f;
        public PrototypeTruck _truck;
        public PrototypeWinch _winch;
        public Component _camera = new Component();
        public PrototypeCarcass aim;
        public bool useSecure, useRelease;
        public enum FieldAction { Secure, Release }
        public enum FindObjectsSortMode { None }
        private static T[] FindObjectsByType<T>(FindObjectsSortMode mode) => throw new System.Exception("offline branch");
        private bool AimedCrewBody() => false;
        private void StandUp() => Seated=false;
        private bool Pressed(FieldAction a) => a==FieldAction.Secure ? useSecure : useRelease;
        public bool handClear=true;
        private bool HasClearDragPath(Vector3 a,Vector3 b,PrototypeCarcass c) => handClear;
        private Collider FindClosestBodyCollider(PrototypeCarcass c) => new Collider {sibling=c,transform=c.transform};
        private bool InteractionRay(Vector3 origin,Vector3 dir,out RaycastHit hit,float range,int mask,QueryTriggerInteraction q)
        {
            hit=default;
            if(!aim || Vector3.Distance(origin,aim.Body.worldCenterOfMass)>range) return false;
            hit.collider=FindClosestBodyCollider(aim);
            return true;
        }

        /*drag fields*/
        /*body use*/
        /*hand*/
        /*cancel*/
        /*nearest*/
        /*action guard*/
            /*cooldown*/
        }
        /*hud range*/
        /*hud nearest*/
        /*dispatch*/

        private System.Action pending;
        private void CmdWinchAction(uint id,byte mode,ulong revision) =>
            pending=()=>DeliverWinchAction(id,mode,revision);
        public System.Action Queue(bool secure)
        {
            pending=null;
            useSecure=secure;
            useRelease=!secure;
            /*input*/
            useSecure=useRelease=false;
            return pending ?? throw new System.Exception("No command captured");
        }
        public void Press(PrototypeCarcass c) { aim=c; HandleBodyUse(true,true); }
        public void Hold(PrototypeCarcass c) { aim=c; HandleBodyUse(false,true); }
        public void Tap(PrototypeCarcass c) { Press(c); HandleBodyUse(false,false); }
        public void Hook(PrototypeCarcass c)
        {
            aim=c;
            CmdBodyUse(c.netId,true,IsDragging,0,0);
        }
        public void Movement(bool reel,bool drag=false,bool sprint=false,bool brake=false)
        {
            /*movement*/
        }
        public void Refresh()
        {
            /*fresh*/
            UpdateDragging(fresh);
            /*refresh*/
        }
    }

    public sealed partial class WinchRace
    {
        private readonly Operator p=new Operator { netId=1 }, q=new Operator { netId=2 };
        private readonly PrototypeCarcass a=Body(11), b=Body(12), c=Body(13);
        private readonly PrototypeWinch w;
        private static PrototypeCarcass Body(uint id)
        {
            var body=new PrototypeCarcass { netId=id, sibling=new PrototypeHuntTarget() };
            body.Body.worldCenterOfMass=body.transform.position=new Vector3(2);
            return body;
        }
        private static void Check(bool pass,string message)
        {
            if(!pass) throw new System.InvalidOperationException(message);
        }
        private static void Invoke(PrototypeWinch winch,string method) =>
            typeof(PrototypeWinch).GetMethod(method,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(winch,null);
        private static PrototypeWinch AddTruck(uint id,float x)
        {
            var truck=new PrototypeTruck();
            var winch=new PrototypeWinch {netId=id,sibling=truck};
            truck.transform.position=winch.transform.position=new Vector3(x);
            NetworkServer.spawned.Add(id,new NetworkIdentity {sibling=winch});
            NetworkClient.spawned.Add(id,NetworkServer.spawned[id]);
            Invoke(winch,"Awake");
            winch.OnStartServer();
            return winch;
        }
        private WinchRace()
        {
            Time.time=0;
            NetworkServer.spawned.Clear();
            NetworkClient.spawned.Clear();
            w=AddTruck(31,0);
        }
        private void Invariants()
        {
            int count=0;
            foreach(var body in new[]{a,b,c})
            {
                bool byP=p.DraggedCarcass==body, byQ=q.DraggedCarcass==body;
                bool byTruck=w.Target==body || body.IsSecured;
                Check((byP?1:0)+(byQ?1:0)+(byTruck?1:0)==(body.IsAttached?1:0),
                    "overlap or orphan "+body.netId);
                Check(byP==body.IsClaimedBy(p.netId) && byQ==body.IsClaimedBy(q.netId) &&
                    byTruck==body.IsClaimedBy(w.netId),"claim owner "+body.netId);
                if(body.IsSecured) count++;
            }
            Check(w.SecuredCount==count,"count mismatch");
        }
        private void Load(PrototypeCarcass body)
        {
            p.Hook(body);
            Check(w.Target==body && w.TrySecure() && body.IsSecured,"stage load");
        }
        private void Concurrent(bool reverse)
        {
            if(reverse) { q.Tap(a); p.Hook(a); }
            else { p.Hook(a); q.Tap(a); }
            Check(reverse ? q.IsDragging && !w.Target : w.Target==a && !q.IsDragging,"hook vs hand");
            Invariants();
        }
        private void TwoHooks(bool reverse)
        {
            if(reverse) { q.Hook(b); p.Hook(a); }
            else { p.Hook(a); q.Hook(b); }
            Check(w.Target==(reverse ? b : a) && !(reverse ? a : b).IsAttached,"competing hooks");
            Invariants();
        }
        private void Pinned()
        {
            p.Press(a);
            Time.time=.44f;
            p.Hold(a);
            Check(!w.Target,"early hook");
            Time.time=.46f;
            p.Hold(b);
            Check(!w.Target && !a.IsAttached && !b.IsAttached,"retargeted hold");
            p.Press(a);
            q.Tap(a);
            Time.time=1;
            p.Hold(a);
            Check(q.DraggedCarcass==a && !w.Target,"claim acquired during hold");
            q.Tap(a);
            p.Hold(a);
            Check(!a.IsAttached,"failed hold retried without a new press");
            p.Press(a);
            Time.time=1.5f;
            p.Hold(a);
            Check(w.Target==a,"fresh hold");
            Invariants();
        }
        private void Transfer()
        {
            p.Tap(a);
            q.Hook(b);
            p.Hook(a);
            Check(w.Target==b && p.DraggedCarcass==a,"busy truck displaced claim");
            w.Release();
            ((PrototypeTruck)w.sibling).Body.linearVelocity=new Vector3(2);
            p.Hook(a);
            Check(p.DraggedCarcass==a && !w.Target && p.GripLatched,"failed transfer lost grip");
            ((PrototypeTruck)w.sibling).Body.linearVelocity=Vector3.zero;
            p.Hook(a);
            Check(w.Target==a && !p.IsDragging,"successful hand transfer");
            Invariants();
        }
        private void TransferMode(bool latched)
        {
            if(latched) p.Tap(a);
            else { p.aim=a; p.Movement(false,true); p.Refresh(); }
            Check(p.DraggedCarcass==a && p.GripLatched==latched,"initial grip mode");
            // A failed winch attempt must not require the hand to reacquire
            // along a newly obstructed centre path or convert held drag to tap.
            p.handClear=false;
            ((PrototypeTruck)w.sibling).Body.linearVelocity=new Vector3(2);
            p.Hook(a);
            Check(a.IsClaimedBy(p.netId) && p.DraggedCarcass==a && p.GripLatched==latched &&
                !w.Target,"moving truck changed hand mode");
            q.Hook(a);
            Invariants();
            p.handClear=true;
            ((PrototypeTruck)w.sibling).Body.linearVelocity=Vector3.zero;
            p.Hook(a);
            Check(!p.IsDragging && !p.GripLatched && w.Target==a && a.IsClaimedBy(w.netId),
                "atomic hand to truck");
            p.Movement(false,false);
            p.Refresh();
            Check(a.IsClaimedBy(w.netId),"late drag release revoked transferred owner");
            Invariants();
        }
        private void TransferGuards()
        {
            p.Tap(a);
            Check(!w.TryAttach(a,q.transform,q.netId) && !w.TryAttach(a,q.transform) &&
                !w.TryAttach(b,p.transform,p.netId),"wrong or absent owner");
            Check(!a.TryTransferClaim(0,w.netId) && !a.TryTransferClaim(p.netId,0) &&
                !a.TryTransferClaim(p.netId,p.netId) && !a.TryTransferClaim(q.netId,w.netId),
                "invalid owner pair");
            Invariants();
            p.Hook(a);
            Check(!a.TryTransferClaim(p.netId,q.netId) && w.TrySecure() &&
                !a.TryTransferClaim(w.netId,p.netId),"old owner or secured transfer");
            Invariants();
        }
        private void TransferCapacity()
        {
            b.IsLarge=true;
            Load(b);
            p.Tap(a);
            p.Hook(a);
            Check(!w.Target && p.GripLatched && a.IsClaimedBy(p.netId) && b.IsSecured,
                "full truck changed ownership");
            Invariants();
        }
        private void HookPath()
        {
            p.Tap(a);
            Physics.obstruction=new Collider();
            try
            {
                Check(!w.HasClearHookPath(a,p.transform),"obstructed path helper");
                p.Hook(a);
                Check(!w.Target && p.GripLatched && a.IsClaimedBy(p.netId) &&
                    w.Status=="Hook path obstructed","path rejection changed grip");
            }
            finally { Physics.obstruction=null; }
            Check(w.HasClearHookPath(a,p.transform),"clear path helper");
            p.Hook(a);
            Check(w.Target==a && !p.IsDragging,"clear path transfer");
            Invariants();
        }
        private void DuplicateRelease(bool hook)
        {
            Load(a);
            if(hook) p.Hook(b); else Load(b);
            var first=p.Queue(false);
            var delayed=q.Queue(false);
            first();
            Check(!b.IsAttached && a.IsSecured && w.SecuredCount==1,"first release");
            delayed();
            Check(a.IsSecured && !b.IsAttached && w.SecuredCount==1,"duplicate release popped earlier cargo");
            Invariants();
        }
        private void SecureRelease(bool releaseFirst)
        {
            p.Hook(a);
            var secure=p.Queue(true);
            var release=q.Queue(false);
            if(releaseFirst) { release(); secure(); }
            else
            {
                secure();
                Check(a.IsSecured,"secure did not commit");
                release();
            }
            Check(!w.Target && a.IsSecured!=releaseFirst && w.SecuredCount==(releaseFirst?0:1),"secure/release ordering");
            Invariants();
        }
        private void Replace(bool secure,bool same)
        {
            p.Hook(a);
            var delayed=q.Queue(secure);
            p.Queue(false)();
            Check(!a.IsAttached,"first unhook");
            var next=same ? a : b;
            p.Hook(next);
            Check(w.Target==next,"new hook");
            Time.time=.02f;
            delayed();
            Check(w.Target==next && next.IsAttached && !next.IsSecured,"stale action");
            Time.time+=.13f;
            q.Queue(secure)();
            Check(!w.Target && next.IsSecured==secure && next.IsAttached==secure,"fresh action");
            Invariants();
        }
        private void ChangedMode()
        {
            Load(a);
            var unload=q.Queue(false);
            p.Hook(b);
            unload();
            Check(a.IsSecured && b.IsAttached && w.Target==b,"unload changed mode");
            Invariants();
        }
        private void SameCount()
        {
            Load(a);
            p.Press(b);
            Time.time=.44f;
            var unload=q.Queue(false);
            p.Queue(false)();
            Time.time=.46f;
            p.Hold(b);
            Check(w.Target==b,"hold did not acquire replacement");
            Time.time=.58f;
            p.Queue(true)();
            Check(w.SecuredCount==1 && b.IsSecured,"new top");
            Time.time=.60f;
            unload();
            Check(b.IsSecured && w.SecuredCount==1,"stale unload changed replacement");
            Invariants();
        }
        private void TimedReplacement(bool secure)
        {
            p.Hook(a);
            p.Press(b);
            Time.time=.40f;
            var old=q.Queue(secure);
            Time.time=.44f;
            p.Hold(b);
            Check(w.Target==a && !b.IsAttached,"hold before threshold");
            p.Queue(false)();
            Time.time=.46f;
            p.Hold(b);
            Check(w.Target==b && !a.IsAttached,"held Use across release");
            Time.time=.48f;
            old();
            Check(w.Target==b && b.IsAttached && !b.IsSecured,"timed stale dispatch");
            Invariants();
        }
        private void HandOnlyControl()
        {
            p.Hook(a);
            var stale=q.Queue(true);
            p.Queue(false)();
            p.Tap(a);
            stale();
            Check(p.DraggedCarcass==a && !w.Target && a.IsClaimedBy(p.netId),"stale secure stole hand");
            q.Queue(false)(); // within Q's cooldown
            Time.time=.13f;
            q.Queue(false)();
            Check(p.DraggedCarcass==a && a.IsClaimedBy(p.netId),"teammate release stole hand");
            Invariants();
        }
        private void GuardControls()
        {
            p.Hook(a);
            p.Queue(false)();
            q.Hook(b);
            Time.time=.10f;
            p.Queue(true)();
            Check(w.Target==b,"same-player cooldown");
            Time.time=.13f;
            p.transform.position=new Vector3(5);
            p.Queue(true)();
            Check(w.Target==b,"5m must be outside");
            p.transform.position=Vector3.zero;
            Time.time=.30f;
            p.Queue(true)();
            Check(!w.Target && b.IsSecured,"fresh teammate secure");
            Invariants();
        }
        private void ReleaseHand()
        {
            p.Tap(a);
            q.Hook(b);
            p.Queue(false)();
            Check(!p.IsDragging && !a.IsAttached && !w.Target && !b.IsAttached,"combined release");
            Invariants();
            System.Console.WriteLine("OBSERVED Release cancels own hand and shared hook together");
        }
        private void Reel(float delay,bool repeat)
        {
            p.Hook(a);
            q.Movement(true);
            q.Refresh();
            Invoke(w,"FixedUpdate");
            Check(a.pulls==1,"initial reel");
            p.Queue(false)();
            p.Hook(b);
            Invoke(w,"FixedUpdate");
            Check(b.pulls==0,"hook inherited old reel without player refresh");
            Time.time=delay;
            if(repeat) q.Movement(true);
            q.Refresh();
            Invoke(w,"FixedUpdate");
            Check(b.pulls==((repeat || delay<.3f)?1:0),"replacement reel");
            Invariants();
            System.Console.WriteLine($"Reel t={delay} renewed={repeat} replacement pulls={b.pulls}");
        }
        private void ChangedTruck()
        {
            var second=AddTruck(32,3);
            p.Hook(a);
            q.transform.position=new Vector3(3);
            q.Hook(b);
            Check(w.Target==a && second.Target==b,"two truck stage");
            var delayed=p.Queue(true);
            p.transform.position=new Vector3(3);
            delayed();
            Check(w.OperationRevision==second.OperationRevision && w.Target==a && second.Target==b && !b.IsSecured && b.IsClaimedBy(second.netId),"different nearest truck");
        }
        public static void Run()
        {
            foreach(bool reverse in new[]{false,true})
            {
                new WinchRace().Concurrent(reverse);
                new WinchRace().TwoHooks(reverse);
                new WinchRace().DuplicateRelease(reverse);
                new WinchRace().SecureRelease(reverse);
                new WinchRace().Replace(reverse,false);
                new WinchRace().Replace(reverse,true);
                new WinchRace().TimedReplacement(reverse);
                new WinchRace().TransferMode(reverse);
            }
            new WinchRace().Pinned();
            new WinchRace().Transfer();
            new WinchRace().TransferGuards();
            new WinchRace().TransferCapacity();
            new WinchRace().HookPath();
            new WinchRace().ChangedMode();
            new WinchRace().SameCount();
            new WinchRace().GuardControls();
            new WinchRace().ReleaseHand();
            new WinchRace().HandOnlyControl();
            new WinchRace().Reel(.28f,false);
            new WinchRace().Reel(.30f,false);
            new WinchRace().Reel(.31f,true);
            new WinchRace().ChangedTruck();
            System.Console.WriteLine("PASS 30 production race schedules");
        }
    }
}
