#requires -Version 7.0
# Offline west-gap replay. Guidance gates now run even without -CheckGuidance.
# No Unity, preferences or networking. Path results and contact are supplied, not simulated.
param([switch]$CheckGuidance)
$ErrorActionPreference='Stop'
$root=Join-Path $PSScriptRoot '../../Assets/Scripts/Prototype'
$drag=Get-Content (Join-Path $root 'PrototypePlayer.Drag.cs') -Raw
$hud=Get-Content (Join-Path $root 'PrototypePlayer.Hud.cs') -Raw
$keys=Get-Content (Join-Path $root 'FieldKeys.cs') -Raw
function Get-FeedbackSource($code,$pattern) {
    $pieces=[regex]::Matches($code,$pattern,[Text.RegularExpressions.RegexOptions]::Singleline)
    if ($pieces.Count -ne 1) {throw "Review drag feedback extraction for $pattern"}
    $pieces[0].Value
}
$limits=Get-FeedbackSource $drag 'private const float DragAcquireRange.*?private const float LargeDragAcceleration[^;]+;'
$server=foreach ($name in 'ReceiveDragInput','UpdateDragging','DragSeparation','TryBeginDragging','ApplyDragForce','CancelDragging') {
    Get-FeedbackSource $drag "private (?:void|float|bool) $name\(.*?\n        \}"
}
$stop=Get-FeedbackSource $drag 'private void StopDragging\(.*?\n        \}'
$tap=Get-FeedbackSource $drag 'private void CmdBodyUse\(.*?(?=var winch=NearestWinch)'
$flag=Get-FeedbackSource $drag 'public bool IsDragging =>[^;]+;'
$status=Get-FeedbackSource $drag 'public string DragStatus =>[^;]+;'
$latch=Get-FeedbackSource $drag 'internal bool GripLatched =>[^;]+;'
$action=Get-FeedbackSource $keys 'internal enum FieldAction\s*\{.*?\}'
$defaults=Get-FeedbackSource $keys 'private static readonly Key\[\] Defaults =.*?;'
$codes=([regex]::Matches($defaults,'Key\.(\w+)') | ForEach-Object {$_.Groups[1].Value}) -join ','
$mapping=Get-FeedbackSource $keys 'internal static Key For\(.*?internal static string Label\(.*?\n        \}'
$keyName=Get-FeedbackSource $hud 'private static string KeyName\(.*?;'
$feedback=(Get-FeedbackSource $hud 'private bool _sawGrip.*?private string DragAttemptHint\(\).*?\n        \}').Replace('UnityEngine.InputSystem.Controls.KeyControl','Button')
$observe=Get-FeedbackSource $hud 'ObserveDragFeedback\(run &&.*?\);'
$route=Get-FeedbackSource $hud 'if \(inField && truckId==0\).*?if \(recovery!=null\) Prompt\(659,recovery\);'
$manual=Get-FeedbackSource $hud 'private string RecoveryHint\(.*?(?=if \(!winch\) return null;)'
$aim=foreach ($name in 'HookAimHint','BodyHint','AimedPrompt') {
    Get-FeedbackSource $hud "private string $name\(.*?\n        \}"
}
$source=@"
using System;
using System.Collections.Generic;
public class DragFeedbackProbe {
    $action
    internal enum Key { $codes, K, NumpadMultiply }
    static class FieldKeys {
        $defaults
        public static Key[] Current;
        public static void Reset()=>Current=(Key[])Defaults.Clone();
        $mapping
    }
    class Button { public bool isPressed,wasPressedThisFrame; public string displayName; }
    class Keyboard {
        public static Keyboard current=new Keyboard();
        readonly Dictionary<Key,Button> buttons=new Dictionary<Key,Button>();
        public Button this[Key key] {
            get {
                if(!buttons.ContainsKey(key)) buttons[key]=new Button();
                return buttons[key];
            }
        }
    }
    $keyName
    struct Vector3 {
        public float x,y,z;
        public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
        public static Vector3 up=>new Vector3(0,1,0);
        public static Vector3 forward=>new Vector3(0,0,1);
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new Vector3(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new Vector3(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator *(Vector3 a,float k)=>new Vector3(a.x*k,a.y*k,a.z*k);
        public float sqrMagnitude=>x*x+y*y+z*z;
        public float magnitude=>MathF.Sqrt(sqrMagnitude);
        public static float Distance(Vector3 a,Vector3 b)=>(a-b).magnitude;
        public static Vector3 ProjectOnPlane(Vector3 a,Vector3 up)=>new Vector3(a.x,0,a.z);
    }
    struct Quaternion {
        public static Quaternion Euler(float x,float y,float z)=>default;
        public static Vector3 operator *(Quaternion q,Vector3 v)=>v;
    }
    static class Mathf {
        public static float Abs(float x)=>Math.Abs(x);
        public static float Min(float a,float b)=>Math.Min(a,b);
        public static float Clamp(float x,float a,float b)=>Math.Clamp(x,a,b);
    }
    class Node { public static implicit operator bool(Node n)=>n!=null; }
    class Transform {
        public Vector3 position;
        public bool IsChildOf(Transform root)=>root==this;
    }
    class PrototypeTruck:Node {public bool IsDriven=>false;}
    class PrototypeHuntTarget:Node {public bool IsDead=>true;}
    class PrototypeWinch:Node {}
    class PrototypeCarcass:Node {
        public Transform transform=new Transform();
        public PrototypeCarcass Body=>this;
        public Vector3 worldCenterOfMass;
        public Vector3 RecoveryCenter=>worldCenterOfMass;
        public uint netId=>7;
        public bool IsLarge=>false;
        public bool IsSecured=>false;
        public bool IsDelivered=>false;
        public bool isKinematic=>false;
        uint owner;
        public bool IsAttached=>owner!=0;
        public bool IsClaimedBy(uint id)=>owner==id;
        public bool TryClaim(uint id){if(IsAttached)return false;owner=id;return true;}
        public void ReleaseClaim(){owner=0;}
        public int pulls;
        public void PullTowards(Vector3 v,float d,float speed,float acceleration,bool reel){pulls++;}
    }
    class Collider:Node {
        public PrototypeCarcass load;
        public string name=>"limb";
        public Transform transform=>load.transform;
        public T GetComponentInParent<T>() where T:class=>load as T;
        public Vector3 ClosestPoint(Vector3 p)=>load.worldCenterOfMass;
    }
    struct RaycastHit {public Collider collider;}
    enum QueryTriggerInteraction {Ignore}
    Collider aimed;
    bool clear=true;
    bool InteractionRay(Vector3 from,Vector3 dir,out RaycastHit hit,float range,int mask,QueryTriggerInteraction mode) {
        hit=new RaycastHit{collider=aimed};return aimed!=null;
    }
    bool HasClearDragPath(Vector3 a,Vector3 b,PrototypeCarcass c)=>clear;
    Collider FindClosestBodyCollider(PrototypeCarcass b)=>throw new Exception("Expected an aimed body");
    static class Time {public static float time; public static float unscaledTime=>time; public static int frameCount;}
    static class PrototypeDeliveryBay {public static Vector3 Pod=>new Vector3(-7.5f,0,-11);}
    class RunState:Node {public bool IsNightActive=>true; public int Cash=>100;}
    RunState run=new RunState();
    Transform transform=new Transform();
    PrototypeTruck _truck=>null;
    PrototypeCarcass _draggedCarcass;
    PrototypeCarcass DraggedCarcass=>_draggedCarcass;
    uint _draggedCarcassNetId;
    uint DragClaimId=>9;
    uint truckId=>0;
    bool _dragHeld,_gripLatched,_dragSuppressedUntilRelease,CarryingCrew,crew;
    bool isServer=true,IsAlive=true,InShip=false,Seated=false,Jumping=false,debugFlight=false,IsAtBase=false;
    float _nextDragAttempt,_serverPitch=0,_serverYaw=0,health=100,charge=100;
    string _dragStatus="Not dragging";
    float EyeHeight=>1.65f;
    uint _pendingBody=>0;
    bool _dropOnTap=>false;
    float HookHoldProgress=>0;
    const float HookHoldSeconds=.45f;
    bool AimedCrewBody()=>crew;
    PrototypeWinch NearestHudWinch()=>null;
    string HookBlockReason(PrototypeCarcass b,bool near,float d,PrototypeWinch w)=>"Bring truck within 30 m";
    $limits
    $flag
    $status
    $latch
    $feedback
    $($server -join [Environment]::NewLine)
    $stop
    $tap throw new Exception("Unexpected hook request"); }
    $manual return null; }
    $($aim -join [Environment]::NewLine)
    Dictionary<int,string> rows=new Dictionary<int,string>();
    void Prompt(int y,string text,bool warning=false)=>rows.Add(y,text);
    string Draw() {
        rows.Clear();
        $observe
        if(!IsAlive || Seated) return "";
        Route();
        return string.Join(" | ",rows.Values);
    }
    // Compare the same replicated status and ID with no server-only held bit.
    // A guest sees the local keyboard independently of the command being suppressed.
    string BothPeers() {
        string host=Draw();
        bool held=_dragHeld;
        var claimed=_draggedCarcass;
        isServer=false;
        _dragHeld=false;
        _draggedCarcass=null;
        string guest=Draw();
        _draggedCarcass=claimed;
        _dragHeld=held;
        isServer=true;
        Check(guest==host,"guest feedback differs: "+guest+" / "+host);
        return host;
    }
    void Route() {
        bool inField=true;
        Collider dragHit=aimed;
        bool hasSwitchAction=false;
        string switchHint=null;
        $route
    }
    static void Check(bool ok,string reason){if(!ok)throw new Exception(reason);}
    readonly List<string> gaps=new List<string>();
    public string[] Replay(bool latched,bool remap) {
        FieldKeys.Reset();
        Keyboard.current=new Keyboard();
        if(remap) {
            FieldKeys.Current[(int)FieldAction.Use]=Key.K;
            FieldKeys.Current[(int)FieldAction.Drag]=Key.NumpadMultiply;
            Keyboard.current[Key.NumpadMultiply].displayName="Numpad Multiply";
        }
        string use=remap?"K":"E",drag=remap?"Numpad Multiply":"V";
        string mode=latched?"tap "+use:"hold "+drag;
        var button=Keyboard.current[FieldKeys.For(FieldAction.Drag)];
        var body=new PrototypeCarcass();
        var limb=new Collider{load=body};
        Time.time=1;
        transform.position=new Vector3(-56.3f,.2f,38);
        body.worldCenterOfMass=new Vector3(-58,.72f,38);
        void Input(bool held) {
            button.isPressed=held;
            ReceiveDragInput(held);
            UpdateDragging(true);
        }
        void Acquire() {
            aimed=limb;
            if(latched) CmdBodyUse(body.netId,false,false,90,0);
            else Input(true);
            Check(IsDragging && body.IsClaimedBy(DragClaimId) && GripLatched==latched,"claim "+mode);
            aimed=null;
        }
        Acquire();
        ApplyDragForce(true);
        string normal=BothPeers();
        string drop=latched?"Tap "+use+" to drop":"Let go of "+drag+" to drop";
        Check(body.pulls==1 && normal.Contains("Walk away") && normal.Contains(drop),"clear "+normal);
        clear=false;
        transform.position=new Vector3(-52.5f,.72f,38);
        for(int i=0;i<20;i++) {
            Time.time+=.02f;
            Input(!latched);
            ApplyDragForce(true);
        }
        Check(IsDragging && body.pulls==1 && DragStatus.Contains("Blocked"),"blocked at 5.5 m");
        string blocked=BothPeers();
        Check(blocked.Contains("Blocked") && blocked.Contains(drop) && blocked.Contains("Move closer"),"missing status or drop "+blocked);
        if(blocked.Contains("Walk away")) gaps.Add(mode+" blocked still advises walking away");
        // Rounded positions recorded in forest-play-result.txt, not a physics replay.
        body.worldCenterOfMass=new Vector3(-53.41f,.39f,37.44f);
        transform.position=new Vector3(-47.88f,.19f,38);
        Input(!latched);
        Check(!IsDragging && !GripLatched && !body.IsAttached && _dragSuppressedUntilRelease &&
              DragStatus=="Cargo too far away","distance cancellation");
        string lost=BothPeers();
        if(!lost.Contains("Grip lost") || !lost.Contains("closer") || !lost.Contains("re-aim"))
            gaps.Add(mode+" missing loss guidance");
        if(!latched && (!lost.Contains(drag) || !lost.Contains("release",StringComparison.OrdinalIgnoreCase)))
            gaps.Add(mode+" missing mapped release instruction");
        clear=true;
        transform.position=new Vector3(-51.41f,.39f,37.44f);
        aimed=limb;
        if(!latched) {
            Time.time+=3;
            Input(true);
            Check(!IsDragging && !body.IsAttached,"suppression ended before key up");
            Check(BothPeers()==lost,"moving closer while still held must not offer regrab");
        }
        Input(false);
        Check(!_dragSuppressedUntilRelease,"release did not rearm");
        string near=Draw();
        Check(near.Contains("Tap "+use) && near.Contains("Hold "+drag),"mapped regrab "+near);
        if(!latched) {
            button.isPressed=true;
            Check(!Draw().Contains("Release") && !Draw().Contains("Cargo too far away"),"old release instruction replayed");
            button.isPressed=false;
        }
        crew=true;
        Check(Draw().Contains("Tap "+use+" to recover crewmate") && rows.Count==1,"crew pickup priority");
        CarryingCrew=true;
        Check(Draw().Contains("Tap "+use+" to put down crewmate") && rows.Count==2,"crew drop priority");
        CarryingCrew=crew=false;
        Time.time+=.3f;
        Acquire();
        ApplyDragForce(true);
        Check(Draw()==normal && body.pulls==2,"clear after regrab");
        if(latched) CmdBodyUse(body.netId,false,true,90,0);
        else Input(false);
        Check(!IsDragging && !body.IsAttached && Draw().Length==0,"ordinary release");
        foreach(string context in new[]{"ship","seat","menu gap","repress","timeout","dead","new mapping"}) {
            Time.time+=1;
            Input(false);
            transform.position=new Vector3(-51.41f,.39f,37.44f);
            Acquire();
            Draw();
            transform.position=new Vector3(-47.88f,.19f,38);
            Input(!latched);
            Check(Draw()==lost,"repeat loss "+context);
            switch(context) {
                case "ship": InShip=true; break;
                case "seat": Seated=true; break;
                case "menu gap": Time.frameCount+=3; break;
                case "repress": button.wasPressedThisFrame=button.isPressed=true; break;
                case "timeout": Time.time+=2.51f; break;
                case "dead": IsAlive=false; break;
                case "new mapping": FieldKeys.Current[(int)FieldAction.Drag]=Key.LeftShift; break;
            }
            string next=Draw();
            if(context=="timeout" && !latched) Check(next==lost,"held guidance expired");
            else if(context=="new mapping" && latched) Check(next==lost,"unrelated binding changed tap notice");
            else Check(!next.Contains("Grip lost") && !next.Contains("Release "),"stale guidance "+context);
            InShip=Seated=button.isPressed=button.wasPressedThisFrame=false;
            IsAlive=true;
            FieldKeys.Current[(int)FieldAction.Drag]=remap?Key.NumpadMultiply:Key.V;
            Input(false);
            if(context!="new mapping" || !latched) Check(Draw().Length==0,"stale after "+context);
        }
        Console.WriteLine(mode+" blocked=["+blocked+"] cancelled=["+lost+"] re-aim=["+near+"]");
        return gaps.ToArray();
    }
}
"@
Add-Type -TypeDefinition $source
$issues=foreach ($remap in $false,$true) {
    foreach ($latched in $true,$false) {
        [DragFeedbackProbe]::new().Replay($latched,$remap)
    }
}
$issues | Write-Output
if ($issues) {throw "$($issues.Count) guidance mismatches"}
Write-Output 'PASS host/guest clear/blocked pulls, boundary, cancellation, held suppression, rearm, crew priority and regrab'
