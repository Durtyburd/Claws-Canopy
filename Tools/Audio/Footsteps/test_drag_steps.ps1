# PowerShell 7, silent in-memory recovery replay. Start with an acquired grip.
# Supply collision outcome, support, cargo claim and root motion independently.
$ErrorActionPreference='Stop'
$src="$PSScriptRoot/../../../Assets/Scripts/Prototype"
$player=Get-Content -Raw "$src/PrototypePlayer.cs"
$drag=Get-Content -Raw "$src/PrototypePlayer.Drag.cs"
$local=Get-Content -Raw "$src/LocalFootsteps.cs"
$model=Get-Content -Raw "$src/FootstepCadence.cs"
$tests=Get-Content -Raw "$PSScriptRoot/test_cadence.ps1"
$unity=$tests.Substring($tests.IndexOf('namespace UnityEngine {'))
$unity=$unity.Substring(0,$unity.IndexOf('namespace ClawCanopy.Prototype'))
$unity=$unity.Replace('public float x,y,z;',@'
public float x,y,z;
public static Vector3 up => new(){y=1};
public static Vector3 down => new(){y=-1};
public static Vector3 operator +(Vector3 a,Vector3 b)=>new(){x=a.x+b.x,y=a.y+b.y,z=a.z+b.z};
public static Vector3 operator -(Vector3 a,Vector3 b)=>a+b*(-1);
public static Vector3 operator *(Vector3 a,float k)=>new(){x=a.x*k,y=a.y*k,z=a.z*k};
public float sqrMagnitude=>x*x+y*y+z*z;
public float magnitude=>MathF.Sqrt(sqrMagnitude);
public static Vector3 ProjectOnPlane(Vector3 v,Vector3 normal)=>new(){x=v.x,z=v.z};
'@).Replace('public int count;', 'public int count; public bool isPlaying=>count>0;')
function Read-DragBlock($source,$signature) {
    $start=$source.IndexOf($signature)
    if ($start -lt 0) {throw $signature}
    $source.Substring($start,$source.IndexOf("`n        }",$start)-$start+10)
}
function Read-DragLine($source,$prefix) {
    $lines=@($source.Split("`n") | Where-Object {$_.Trim().StartsWith($prefix)})
    if($lines.Count -ne 1){throw $prefix}
    $lines[0]
}
$update=Read-DragBlock $drag 'private void UpdateDragging('
$fixed=Read-DragBlock $player 'private void FixedUpdate('
$last=-1
foreach($token in 'UpdateDragging(fresh)','bool running =','_runningSteps = running','float moveSpeed =','_controller.Move((move * moveSpeed','ApplyDragForce(fresh)'){
    $next=$fixed.IndexOf($token)
    if($next -le $last){throw "Review movement order at $token"}
    $last=$next
}
$real=@(
    Read-DragBlock $player 'private void SampleSteps('
    Read-DragBlock $player 'internal float FootstepReach'
    Read-DragLine $player 'internal bool ExposedOnFoot'
    Read-DragLine $drag 'public bool IsDragging'
    Read-DragLine $drag 'private bool IsDraggingLarge'
    $drag.Substring($drag.IndexOf('private const float DragAcquireRange'),$drag.IndexOf('[SyncVar]')-$drag.IndexOf('private const float DragAcquireRange'))
    foreach($name in 'ReceiveDragInput','ApplyDragForce','StopDragging','CancelDragging'){Read-DragBlock $drag "private void $name("}
    Read-DragBlock $drag 'private float DragSeparation('
    $update.Substring(0,$update.IndexOf('if (Time.time < _nextDragAttempt'))
    'throw new Exception("unexpected acquisition"); }'
    'float Speed(bool fresh){'
    Read-DragLine $fixed 'bool running ='
    Read-DragLine $fixed '_runningSteps = running'
    Read-DragLine $fixed 'float moveSpeed ='
    'return moveSpeed;}'
) -join "`n"
$driver=@'
namespace ClawCanopy.Prototype {
 public class Recovery {
    class PrototypeCarcass {
        public bool IsLarge,claimed=true;
        public bool IsAttached=>claimed;
        public bool IsDelivered=>false;
        public bool IsSecured=>false;
        public bool isKinematic=>false;
        public PrototypeCarcass Body=>this;
        public Vector3 worldCenterOfMass;
        public bool IsClaimedBy(uint id)=>claimed;
        public void ReleaseClaim()=>claimed=false;
        public int pulls;
        public void PullTowards(Vector3 p,float d,float v,float a,bool b)=>pulls++;
    }
    class Ground : UnityEngine.Object {
        public Ground Run=>this;
        public bool IsNightActive=>true;
        public Vector3 position,velocity;
        public bool enabled=>true;
        public bool isGrounded=>true;
    }
    Ground Session=new(),transform=new(),_controller=new();
    static class Physics { public const int DefaultRaycastLayers=0; }
    enum QueryTriggerInteraction { Ignore }
    static class Time { public const float deltaTime=.05f; }
    Collider road=new(){name="Dirt route - Return road",bounds=new Bounds{center=new Vector3()}};
    bool InteractionRay(Vector3 p,Vector3 d,out (Vector3 normal,Collider collider) hit,float r,int mask,QueryTriggerInteraction flag){
        hit=(Vector3.up,road); return true;
    }
    bool blocked;
    bool HasClearDragPath(Vector3 a, Vector3 b, PrototypeCarcass body)=>!blocked;
    const uint DragClaimId=1,truckId=0;
    bool isServer=true,IsAlive=true,Seated=false,debugFlight=false,Jumping=false,InShip=false,
        _sprint=true,_sprintExhausted=false,CarryingCrew=false,low,_dragHeld,_gripLatched,
        _dragSuppressedUntilRelease,_runningSteps,_stepping;
    object _truck=null;
    string _dragStatus;
    uint _draggedCarcassNetId=7;
    PrototypeCarcass _draggedCarcass=new();
    Vector3 _move=new(){z=1},_stepOrigin;
    float _stepElapsed;
    LocalFootsteps _steps;
    static Dictionary<string,AudioClip> clips=new();
    // METHODS
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);}
    Recovery(bool latch,bool large=false,bool crouch=false){
        _steps=new LocalFootsteps(new AudioSource(),clips,123);
        low=crouch;
        _draggedCarcass.IsLarge=large;
        _gripLatched=latch;
        ReceiveDragInput(!latch);
        SampleSteps();
    }
    void MoveRoot(float dz){
        _controller.velocity=new Vector3{z=dz/Time.deltaTime};
        transform.position+=new Vector3{z=dz};
    }
    void Travel(float dz){MoveRoot(dz); SampleSteps();}
    void Prime(){
        for(int i=0;i<28;i++) Travel(.0675f);
        Check(_steps.Played==0,"early step");
    }
    public static void Run(string[] files){
        foreach(string f in files) clips.Add(f,new AudioClip());
        foreach(bool latch in new[]{false,true}){
            var unsupported=new Recovery(latch);
            unsupported.Prime();
            unsupported.road.name="unmapped obstruction";
            unsupported.Travel(.0675f);
            unsupported.road.name="Dirt route - Return road";
            unsupported.Travel(.0675f);
            Check(unsupported._steps.Played==0,"unmapped support must reset phase");
            foreach(bool large in new[]{false,true})
            foreach(bool crouch in new[]{false,true})
            foreach(bool obstacle in new[]{false,true}){
                var p=new Recovery(latch,large,crouch){blocked=obstacle};
                var body=p._draggedCarcass;
                for(int i=0;i<160;i++){
                    // Player against a wall, then backing around it. Cargo stays
                    // within the leash even when the supplied path is blocked.
                    p.UpdateDragging(true);
                    float speed=p.Speed(true);
                    Check(p.IsDragging && !p._runningSteps && speed==(large?.75f:1.35f),"drag budget");
                    float dz=i<100?0:-speed*Time.deltaTime;
                    p.MoveRoot(dz);
                    body.worldCenterOfMass=new Vector3{z=.5f};
                    p.ApplyDragForce(true);
                    p.SampleSteps();
                    if(i<100) Check(p._steps.Played==0,"stationary");
                    Check(p.FootstepReach==(i>=100 && !large && !crouch?6:0),"hearing");
                }
                Check(p._steps.Played==(large?1:2) && p._steps.LastStep.StartsWith(crouch?"dirt_crouch_":"dirt_walk_"),"moving contacts");
                Check(obstacle?body.pulls==0 && p._dragStatus.StartsWith("Blocked"):body.pulls==160,"path outcome");
            }
            foreach(bool pinned in new[]{false,true})
            foreach(string loss in new[]{"release","claim","lag","timeout","afterMove"}){
                var p=new Recovery(latch);
                p.Prime();
                if(loss=="release"){
                    if(latch)p.CancelDragging("Drag released");else p.ReceiveDragInput(false);
                }
                if(loss=="claim")p._draggedCarcass.claimed=false;
                if(loss=="lag")p._draggedCarcass.worldCenterOfMass=new Vector3{z=-5};
                bool fresh=loss!="timeout";
                p.UpdateDragging(fresh);
                float speed=p.Speed(fresh);
                p.MoveRoot(pinned || !fresh ? 0 : speed*Time.deltaTime);
                if(loss=="afterMove"){
                    p._draggedCarcass.claimed=false;
                }
                p.ApplyDragForce(fresh);
                p.SampleSteps();
                Check(!p.IsDragging && !p._gripLatched,"lost grip");
                bool sprint=fresh && loss!="afterMove";
                Check(p._runningSteps==sprint && speed==(sprint?6:fresh?1.35f:4),"loss order "+loss);
                if(pinned || !fresh) Check(p._steps.Played==0,"loss alone");
                else {
                    Check(p._steps.Played==1 && p._steps.LastStep.StartsWith(sprint?"dirt_sprint_":"dirt_walk_"),"crossing "+loss);
                }
            }
        }
    }
 }
}
'@
$code="#define UNITY_STANDALONE_WIN`n#define DEVELOPMENT_BUILD`n"+$local+"`n"+($model -replace '^using System;','')+"`n"+$unity+"`n"+$driver.Replace('// METHODS',$real)
Add-Type -TypeDefinition $code
$clips=Get-ChildItem "$src/../../Art/Audio/Resources/ForestSteps" -Filter '*.wav'
[ClawCanopy.Prototype.Recovery]::Run($clips.BaseName)
'PASS 16 stationary/backing routes, 2 support interruptions and 20 grip-loss cases. Silent request counters only.'
