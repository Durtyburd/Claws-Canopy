#requires -Version 7.0
# Run from any directory with pwsh -NoProfile -File <path>/CheckRecoveryHints.ps1.
# Compile the HUD's actual selection, ray and prompt logic in memory. Positions
# are metres on one axis. This cannot verify real physics, replication or pixels.
$ErrorActionPreference = 'Stop'
$assets = Join-Path $PSScriptRoot '../../Assets'
$hud = Get-Content (Join-Path $assets 'Scripts/Prototype/PrototypePlayer.Hud.cs') -Raw
$drag = Get-Content (Join-Path $assets 'Scripts/Prototype/PrototypePlayer.Drag.cs') -Raw
$player = Get-Content (Join-Path $assets 'Scripts/Prototype/PrototypePlayer.cs') -Raw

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
    $player -notmatch 'NearestWinch\(\s*30f?\s*\)' -or
    $player -notmatch 'action\s*==\s*6\s*\?\s*90\s*:\s*4\b') {
    throw 'Review operator, hook and Use distances in PrototypePlayer.'
}

$reach = Get-RecoverySnippet $drag 'private const float DragAcquireRange\s*=[^;]+;'
$lag = Get-RecoverySnippet $drag 'private const float DragMaximumLag\s*=[^;]+;'
$ray = Get-RecoverySnippet $hud '(?s)Collider aimed\s*=.*?(?=\s*if \(inField\))'
$limits = Get-RecoverySnippet $hud 'private const float HudCableRange\s*=[^;]+;'
$dispatch = Get-RecoverySnippet $hud '(?s)private void DrawFieldPrompts\(.*?\n        \}'
if ($dispatch -match 'KeyName\(FieldAction\.Release\)' -or
    $dispatch -notmatch 'recovery\s*=\s*RecoveryHint\(winch,\s*dragging\)' -or
    $dispatch -notmatch 'Prompt\(\s*659,\s*recovery\)' -or
    $dispatch -notmatch 'AimedPrompt\(aimed,\s*dragHit,\s*winch\)') {
    throw 'Review recovery prompt routing. Release and unload hints must use the winch gates.'
}
$methods = foreach ($name in 'RecoveryHint','BodyHint','NearestHudWinch','AimedPrompt') {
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
        public bool IsDriven = false;
    }
    class PrototypeWinch : Node {
        public PrototypeCarcass Target;
        public int SecuredCount;
        public string Status = "Hooked";
    }
    class PrototypeCarcass : Node {
        public bool IsLarge, IsDelivered, IsAttached, IsSecured, isKinematic;
        public float worldCenterOfMass;
        public PrototypeCarcass Body => this;
    }
    class PrototypeHuntTarget : Node { public bool IsDead; }
    class Collider : Node {}
    static class Vector3 { public static float Distance(float a,float b) => Math.Abs(a-b); }
    static class NetworkClient { public static Dictionary<uint,Node> spawned = new Dictionary<uint,Node>(); }
    enum QueryTriggerInteraction { Ignore }
    static class Physics {
        public static Collider first;
        public static float distance;
        public static bool Raycast(float origin,float direction,out (Collider collider,float distance) hit,
            float limit,int mask,QueryTriggerInteraction triggers) {
            hit = (first,distance);
            return first && distance <= limit;
        }
    }
    enum FieldAction { Drag, Use, Reel, Secure, Release }
    static string KeyName(FieldAction action) => "[" + action + "]";
    void Prompt(int y,string text) {}
    Node transform = new Node(), _camera = new Node();
    bool isServer = true, IsDragging, InShip;
    uint truckId;
    $reach
    $lag
    $limits
    $($methods -join [Environment]::NewLine)

    string Aim(float distance = 4) {
        Physics.distance = distance;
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
        Physics.first = new Collider { component = body, animal = animal };
        NetworkClient.spawned.Add(1,new Node { component = winch });
        string Hint() => RecoveryHint(NearestHudWinch(),IsDragging);

        Check(Hint()==null,"empty winch");
        Check(Aim()==null,"living animal");
        animal.IsDead = true;
        body.worldCenterOfMass = 4;
        Check(Aim().Contains("[Drag]") && Aim().Contains("[Use]"),"both actions at 4 m");
        Check(!Aim(4.01f).Contains("[Use]") && Aim(4.5f).Contains("[Drag]"),"drag-only ray");
        Check(Aim(4.51f)==null,"past drag reach");
        body.worldCenterOfMass = 5.5f;
        Check(Aim().Contains("[Drag]") && !Aim().Contains("[Use]"),"extended limb hit");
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
        isServer = true;
        body.isKinematic = false;

        winch.position = 30;
        Check(NearestHudWinch()==null && !Aim().Contains("[Use]"),"truck at 30 m excluded");
        winch.position = 29.99f;
        truck.WinchPoint.position = 30;
        Check(Aim().Contains("[Use]"),"cable at 30 m included");
        truck.WinchPoint.position = 30.01f;
        Check(!Aim().Contains("[Use]"),"past cable limit");
        truck.WinchPoint.position = 0;
        winch.SecuredCount = 3;
        Check(!Aim().Contains("[Use]"),"full bed");
        winch.SecuredCount = 1;
        body.IsLarge = true;
        Check(!Aim().Contains("[Use]"),"large tow needs empty truck");
        winch.position = 5;
        Check(!Hint().Contains("[Release]"),"outside operator range at exactly 5 m");
        winch.position = 4.99f;
        Check(Hint().Contains("[Release] Unload one"),"one secured load");
        var closer = new PrototypeWinch { position = 2 };
        NetworkClient.spawned.Add(2,new Node { component = closer });
        Check(NearestHudWinch()==closer && Hint()==null,"nearest truck wins without cached winch");
        NetworkClient.spawned.Remove(2);

        winch.Target = new PrototypeCarcass { worldCenterOfMass = 3.51f };
        Check(Aim().Contains("Hook in use"),"hook already claimed");
        Check(Hint().Contains("[Release] Release hook") && !Hint().Contains("Unload"),"hook before bed");
        Check(Hint().Contains("[Reel]") && !Hint().Contains("[Secure]"),"reel before securing");
        truckId = 1;
        Check(Aim()==null && !Hint().Contains("[Reel]") && Hint().Contains("Exit truck"),"driver cannot reel");
        winch.Target.worldCenterOfMass = 3.5f;
        Check(Hint().Contains("[Secure]"),"driver can secure at limit");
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
        InShip = true;
        Check(Aim()==null,"shop suppresses aim");
        return count;
    }
}
"@
Add-Type -TypeDefinition $source
$count = [RecoveryHintRegression]::new().Run()
Write-Output "PASS $count mocked recovery hint checks"
