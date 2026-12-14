#requires -Version 7.0
# Run from any directory with pwsh -NoProfile -File <path>/CheckRecoveryHints.ps1.
# Compile the HUD's actual selection, ray and prompt logic in memory. Positions
# are metres on one axis. This cannot verify real physics, replication or pixels.
$ErrorActionPreference = 'Stop'
$assets = Join-Path $PSScriptRoot '../../Assets'
$hud = Get-Content (Join-Path $assets 'Scripts/Prototype/PrototypePlayer.Hud.cs') -Raw
$drag = Get-Content (Join-Path $assets 'Scripts/Prototype/PrototypePlayer.Drag.cs') -Raw
$player = Get-Content (Join-Path $assets 'Scripts/Prototype/PrototypePlayer.cs') -Raw
$winchSource = Get-Content (Join-Path $assets 'Scripts/Recovery/PrototypeWinch.cs') -Raw

function Get-RecoverySnippet($source, $pattern) {
    $found = [regex]::Matches($source, $pattern)
    if ($found.Count -ne 1) { throw "Review recovery source. Expected one match for $pattern" }
    $found[0].Value
}

# The HUD mirrors private truck tuning. Fail explicitly if the scene or the
# operator ranges change instead of testing stale HUD constants in isolation.
$scene = Join-Path $assets 'Scenes/LoggingForestBlockout.unity'
$settings = Select-String -Path $scene -Pattern '^\s+(hookReach|cableRange|secureRange|smallCapacity):'
foreach ($entry in @{hookReach=4; cableRange=30; secureRange=3.5; smallCapacity=3}.GetEnumerator()) {
    $lines = @($settings | Where-Object { $_.Matches[0].Groups[1].Value -eq $entry.Key })
    if (!$lines.Count -or ($lines | Where-Object { [float]($_.Line.Split(':')[1]) -ne $entry.Value })) {
        throw "Review mirrored winch tuning for $($entry.Key)"
    }
}
if ([regex]::Matches($player, 'NearestWinch\(\s*5f?\s*\)').Count -ne 2 -or
    $drag -notmatch 'NearestWinch\(\s*30f?\s*\)' -or
    $drag -notmatch 'hook\s*\?\s*4f?\s*:\s*DragAcquireRange' -or
    $player -notmatch 'action\s*==\s*6\s*\?\s*90\s*:\s*4\b') {
    throw 'Review operator, hook and Use distances in PrototypePlayer.'
}

$reach = Get-RecoverySnippet $drag 'private const float DragAcquireRange\s*=[^;]+;'
$lag = Get-RecoverySnippet $drag 'private const float DragMaximumLag\s*=[^;]+;'
$hold = Get-RecoverySnippet $drag 'private const float HookHoldSeconds\s*=[^;]+;'
$capacity = Get-RecoverySnippet $winchSource 'private int smallCapacity\s*=[^;]+;'
$canFit = Get-RecoverySnippet $winchSource '(?s)internal bool CanFit\(bool large\).*?\n        \}'
$ray = Get-RecoverySnippet $hud '(?s)Collider aimed\s*=.*?(?=\s*if \(inField\))'
$limits = Get-RecoverySnippet $hud 'private const float HudCableRange\s*=[^;]+;'
$dispatch = Get-RecoverySnippet $hud '(?s)private void DrawFieldPrompts\(.*?\n        \}'
$exitPrompt = Get-RecoverySnippet $dispatch 'if \(inField && ExitBlockedNotice\)\s*Prompt\(581,[^;]+;'
$exitState = Get-RecoverySnippet $player '(?s)private double _exitBlockedUntil;.*?private void DriverTruckChanged\(.*?;'
$denied = Get-RecoverySnippet $player '(?s)private void TargetExitBlocked\(.*?\n        \}'
if ($player -notmatch '\[SyncVar\(hook\s*=\s*nameof\(DriverTruckChanged\)\)\]\s*private uint truckId;' -or
    $player -notmatch '(?s)if \(!force && IsAlive && !_truck.TryDriverExit\(out exit\)\)\s*\{\s*if \(connectionToClient != null\) TargetExitBlocked\(connectionToClient, truckId\);\s*return;') {
    throw 'Review the voluntary exit result and driver change hook'
}
if ($dispatch -match 'KeyName\(FieldAction\.Release\)' -or
    $dispatch -notmatch 'recovery\s*=\s*RecoveryHint\(winch,\s*dragging\)' -or
    $dispatch -notmatch 'Prompt\(\s*659,\s*recovery\)' -or
    $dispatch -notmatch 'AimedPrompt\(aimed,\s*dragHit,\s*winch\)') {
    throw 'Review recovery prompt routing. Release and unload hints must use the winch gates.'
}
$methods = foreach ($name in 'RecoveryHint','BodyHint','HookBlockReason','NearestHudWinch','AimedPrompt') {
    Get-RecoverySnippet $hud "(?s)private \w+ $name\(.*?\n        \}"
}

$source = @"
using System;
using System.Collections.Generic;

public class RecoveryHintRegression {
    class Node {
        public float position, forward = 1;
        public Node transform => this;
        public string name = "";
        public object component, animal;
        public static implicit operator bool(Node n) => n != null;
        public T GetComponent<T>() where T:class => component as T;
        public T GetComponentInParent<T>() where T:class => component as T ?? animal as T;
        public bool TryGetComponent<T>(out T value) where T:class {
            value = GetComponent<T>();
            return value != null;
        }
    }
    class PrototypeTruck : Node {
        public Node WinchPoint = new Node();
        public float SpeedMetresPerSecond;
        public PrototypeTruck Body => this;
        public PrototypeTruck linearVelocity => this;
        public float sqrMagnitude => SpeedMetresPerSecond*SpeedMetresPerSecond;
        public bool IsDriven = false;
    }
    class PrototypeWinch : Node {
        public PrototypeCarcass Target;
        public bool unresolved;
        public bool HasHookTargetId=>unresolved || Target!=null;
        public int _securedCount;
        public int SecuredCount { get=>_securedCount; set=>_securedCount=value; }
        public bool _largeTow;
        public bool MotionBlocked;
        public bool HasClearHookPath(PrototypeCarcass body,Node actor)=>true;
        $capacity
        $canFit
        public string Status = "Hooked";
    }
    class PrototypeCarcass : Node {
        public bool IsLarge, IsDelivered, IsAttached, IsSecured, isKinematic;
        public float worldCenterOfMass;
        public float? proxyCenter;
        public float RecoveryCenter=>proxyCenter ?? worldCenterOfMass;
        public PrototypeCarcass Body => this;
    }
    class PrototypeHuntTarget : Node { public bool IsDead; }
    class Collider : Node {}
    static class Vector3 { public const float up=1; public static float Distance(float a,float b) => Math.Abs(a-b); }
    const float EyeHeight=1.65f;
    bool HasClearDragPath(float from,float to,PrototypeCarcass body)=>true;
    static class NetworkClient { public static Dictionary<uint,Node> spawned = new Dictionary<uint,Node>(); }
    enum QueryTriggerInteraction { Ignore }
    // Supply the nearest non-self hit. Scene physics and hit filtering are outside this HUD test.
    Collider first;
    float hitDistance;
    bool InteractionRay(float origin,float direction,out (Collider collider,float distance) hit,
        float limit,int mask,QueryTriggerInteraction triggers) {
        hit = (first,hitDistance);
        return first && hitDistance <= limit && mask == ~0 && triggers == QueryTriggerInteraction.Ignore;
    }
    enum FieldAction { Drag, Use, Reel, Secure, Release }
    string useKey="[Use]";
    string KeyName(FieldAction action) => action==FieldAction.Use ? useKey : "[" + action + "]";
    class NetworkConnectionToClient {}
    static class Time {public static double unscaledTimeAsDouble;}
    bool isLocalPlayer=true,IsAlive=true;
    $exitState
    $denied
    string winchStatus;
    void Prompt(int y,string text,bool warning=false) {
        if(y!=581 || winchStatus!=null) throw new Exception("Competing status: "+text);
        winchStatus=(warning?"!":"")+text;
    }
    Node transform = new Node(), _camera = new Node();
    bool isServer = true, IsDragging, InShip;
    bool GripLatched;
    float HookHoldProgress;
    PrototypeCarcass DraggedCarcass;
    string DragStatus = "Dragging";
    uint truckId;
    $hold
    $reach
    $lag
    $limits
    $($methods -join [Environment]::NewLine)

    string Aim(float distance = 4) {
        hitDistance = distance;
        $ray
        return AimedPrompt(aimed,dragHit,NearestHudWinch());
    }
    int count;
    void Check(bool ok,string label) {
        if (!ok) throw new InvalidOperationException("Recovery hint failed: " + label);
        count++;
    }
    public int Run() {
        NetworkClient.spawned.Clear();
        var truck = new PrototypeTruck();
        var winch = new PrototypeWinch { component = truck };
        var body = new PrototypeCarcass();
        var animal = new PrototypeHuntTarget();
        first = new Collider { component = body, animal = animal };
        NetworkClient.spawned.Add(1,new Node { component = winch });
        string Hint() {
            winchStatus=null;
            bool inField=!InShip;
            $exitPrompt
            return RecoveryHint(NearestHudWinch(),IsDragging);
        }

        Check(Hint()==null,"empty winch");
        truckId=1;
        TargetExitBlocked(null,1);
        Check(Hint()==null && winchStatus.StartsWith("!Exit blocked"),"denial with no active hook");
        NetworkClient.spawned.Clear();
        Check(Hint()==null && winchStatus.EndsWith("retry [Use]"),"denial without a resolved winch");
        NetworkClient.spawned.Add(1,new Node {component=winch});
        DriverTruckChanged(1,0); truckId=0;
        Check(Aim()==null,"living animal");
        animal.IsDead = true;
        body.worldCenterOfMass = 4;
        bool ManualOnly(string s) => s.Contains("Tap [Use] Grip") && s.Contains("Hold [Drag] Drag")
            && !s.Contains("Hold [Use]") && !s.Contains("0.45s");
        Check(HookHoldSeconds==.45f && Aim().Contains("[Use]  Tap grip / Hold " + HookHoldSeconds.ToString("0.00") +
            "s hook") && Aim().Contains("Hold [Drag] Drag"),"tap, timed hold and alternate at 4 m");
        HookHoldProgress=.5f;
        Check(Aim()=="Hold [Use] to hook   50%","mapped hold progress");
        Check(ManualOnly(Aim(4.01f)) && ManualOnly(Aim(4.5f)),"manual only beyond hook ray");
        HookHoldProgress=0;
        Check(Aim(4.51f)==null,"past drag reach");
        body.worldCenterOfMass = 5.5f;
        Check(ManualOnly(Aim()),"extended limb hit");
        body.worldCenterOfMass = 5.51f;
        Check(!Aim().Contains("[Drag]"),"center too distant");
        body.worldCenterOfMass = 0;
        body.IsAttached = true;
        Check(Aim()==null,"claimed body");
        body.IsAttached = false;
        body.IsSecured = true;
        Check(Aim()==null,"secured body");
        body.IsSecured = false;
        body.IsDelivered = true;
        Check(Aim()==null,"delivered body");
        body.IsDelivered = false;
        body.isKinematic = true;
        Check(Aim()==null,"host kinematic body");
        isServer = false;
        Check(Aim().Contains("[Drag]"),"remote kinematic proxy");
        // Fixed limb hit. Place proxy origin and intended center on opposite sides of each gate.
        body.worldCenterOfMass=4.45f;
        body.proxyCenter=3.70f;
        Check(Aim().Contains("s hook"),"guest hook allowed by recovered center");
        body.worldCenterOfMass=3.70f;
        body.proxyCenter=4.45f;
        Check(ManualOnly(Aim()) && Aim().Contains("Within 4 m"),"guest hook denied by recovered center");
        body.worldCenterOfMass=5.59f;
        body.proxyCenter=5.40f;
        Check(ManualOnly(Aim()),"guest drag allowed by recovered center");
        body.worldCenterOfMass=5.40f;
        body.proxyCenter=5.59f;
        Check(Aim()=="Move closer to the center of the body","guest drag denied by recovered center");
        truck.WinchPoint.position=-28;
        body.worldCenterOfMass=3;
        body.proxyCenter=2;
        Check(Aim().Contains("s hook"),"guest cable allowed at 30 m");
        body.worldCenterOfMass=2;
        body.proxyCenter=3;
        Check(ManualOnly(Aim()) && Aim().Contains("Beyond 30 m"),"guest cable denied beyond 30 m");
        truck.WinchPoint.position=0;
        winch.Target=body;
        body.worldCenterOfMass=4.842f;
        body.proxyCenter=2.002f;
        Check(Hint().Contains("[Secure]") && !Hint().Contains("[Reel]"),"guest secure uses recovered tow center");
        body.worldCenterOfMass=2.002f;
        body.proxyCenter=4.842f;
        Check(Hint().Contains("[Reel]") && !Hint().Contains("[Secure]"),"guest reel uses recovered tow center");
        winch.Target=null;
        body.worldCenterOfMass=0;
        body.proxyCenter=null;
        // A guest can receive the winch state before the hooked body spawns.
        winch.unresolved=true;
        Check(ManualOnly(Aim()),"unresolved hook suppresses idle attachment");
        HookHoldProgress=.5f;
        foreach (int countSeen in new[]{0,1,3}) {
            winch.SecuredCount=countSeen;
            foreach (float distance in new[]{4.99f,5f}) {
                winch.position=distance;
                Check(Hint()==null && winchStatus==null,"unresolved target hides bed and approach");
                string hint=Aim();
                Check(ManualOnly(hint) && hint.Contains("Hook in use") && !hint.Contains("%"),
                    "unresolved target keeps manual grip only");
            }
        }
        winch.position=1;
        IsDragging=true;
        DraggedCarcass=body;
        body.IsAttached=true;
        Check(Aim()==null && Hint().Contains("Let go of [Drag]"),"unresolved hook preserves alternate drop");
        GripLatched=true;
        Check(Aim()==null && Hint().Contains("Tap [Use] to drop"),"unresolved hook preserves latched drop");
        GripLatched=IsDragging=body.IsAttached=false;
        DraggedCarcass=null;
        HookHoldProgress=0;
        winch.Target=new PrototypeCarcass();
        winch.unresolved=false;
        Check(Hint().Contains("[Release] Release hook"),"resolved hook takes priority over bed");
        winch.Target=null;
        Check(Hint().Contains("[Release] Unload one"),"cleared hook restores bed");
        winch.SecuredCount=0;
        Check(Aim().Contains("s hook"),"cleared hook restores attachment");
        isServer = true;
        body.isKinematic = false;

        winch.position = 30;
        Check(NearestHudWinch()==null && ManualOnly(Aim()),"truck at 30 m excluded");
        winch.position = 29.99f;
        truck.WinchPoint.position = 30;
        Check(Aim().Contains("s hook"),"cable at 30 m included");
        truck.WinchPoint.position = 30.01f;
        Check(ManualOnly(Aim()),"past cable limit");
        truck.WinchPoint.position = 0;
        winch.SecuredCount = 3;
        Check(ManualOnly(Aim()),"full bed");
        winch.SecuredCount = 1;
        Check(Aim().Contains("s hook"),"small candidate fits behind small cargo");
        winch._largeTow = true;
        Check(ManualOnly(Aim()) && Aim().Contains("Unload truck to hook"),"small candidate blocked behind large tow");
        isServer = false;
        Check(ManualOnly(Aim()) && Aim().Contains("Unload truck to hook"),"remote small candidate blocked behind large tow");
        isServer = true;
        winch._largeTow = false;
        body.IsLarge = true;
        Check(ManualOnly(Aim()),"large tow needs empty truck");
        winch.position = 5;
        Check(!Hint().Contains("[Release]"),"outside operator range at exactly 5 m");
        winch.position = 4.99f;
        Check(Hint().Contains("[Release] Unload one"),"one secured load");
        var closer = new PrototypeWinch { position = 2 };
        NetworkClient.spawned.Add(2,new Node { component = closer });
        Check(NearestHudWinch()==closer && Hint()==null,"nearest truck wins without cached winch");
        NetworkClient.spawned.Remove(2);

        // Deliberately disagree with the local velocity. A guest's kinematic
        // proxy cannot establish motion, while a host can use the live truck.
        body.IsLarge=false;
        isServer=false;
        winch.MotionBlocked=true;
        Check(ManualOnly(Aim()) && Aim().Contains("Stop truck to hook"),"moving guest keeps hand grip only");
        Check(Hint().Contains("[Release] Unload one"),"moving guest can still unload");
        isServer=true;
        Check(Aim().Contains("s hook"),"stationary host ignores stale blocked flag");
        truck.SpeedMetresPerSecond=1.01f;
        winch.MotionBlocked=false;
        Check(ManualOnly(Aim()) && Aim().Contains("Stop truck to hook"),"host hook uses live speed");
        isServer=false;
        Check(Aim().Contains("s hook"),"stationary guest ignores proxy speed");
        truck.SpeedMetresPerSecond=0;
        winch.Target=new PrototypeCarcass();
        foreach (float gap in new[]{3.51f,3.5f}) {
            winch.Target.worldCenterOfMass=gap;
            winch.Status=gap>3.5f ? "Reeling" : "Ready to secure";
            string action=gap>3.5f ? "[Reel]" : "[Secure]";
            winch.MotionBlocked=true;
            string blocked=Hint();
            Check(blocked.Contains("Stop truck") && !blocked.Contains("[Reel]") &&
                !blocked.Contains("[Secure]") && winchStatus==null,"guest suppresses stale "+winch.Status);
            Check(blocked.Contains("[Release] Release hook") && !blocked.Contains("Unload"),
                "moving guest keeps hook release before bed "+action);
            isServer=true;
            Check(Hint().Contains(action),"stationary host ignores flag for "+action);
            isServer=false;
            winch.MotionBlocked=false;
            truck.SpeedMetresPerSecond=1.01f;
            Check(Hint().Contains(action) && winchStatus!=null && winchStatus.Contains(winch.Status),
                "guest restores status and action after stop "+action);
            truck.SpeedMetresPerSecond=0;
        }
        isServer=true;
        body.IsLarge=true;
        winch.Status="Hooked";
        winch.Target = new PrototypeCarcass { worldCenterOfMass = 3.51f };
        Check(Aim().Contains("Hook in use"),"hook already claimed");
        Check(Hint().Contains("[Release] Release hook") && !Hint().Contains("Unload"),"hook before bed");
        Check(Hint().Contains("[Reel]") && !Hint().Contains("[Secure]"),"reel before securing");
        truckId = 1;
        Check(Aim()==null && !Hint().Contains("[Reel]") && Hint().Contains("Exit truck"),"driver cannot reel");
        winch.Target.worldCenterOfMass = 3.5f;
        Check(Hint().Contains("[Secure]"),"driver can secure at limit");
        foreach(bool host in new[]{true,false}) {
            isServer=host;
            Time.unscaledTimeAsDouble=10;
            truckId=1;
            string actions=Hint();
            string normal=winchStatus;
            Check(normal.Contains("WINCH") && actions.Contains("[Release]"),"active hook while driving");
            TargetExitBlocked(null,2);
            Check(Hint()==actions && winchStatus==normal,"wrong truck refusal");
            isLocalPlayer=false;
            TargetExitBlocked(null,1);
            isLocalPlayer=true;
            Check(Hint()==actions && winchStatus==normal,"remote driver refusal");
            TargetExitBlocked(null,1);
            Check(Hint()==actions && winchStatus.StartsWith("!Exit blocked") &&
                winchStatus.EndsWith("retry [Use]"),"denial takes status row only");
            useKey="Numpad Multiply";
            Time.unscaledTimeAsDouble=12.49;
            Check(Hint()==actions && winchStatus.EndsWith("retry Numpad Multiply"),"live remap");
            Time.unscaledTimeAsDouble=12.5;
            Check(Hint()==actions && winchStatus==normal,"exact expiry restores winch");
            TargetExitBlocked(null,1);
            IsAlive=false;
            Check(!ExitBlockedNotice,"death hides denial");
            IsAlive=true;
            DriverTruckChanged(1,2); truckId=2;
            Check(Hint()==actions && winchStatus==normal,"replacement truck clears denial");
            TargetExitBlocked(null,2);
            Check(Hint()==actions && winchStatus.Contains("Exit blocked"),"new driver denial");
            DriverTruckChanged(2,0); truckId=0;
            TargetExitBlocked(null,2);
            Check(Hint()==actions && winchStatus==normal,"late denial after successful exit");
            useKey="[Use]";
        }
        isServer=true;
        truckId = 0;
        truck.SpeedMetresPerSecond = 1.01f;
        Check(!Hint().Contains("[Secure]") && Hint().Contains("[Release]"),"moving truck");
        truck.SpeedMetresPerSecond = 1;
        Check(Hint().Contains("[Secure]"),"speed threshold");
        winch.position = 5;
        Check(!Hint().Contains("[Release]") && !Hint().Contains("[Secure]"),"hook out of operator range");
        winch.position = 1;
        IsDragging = true;
        Check(Hint().Contains("Walk away") && Hint().Contains("[Drag]") &&
            !Hint().Contains("[Release]"),"drop by releasing manual drag key");
        GripLatched = true;
        Check(Hint().Contains("Tap [Use] to drop") && !Hint().Contains("[Drag]"),"latched drop looking away");
        winch.Target=null;
        winch.SecuredCount=0;
        body.IsAttached=true;
        DraggedCarcass=new PrototypeCarcass();
        Check(Aim()==null,"cannot transfer a different body");
        DraggedCarcass=body;
        Check(Aim().Contains("Hold [Use]") && !Aim().Contains("[Drag]"),"transfer hand claim to hook");
        HookHoldProgress=.75f;
        Check(Aim().Contains("75%") && Hint().Contains("Tap [Use]"),"transfer progress and drop");
        truck.SpeedMetresPerSecond=1.01f;
        Check(Aim()==null && Hint().Contains("Tap [Use]"),"moving truck blocks transfer only");
        InShip = true;
        Check(Aim()==null,"shop suppresses aim");
        return count;
    }
}
"@
Add-Type -TypeDefinition $source
$count = [RecoveryHintRegression]::new().Run()
Write-Output "PASS $count mocked recovery hint checks"
