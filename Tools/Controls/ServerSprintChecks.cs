// The harness imports the real SyncVar declaration, ReceiveMovement, FixedUpdate
// and eligibility properties. No weaving, transport, collision solver or audio.
using System;

partial class SprintChecks
{
    sealed class SyncVar : Attribute {}
    static class Time { public static float time; public const float fixedDeltaTime=.02f; }
    static class NetworkTime { public static double time => Time.time; }
    static class Mathf
    {
        public static float Clamp(float value,float min,float max) => Math.Clamp(value,min,max);
        public static float Max(float a,float b) => MathF.Max(a,b);
    }
    record struct Vector2(float x,float y)
    {
        public static Vector2 zero => default;
        public float sqrMagnitude => x*x+y*y;
        public static Vector2 ClampMagnitude(Vector2 v,float max)
        {
            float scale=max/MathF.Max(max,MathF.Sqrt(v.sqrMagnitude));
            return new(v.x*scale,v.y*scale);
        }
    }
    public record struct Vector3(float x,float y,float z)
    {
        public static Vector3 up => new(0,1,0);
        public static Vector3 zero => default;
        public static Vector3 operator +(Vector3 a,Vector3 b) => new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator *(Vector3 a,float k) => new(a.x*k,a.y*k,a.z*k);
        float Length => MathF.Sqrt(x*x+y*y+z*z);
        public static Vector3 ClampMagnitude(Vector3 v,float max) => v.Length>max ? v*(max/v.Length) : v;
        public static Vector3 MoveTowards(Vector3 a,Vector3 b,float step)
        {
            if (b!=zero) throw new Exception("expected decay to zero");
            return a.Length<=step ? zero : a*(1-step/a.Length);
        }
        public static float Distance(Vector3 a,Vector3 b) => throw new Exception("unexpected winch");
    }
    struct Quaternion
    {
        public static Quaternion Euler(float pitch,float yaw,float roll) => default;
        public static Vector3 operator *(Quaternion rotation,Vector3 v) => v; // zero yaw/pitch
    }
    enum CollisionFlags { Above=1, Below=2 }
    class Controller
    {
        public bool enabled=true, detectCollisions;
        public float height, speed;
        public Vector3 center;
        public bool isGrounded => true;
        public CollisionFlags Move(Vector3 displacement)
        {
            speed=displacement.z/Time.fixedDeltaTime;
            return CollisionFlags.Below;
        }
    }
    class Pose { public Quaternion rotation; public Vector3 position; }
    class Truck
    {
        public uint netId => 7;
        public Truck transform => this;
        public Vector3 eulerAngles => default;
        public Pose ExitPoint=new();
        public bool IsDriven;
        public float damage;
        public void SetDriven(bool value) => IsDriven=value;
        public void TakeDamage(float value) => damage+=value;
        public bool TryDriverExit(out Vector3 exit) { exit=ExitPoint.position; return true; }
        public static implicit operator bool(Truck t) => t!=null;
        public Pose Seat=new();
        public float throttle;
        public void SetDriverInput(float power,float steer,bool brake) => throttle=power;
    }
    class Winch
    {
        public Pose transform=new();
        public uint netId => 1;
        public void Reel(bool active) => throw new Exception("unexpected winch");
    }
    class Body { public bool IsLarge; }
    readonly Controller _controller=new();
    readonly Pose transform=new();
    Truck _truck;
    Winch _winch;
    Body _draggedCarcass;
    uint _draggedCarcassNetId=0,_carriedCrewId,winchId;
    bool isServer=true, _sprint, _sprintExhausted, _brake, _reel, low, debugFlight, _jumping, _jumpRequested,
         _waitingForDeployment, whiteLight=false;
    int _chair;
    string _launchNotice=null;
    float _lastInput,_serverPitch,_serverYaw,viewPitch,_vertical,_lastDebugLift=0,_debugLift=0,
          _noticeUntil=0, charge=100, health=100, stamina=50;
    Vector2 _move;
    Vector3 _impact;
    bool DevelopmentCheatsEnabled => true;
    bool BeamActive => false;
    bool CanStand() => true;
    Winch NearestWinch(float distance) => null;
    void TickCrewCarry() {}
    void ReceiveDragInput(bool held) {}
    void UpdateDragging(bool fresh) {}
    void ApplyDragForce(bool fresh) {}
    void CancelDragging(string reason) => _draggedCarcass=null;
    uint truckId;
    bool debugInvulnerable => false;
    object _rearSource => null;
    object connectionToClient => null;
    void ClearRear(object source) {}
    void ClearCrewCarry() => _carriedCrewId=0;
    void TargetExitBlocked(object owner,uint id) => throw new Exception("unexpected blocked exit");
    void TickChair(bool fresh) {}
    void ExpireOutsideBase() => throw new Exception("unexpected expiry");

    void Packet(bool sprint=true,bool crouch=false,float forward=1) =>
        ReceiveMovement(new Vector2(0,forward),0,0,sprint,crouch,false,false,false);

    void Tick(string state,bool running,float speed,float staminaDelta)
    {
        float before=stamina;
        _controller.speed=0;
        FixedUpdate();
        if (_runningSteps!=running || MathF.Abs(_controller.speed-speed)>.0001f ||
            MathF.Abs(stamina-before-staminaDelta)>.0001f)
            throw new Exception($"{state}: expected running/speed/stamina change {running}/{speed}/{staminaDelta}, " +
                                $"got {_runningSteps}/{_controller.speed}/{stamina-before}");
        Time.time+=Time.fixedDeltaTime;
    }

    // Characterize current stored velocity, not a prescribed exit policy.
    // Supply a successful chassis hit and clear exit. No collision integration.
    void Impact(string mode)
    {
        var truck=new Truck();
        var impulse=new Vector3(0,3,8);
        if (mode=="in-cab") Enter(truck);
        ReceiveImpact(18,impulse);
        if (health!=82 || _impact!=impulse || truck.damage!=(mode=="in-cab"?18:0))
            throw new Exception("impact or damage routing");
        if (mode=="partial") FixedUpdate();
        float first=mode=="partial" ? 8*(1-.24f/MathF.Sqrt(73)) : 8;
        if (mode!="foot" && mode!="in-cab") Enter(truck);
        for (int i=0;i<100;i++)
        {
            Time.time+=Time.fixedDeltaTime;
            FixedUpdate();
        }
        if (mode=="foot")
        {
            if (_impact!=default || _controller.speed!=0) throw new Exception("foot decay");
            return;
        }
        if (!truck.IsDriven || _controller.enabled || MathF.Abs(_impact.z-first)>.0001f)
            throw new Exception("stored impact changed in cab");
        LeaveTruck();
        if (truck.IsDriven || !_controller.enabled || truckId!=0) throw new Exception("failed exit");
        FixedUpdate();
        if (MathF.Abs(_controller.speed-first)>.0001f || _impact.z>=first)
            throw new Exception("expected stored impact and renewed decay on foot");
    }

    void Run(string mode)
    {
        if (mode is "foot" or "before-entry" or "partial" or "in-cab") { Impact(mode); return; }
        Packet();
        if (mode=="empty" || mode=="exhausted" || mode=="intermittent" || mode=="threshold")
        {
            stamina=mode=="empty" ? 0 : .1f;
            if (stamina>0) Tick("last positive stamina",true,6,-.1f);
            Tick("zero stamina",false,4,.24f);
            if (!_sprintExhausted) throw new Exception("exhaustion not retained");
            if (mode=="threshold")
            {
                stamina=11.99f;
                Tick("just below recovery threshold",false,4,.24f);
                stamina=12;
            }
            else
            {
                // Refresh input while stamina recovers, so stale input cannot
                // accidentally satisfy the no-sprint assertion.
                int ticks=0;
                while (stamina<12 && ticks<60)
                {
                    Packet(sprint:mode!="intermittent" || ticks%2==1);
                    Tick($"recovery {ticks}",false,4,.24f);
                    ticks++;
                }
                if (stamina<12) throw new Exception("recovery stalled");
            }
            Packet();
            Tick("recovered",true,6,-.36f);
            Tick("continued sprint below 12",true,6,-.36f);
            return;
        }
        if (mode=="normal-release")
        {
            stamina=5;
            Tick("positive stamina without exhaustion",true,6,-.36f);
            Packet(sprint:false);
            Tick("voluntary release",false,4,.24f);
            Packet();
            Tick("immediate repress below 12",true,6,-.36f);
            return;
        }
        if (mode=="client")
        {
            isServer=false;
            Tick("no client prediction",false,0,0);
            return;
        }
        Tick("start",true,6,-.36f);
        switch (mode)
        {
            case "stop":
                Packet(forward:0);
                Tick("stationary with sprint held",false,0,.24f);
                Packet();
                Tick("resume",true,6,-.36f);
                Packet(sprint:false);
                Tick("release sprint while moving",false,4,.24f);
                break;
            case "stale":
                Time.time=.299f;
                Tick("last fresh sample",true,6,-.36f);
                Tick("stale",false,0,.24f);
                break;
            case "low":
                Packet(crouch:true);
                Tick("crouch",false,2,.24f);
                break;
            case "carry":
                _carriedCrewId=1;
                Tick("crew",false,2.6f,.24f);
                _carriedCrewId=0;
                break;
            case "drag":
                _draggedCarcass=new Body();
                Tick("small",false,1.35f,.24f);
                _draggedCarcass.IsLarge=true;
                Tick("large",false,.75f,.24f);
                _draggedCarcass=null;
                break;
            case "vehicle":
                _truck=new Truck();
                Tick("driving",false,0,0);
                if (_controller.enabled || _truck.throttle!=1) throw new Exception("driver branch skipped");
                _truck=null;
                break;
            case "seat":
                _chair=1;
                Tick("seated",false,0,0);
                _chair=0;
                break;
            case "death":
                health=0;
                Tick("dead",false,0,0);
                health=100;
                break;
            case "spectator":
                _waitingForDeployment=true;
                Tick("spectator",false,0,0);
                _waitingForDeployment=false;
                break;
            case "flight":
                debugFlight=true;
                Tick("flight",false,24,0);
                debugFlight=false;
                break;
            default: throw new Exception(mode);
        }
        Packet();
        Tick("fresh sprint after "+mode,true,6,-.36f);
    }
    static int Main(string[] args)
    {
        try { new SprintChecks().Run(args[0]); return 0; }
        catch (Exception error) { Console.Error.WriteLine(error.Message); return 1; }
    }
}
