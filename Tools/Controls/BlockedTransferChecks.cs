// Production gesture, drag, hook, ray filters and ownership methods are extracted
// by test_blocked_transfer.py. Calls are synchronous. No Unity contact simulation.
using System;

static class Time { public static float time=1; public static float unscaledTime => time; }
static class Mathf
{
    public static float Min(float a,float b) => Math.Min(a,b);
    public static float Clamp(float v,float a,float b) => Math.Clamp(v,a,b);
    public static float Clamp01(float v) => Clamp(v,0,1);
}
record struct Vector3(float x,float y,float z)
{
    public static Vector3 up => new(0,1,0);
    public static Vector3 forward => new(0,0,1);
    public static Vector3 zero => default;
    public float sqrMagnitude => x*x+y*y+z*z;
    public float magnitude => MathF.Sqrt(sqrMagnitude);
    public Vector3 normalized => this/magnitude;
    public static Vector3 ProjectOnPlane(Vector3 a,Vector3 normal) => new(a.x,0,a.z);
    public static float Distance(Vector3 a,Vector3 b) => (a-b).magnitude;
    public static float Dot(Vector3 a,Vector3 b) => a.x*b.x+a.y*b.y+a.z*b.z;
    public static Vector3 operator +(Vector3 a,Vector3 b) => new(a.x+b.x,a.y+b.y,a.z+b.z);
    public static Vector3 operator -(Vector3 a,Vector3 b) => new(a.x-b.x,a.y-b.y,a.z-b.z);
    public static Vector3 operator *(Vector3 a,float b) => new(a.x*b,a.y*b,a.z*b);
    public static Vector3 operator /(Vector3 a,float b) => a*(1/b);
}
struct Quaternion
{
    public static Quaternion Euler(float x,float y,float z) => default;
    public static Vector3 operator *(Quaternion q,Vector3 v) => v;
}
class Transform
{
    public Vector3 position;
    public Transform transform => this;
    public bool IsChildOf(Transform root) => root==this;
    public static implicit operator bool(Transform t) => t!=null;
}
enum ForceMode { Acceleration }
class Rigidbody : Transform
{
    public float mass => 1;
    public Vector3 applied;
    public void AddForce(Vector3 value,ForceMode mode) => applied+=value;
    public Vector3 worldCenterOfMass => position;
    public Vector3 linearVelocity;
    public bool isKinematic;
}
class PrototypeHuntTarget { public bool IsDead => true; }
partial class PrototypeCarcass : Transform
{
    public readonly Rigidbody Body=new() { position=new(1,.5f,3) };
    internal Vector3 RecoveryCenter => Body.worldCenterOfMass;
    public uint netId=43;
    public bool IsLarge => false;
    public bool IsDelivered => delivered;
    public bool IsAttached => attached;
    public bool IsSecured => secured;
    bool attached,secured;
    bool delivered => false;
    bool CanMutate => true;
    string cargoId;
    uint ownerId;
    public int pulls;
    Rigidbody[] _parts;
    T[] GetComponentsInChildren<T>() => (T[])(object)new[]{Body};
    public T GetComponent<T>() where T:new() => new();
    bool TryGetComponent<T>(out T t) where T:new() { t=new(); return true; }
}
class PrototypeCreatureRagdoll { public void RefreshTransportState() {} }
class PrototypeTruck : Transform { public readonly Rigidbody Body=new(); public Transform WinchPoint => Body; }
partial class PrototypeWinch : Transform
{
    public PrototypeWinch() { _truck=new(); }
    public uint netId=80;
    public PrototypeCarcass Target => _target;
    bool CanSimulate => true;
    int GetInstanceID() => throw new Exception();
}
record Collider(Transform transform)
{
    public static implicit operator bool(Collider c) => c!=null;
    public Rigidbody attachedRigidbody => (transform as PrototypeCarcass)?.Body;
    public T GetComponentInParent<T>() where T:class => transform as T;
    public Vector3 ClosestPoint(Vector3 origin) => origin+Vector3.forward*2;
}
record struct RaycastHit(Collider collider,float distance);
enum QueryTriggerInteraction { Ignore }
static class Physics
{
    public static readonly PrototypeCarcass load=new();
    public static Transform aim=load;
    public static bool eyeBlocked,hookBlocked,pullBlocked;
    public static int RaycastNonAlloc(Vector3 origin,Vector3 direction,RaycastHit[] hits,
        float range,int mask,QueryTriggerInteraction triggers)
    {
        // Aim straight ahead at an exposed limb. The off-axis centre is lower.
        if (direction==Vector3.forward)
        {
            if (aim==null) return 0;
            hits[0]=new(new(aim),2);
            return 1;
        }
        bool blocked=origin.y switch {
            1.65f => eyeBlocked, 1f => hookBlocked, .5f => pullBlocked,
            _ => throw new Exception($"unknown ray {origin.y}")
        };
        // A replacement root owns its own centre hit. Reporting the old root
        // here would block the hook and mask a missing identity check.
        hits[0]=new(new(aim as PrototypeCarcass ?? load),range);
        if (!blocked) return 1;
        hits[1]=new(new(new Transform()),range*.5f);
        return 2;
    }
}
partial class PrototypePlayer : Transform
{
    readonly PrototypeWinch winch=new();
    readonly Transform _camera=new() { position=Vector3.up*1.65f };
    PrototypeWinch _winch;
    uint winchId;
    uint netId=7;
    int truckId => 0;
    PrototypeTruck _truck => null;
    int GetInstanceID() => throw new Exception();
    bool IsAlive => true;
    bool isServer => true;
    bool Jumping => false;
    bool Seated => false;
    bool debugFlight => false;
    bool CarryingCrew => false;
    bool AimedCrewBody() => false;
    PrototypeCarcass DraggedCarcass => _draggedCarcass;
    float EyeHeight => 1.65f;
    float _yaw => 0;
    float _pitch => 0;
    float _serverYaw => 0;
    float _serverPitch => 0;
    PrototypeWinch NearestWinch(float range) => winch;
    Collider FindClosestBodyCollider(PrototypeCarcass body) => new(body);
    static PrototypeCarcass load => Physics.load;
    bool Hand => IsDragging && DraggedCarcass==load && load.IsClaimedBy(netId) && !winch.Target;
    bool Free => !load.IsAttached && !IsDragging && !GripLatched && !winch.Target;
    bool Hook => !IsDragging && !GripLatched && _winch==winch && winch.Target==load &&
                 winchId==winch.netId && load.IsClaimedBy(winch.netId);
    static void Require(bool ok,string label) { if (!ok) throw new Exception(label); }
    void Tick(bool held,float dt=.05f)
    {
        Time.time+=dt;
        ReceiveDragInput(held);
        UpdateDragging(true);
        ApplyDragForce(true);
    }
    void Use(bool hold,bool v=false)
    {
        Require(HandleBodyUse(true,true),"Use bypassed gesture");
        // Keep sending ordinary input while holding so the claim cannot time out.
        for (int i=0;i<(hold ? 10 : 2) && _pendingBody!=0;i++)
        {
            Tick(v);
            HandleBodyUse(false,true);
        }
        HandleBodyUse(false,false);
        Require(_pendingBody==0,"unfinished gesture");
    }
    void ClearPath()
    {
        position=new(-.5f,0,0);
        _camera.position=position+Vector3.up*EyeHeight;
        Physics.eyeBlocked=Physics.hookBlocked=Physics.pullBlocked=false;
        Physics.aim=load;
    }
    void Check(string scenario)
    {
        if (scenario.StartsWith("pull-")) { CheckBlockedPull(scenario); return; }
        if (scenario=="held")
        {
            Physics.eyeBlocked=true;
            Tick(true);
            Require(Free,"V crossed blocked centre");
            ClearPath();
            Tick(true,.1f);
            Require(Free,"V retried early");
            Tick(true,.06f);
            Require(Hand && !GripLatched,"held V did not retry");
            Tick(false);
            Require(Free,"V release retained grip");
            return;
        }
        if (scenario is "tap" or "hold" or "held-clear")
        {
            Physics.eyeBlocked=Physics.hookBlocked=true;
            if (scenario=="held-clear")
            {
                Require(HandleBodyUse(true,true),"expected pinned gesture");
                for (int i=0;i<10;i++) { Tick(false); HandleBodyUse(false,true); }
                Require(_pendingBody==0 && Free,"hold did not resolve while blocked");
                ClearPath();
                for (int i=0;i<10;i++) { Tick(false); HandleBodyUse(false,true); }
                HandleBodyUse(false,false);
            }
            else Use(scenario=="hold");
            Require(Free,"blocked centre acquired");
            ClearPath();
            Tick(false);
            Require(Free,"stepping clear replayed Use");
            Use(scenario!="tap");
            Require(scenario!="tap" ? Hook : Hand && GripLatched,"fresh Use failed");
            return;
        }
        bool v=scenario.EndsWith("-v");
        if (v) Tick(true); else Use(false);
        Require(Hand && GripLatched==!v,"initial hand ownership");
        if (scenario=="atomic")
        {
            Require(!load.TryTransferClaim(0,80) && !load.TryTransferClaim(netId,0) &&
                    !load.TryTransferClaim(netId,netId) && !load.TryTransferClaim(88,80) &&
                    Hand,"invalid owner accepted");
            Use(true);
            Require(Hook && !load.TryTransferClaim(netId,88),"stale owner reclaimed transferred hook");
            CmdBodyUse(load.netId,true,true,0,0);
            Require(Hook,"duplicate command changed transferred owner");
            return;
        }
        if (scenario=="same-id")
        {
            var replacement=new PrototypeCarcass { netId=load.netId };
            Require(replacement.TryClaim(netId),"replacement fixture");
            Physics.aim=replacement;
            CmdBodyUse(load.netId,true,true,0,0);
            Require(Hand && replacement.IsClaimedBy(netId),"same ID different root accepted");
            return;
        }
        Physics.hookBlocked=Physics.pullBlocked=true;
        Physics.eyeBlocked=scenario!="reclaim" && scenario!="hook-v";
        int pulls=load.pulls;
        Tick(v);
        Require(Hand && load.pulls==pulls,"blocked pull changed grip or applied force");
        if (scenario is "move" or "move-v")
        {
            ClearPath();
            Tick(v);
            Require(Hand && load.pulls==pulls+1,"pull did not resume");
            if (v)
            {
                Tick(false);
                Require(Free,"resumed V remained latched");
            }
            return;
        }
        if (scenario is "other-owner" or "stale-free")
        {
            ClearPath(); // A blocker must not mask an invalid ownership check.
            load.ReleaseClaim();
            if (scenario=="other-owner") Require(load.TryClaim(88),"fixture claim");
            CmdBodyUse(load.netId,true,true,0,0);
            Tick(false);
            Require(!IsDragging && !winch.Target && (scenario=="other-owner" ? load.IsClaimedBy(88) : Free),
                    "stale hand transfer stole or acquired cargo");
            return;
        }
        if (scenario is "lost-aim" or "drop") Physics.aim=null;
        Use(scenario!="drop",v);
        if (scenario=="drop") { Require(Free,"intentional tap drop blocked"); return; }
        if (scenario is "both-e" or "both-v" or "hook-v")
        {
            Require(Hand && GripLatched==!v && _dragHeld==v,"blocked transfer changed ownership or mode");
            ClearPath();
            Tick(v,.05f);
            Require(Hand && GripLatched==!v && load.pulls==pulls+1,"original grip did not resume immediately");
            Tick(false);
            Require(v ? Free : Hand && GripLatched,"V release left a latch or dropped E");
            if (Free) Use(false);
            Require(Hand,"cannot reclaim after clear");
            Use(true);
            Require(Hook,"cannot retry hook after clear");
            return;
        }
        Require(Hand && GripLatched,"failed transfer lost hand ownership");
        ClearPath();
        Use(true);
        Require(Hook,"re-aimed transfer failed");
    }
    static int Main(string[] args)
    {
        try { new PrototypePlayer().Check(args[0]); return 0; }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
