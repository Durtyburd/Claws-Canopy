# Silent in-memory replay of the player exit and local audio path in PowerShell 7.
# Supply TryDriverExit results, guest poses and ground hits. No physics or network.
$ErrorActionPreference='Stop'
$src="$PSScriptRoot/../../../Assets/Scripts/Prototype"
$player=Get-Content -Raw "$src/PrototypePlayer.cs"
$local=Get-Content -Raw "$src/LocalFootsteps.cs"
$model=Get-Content -Raw "$src/FootstepCadence.cs"
$tests=Get-Content -Raw "$PSScriptRoot/test_cadence.ps1"
$unity=$tests.Substring($tests.IndexOf('namespace UnityEngine {'))
$unity=$unity.Substring(0,$unity.IndexOf('namespace ClawCanopy.Prototype'))
$unity=$unity.Replace('public float x,y,z;',@'
public float x,y,z;
public static Vector3 up=>new(){y=1};
public static Vector3 down=>new(){y=-1};
public static Vector3 operator +(Vector3 a,Vector3 b)=>new(){x=a.x+b.x,y=a.y+b.y,z=a.z+b.z};
public static Vector3 operator *(Vector3 a,float k)=>new(){x=a.x*k,y=a.y*k,z=a.z*k};
'@).Replace('public int count;', 'public int count; public bool isPlaying=>count>0;')
function Read-DriverMethod([string]$name) {
    $match=[regex]::Match($player,"(?ms)^        private void $name\(.*?^        \}")
    if (!$match.Success) { throw "Cannot locate $name" }
    $match.Value
}
$real=@(
    Read-DriverMethod SampleSteps
    Read-DriverMethod LeaveTruck
    foreach($prefix in 'internal bool ExposedOnFoot','if (isLocalPlayer) { UpdateBackupView(); SampleSteps(); }'){
        $line=@($player.Split("`n") | Where-Object {$_.Trim().StartsWith($prefix)})
        if($line.Count -ne 1){throw "Review $prefix"}
        if($prefix.StartsWith('if')){"void Frame(){ "+$line[0]+" }"}else{$line[0]}
    }
) -join "`n"
$driver=@'
namespace ClawCanopy.Prototype {
 public class Driver {
    class Node:UnityEngine.Object {
        public Node Run=>this;
        public bool IsNightActive=>true;
        public Vector3 position;
        public bool enabled=true;
    }
    class Truck {
        public Node ExitPoint=new(){position=new(){x=-3.4f,y=.4f,z=1}};
        public bool driven=true,allowed;
        public int probes;
        public void SetDriven(bool b)=>driven=b;
        public bool TryDriverExit(out Vector3 exit){probes++;exit=landing;return allowed;}
    }
    static Vector3 landing=new(){x=-3.4f,y=.10f,z=1};
    static Vector3 seat=new(){x=-.48f,y=.71f,z=.83f};
    Node Session=new(),transform=new(),_controller=new();
    Truck _truck;
    uint truckId;
    bool IsAlive=true,Seated=false,debugFlight=false,Jumping=false,InShip=false,
        isLocalPlayer=true,low,_runningSteps=false,_stepping,alwaysSupported;
    Vector3 _stepOrigin;
    float _stepElapsed;
    int _move=0;
    int DriveAxes(int input,bool driving)=>input;
    void CancelDragging(string reason){}
    void UpdateBackupView(){}
    // LeaveTruck now sends the denial notice. No transport or HUD in this replay.
    readonly object connectionToClient=new object();
    void TargetExitBlocked(object owner,uint id)=>Check(owner==connectionToClient && id==truckId,"denial owner");
    static class Physics { public const int DefaultRaycastLayers=0; }
    enum QueryTriggerInteraction { Ignore }
    static class Time { public const float deltaTime=.05f; }
    Collider road=new(){name="Dirt route - Return road",bounds=new Bounds{center=new Vector3()}};
    bool InteractionRay(Vector3 origin,Vector3 d,out (Vector3 normal,Collider collider) hit,float range,int mask,QueryTriggerInteraction flag){
        hit=(Vector3.up,road); return alwaysSupported || origin.y<=range;
    }
    LocalFootsteps _steps;
    static Dictionary<string,AudioClip> clips=new();
    // METHODS
    Driver(){_steps=new LocalFootsteps(new AudioSource(),clips,7);}
    static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);}
    Truck Enter(){
        truckId=7;_truck=new Truck();_controller.enabled=false;
        transform.position=seat; Frame(); return _truck;
    }
    void At(Vector3 pos){transform.position=pos;Frame();}
    void Advance(string surface,float dz,int samples=1){
        road.name=surface;
        for(int i=0;i<samples;i++)At(transform.position+new Vector3{z=dz});
    }
    static void ReturnSurfaces(){
        const string dirt="Dirt route - Return road", leaves="South shaped forest terrain";
        const string yard="Dirt route - Camp yard", pad="Processing platform";
        // Relative positions only. The winning support is supplied on each sample.
        var walk=new Driver();
        walk.Frame();
        walk.Advance(dirt,.2f,9);
        walk.Advance(dirt,0,12);
        Check(walk._steps.Played==0,"idle at 1.8 m");
        walk.Advance(leaves,.2f);
        Check(walk._steps.Played==1 && walk._steps.LastStep.StartsWith("leaves_walk_"),
              "mapped crossing lost phase or selected old surface");
        walk.Advance(leaves,.2f,9);
        Check(walk._steps.Played==1,"early return crossing");
        walk.Advance(yard,.1f);
        Check(walk._steps.Played==2 && walk._steps.LastStep.StartsWith("dirt_walk_"),
              "mapped return lost fractional remainder");

        // Guest motor stays disabled. Put an unknown hit immediately after
        // dismount, then cross a second unmapped patch just short of a contact.
        var ride=new Driver();
        ride.Frame();
        ride.Advance(dirt,.2f,9);
        ride.Enter();
        ride.Advance(dirt,.25f,24);
        ride.truckId=0;
        ride.road.name=pad;
        ride.At(landing);
        ride.Advance(pad,.2f,12);
        ride.Advance(leaves,.2f,10); // first sample anchors, then 1.8 m
        Check(!ride._controller.enabled && ride._steps.Played==0,"cab or platform phase leaked");
        ride.Advance(pad,.2f);
        ride.Advance(yard,.2f,10);
        Check(ride._steps.Played==0,"unmapped hit failed to clear partial step");
        ride.Advance(yard,.2f);
        Check(ride._steps.Played==1 && ride._steps.LastStep.StartsWith("dirt_walk_"),
              "no new contact after supported yard travel");

        // At 50 ms, 8*dt+.08 = .48 m. Straddle the correction cutoff without
        // relying on exact float equality. Neither input is a measured network trace.
        foreach(float correction in new[]{.47f,.49f}){
            var guest=new Driver();
            guest.Frame();
            guest.Advance(dirt,.2f,9);
            guest.Enter();
            guest.truckId=0;
            guest.road.name=leaves;
            guest.At(landing);
            guest.Advance(leaves,correction);
            guest.Advance(leaves,0,4);
            guest.Advance(leaves,.2f,7);
            Check(guest._steps.Played==0,"premature dismount contact");
            guest.Advance(yard,.1f); // 1.97 m including accepted correction, otherwise 1.50 m
            int expected=correction<.48f?1:0;
            Check(guest._steps.Played==expected,"dismount correction gate "+correction);
            guest.Advance(yard,.15f,3);
            Check(guest._steps.Played==1 && guest._steps.LastStep.StartsWith("dirt_walk_"),
                  "wrong material or duplicate after dismount "+correction);
        }
        Console.WriteLine("PASS dirt/leaves continuity, cab and unmapped resets, 0.47/0.49 m dismount corrections.");
    }
    public static void Run(string[] names){
        foreach(string n in names)clips.Add(n,new AudioClip());
        ReturnSurfaces();
        var p=new Driver();
        for(int i=0;i<=10;i++)p.At(new Vector3{z=i*.2f});
        Check(p._steps.Played==1 && p._steps.Playing,"approach");
        var truck=p.Enter();
        Check(!p._stepping && !p._steps.Playing,"entry stop");
        for(int i=0;i<12;i++){
            p.LeaveTruck();p.At(new Vector3{x=i*.3f});
            Check(truck.driven && p.truckId==7 && !p._controller.enabled && !p._stepping,"denied");
        }
        truck.allowed=true;p.LeaveTruck();p.Frame();
        Check(!truck.driven && p.truckId==0 && p._controller.enabled && p._steps.Played==1,"exit");
        for(int i=1;i<=9;i++)p.At(landing+new Vector3{z=i*.2f});
        Check(p._steps.Played==1,"old phase");
        p.At(landing+new Vector3{z=2});
        Check(p._steps.Played==2,"walk resumed");
        foreach(bool disconnect in new[]{true,false}){
            var q=new Driver(); var t=q.Enter();
            q.isLocalPlayer=!disconnect; q.IsAlive=disconnect;
            q.LeaveTruck(disconnect);q.Frame();
            Check(t.probes==0 && !t.driven && q.truckId==0 && !q._stepping && q._steps.Played==0,"forced/dead");
        }
        Console.WriteLine("PASS entry stops source, 12 denials, fresh exit phase, dead and nonlocal forced release.");
        foreach(bool crouch in new[]{false,true})
        foreach(bool continuous in new[]{false,true}){
            int first=0,starts=0;
            for(int slices=1;slices<=12;slices++){
                var g=new Driver{low=crouch,alwaysSupported=continuous};
                g.Enter();g.truckId=0;g.Frame();
                for(int i=1;i<=slices;i++){
                    float f=(float)i/slices;g.At(seat*(1-f)+landing*f);
                }
                int expected=continuous && slices>=7 ? (crouch?2:1) : 0;
                Check(g._steps.Played==expected,"interpolation "+slices);
                if(expected>0 && first==0)first=slices;
                starts+=g._steps.Played;
            }
            Console.WriteLine($"PASS crouch={crouch} continuousSupport={continuous} firstSlices={first} totalRequests={starts}");
        }
        var missed=new Driver();
        for(int i=0;i<=9;i++)missed.At(new Vector3{z=i*.2f});
        missed.truckId=7;missed.truckId=0;
        missed.At(new Vector3{z=2});
        Check(missed._steps.Played==1,"unobserved entry control");
        Console.WriteLine("PASS no driving sample retains partial phase for a short correction.");
    }
 }
}
'@
$code="#define UNITY_STANDALONE_WIN`n#define DEVELOPMENT_BUILD`n"+$local+"`n"+($model -replace '^using System;','')+"`n"+$unity+"`n"+$driver.Replace('// METHODS',$real)
Add-Type -TypeDefinition $code
$clips=Get-ChildItem "$src/../../Art/Audio/Resources/ForestSteps" -Filter '*.wav'
[ClawCanopy.Prototype.Driver]::Run($clips.BaseName)
