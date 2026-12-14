// Production methods come from test_disconnect_grip.py. Stationary trucks,
// a scripted visible dead specimen, and a blocked cab exit. Pull counts calls
// into physics. No transport, vehicle motion or Unity object destruction.
using System;
using System.Collections.Generic;

static class Time { public static float time = 1; public const float fixedDeltaTime=.02f; }
static class Mathf
{
    public static float Max(float a,float b) => Math.Max(a,b);
    public static float Min(float a,float b) => Math.Min(a,b);
    public static int RoundToInt(float v) => (int)MathF.Round(v);
    public static int Clamp(int v,int a,int b) => Math.Clamp(v,a,b);
    public static float Clamp(float v,float a,float b) => Math.Clamp(v,a,b);
}
record struct Vector2(float x,float y)
{
    public float sqrMagnitude => x*x+y*y;
    public static Vector2 ClampMagnitude(Vector2 v,float limit) => v;
    public static Vector2 zero => default;
}
record struct Vector3(float x,float y,float z)
{
    public static Vector3 up => new(0,1,0);
    public static Vector3 forward => new(0,0,1);
    public static Vector3 zero => default;
    public float sqrMagnitude => x*x+y*y+z*z;
    public float magnitude => MathF.Sqrt(sqrMagnitude);
    public static float Distance(Vector3 a,Vector3 b) => (a-b).magnitude;
    public static Vector3 operator -(Vector3 a,Vector3 b) => new(a.x-b.x,a.y-b.y,a.z-b.z);
    public static Vector3 operator +(Vector3 a,Vector3 b) => new(a.x+b.x,a.y+b.y,a.z+b.z);
    public static Vector3 operator *(Vector3 a,float b) => new(a.x*b,a.y*b,a.z*b);
    public static Vector3 operator /(Vector3 a,float b) => a*(1/b);
    public static float Dot(Vector3 a,Vector3 b) => a.x*b.x+a.y*b.y+a.z*b.z;
}
struct Quaternion
{
    public static Quaternion identity => default;
    public static Quaternion Euler(float x,float y,float z) => default;
    public static Quaternion Inverse(Quaternion q) => q;
    public static Quaternion operator *(Quaternion a,Quaternion b) => a;
    public static Vector3 operator *(Quaternion a,Vector3 b) => b;
}
class Transform
{
    public void SetPositionAndRotation(Vector3 p,Quaternion q) { position=p; rotation=q; }
    public Vector3 position;
    public Quaternion rotation;
    public Vector3 TransformPoint(Vector3 v) => v+position;
    public bool IsChildOf(Transform parent) => this==parent;
}
enum ForceMode { Acceleration }
class Body : Transform
{
    public float mass => 1;
    public Vector3 applied;
    public static implicit operator bool(Body b) => b!=null;
    public void AddForce(Vector3 value,ForceMode mode) => applied+=value;
    public bool isKinematic;
    public Vector3 linearVelocity,angularVelocity;
    public Vector3 centerOfMass => default;
    public Vector3 worldCenterOfMass => position;
    public void MovePosition(Vector3 v) => position=v;
    public void MoveRotation(Quaternion q) => rotation=q;
}
class PrototypeHuntTarget { public bool IsDead => true; }
class PrototypeCreatureRagdoll
{
    public void RefreshTransportState() {}
    public void Relocate(Vector3 v,Quaternion q) {}
}
partial class PrototypeCarcass
{
    public uint netId=42;
    public readonly Body Body=new() { position=new(0,0,2) };
    internal Vector3 RecoveryCenter => Body.worldCenterOfMass;
    Body[] _parts;
    T[] GetComponentsInChildren<T>() => (T[])(object)new[]{Body};
    public Transform transform => Body;
    public bool IsLarge;
    public float BodyLengthMetres => 9;
    bool CanMutate => true;
    bool attached, secured;
    public bool delivered;
    uint ownerId;
    public string cargoId;
    public bool IsDelivered => delivered;
    public bool IsAttached => attached;
    public bool IsSecured => secured;
    bool TryGetComponent<T>(out T value) where T:new() { value=new T(); return true; }
    public T GetComponent<T>() where T:class => null;
    public static implicit operator bool(PrototypeCarcass value) => value!=null;
}
partial class PrototypeTruck
{
    public readonly Body Body=new();
    public Transform transform => Body;
    public Transform anchor;
    public Transform WinchPoint => anchor ?? Body;
    public Transform ExitPoint => Body;
    // This suite exercises forced disconnect cleanup. Placement is covered
    // by test_reverse_exit using the extracted truck method.
    public bool exitClear;
    internal bool TryDriverExit(out Vector3 exit)
    {
        exit=transform.position+new Vector3(-3.4f,.1f,1);
        return exitClear;
    }
    bool CanSimulate => true;
    bool _brake,_headlights,_isDriven;
    public bool _reverse;
    float _wheel,_steer,_throttle,_lastInputTime;
    public bool Parked => !_isDriven && !_reverse && !_headlights && _brake &&
                          _steer==0 && _wheel==0 && _throttle==0;
    public static implicit operator bool(PrototypeTruck value) => value!=null;
}
partial class PrototypeWinch
{
    public readonly PrototypeTruck _truck=new();
    public Transform transform => _truck.transform;
    public uint netId=77;
    int GetInstanceID() => throw new Exception("missing winch identity");
    bool CanSimulate => true;
    readonly List<PrototypeCarcass> _cargo=new();
    readonly Dictionary<PrototypeCarcass,Quaternion> _cargoRotations=new();
    PrototypeCarcass _target;
    public bool unresolved;
    public PrototypeCarcass Target => unresolved ? null : _target;
    uint _targetNetId;
    bool _reeling;
    float _lastReelRequest;
    string _status;
    public int pulls;
    // Copy only replicated capacity fields. The observer has no server cargo list.
    public void Observe(PrototypeWinch server)
    {
        _securedCount=server._securedCount;
        _largeTow=server._largeTow;
    }
    public bool blocked;
    bool PathBlocked(Vector3 a,Vector3 b,PrototypeCarcass c,Transform actor) => blocked;
    void SetTruckCollisions(PrototypeCarcass body,bool enabled) {}
    public void Tick() => FixedUpdate();
    object _cableMaterial => null;
    void Destroy(object material) {}
    public void RemoveTruck() => OnDestroy();
    public static implicit operator bool(PrototypeWinch value) => value!=null;
}
enum FindObjectsSortMode { None }
enum QueryTriggerInteraction { Ignore }
static class Physics
{
    public static void SyncTransforms() {}
    public static bool CheckCapsule(Vector3 a,Vector3 b,float r,int mask,QueryTriggerInteraction q) => true;
}
record Collider(PrototypeCarcass Body)
{
    public Transform transform => Body.transform;
    public T GetComponentInParent<T>() where T:class => Body as T;
    public Vector3 ClosestPoint(Vector3 origin) => transform.position;
}
record RaycastHit(Collider collider);
class NetworkBehaviour { public virtual void OnStopServer() {} }
record NetworkIdentity(PrototypeWinch Winch)
{
    public static implicit operator bool(NetworkIdentity value) => value!=null;
    public bool TryGetComponent<T>(out T component) where T:class
    {
        component=Winch as T;
        return component!=null;
    }
}
static class NetworkServer
{
    public static bool active=true;
    public static readonly Dictionary<uint,NetworkIdentity> spawned=new();
}
static class NetworkClient
{
    // Same observed objects until QueueWinch freezes the outgoing arguments.
    public static Dictionary<uint,NetworkIdentity> spawned => NetworkServer.spawned;
}
partial class PrototypePlayer : NetworkBehaviour
{
    static readonly List<PrototypePlayer> Players=new();
    static readonly PrototypeWinch hook=new();
    static readonly PrototypeCarcass body=new();
    static PrototypeWinch[] scene={hook};
    static T[] FindObjectsByType<T>(FindObjectsSortMode mode) => (T[])(object)scene;
    readonly Transform transform=new();
    readonly uint netId;
    readonly object connectionToClient=new();
    int blockedNotices;
    void TargetExitBlocked(object owner,uint id)
    {
        Expect(owner==connectionToClient && id!=0 && id==truckId,"wrong exit notice recipient");
        blockedNotices++;
    }
    PrototypePlayer(uint id) { netId=id; Players.Add(this); }
    int GetInstanceID() => throw new Exception("missing player identity");
    bool isServer => true;
    bool CarryingCrew => false;
    public static implicit operator bool(PrototypePlayer p) => p!=null;
    int _chair,grassZones;
    float _boarding,_debugLift;
    bool _holdingScreen,debugFlight;
    bool IsCarriedByCrew => false;
    string _launchNotice;
    void FaceHatch() {} // Local input is exercised in ControlsHarness.
    void TickChair(bool fresh) => throw new Exception("chair input after revival");
    bool Jumping => false;
    float EyeHeight => 1.65f;
    float health=100;
    bool _waitingForDeployment;
    class Controller { public bool enabled=true,detectCollisions; }
    readonly Controller _controller=new();
    void ClearCrewCarry() {}
    void ShowSpectatorState(bool oldValue,bool value) => hidden=value;
    void StandUp() => throw new Exception();
    bool CanStand() => true;
    PrototypeTruck _truck;
    PrototypeWinch _winch;
    PrototypeCarcass _draggedCarcass;
    uint _draggedCarcassNetId,truckId,winchId;
    bool _gripLatched,_dragHeld,_dragSuppressedUntilRelease,_brake,_sprint,_reel,low;
    float _nextDragAttempt,_lastInput,_serverYaw,_serverPitch,viewPitch,_actionTime;
    Vector2 _move;
    string _dragStatus;
    bool InteractionRay(Vector3 p,Vector3 d,out RaycastHit hit,float range,int mask,QueryTriggerInteraction q)
    { hit=new(new(body)); return true; }
    Collider FindClosestBodyCollider(PrototypeCarcass b) => new(b);
    bool HasClearDragPath(Vector3 p,Vector3 q,PrototypeCarcass b) => true;
    void Input(bool drag=false,bool reel=false)
    {
        ReceiveMovement(default,0,0,false,false,reel,drag,false);
        RecoveryTick();
    }
    static void Expect(bool value,string reason)
    {
        if (!value) throw new Exception(reason);
    }
    static int Main(string[] args)
    {
        try { Check(args[0]); return 0; }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
    static void ReelRange(string scenario,PrototypePlayer guest,PrototypePlayer host)
    {
        body.Body.position=new(0,0,3.8f);
        host.transform.position=new(0,0,2);
        host.CmdBodyUse(body.netId,true,false,0,0);
        Expect(hook.Target==body && guest._winch==null,"teammate hook setup");
        void Sample(float z,bool held=true)
        {
            Time.time+=.05f;
            guest.transform.position=new(0,0,z);
            guest.Input(reel:held);
        }
        void Pulls(int count)
        {
            hook.Tick();
            Expect(hook.pulls==count && hook.Target==body,
                $"t={Time.time} expected {count} pulls, got {hook.pulls}, guest cache {guest.winchId}");
        }
        switch (scenario)
        {
            case "range-enter":
            case "range-offline":
                Sample(-5.1f);
                Sample(-5);
                Pulls(0);
                Sample(-4.99f);
                Pulls(1);
                Expect(guest.winchId==hook.netId,"missing replicated winch id");
                break;
            case "range-release":
                Sample(-5.1f);
                Sample(-4.9f,false);
                Pulls(0);
                Sample(-4.9f);
                Pulls(1);
                Sample(-4.9f,false);
                Time.time+=.5f;
                guest.RecoveryTick();
                Pulls(1);
                break;
            case "range-out":
                Sample(-4.9f);
                Pulls(1);
                for (int i=0;i<12;i++) Sample(i%2==0 ? -5 : -5.1f);
                Pulls(1);
                Sample(-4.9f);
                Pulls(2);
                break;
            case "range-stale":
                Sample(-5.1f);
                guest.transform.position=new(0,0,-4.9f);
                Time.time+=.32f;
                guest.RecoveryTick();
                Pulls(0);
                Sample(-4.9f);
                Pulls(1);
                break;
            case "range-teammate":
                Sample(-4.9f);
                Pulls(1);
                for (int i=0;i<12;i++)
                {
                    host.Input(reel:true);
                    Sample(-5.1f,i<6);
                }
                Pulls(2);
                break;
            case "range-cache":
            case "range-overlap":
                var prior=new PrototypeWinch { netId=78 };
                prior.transform.position=new(0,0,-6);
                scene=new[]{prior,hook};
                NetworkServer.spawned.Clear();
                NetworkServer.spawned.Add(prior.netId,new(prior));
                NetworkServer.spawned.Add(hook.netId,new(hook));
                Sample(-6);
                Expect(guest.winchId==78,"prior cache setup");
                Sample(scenario=="range-cache" ? -1 : -1.1f);
                Expect(guest.winchId==77,"held sample retained non-nearest winch");
                Pulls(1);
                break;
            case "range-unspawned":
                NetworkServer.spawned.Remove(hook.netId);
                Sample(-1);
                Expect(guest.winchId==0,"active host selected scene-only winch");
                Pulls(0);
                NetworkServer.spawned.Add(hook.netId,new(hook));
                Sample(-1);
                Pulls(1);
                break;
            default: throw new Exception(scenario);
        }
    }
    static void Capacity(string scenario)
    {
        var observer=new PrototypeWinch();
        var actor=new Transform();
        var large=new PrototypeCarcass { netId=43,IsLarge=true };
        var second=new PrototypeCarcass { netId=44 };
        var third=new PrototypeCarcass { netId=45 };
        var extra=new PrototypeCarcass { netId=46 };
        void Fit(int count,bool smallOK,bool largeOK)
        {
            observer.Observe(hook);
            foreach (var w in new[]{hook,observer})
                Expect(w.SecuredCount==count && w.CanFit(false)==smallOK && w.CanFit(true)==largeOK,
                       $"capacity mismatch at {count} expected small={smallOK} large={largeOK}");
        }
        void Secure(PrototypeCarcass item)
        {
            Expect(hook.TryAttach(item,actor) && hook.TrySecure() && item.IsSecured,"secure failed");
        }
        void Reject(PrototypeCarcass item)
        {
            Expect(!hook.TryAttach(item,actor) && hook.Target==null && !item.IsAttached,"blocked cargo claimed");
        }
        Fit(0,true,true);
        if (scenario=="cargo-swap")
        {
            Secure(body);
            Fit(1,true,false);
            Reject(large);
            hook.Release();
            Secure(large); // No intermediate zero-count observation.
            Fit(1,false,false);
            Reject(second);
            hook.Release();
            Secure(second);
            Fit(1,true,false);
            hook.Release();
            Fit(0,true,true);
        }
        else if (scenario=="cargo-prune")
        {
            Secure(large);
            Fit(1,false,false);
            large.delivered=true; // Inject stale cargo independently of pad eligibility.
            hook.ForgetDelivered(extra);
            Fit(0,true,true);
            Secure(body);
            hook.ForgetDelivered(large); // Late duplicate cannot remove replacement.
            Fit(1,true,false);
            body.delivered=true;
            hook.Tick();
            Fit(0,true,true);
            Expect(hook.TryAttach(second,actor),"hook after prune");
            second.delivered=true;
            hook.ForgetDelivered(second);
            Expect(hook.Target==null,"delivered target retained");
            Fit(0,true,true);
        }
        else if (scenario=="cargo-full")
        {
            Secure(body);
            Secure(second);
            Fit(2,true,false);
            Secure(third);
            Fit(3,false,false);
            Reject(extra);
            Reject(large);
            second.delivered=true;
            hook.ForgetDelivered(second);
            Fit(2,true,false);
            Secure(extra);
            Fit(3,false,false);
        }
        else throw new Exception(scenario);
    }
    // Capture the arguments at the outgoing command boundary, then allow
    // another crew member to mutate the truck before server dispatch.
    Action delayedWinch;
    void QueueWinch(uint truck,byte intent,ulong revision)
    {
        Expect(delayedWinch==null,"duplicate outgoing winch command");
        delayedWinch=()=>CmdWinchAction(truck,intent,revision);
    }
    void DispatchWinch(bool secure)
    {
        RequestWinchAction(secure);
        delayedWinch?.Invoke();
        delayedWinch=null;
    }
    void RevisionCase(string scenario)
    {
        var first=new PrototypeCarcass { netId=101 };
        var next=new PrototypeCarcass { netId=102 };
        bool secure=scenario=="revision-secure";
        bool bed=scenario is "revision-bed" or "revision-prune";
        void Attach(PrototypeWinch w,PrototypeCarcass cargo,bool stow=false)
        {
            Expect(w.TryAttach(cargo,transform) && (!stow || w.TrySecure()),"seed attachment");
        }
        if (scenario=="revision-prune") Attach(hook,next,true);
        if (scenario=="revision-unresolved") Attach(hook,next,true);
        Attach(hook,first,bed);
        Input(drag:true);
        Expect(body.IsClaimedBy(netId),"independent hand setup");
        if (scenario=="revision-legacy")
        {
            CmdAction(1);
            Time.time+=.2f;
            CmdAction(2);
            Expect(hook.Target==first && body.IsClaimedBy(netId) && !_dragSuppressedUntilRelease,
                   "legacy command affected recovery");
            return;
        }
        if (scenario=="revision-unresolved")
        {
            hook.unresolved=true;
            RequestWinchAction(false);
            hook.unresolved=false;
            delayedWinch();
            Expect(!body.IsAttached && hook.Target==first && next.IsSecured && hook.SecuredCount==1,
                   "unresolved hook permitted a truck operation");
            return;
        }
        if (scenario=="revision-range")
        {
            RequestWinchAction(false);
            transform.position=new(0,0,5);
            delayedWinch();
            Expect(!body.IsAttached && hook.Target==first && first.IsClaimedBy(hook.netId),
                   "out-of-range release changed truck or retained hand");
            return;
        }
        RequestWinchAction(secure);
        Expect(delayedWinch!=null,"missing outgoing command");
        var observed=hook.OperationRevision;
        var active=hook;
        var expected=next;
        switch (scenario)
        {
            case "revision-truck":
                NetworkServer.spawned.Remove(hook.netId);
                active=new PrototypeWinch { netId=78 };
                NetworkServer.spawned.Add(active.netId,new(active));
                Attach(active,next);
                Expect(active.OperationRevision==observed,"replacement must have matching revision");
                break;
            case "revision-prune":
                first.delivered=true;
                break;
            case "revision-rehook":
                hook.Release();
                Attach(hook,first);
                expected=first;
                break;
            case "revision-bed":
            case "revision-secure":
            case "revision-unhook":
                hook.Release();
                Attach(hook,next,bed);
                break;
            default: throw new Exception(scenario);
        }
        Time.time+=.2f;
        delayedWinch();
        Expect(expected.IsClaimedBy(active.netId) && (bed ?
               active.SecuredCount==1 && expected.IsSecured : active.Target==expected && !expected.IsSecured),
               "delayed command operated replacement");
        if (active==hook) Expect(hook.OperationRevision!=observed,"state change reused revision");
        else Expect(first.IsClaimedBy(hook.netId),"unspawned truck changed");
        Expect(secure ? body.IsClaimedBy(netId) : !body.IsAttached && !IsDragging && _dragSuppressedUntilRelease,
               "stale command mishandled independent hand");
        Time.time+=.2f;
        delayedWinch=null;
        DispatchWinch(secure);
        Expect(secure ? expected.IsSecured : !expected.IsAttached,"fresh retry did not work");
    }
    static void HatchInput(string scenario)
    {
        var host=new PrototypePlayer(9);
        var guest=new PrototypePlayer(8) { health=0, _boarding=1, _launchNotice="old",
                                           _debugLift=1, grassZones=1 };
        var truck=hook._truck;
        // Neutral rotation, rear winch offset from LoggingForestBlockout.
        // Rear chassis edge z=-7.1 leaves the pod deck clear.
        truck.Body.position=scenario=="hatch-base" ? new(0,.3f,0) :
            new(-8.25f,.3f,scenario=="hatch-far" ? -3.8f : -4.5f);
        truck.anchor=new() { position=truck.Body.position+new Vector3(0,1.3f,-3.12f) };
        body.Body.position=truck.Body.position+new Vector3(-3.5f,.2f,-3);
        host.transform.position=body.Body.position+new Vector3(-1,-.5f,1);
        bool loaded=scenario!="hatch-empty";
        if (loaded) Expect(hook.TryAttach(body,host.transform),"teammate hook setup");
        // The teammate leaves the hooked load to operate the pad.
        host.transform.position=new(5,0,0);
        guest.transform.position=new(11,.16f,0);
        if (scenario=="hatch-moving") truck.Body.linearVelocity=new(0,0,2);
        hook.blocked=scenario=="hatch-blocked";
        hook.Tick();
        Expect(hook.pulls==0,"pre-existing pull");
        // Only the current, living generation may refresh the motion timer,
        // change aim/holds, or acquire a nearby winch.
        void Reject(uint generation)
        {
            float last=guest._lastInput;
            Time.time+=.05f;
            guest.CmdFieldInput(new(1,1),90,30,true,true,true,true,true,true,generation);
            Expect(guest._lastInput==last && !guest._holdingScreen && !guest._reel &&
                   !guest._sprint && !guest.low && !guest._brake && !guest._dragHeld &&
                   guest._move==default && guest._serverYaw==0 && guest._serverPitch==0 &&
                   guest._winch==null,"invalid movement packet mutated state");
        }
        Reject(0); // Current generation, but still dead.
        guest.ReviveAtPod();
        Expect(guest._revivalGeneration==1 && host._revivalGeneration==0,"generation isolation");
        Reject(0);
        Reject(2);
        Expect(guest._boarding==0 && guest._launchNotice==null && guest._debugLift==0 &&
               guest.grassZones==0,"stale recovery state");
        Expect(guest.IsAlive && !guest.Seated && guest._winch==null &&
               Vector3.Distance(guest.transform.position,new(-8.25f,.06f,-8.95f))<.001f,"revival lane");
        // Direct valid-generation server sample, independent of local key filtering.
        bool use=scenario!="hatch-reel", reel=scenario!="hatch-use";
        guest.CmdInput(default,0,0,false,false,reel,false,false,use);
        Expect(guest._lastInput==Time.time && guest._reel==reel,"wrapper dropped current packet");
        guest.CmdFieldInput(default,0,0,false,false,false,false,false,false,0);
        Expect(guest._reel==reel && guest._holdingScreen==use,"stale neutral cleared current holds");
        guest.RecoveryTick();
        hook.Tick();
        Expect(guest._holdingScreen==use && !guest.Seated && !guest.IsDragging,"held use");
        Expect(hook.Target==(loaded ? body : null),"changed attachment");
        bool pull=scenario is "hatch-reel" or "hatch-both";
        Expect(hook.pulls==(pull ? 1 : 0) &&
               MathF.Abs(body.Body.applied.magnitude-(pull ? 12 : 0))<.001f,"unexpected hatch acceleration");
    }
    static void Check(string scenario)
    {
        NetworkServer.active=scenario!="range-offline";
        NetworkServer.spawned.Add(2,null);
        NetworkServer.spawned.Add(3,new(null));
        if (NetworkServer.active) NetworkServer.spawned.Add(hook.netId,new(hook));
        if (scenario.StartsWith("hatch-")) { HatchInput(scenario); return; }
        if (scenario.StartsWith("phase-")) { CheckDeployment(scenario); return; }
        if (scenario.StartsWith("model-")) { ModelReset(scenario); return; }
        if (scenario.StartsWith("cargo-")) { Capacity(scenario); return; }
        var guest=new PrototypePlayer(8);
        var host=new PrototypePlayer(9);
        if (scenario.StartsWith("release-")) { guest.ReleaseCooldown(scenario); return; }
        if (scenario.StartsWith("revision-")) { guest.RevisionCase(scenario); return; }
        if (scenario.StartsWith("range-")) { ReelRange(scenario,guest,host); return; }
        body.IsLarge=scenario=="driver-tow";
        bool held=scenario is "held" or "silent-held";
        if (held) guest.Input(drag:true);
        else
        {
            guest.Input(); // Fresh movement packet precedes the E gesture.
            guest.CmdBodyUse(body.netId,false,false,0,0);
        }
        Expect(guest.IsDragging && body.IsClaimedBy(8) && guest._gripLatched==!held,"initial grip");
        string id=body.cargoId;
        host.CmdBodyUse(body.netId,false,false,0,0);
        Expect(!host.IsDragging && body.IsClaimedBy(8),"second hand stole claim");
        bool failed=scenario=="failed-hook";
        bool transfer=scenario.StartsWith("driver-") || scenario.EndsWith("reel") || scenario=="transfer";
        if (failed || transfer)
        {
            hook.blocked=failed;
            guest.CmdBodyUse(body.netId,true,true,0,0);
            Expect(failed ? guest._gripLatched && body.IsClaimedBy(8) && hook.Target==null :
                !guest.IsDragging && !guest._gripLatched && hook.Target==body && body.IsClaimedBy(77),"hook transfer");
        }
        if (scenario=="other-claim")
        {
            // Defensive stale-reference test. Simulate ownership changing before cleanup.
            body.ReleaseClaim();
            host.CmdBodyUse(body.netId,false,false,0,0);
            Expect(body.IsClaimedBy(9),"replacement claim missing");
            guest.CmdBodyUse(body.netId,true,true,0,0);
            Expect(!hook.Target && body.IsClaimedBy(9) && host.IsDragging,
                   "late transfer stole replacement claim");
        }
        bool secured=scenario is "driver-tow" or "driver-bed";
        bool driving=scenario.StartsWith("driver-");
        if (secured) guest.DispatchWinch(true);
        if (driving)
        {
            guest._truck=hook._truck;
            guest.truckId=77;
            hook._truck.SetDriven(true);
            hook._truck.SetDriverInput(-1,1,false);
            hook._truck._reverse=true;
            Expect(!hook._truck.Parked,"driver setup");
        }
        if (scenario.EndsWith("reel"))
        {
            guest.Input(reel:true);
            hook.Tick();
            Expect(hook.pulls==1,"no reel request");
        }
        if (scenario=="waiting-hand") host.Input(drag:true);
        if (scenario.StartsWith("silent-"))
        {
            // No packets after t=1. Simulate the still-spawned player until timeout.
            Time.time=1.28f;
            guest.RecoveryTick();
            Expect(transfer || body.IsClaimedBy(8),"early stale-hand cleanup");
            Time.time=1.32f;
            guest.RecoveryTick();
            if (!transfer)
            {
                Expect(!guest.IsDragging && !body.IsAttached,"grip survived stale input");
                host.Input(drag:true);
                Expect(body.IsClaimedBy(9),"reclaim before disconnect");
            }
        }
        guest.OnStopServer();
        Expect(guest.blockedNotices==0,"forced disconnect sent blocked exit notice");
        Expect(!Players.Contains(guest) && !guest.IsDragging && !guest._dragHeld && !guest._gripLatched &&
               guest._draggedCarcassNetId==0 && guest.truckId==0 && guest._truck==null,"disconnect state");
        if (driving) Expect(hook._truck.Parked,"blocked exit retained driver commands");
        var returning=new PrototypePlayer(10);
        returning.WaitForDeployment();
        returning.Input(drag:true,reel:true);
        returning.CmdBodyUse(body.netId,false,false,0,0);
        returning.DispatchWinch(false);
        Expect(!returning.IsAlive && !returning.IsDragging && !returning._reel &&
               returning.winchId==0 && body.cargoId==id,"spectator inherited recovery");
        if (!transfer)
        {
            if (scenario=="waiting-hand")
            {
                Time.time=1.1f;
                host.Input(drag:true);
                Expect(!body.IsAttached,"failed grip retried before acquire interval");
                Time.time=1.16f;
                host.Input(drag:true);
            }
            else if (scenario!="other-claim" && !scenario.StartsWith("silent-"))
            {
                Expect(!body.IsAttached && !body.Body.isKinematic,"orphaned hand grip");
                host.Input(drag:true);
            }
            Expect(body.IsClaimedBy(9) && host.IsDragging,"survivor reclaim");
            return;
        }
        Expect(body.IsClaimedBy(77) && body.IsSecured==secured && hook.SecuredCount==(secured ? 1 : 0) &&
               hook.Target==(secured ? null : body),"disconnect or rejoin changed truck claim");
        if (scenario=="silent-reel")
        {
            Time.time=1.76f;
            hook.Tick();
            Expect(hook.pulls==2,"last fresh tick did not renew reel");
            Time.time=1.8f;
            hook.Tick();
            Expect(hook.pulls==2,"stale input renewed reel");
        }
        if (scenario is "reel" or "shared-reel")
        {
            Time.time=1.49f;
            hook.Tick();
            Expect(hook.pulls==2,"reel cutoff before 0.5s");
            if (scenario=="shared-reel") host.Input(reel:true);
            Time.time=1.5f;
            hook.Tick();
            Expect(hook.pulls==(scenario=="shared-reel" ? 3 : 2),"reel cutoff or survivor refresh");
            Time.time=2;
            hook.Tick();
            Expect(hook.pulls==(scenario=="shared-reel" ? 3 : 2),"abandoned reel continued");
        }
        if (secured)
        {
            Expect(!body.TryTransferClaim(hook.netId,host.netId) && body.IsClaimedBy(hook.netId) &&
                   body.IsSecured,"transferred secured cargo");
            hook.Tick();
            Expect(body.Body.isKinematic==!body.IsLarge && hook.pulls==(body.IsLarge ? 1 : 0),"tow vs bed");
        }
        if (scenario=="transfer") hook.RemoveTruck();
        else host.DispatchWinch(false);
        Expect(!body.IsAttached && !body.IsSecured && !body.Body.isKinematic && body.cargoId==id,"release failed");
    }
}
