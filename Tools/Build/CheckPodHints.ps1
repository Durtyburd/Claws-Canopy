#requires -Version 7.0
# Run with pwsh -NoProfile -File Tools/Build/CheckPodHints.ps1.
# Exercise the real HUD dispatch in memory. Supply the first non-self hit and
# pad occupancy directly. No Unity scene, input device, networking or save I/O.
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../../Assets/Scripts/Prototype'
$hud = Get-Content (Join-Path $root 'PrototypePlayer.Hud.cs') -Raw
function Get-PodSnippet($source, $pattern) {
    $matchesFound = [regex]::Matches($source, $pattern)
    if ($matchesFound.Count -ne 1) { throw "Review pod HUD source for $pattern" }
    $matchesFound[0].Value
}
$methods = foreach ($name in 'DrawFieldPrompts','AimedPrompt') {
    Get-PodSnippet $hud "(?s)private \w+ $name\(.*?\n        \}"
}
$bay = Get-Content (Join-Path $root 'PrototypeDeliveryBay.cs') -Raw
$pod = Get-PodSnippet $bay 'public static readonly Vector3 Pod\s*=[^;]+;'
$emptyPad = Get-PodSnippet $bay '"Place a loose carcass or fallen crewmate on the pad"'
$truckOnPad = Get-PodSnippet $bay '"Unload with G and move the truck clear"'
if ($bay -notmatch 'if\s*\(run\.LaunchTime\s*>\s*0\s*&&\s*NetworkTime\.time\s*-\s*run\.LaunchTime\s*<\s*4\)\s*return "Launch in progress";' -or
    (Get-Content (Join-Path $root '../Economy/PrototypeRun.cs') -Raw) -notmatch '\[SyncVar\]\s+internal double LaunchTime;') {
    throw 'Review replicated launch timestamp and server lockout.'
}
$atBase = Get-PodSnippet (Get-Content (Join-Path $root 'PrototypePlayer.cs') -Raw) 'public bool IsAtBase\s*=>[^;]+;'
$reach = Get-PodSnippet (Get-Content (Join-Path $root 'PrototypePlayer.Drag.cs') -Raw) 'private const float DragAcquireRange\s*=[^;]+;'

$source = @"
using System;
using System.Collections.Generic;
public class PodHints {
    struct Vector3 {
        public float x,z;
        public Vector3(float x,float y,float z){this.x=x;this.z=z;}
    }
    class Node {
        public Node transform => this;
        public Vector3 position, forward=default;
        public static implicit operator bool(Node n) => n!=null;
    }
    class PrototypeRun : Node { public bool IsNightActive=true; public int DepartureTime, Cash=100; public double LaunchTime; }
    static class NetworkTime { public static double time; }
    class PrototypeDeliveryBay : Node {
        $pod
        public static PrototypeDeliveryBay Current=new PrototypeDeliveryBay();
    }
    class PrototypeTruck : Node { public bool IsDriven=false; }
    class PrototypeWinch {}
    class Collider : Node {
        public string name;
        public PrototypeDeliveryBay parent;
        public T GetComponentInParent<T>() where T:class => parent as T;
    }
    enum QueryTriggerInteraction { Ignore }
    Collider first;
    float distance;
    bool InteractionRay(Vector3 from,Vector3 dir,out (Collider collider,float distance) hit,
        float reach,int mask,QueryTriggerInteraction triggers) {
        hit=(first,distance);
        return first && distance<=reach;
    }
    bool onPad, Seated, CarryingCrew;
    bool OnCargoPad()=>onPad;
    bool AimedCrewBody()=>false;
    bool InShip=>false; bool isServer; bool debugFlight=>false;
    bool IsDragging, _dragHeld, pending;
    float _gripLostUntil=>0;
    string DragAttemptHint()=>"Attempt";
    int truckId;
    bool ExitBlockedNotice;
    float charge=100, health=100, _boarding=.5f, _focus=.5f, _lightHintUntil=0;
    string _launchNotice, DragStatus="";
    Node transform=new Node(), _camera=new Node();
    class Manager : Node {public string SaveError=>null;}
    Manager Session=>null;
    PrototypeWinch NearestHudWinch()=>null;
    string RecoveryHint(PrototypeWinch w,bool d)=>null;
    string HookAimHint(Collider c)=>pending?"Re-aim":null;
    string BodyHint(Collider c,bool near,PrototypeWinch w)=>null;
    enum FieldAction { Use,Brake,Drag,Light,Deploy,Buy,Service,Sprint,Forward }
    string KeyName(FieldAction a)=>"["+a+"]";
    static class FieldKeys {public static FieldAction For(FieldAction a)=>a;}
    class Input {
        public Input this[FieldAction a]=>this;
        public bool isPressed; public bool wasPressedThisFrame=>false;
        public Input scroll=>this; public Input middleButton=>this; public Input ReadValue()=>this;
        public float y=>0; public Input current=>this;
    }
    Input Keyboard=new Input(), Mouse=new Input();
    static class Time {public static float unscaledTime=>1;}
    static class Mathf {
        public static float Abs(float f)=>Math.Abs(f);
        public static float Clamp01(float f)=>f;
        public static float Min(float a,float b)=>Math.Min(a,b);
    }
    class Rect {public Rect(params float[] values){}}
    class Color32 {public Color32(params int[] values){}}
    Color32 Amber=>null;
    void Block(Rect r,Color32 c){}
    $atBase
    $reach
    $($methods -join [Environment]::NewLine)

    Dictionary<int,string> rows=new Dictionary<int,string>();
    void Prompt(int y,string text,bool warning=false)=>rows.Add(y,(warning?"!":"")+text);
    PrototypeRun run=new PrototypeRun();
    int checks;
    PrototypeDeliveryBay parent=PrototypeDeliveryBay.Current;
    void Frame(string target=null,float metres=2) {
        rows.Clear();
        first=target==null?null:new Collider{name=target,parent=parent};
        distance=metres;
        DrawFieldPrompts(run);
    }
    void Check(bool ok,string state) {
        if (!ok) throw new Exception(state+" failed: "+string.Join(" | ",rows));
        checks++;
    }
    bool Has(int y,string text)=>rows.TryGetValue(y,out var line) && line.Contains(text);
    public int Run() {
        // Exercise both sides of the old generic base hint and a real look-away transition.
        foreach (int x in new[]{-7,8}) {
            transform.position=new Vector3(x,0,0);
            Frame(); Check(IsAtBase && rows.Count==0,"idle at base x="+x);
            Frame("Plating"); Check(rows.Count==0,"untargeted plating");
        }
        Frame("OrbitalSeat0",4); Check(Has(620,"[Use]") && Has(620,"Sit in pod"),"chair at reach");
        Frame(); Check(rows.Count==0,"look away from chair");
        Frame("OrbitalSeat0",4.01f); Check(rows.Count==0,"distant chair");
        Frame("OrbitalButton",4); Check(Has(620,"[Use]") && Has(620,"Launch cargo") &&
            Has(503,"!") && Has(503,"kills"),"switch and hazard");
        foreach (bool host in new[]{true,false}) {
            isServer=host;
            string peer=host?"host":"guest";
            NetworkTime.time=0;
            run.LaunchTime=0;
            Frame("OrbitalButton");
            Check(Has(620,"[Use]") && Has(503,"kills"),peer+" initial zero timestamp");
            foreach (bool raw in new[]{true,false}) {
                Keyboard.isPressed=raw;
                _dragHeld=!raw;
                Frame("OrbitalButton");
                Check(Has(503,"kills") && Has(620,"[Use]  Launch cargo"),peer+" switch while attempting drag");
                Frame("OrbitalButton",4.01f);
                Check(Has(620,"Attempt"),peer+" distant switch retains drag attempt");
                IsDragging=true;
                DragStatus="Holding cargo";
                Frame("OrbitalButton");
                Check(Has(620,"Holding cargo"),peer+" held cargo priority");
                IsDragging=false;
                pending=true;
                Frame("OrbitalButton");
                Check(Has(620,"Re-aim"),peer+" pending interaction priority");
                pending=false;
                run.LaunchTime=10;
                NetworkTime.time=11;
                Frame("OrbitalButton");
                Check(Has(620,"Launch in progress"),peer+" busy switch during drag attempt");
                _launchNotice="Launch in progress";
                Frame("OrbitalButton");
                Check(Has(542,"Launch in progress") && !rows.ContainsKey(620),peer+" busy shown once");
                _launchNotice=null;
                run.LaunchTime=0;
                Keyboard.isPressed=_dragHeld=false;
            }
            run.LaunchTime=12345.25;
            foreach (double elapsed in new[]{-.01,0,3.999999,4,4.000001}) {
                NetworkTime.time=run.LaunchTime+elapsed;
                Frame("OrbitalButton");
                bool locked=elapsed<4;
                Check(Has(503,"kills") && Has(620,"[Use]")!=locked &&
                    Has(620,"Launch cargo")!=locked && Has(620,"Launch in progress")==locked,
                    peer+" elapsed="+elapsed);
            }
        }
        NetworkTime.time=run.LaunchTime+1;
        var current=PrototypeDeliveryBay.Current;
        parent=new PrototypeDeliveryBay();
        Frame("OrbitalButton");
        Check(Has(503,"kills") && Has(620,"Launch in progress"),"other bay uses current lockout");
        NetworkTime.time=run.LaunchTime+4;
        Frame("OrbitalButton");
        Check(Has(503,"kills") && Has(620,"[Use]"),"other valid bay routes to current");
        foreach(double elapsed in new[]{1d,4d}) {
            NetworkTime.time=run.LaunchTime+elapsed;
            parent=null;
            Frame("OrbitalButton");
            Check(rows.Count==0,"no bay parent");
            parent=current;
            PrototypeDeliveryBay.Current=null;
            Frame("OrbitalButton");
            Check(Has(503,"kills") && rows.Count==1,"missing current preserves warning only");
            PrototypeDeliveryBay.Current=current;
        }
        NetworkTime.time=run.LaunchTime+1;
        foreach (bool host in new[]{true,false}) {
            isServer=host;
            foreach (string result in new[]{
                "Launched 1 specimen", "Launched 2 specimens",
                "Launched 1 specimen. Crew revived at pod (1)",
                "Launched 3 specimens. Crew revived at pod (2)",
                "Crew revived at pod (1)"}) {
                _launchNotice=result;
                Frame("OrbitalButton");
                Check(Has(503,"kills") && rows.TryGetValue(542,out var notice) && notice==result &&
                    Has(620,"Launch in progress"),"exact launch result host="+host+" "+result);
            }
        }
        foreach (var rejection in new[] { $emptyPad, $truckOnPad }) {
            isServer=false;
            _launchNotice=rejection;
            string expected=rejection==$truckOnPad ? "Move the truck completely clear of the cargo pad" : rejection;
            run.LaunchTime=0;
            NetworkTime.time=1;
            Frame("OrbitalButton");
            Check(Has(542,expected) && Has(620,"[Use]"),"prelaunch rejection "+expected);
            // A teammate launches while this guest still has the earlier rejection.
            run.LaunchTime=2;
            foreach (double elapsed in new[]{-.01,0,3.999999}) {
                NetworkTime.time=run.LaunchTime+elapsed;
                Frame("OrbitalButton");
                Check(!rows.ContainsKey(542) && Has(503,"kills") && Has(620,"Launch in progress"),
                    "superseded rejection "+expected);
            }
            onPad=true;
            Frame();
            Check(rows.Count==1 && Has(503,"!Leave"),"occupant sees hazard without stale rejection");
            onPad=false;
            NetworkTime.time=run.LaunchTime+4;
            Frame("OrbitalButton");
            Check(Has(542,expected) && Has(620,"[Use]"),"fresh rejection at exact boundary "+expected);
        }
        _launchNotice="Crew revived at pod (1)";
        NetworkTime.time=run.LaunchTime+1;
        Frame("OrbitalButton");
        Check(Has(542,_launchNotice) && Has(620,"Launch in progress"),"rescue success remains during launch");
        _launchNotice="Launch in progress";
        foreach(double elapsed in new[]{1d,3.999999}) {
            NetworkTime.time=run.LaunchTime+elapsed;
            Frame("OrbitalButton");
            Check(Has(503,"kills") && Has(542,_launchNotice) && rows.Count==2,"retry status exactly once");
            Frame("OrbitalSeat2");
            Check(Has(542,_launchNotice) && Has(620,"Sit in pod"),"retry notice after looking away");
        }
        NetworkTime.time=run.LaunchTime+4;
        Frame("OrbitalButton");
        Check(Has(503,"kills") && Has(620,"[Use]") && !rows.ContainsKey(542),"retry cannot extend lockout");
        Frame(); Check(rows.Count==0,"stale retry after looking away");
        _launchNotice=null;
        NetworkTime.time=run.LaunchTime+1;
        Frame("OrbitalSeat2"); Check(Has(620,"Sit in pod") && rows.Count==1,"seat during launch");
        Frame("Plating"); Check(rows.Count==0,"no generic launch status");
        Frame("OrbitalButton",4.01f); Check(rows.Count==0,"distant switch during launch");
        onPad=true; Frame("OrbitalButton");
        Check(Has(503,"!Leave") && !Has(620,"[Use]"),"occupant warning during launch");
        CarryingCrew=true; Frame("OrbitalButton");
        Check(Has(503,"!Leave") && Has(620,"put down") && Has(659,"Clear pad"),"crew drop during launch");
        CarryingCrew=onPad=false;
        run.IsNightActive=false;
        Frame("OrbitalButton"); Check(rows.Count==0,"no active hunt");
        run.IsNightActive=true;
        run.LaunchTime=0;
        Frame("Plating"); Check(rows.Count==0,"switch behind obstruction");
        Frame("OrbitalButton",4.01f); Check(rows.Count==0,"distant switch");
        onPad=true; Frame(); Check(Has(503,"!Leave") && !rows.ContainsKey(620),"occupant facing away");
        CarryingCrew=true; Frame("OrbitalButton");
        Check(Has(503,"!Leave") && Has(620,"put down") && Has(659,"Clear pad"),"carry and hazard");
        CarryingCrew=onPad=false; _launchNotice="Unload with G and move the truck clear";
        Frame(); Check(Has(542,"clear") && !rows.ContainsKey(620),"truck interlock");
        truckId=3; onPad=true; Frame();
        Check(Has(620,"[Use] Exit truck") && !rows.ContainsKey(581),"driving without a refusal");
        ExitBlockedNotice=true; Frame();
        Check(Has(503,"!Leave") && Has(542,"clear") && Has(581,"!Exit blocked") && Has(581,"retry [Use]") &&
              Has(620,"[Brake]") && Has(620,"[Light]") && Has(620,"[Use] Exit truck"),"denial, hazards and mapped driver controls");
        ExitBlockedNotice=false; truckId=0; onPad=false; Frame();
        Check(rows.Count==1 && Has(542,"clear"),"successful exit preserves unrelated notice only");
        _launchNotice=null; charge=20; Frame(); Check(Has(620,"[Service]") && rows.Count==1,"low charge at base");
        charge=21; Frame(); Check(rows.Count==0,"recharge hint clears");
        transform.position=PrototypeDeliveryBay.Pod; Frame();
        Check(Has(620,"[Forward]") && Has(620,"hatch"),"inside pod");
        Frame("OrbitalSeat1"); Check(Has(620,"Sit in pod"),"aim beats hatch");
        Seated=true; Frame(); Check(Has(585,"!") && Has(585,"unpaid cargo") &&
            Has(624,"[Use]") && Has(624,"[Brake]"),"seated safety and controls");
        run.DepartureTime=1; Frame(); Check(Has(585,"unpaid cargo") && Has(624,"Stay seated"),"departure");
        return checks;
    }
}
"@
Add-Type -TypeDefinition $source
$count = [PodHints]::new().Run()
Write-Output "PASS $count mocked pod and cargo HUD checks"
