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
$pod = Get-PodSnippet (Get-Content (Join-Path $root 'PrototypeDeliveryBay.cs') -Raw) 'public static readonly Vector3 Pod\s*=[^;]+;'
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
    class PrototypeRun : Node { public bool IsNightActive=true; public int DepartureTime, Cash=100; }
    class PrototypeDeliveryBay : Node { $pod }
    class PrototypeTruck : Node { public bool IsDriven=false; }
    class PrototypeWinch {}
    class Collider : Node {
        public string name;
        public T GetComponentInParent<T>() where T:class => new PrototypeDeliveryBay() as T;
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
    bool InShip=>false; bool isServer=>false; bool debugFlight=>false;
    bool IsDragging=>false; bool _dragHeld=>false;
    int truckId=>0; float charge=100, health=100, _boarding=.5f, _focus=.5f, _lightHintUntil=0;
    string _launchNotice, DragStatus="";
    Node transform=new Node(), _camera=new Node();
    class Manager : Node {public string SaveError=>null;}
    Manager Session=>null;
    PrototypeWinch NearestHudWinch()=>null;
    string RecoveryHint(PrototypeWinch w,bool d)=>null;
    string HookAimHint(Collider c)=>null;
    string BodyHint(Collider c,bool near,PrototypeWinch w)=>null;
    enum FieldAction { Use,Brake,Drag,Light,Deploy,Buy,Service,Sprint,Forward }
    string KeyName(FieldAction a)=>"["+a+"]";
    static class FieldKeys {public static FieldAction For(FieldAction a)=>a;}
    class Input {
        public Input this[FieldAction a]=>this;
        public bool isPressed=>false; public bool wasPressedThisFrame=>false;
        public Input scroll=>this; public Input middleButton=>this; public Input ReadValue()=>this;
        public float y=>0; public Input current=>null;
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
    void Frame(string target=null,float metres=2) {
        rows.Clear();
        first=target==null?null:new Collider{name=target};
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
        Frame("Plating"); Check(rows.Count==0,"switch behind obstruction");
        Frame("OrbitalButton",4.01f); Check(rows.Count==0,"distant switch");
        onPad=true; Frame(); Check(Has(503,"!Leave") && !rows.ContainsKey(620),"occupant facing away");
        CarryingCrew=true; Frame("OrbitalButton");
        Check(Has(503,"!Leave") && Has(620,"put down") && Has(659,"Clear pad"),"carry and hazard");
        CarryingCrew=onPad=false; _launchNotice="Unload with G and move the truck clear";
        Frame(); Check(Has(542,"clear") && !rows.ContainsKey(620),"truck interlock");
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
