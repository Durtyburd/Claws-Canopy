// Two server-side command recipients, manually ordered. Script ray candidates,
// collider overlaps and packet arrival times, without Mirror or Unity physics.
using System;
using System.Collections.Generic;
static class Mathf
{
    public static float Abs(float v) => Math.Abs(v);
    public static int Max(int a,int b) => Math.Max(a,b);
    public static float Max(float a,float b) => Math.Max(a,b);
    public static int Clamp(int v,int a,int b) => Math.Clamp(v,a,b);
    public static int RoundToInt(float v) => (int)Math.Round(v);
}

static class Time { public static float time; }
static class NetworkTime { public static double time; }
static class NetworkClient { public static bool active => true; }
static class NetworkServer
{
    public static bool active=true;
    public static int destroys;
    public static void Destroy(object obj) => destroys++;
}
static class Debug { public static void LogException(Exception e,object sender) => throw e; }
record struct Vector3(float x,float y,float z)
{
    public static Vector3 up => new(0,1,0);
    public static Vector3 forward => new(0,0,1);
    public float sqrMagnitude => x*x+y*y+z*z;
    public static Vector3 operator +(Vector3 a,Vector3 b) => new(a.x+b.x,a.y+b.y,a.z+b.z);
    public static Vector3 operator -(Vector3 a,Vector3 b) => new(a.x-b.x,a.y-b.y,a.z-b.z);
    public static Vector3 operator *(Vector3 a,float b) => new(a.x*b,a.y*b,a.z*b);
}
struct Vector2 { public static Vector2 zero => default; }
struct Quaternion
{
    public static Quaternion identity => default;
    public static Quaternion Euler(float x,float y,float z) => default;
    public static Vector3 operator *(Quaternion q,Vector3 v) => v;
}
class Transform { public Vector3 position; }
enum FindObjectsSortMode { None }
enum FindObjectsInactive { Include }
enum QueryTriggerInteraction { Ignore }
class PrototypeTruck { public static implicit operator bool(PrototypeTruck t) => t!=null; }
record Collider(object parent,string name="")
{
    public T GetComponentInParent<T>() where T:class => parent as T;
}
record RaycastHit(Collider collider);
static class Physics
{
    public static Collider[] overlaps=Array.Empty<Collider>();
    public static Collider[] OverlapBox(Vector3 center,Vector3 half,Quaternion rot,int mask,QueryTriggerInteraction query)
    {
        if (half!=new Vector3(5,2.6f,5) || center!=PrototypeDeliveryBay.Center+Vector3.up*2.5f ||
            mask!=-1 || query!=QueryTriggerInteraction.Ignore) throw new Exception("unexpected truck query");
        return overlaps;
    }
    public static bool Raycast(Vector3 o,Vector3 d,out RaycastHit hit,int range,int mask,QueryTriggerInteraction q)
        => throw new Exception("unexpected non-Use ray");
}
partial class PrototypeRun
{
    public static implicit operator bool(PrototypeRun r) => r!=null;
    public double LaunchTime,DepartureTime;
    int cash,quotaCredit,quotaTarget,day,cycle,SelectedOffer=-1;
    float secondsRemaining;
    bool isNightActive,runFailed,OfferPaid;
    readonly List<string> Offers=new();
    public void Expire() => SettleNight(true);
}
class PrototypeHuntTarget { public bool IsDead => true; }
partial class PrototypeCarcass
{
    public readonly Transform transform=new();
    public bool attached,secured,delivered;
    public bool IsAttached => attached;
    public bool IsSecured => secured;
    string SpeciesKey => "test";
    int Value => 10;
    bool CanMutate => NetworkServer.active;
    public string cargoId;
    object gameObject => this;
    bool TryGetComponent<T>(out T value) where T:new() { value=new T(); return true; }
    void Destroy(object o) => throw new Exception("unexpected offline destroy");
}
partial class PrototypeDeliveryBay
{
    PrototypeRun _run;
    bool _animating;
    class Pad { public void Animate(float elapsed) {} }
    readonly Pad _pad=new();
    T FindAnyObjectByType<T>(FindObjectsInactive flag) => (T)(object)Session.Run;
    public bool Animating() { Update(); return _animating; }
    public static readonly Vector3 Center=new(11,.16f,0);
    readonly Vector3 _center=Center;
    public static readonly PrototypeDeliveryBay Current=new();
    public static implicit operator bool(PrototypeDeliveryBay bay) => bay!=null;
    public static readonly List<PrototypeCarcass> Cargo=new();
    // Retain destroyed entries to simulate a second query before deferred removal.
    static T[] FindObjectsByType<T>(FindObjectsSortMode mode) => (T[])(object)Cargo.ToArray();
}
static class Session { public static readonly PrototypeRun Run=new(); }
partial class PrototypePlayer
{
    static readonly List<PrototypePlayer> Players=new();
    public static IEnumerable<PrototypePlayer> Active => Players;
    public static implicit operator bool(PrototypePlayer p) => p!=null;
    public readonly Transform transform=new();
    static readonly Vector3 pad=PrototypeDeliveryBay.Center;
    readonly uint netId;
    PrototypePlayer(float x=-6)
    {
        Players.Add(this);
        netId=(uint)Players.Count;
        transform.position=pad+new Vector3(x,0,-3.5f);
    }
    float health=100,_actionTime,_boarding,_serverPitch,_serverYaw,viewPitch,_debugLift;
    int _chair,grassZones;
    uint _carriedCrewId,_crewCarrierId,winchId;
    int truckId => 0;
    PrototypeTruck _truck => null;
    PrototypePlayer _crewPartner,aimedBody;
    string _launchNotice;
    double _noticeUntil;
    object _winch;
    Vector2 _move;
    bool debugFlight,_holdingScreen,_sprint,_reel,_brake,low;
    bool IsDragging => false;
    bool IsSpectator { get; set; }
    bool isServer => NetworkServer.active;
    float EyeHeight => 1.65f;
    class Controller { public bool detectCollisions; }
    readonly Controller _controller=new();
    void StandUp() => throw new Exception();
    void LeaveTruck(bool force=false) {}
    void CancelDragging(string status) {}
    void MoveCrew(Vector3 next) => transform.position=next;
    void FaceHatch() {}
    PrototypePlayer FindCrewBody(Vector3 eye,Vector3 aim,List<PrototypePlayer> roster) =>
        CanPickUpCrew(aimedBody) && roster.Contains(aimedBody) ? aimedBody : null;
    bool InteractionRay(Vector3 o,Vector3 d,out RaycastHit hit,float range,int mask,QueryTriggerInteraction q)
    {
        hit=new(new(PrototypeDeliveryBay.Current,"OrbitalButton"));
        return true;
    }
    static PrototypeCarcass Add(string id,Vector3 delta=default)
    {
        var c=new PrototypeCarcass { cargoId=id };
        c.transform.position=pad+delta;
        PrototypeDeliveryBay.Cargo.Add(c);
        return c;
    }
    static void Clock(double t) { Time.time=(float)t; NetworkTime.time=t; }
    void Use(double t) { Clock(t); NoticeTick(); CmdAction(0); }
    static void Require(bool value,string name)
    {
        if (!value) throw new Exception(name);
    }
    static int Main(string[] args)
    {
        try { Check(args[0]); return 0; }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
    static void Check(string scenario)
    {
        var run=Session.Run;
        var bay=PrototypeDeliveryBay.Current;
        var host=new PrototypePlayer();
        var guest=new PrototypePlayer(-7);
        Clock(scenario=="zero" ? 0 : scenario=="positive" ? .001 : 10);
        run.BeginNight();
        int cash=run.Cash;
        void Credits(int count) => Require(NetworkServer.destroys==count && run.Cash==cash+10*count &&
            run.QuotaCredit==10*count,"duplicate or missing delivery");
        const string busy="Launch in progress";
        const string empty="Place a loose carcass or fallen crewmate on the pad";
        switch (scenario)
        {
            case "host-first":
            case "guest-first":
                var (first,last)=scenario=="host-first" ? (host,guest) : (guest,host);
                Add("one");
                first.Use(10);
                Add("one"); // duplicate receipt on another root
                var next=Add("two");
                last.Use(10);
                Require(first._launchNotice=="Launched 1 specimens" && last._launchNotice==busy,"same-frame results");
                first.Use(13.999);
                Require(first._launchNotice==busy && !next.delivered && run.LaunchTime==10,"early cooldown");
                last.Use(14);
                Require(next.delivered && run.LaunchTime==14,"exact cooldown");
                Credits(2);
                break;
            case "truck":
                var casualty=new PrototypePlayer(-4) { health=0 };
                var occupant=new PrototypePlayer(-5);
                Add("one");
                Physics.overlaps=new[]{new Collider(null),new Collider(new PrototypeTruck())};
                guest.Use(10);
                Require(guest._launchNotice=="Unload with G and move the truck clear" &&
                    !casualty.IsAlive && occupant.IsAlive && run.LaunchTime==0,"truck failed to block");
                Credits(0);
                Physics.overlaps=Array.Empty<Collider>();
                guest.Use(10.119);
                Require(run.LaunchTime==0,"per-player cooldown bypass");
                host.Use(10.119);
                Require(casualty.health==1 && !occupant.IsAlive && host._launchNotice=="Launched 1 specimens. Crew revived at pod (1)",
                    "guest rejection blocked host or wrong combined result");
                Credits(1);
                break;
            case "edges":
                Add("corner",new(5,0,-5));
                Add("bottom",new(-5,-.5f,5));
                Add("outside",new(5.001f,0,0));
                Add("top",new(0,5,0));
                Add("below",new(0,-.501f,0));
                Add("hook").attached=true;
                Add("bed").secured=true;
                guest.Use(10);
                Credits(2);
                break;
            case "pickup":
            case "drop-first":
            case "launch-first":
            case "casualty":
                var down=new PrototypePlayer(-4) { health=0 };
                guest.transform.position=pad+new Vector3(-4.5f,0,-3.5f);
                guest.aimedBody=down;
                guest.Use(10);
                Require(guest.CarryingCrew && down.IsCarriedByCrew && guest._launchNotice==null,"pickup lost to button");
                guest.aimedBody=null;
                guest.Use(10.119);
                Require(guest.CarryingCrew,"early drop");
                if (scenario=="casualty")
                {
                    Add("one");
                    host.Use(10.12);
                    Require(!guest.IsAlive && !down.IsAlive && !down.IsCarriedByCrew,"same-launch rescue");
                    Credits(1);
                    host.Use(14.12);
                    Require(guest.health==1 && down.health==1 && guest.transform.position!=down.transform.position,
                        "later rescue or hatch collision");
                    break;
                }
                if (scenario=="launch-first")
                {
                    host.Use(10.12);
                    Require(host._launchNotice==empty && run.LaunchTime==0,"held body counted");
                }
                guest.Use(10.12);
                Require(!guest.CarryingCrew && !down.IsCarriedByCrew && run.LaunchTime==0 && guest._launchNotice==null,
                    "drop also launched");
                if (scenario=="pickup") break;
                host.Use(10.12);
                if (scenario=="launch-first")
                {
                    Require(!down.IsAlive,"same-player repeated launch");
                    host.Use(10.25);
                }
                Require(down.health==1 && !guest.IsAlive && host._launchNotice=="Crew revived at pod (1)",
                    "drop timing or occupant handling");
                Credits(0);
                break;
            case "excluded":
                Add("one");
                guest.IsSpectator=true;
                guest.Use(10);
                guest.IsSpectator=false;
                guest._chair=1;
                guest.Use(11);
                guest._chair=0;
                guest.health=0;
                guest.Use(12);
                NetworkServer.active=false;
                Require(bay.Launch(run)=="No active hunt" && run.LaunchTime==0,"authority or life gate");
                Credits(0);
                break;
            case "delayed":
                Add("first");
                host.Use(10);
                var later=Add("later");
                guest.Use(13.99);
                Require(guest._launchNotice==busy && !later.delivered,"guest bypassed global cooldown");
                guest.Use(14.01);
                Require(run.LaunchTime==10 && !later.delivered,"personal cooldown bypass");
                guest.Use(14.12);
                Require(later.delivered && run.LaunchTime==14.12,"guest remained blocked");
                Credits(2);
                break;
            case "stale-result":
                guest.Use(10);
                Require(guest._launchNotice==empty,"missing empty result");
                Add("late");
                host.Use(10.05);
                Clock(10.2);
                guest.NoticeTick();
                Credits(1);
                Console.WriteLine($"after launch host={host._launchNotice} guest={guest._launchNotice}");
                Clock(14.01);
                guest.NoticeTick();
                Require(guest._launchNotice==null,"guest notice never expired");
                break;
            case "return":
            case "wipe":
            case "expire":
            case "load":
                Add("one");
                host.Use(10);
                if (scenario=="return") run.EndNightEarly();
                if (scenario=="wipe") run.CrewWipe();
                if (scenario=="expire") run.Expire();
                if (scenario=="load") run.LoadShop(null);
                Require(bay.Launch(run)=="No active hunt","inactive launch");
                Clock(10.2);
                Console.WriteLine($"{scenario} inactive launch stamp {run.LaunchTime}, animating={bay.Animating()}");
                run.BeginNight();
                Require(run.LaunchTime==0 && !bay.Animating(),"cooldown crossed rounds");
                Add("next");
                guest.Use(10.25);
                Require(run.LaunchTime==10.25 && NetworkServer.destroys==2,"next round blocked");
                break;
            case "zero":
            case "positive":
                Add("one");
                var result=bay.Launch(run);
                Add("two");
                var repeat=bay.Launch(run);
                Require(result=="Launched 1 specimens","initial launch failed");
                if (scenario=="positive")
                {
                    Require(repeat==busy,"positive clock repeated launch");
                    Credits(1);
                }
                else Console.WriteLine($"synthetic zero clock: {result}, repeat {repeat}, destroys {NetworkServer.destroys}");
                break;
            default: throw new Exception(scenario);
        }
    }
}
