#requires -Version 7.0
# pwsh -NoProfile -File Tools/Build/CheckHookTarget.ps1
# Exercise the real HUD routes with a supplied first hit and pinned network ID.
# Physics, transport, real input timing and rendering are outside this offline test.
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../../Assets/Scripts/Prototype'
$hud = Get-Content (Join-Path $root 'PrototypePlayer.Hud.cs') -Raw
$drag = Get-Content (Join-Path $root 'PrototypePlayer.Drag.cs') -Raw
function Get-HookSnippet($text, $pattern) {
    $hits = [regex]::Matches($text, $pattern)
    if ($hits.Count -ne 1) { throw "Review hook extraction for $pattern" }
    $hits[0].Value
}
$methods = foreach ($name in 'HookAimHint','BodyHint','AimedPrompt') {
    Get-HookSnippet $hud "(?s)private string $name\(.*?\n        \}"
}
$hold = Get-HookSnippet $drag '(?s)private const float HookHoldSeconds.*?internal float HookHoldProgress.*?;'
$inputMethods = foreach ($name in 'HandleBodyUse','CancelDragging','StopDragging') {
    Get-HookSnippet $drag "(?s)private (?:bool|void) $name\(.*?\n        \}"
}
$identityGate = Get-HookSnippet $drag 'if \(dropping != IsDragging .*?return;'
$route = Get-HookSnippet $hud '(?s)if \(inField && truckId==0\).*?if \(recovery!=null\) Prompt\(659,recovery\);'
$manual = Get-HookSnippet $hud '(?s)private string RecoveryHint\(.*?(?=if \(!winch\) return null;)'
$source = @"
using System;
using System.Collections.Generic;
public class HookTargetProbe {
    class Node {
        public static Node operator +(Node n,float offset)=>n;
        public static implicit operator bool(Node n)=>n!=null;
        public Node transform=>this;
        public Node position=>this;
        public float x=>0; public float z=>0;
    }
    class Collider : Node {
        public string name="";
        public PrototypeCarcass parent;
        public T GetComponentInParent<T>() where T:class => parent as T;
    }
    class PrototypeCarcass : Node {
        public uint netId;
        public T GetComponent<T>() where T:class => null;
        public bool IsClaimedBy(uint id)=>IsAttached && id==DragClaimId;
        public void ReleaseClaim()=>IsAttached=false;
        public PrototypeCarcass Body=>this;
        public Node worldCenterOfMass=>this;
        public Node RecoveryCenter=>worldCenterOfMass;
        public bool IsAttached, IsDelivered=false, IsSecured=false, isKinematic=false;
    }
    class PrototypeHuntTarget : Node { public bool IsDead=>true; }
    class PrototypeTruck : Node { public bool IsDriven=>false; }
    class PrototypeWinch {}
    static class PrototypeDeliveryBay {public static Node Pod=>new Node();}
    class Manager : Node { public string SaveError=>null; public int Cash=>100; public bool IsNightActive=>true; }
    Manager Session=>null;
    Manager run=new Manager();
    static class Time { public static float unscaledTime; }
    static class Mathf {
        public static float Abs(float a)=>Math.Abs(a);
        public static float Min(float a,float b)=>Math.Min(a,b);
        public static float Clamp01(float a)=>Math.Clamp(a,0f,1f);
    }
    static class Vector3 {public const float up=1, forward=1; public static float Distance(Node a,Node b)=>2;}
    static class Quaternion {public static float Euler(float x,float y,float z)=>1;}
    enum QueryTriggerInteraction { Ignore }
    struct Hit { public Collider collider=>null; }
    Node _camera=new Node();
    bool Seated=false, _dragSuppressedUntilRelease;
    float _pitch=0, _yaw=0, DragAcquireRange=4.5f;
    const uint DragClaimId=42;
    uint _draggedCarcassNetId;
    PrototypeCarcass _draggedCarcass;
    bool _gripLatched;
    string _dragStatus="Dragging";
    bool GripLatched {get=>_gripLatched; set=>_gripLatched=value;}
    bool InteractionRay(Node origin,float direction,out Hit hit,float range,int mask,QueryTriggerInteraction mode)
        =>throw new Exception("Held press must pin the existing claim without a ray");
    int commands, accepted;
    void CmdBodyUse(uint expected,bool hook,bool dropping,float yaw,float pitch) {
        commands++;
        if (hook || !dropping || expected!=7) throw new Exception("Wrong pending command");
        $identityGate
        accepted++;
    }
    const float EyeHeight=1.65f;
    bool HasClearDragPath(Node from,Node to,PrototypeCarcass body)=>true;
    enum FieldAction { Use,Drag,Brake,Light,Service,Deploy,Sprint,Forward,Buy }
    string KeyName(FieldAction a)=>a==FieldAction.Use?"K":"["+a+"]";
    static class FieldKeys { public static FieldAction For(FieldAction a)=>a; }
    class Keyboard {
        public static Keyboard current=>null;
        public Keyboard this[FieldAction action]=>this;
        public bool isPressed=>false;
    }
    bool inField=true, CarryingCrew, crew, _dragHeld=false;
    bool InShip=false, debugFlight=false, isServer=false, IsAtBase=false;
    int truckId=0;
    float health=100, charge=100, DragMaximumLag=5.5f;
    Node transform=new Node();
    bool AimedCrewBody()=>crew;
    PrototypeCarcass DraggedCarcass {
        get=>_draggedCarcass;
        set { _draggedCarcass=value; _draggedCarcassNetId=value?.netId??0; }
    }
    bool IsDragging=>DraggedCarcass!=null;
    string DragStatus=>_dragStatus;
    float _gripLostUntil=>0;
    string DragAttemptHint()=>throw new Exception("Unexpected drag attempt");
    PrototypeWinch NearestHudWinch()=>null;
    string HookBlockReason(PrototypeCarcass body,bool near,float d,PrototypeWinch w)=>near?null:"Out of range";
    $hold
    $($inputMethods -join [Environment]::NewLine)
    $manual return null; }
    $($methods -join [Environment]::NewLine)
    Dictionary<int,string> rows=new Dictionary<int,string>();
    void Prompt(int y,string text,bool warning=false)=>rows.Add(y,text);
    void Draw(Collider aimed,Collider dragHit) {
        bool hasSwitchAction=false;
        string switchHint=null;
        $route
    }
    public string Interrupted(bool replace, bool originalHit, bool retain=false) {
        isServer=true;
        var a=new PrototypeCarcass {netId=7,IsAttached=true};
        var b=new PrototypeCarcass {netId=8,IsAttached=true};
        DraggedCarcass=a;
        GripLatched=true;
        Time.unscaledTime=0;
        if (!HandleBodyUse(true,true) || !_dropOnTap || _pendingBody!=7 || commands!=0)
            throw new Exception("Did not pin held body");
        Time.unscaledTime=HookHoldSeconds/2;
        if (retain) {
            var part=new Collider {parent=originalHit?a:b};
            Draw(part,part);
            if (!HandleBodyUse(false,false) || commands!=1 || accepted!=1 || _pendingBody!=0 ||
                !rows[659].Contains("Tap K to drop")) throw new Exception("Valid drop lost");
            return rows[620];
        }
        CancelDragging("Cargo too far away");
        if (IsDragging || a.IsAttached || !_dragSuppressedUntilRelease || GripLatched)
            throw new Exception("Claim was not released");
        // A replacement is an identity control, not a simulated network race.
        if (replace) { DraggedCarcass=b; GripLatched=true; _dragStatus="Dragging"; }
        if (!HandleBodyUse(false,true) || !_dropOnTap || _pendingBody!=7 || commands!=0)
            throw new Exception("Pending snapshot changed before release");
        var hit=originalHit ? new Collider {parent=a} : replace ? new Collider {parent=b} : null;
        Draw(hit,hit);
        string text=rows[620];
        if (!HandleBodyUse(false,false) || commands!=1 || accepted!=0 || _pendingBody!=0)
            throw new Exception("Expected stale release rejected by production identity gate");
        return text;
    }
    public int Run() {
        int count=0;
        var a=new PrototypeCarcass {netId=7};
        var limb=new Collider {parent=a};
        var b=new Collider {parent=new PrototypeCarcass {netId=8}};
        void Expect(Collider hit,string text,string lower=null,bool near=true) {
            rows.Clear();
            Draw(near?hit:null,hit);
            if (!rows.TryGetValue(620,out string main) || !main.Contains(text) ||
                (main.Contains("%") && !text.Contains("%")) ||
                (lower!=null && (!rows.TryGetValue(659,out string second) || !second.Contains(lower))))
                throw new Exception("Expected "+text+" / "+lower+" but saw "+string.Join(" ",rows));
            count++;
        }
        _bodyDownTime=0;
        _pendingBody=a.netId;
        Time.unscaledTime=HookHoldSeconds/2;
        Expect(limb,"Hold K to hook   50%");
        Expect(b,"Release K, then re-aim");
        Expect(null,"Release K, then re-aim");
        Expect(new Collider(),"Release K, then re-aim");
        Expect(new Collider {parent=a},"Hold K to hook   50%");
        Expect(limb,"Out of range",near:false);
        crew=true;
        Expect(b,"Tap K to recover crewmate");
        CarryingCrew=true;
        Expect(b,"Tap K to put down crewmate","Place body on cargo pad");
        CarryingCrew=crew=false;
        DraggedCarcass=a;
        a.IsAttached=GripLatched=_dropOnTap=true;
        Expect(b,"Re-aim at held body","Tap K to drop");
        Expect(null,"Release K early to drop","Tap K to drop");
        Expect(limb,"Hold K to hook   50%","Tap K to drop");
        GripLatched=false;
        Expect(b,"Re-aim at held body","Let go of [Drag] to drop");
        DraggedCarcass=null;
        _pendingBody=0;
        Expect(b,"Tap grip");
        return count;
    }
}
"@
Add-Type -TypeDefinition $source
$count = [HookTargetProbe]::new().Run()
Write-Output "PASS $count extracted hook target checks"

# Releasing a retained grip still drops the pinned body even when aim changes.
foreach ($originalHit in $false,$true) {
    $expected = if ($originalHit) { 'Dragging   Hold K to hook   50%' } else { 'Re-aim at held body to hook   /   Release K early to drop' }
    $actual = [HookTargetProbe]::new().Interrupted($false,$originalHit,$true)
    if ($actual -cne $expected) { throw "Retained grip originalHit=$originalHit expected '$expected', saw '$actual'" }
}
Write-Output 'PASS retained grip accepts early release over original and different bodies'
foreach ($replace in $false,$true) {
    foreach ($originalHit in $false,$true) {
        $actual = [HookTargetProbe]::new().Interrupted($replace,$originalHit)
        if ($actual -cne 'Release K, then re-aim and hold again') {
            throw "Interrupted grip replacement=$replace originalHit=$originalHit saw '$actual'"
        }
    }
}
Write-Output 'PASS 4 lost or replaced grip checks against the production HUD'
