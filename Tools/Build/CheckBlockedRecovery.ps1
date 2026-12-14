#requires -Version 7.0
# pwsh -NoProfile -File Tools/Build/CheckBlockedRecovery.ps1 [-CheckHud]
# Default: exercise live source predicates against deterministic point colliders
# in a vertical plane. No Unity, scene, replication, or real input is involved.
# -CheckHud enforces parity for each exposed limb and independent center path.
param([switch]$CheckHud)
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../../Assets/Scripts'
$drag = Get-Content (Join-Path $root 'Prototype/PrototypePlayer.Drag.cs') -Raw
$crew = Get-Content (Join-Path $root 'Prototype/PrototypePlayer.CrewCarry.cs') -Raw
$winch = Get-Content (Join-Path $root 'Recovery/PrototypeWinch.cs') -Raw
$hud = Get-Content (Join-Path $root 'Prototype/PrototypePlayer.Hud.cs') -Raw
$player = Get-Content (Join-Path $root 'Prototype/PrototypePlayer.cs') -Raw
function Get-BlockedSnippet($source, $pattern) {
    $found = [regex]::Matches($source, $pattern)
    if ($found.Count -ne 1) { throw "Review blocked recovery extraction for $pattern" }
    $found[0].Value
}
$playerMethods = foreach ($name in 'InteractionRay','TryBeginDragging','HasClearDragPath') {
    Get-BlockedSnippet $drag "(?s)(?:private|internal) bool $name\(.*?\n        \}"
}
$winchMethods = foreach ($name in 'TryAttach','HasClearHookPath','PathBlocked') {
    Get-BlockedSnippet $winch "(?s)(?:private|public|internal) bool $name\(.*?\n        \}"
}
$advanceRevision = Get-BlockedSnippet $winch 'private void AdvanceRevision\(\)\s*=>[^;]+;'
$hudMethods = foreach ($name in 'BodyHint','HookBlockReason') {
    Get-BlockedSnippet $hud "(?s)private string $name\(.*?\n        \}"
}
$eye = Get-BlockedSnippet $player 'public float EyeHeight\s*=>[^;]+;'
$dragBuffer = Get-BlockedSnippet $drag 'private readonly RaycastHit\[\] _dragPathHits\s*=[^;]+;'
$hookBuffer = Get-BlockedSnippet $winch 'private readonly RaycastHit\[\] _hits\s*=[^;]+;'
$reach = Get-BlockedSnippet $winch 'private float hookReach\s*=[^;]+;'
$range = Get-BlockedSnippet $winch 'private float cableRange\s*=[^;]+;'
$limits = Get-BlockedSnippet $hud 'private const float HudCableRange\s*=[^;]+;'
$constants = foreach ($name in 'DragAcquireRange','DragMaximumLag','HookHoldSeconds') {
    Get-BlockedSnippet $drag "private const float $name\s*=[^;]+;"
}
# Keep the actual early returns before the acquisition rays. If the surrounding
# guards change, revisit the preconditions supplied by this isolated harness.
$tap = Get-BlockedSnippet $drag '(?s)private void CmdBodyUse\(.*?(?=var direction=Quaternion)'
$put = Get-BlockedSnippet $crew '(?s)internal bool TryCrewUse\(\).*?(?=if \(!CanCarryCrew\))'
$dropHint = Get-BlockedSnippet $hud '(?s)private string RecoveryHint\(.*?(?=if \(!winch\) return null;)'
$carryHint = Get-BlockedSnippet $hud '(?s)if \(inField && truckId==0\).*?(?=if \(AimedCrewBody\(\)\))'

$source = @"
using System;
using System.Collections.Generic;
public class BlockedRecoveryProbe {
    struct Vector3 {
        public float x,y;
        public Vector3(float x,float y){ this.x=x; this.y=y; }
        public static Vector3 up => new Vector3(0,1);
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new Vector3(a.x+b.x,a.y+b.y);
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new Vector3(a.x-b.x,a.y-b.y);
        public static Vector3 operator *(Vector3 a,float k)=>new Vector3(a.x*k,a.y*k);
        public static Vector3 operator /(Vector3 a,float k)=>a*(1f/k);
        public float sqrMagnitude=>x*x+y*y;
        public float magnitude=>(float)Math.Sqrt(sqrMagnitude);
        public Vector3 normalized=>this/magnitude;
        public static float Distance(Vector3 a,Vector3 b)=>(a-b).magnitude;
    }
    class Node { public static implicit operator bool(Node n)=>n!=null; }
    class Transform : Node {
        public Transform parent;
        public Vector3 position;
        public bool IsChildOf(Transform root)=>this==root || (parent!=null && parent.IsChildOf(root));
    }
    class Body : Node { public Vector3 worldCenterOfMass, linearVelocity=default; public bool isKinematic; }
    class PrototypeCarcass : Node {
        public Transform transform=new Transform();
        public Body Body=new Body {worldCenterOfMass=new Vector3(3,.35f)};
        public Vector3? proxyCenter;
        public Vector3 RecoveryCenter=>proxyCenter ?? Body.worldCenterOfMass;
        public uint netId=>7;
        public bool IsDelivered=>false; public bool IsSecured=>false; public bool IsLarge=>false;
        uint? owner;
        public bool IsAttached=>owner.HasValue;
        public bool IsClaimedBy(uint id)=>owner==id;
        public int claims, transfers;
        public bool TryClaim(uint id) {
            claims++;
            if(IsAttached) return false;
            owner=id;
            return true;
        }
        public bool TryTransferClaim(uint from,uint to) {
            transfers++;
            if(from==0 || to==0 || from==to || !IsClaimedBy(from)) return false;
            owner=to;
            return true;
        }
        public void ResetClaim(){owner=null; claims=transfers=0;}
    }
    class PrototypeHuntTarget : Node { public bool IsDead=>true; }
    class PrototypeTruck : Node {
        public Transform WinchPoint=new Transform();
        public Body Body=new Body();
    }
    class Collider : Node {
        public Transform transform=new Transform();
        public PrototypeCarcass owner;
        public Body attachedRigidbody;
        public bool trigger;
        public Vector3 ClosestPoint(Vector3 eye)=>transform.position;
        public T GetComponentInParent<T>() where T:class=>owner as T;
    }
    enum QueryTriggerInteraction { Ignore }
    struct RaycastHit { public Collider collider; public float distance; }
    static class Physics {
        public static List<Collider> scene=new List<Collider>();
        public static int queries;
        public static int RaycastNonAlloc(Vector3 from,Vector3 dir,RaycastHit[] hits,float distance,
                                          int mask,QueryTriggerInteraction triggers) {
            if(mask!=-1 || triggers!=QueryTriggerInteraction.Ignore) throw new Exception("Ray filter changed");
            queries++;
            int count=0;
            foreach(var c in scene) {
                if(c.trigger) continue;
                var delta=c.transform.position-from;
                float along=delta.x*dir.x+delta.y*dir.y;
                if(along<=0 || along>distance || (delta-dir*along).magnitude>.01f) continue;
                hits[count++]=new RaycastHit{collider=c,distance=along};
                if(count==hits.Length) break;
            }
            return count;
        }
    }
    class PrototypeWinch : Node {
        public Transform transform=new Transform();
        PrototypeTruck _truck=new PrototypeTruck();
        public T GetComponent<T>() where T:class=>_truck as T;
        public bool MotionBlocked=>false;
        public bool CanFit(bool large)=>true;
        public PrototypeCarcass Target=>_target;
        public void ResetTarget(){_target=null; _targetNetId=0;}
        PrototypeCarcass _target;
        public uint _targetNetId;
        public bool HasHookTargetId=>_targetNetId!=0;
        ulong _operationRevision;
        $advanceRevision
        public bool _reeling;
        public string _status;
        bool CanSimulate=>true;
        uint ClaimId=>8;
        void PruneCargo(){}
        bool HasCargoRoom(PrototypeCarcass body)=>true;
        $reach
        $range
        $hookBuffer
        $($winchMethods -join [Environment]::NewLine)
    }
    Transform transform=new Transform();
    bool Seated=>false; bool low=>false; bool isServer=true; bool IsAlive=>true;
    bool CarryingCrew, debugFlight=false, inField=true, GripLatched=true;
    uint netId=>9; uint DragClaimId=>9; uint truckId=>0;
    PrototypeTruck _truck=>null;
    PrototypeCarcass _draggedCarcass;
    PrototypeCarcass DraggedCarcass=>_draggedCarcass;
    bool IsDragging=>_draggedCarcass!=null;
    uint _draggedCarcassNetId;
    string _dragStatus;
    string DragStatus=>_dragStatus;
    float HookHoldProgress;
    Collider FindClosestBodyCollider(PrototypeCarcass body)=>throw new Exception("Expected limb hit");
    enum FieldAction {Use,Drag}
    string KeyName(FieldAction key)=>"["+key+"]";
    void CancelDragging(string why){_draggedCarcass=null;}
    void TickCrewCarry(){}
    void ClearCrewCarry(){CarryingCrew=false;}
    Dictionary<int,string> rows=new Dictionary<int,string>();
    void Prompt(int row,string label)=>rows.Add(row,label);
    $eye
    $dragBuffer
    $limits
    $($constants -join [Environment]::NewLine)
    $(($playerMethods -join [Environment]::NewLine).Replace('internal bool InteractionRay','private bool InteractionRay'))
    $($hudMethods -join [Environment]::NewLine)
    $tap throw new Exception("Tap drop fell through to aim"); }
    $put throw new Exception("Carry drop fell through to aim"); }
    $dropHint return null; }
    void CrewHint() { $carryHint } }

    static void Check(bool ok,string name){if(!ok) throw new Exception(name);}
    static Collider Point(float x,float y,Transform parent=null) {
        var c=new Collider();
        c.transform.parent=parent;
        c.transform.position=new Vector3(x,y);
        Physics.scene.Add(c);
        return c;
    }
    readonly List<string> mismatches=new List<string>();
    int cases;
    void Test(string name,bool manual,bool hook,bool proxy=false) {
        Physics.scene.Clear();
        var winch=new PrototypeWinch();
        var body=new PrototypeCarcass();
        var eye=Vector3.up*EyeHeight;
        // Midpoints to (3, .35) are (1.5, 1) from the eye and (1.5, .675)
        // from the hook origin. Neither blocks the horizontal exposed-limb ray.
        var limb=Point(2,1.65f,body.transform);
        limb.owner=body;
        if(name=="eye blocked" || name=="both blocked") Point(1.5f,1);
        if(name=="low blocked" || name=="both blocked") Point(1.5f,.675f);
        // Opposite visibility to the guest's raw origin (3,1.25). Its two ray
        // midpoints miss both real blockers and the shared horizontal limb hit.
        if(proxy) {
            if(manual) Point(1.5f,1.45f);
            if(hook) Point(1.5f,1.125f);
            name="guest "+name;
        }
        if(name=="self") {
            Point(.1f,1.65f,transform);
            Point(1.5f,1,transform); Point(1.5f,.675f,transform);
        }
        if(name=="target") {Point(1.5f,1,body.transform); Point(1.5f,.675f,body.transform);}
        if(name=="truck") {Point(1.5f,1,winch.transform); Point(1.5f,.675f,winch.transform);}
        if(name=="trigger") {
            Point(1,1.65f).trigger=true;
            Point(1.5f,1).trigger=true; Point(1.5f,.675f).trigger=true;
        }
        if(name=="attached rigidbody") {
            Point(1.5f,1).attachedRigidbody=body.Body;
            Point(1.5f,.675f).attachedRigidbody=body.Body;
        }
        if(name=="eye full" || name=="low full")
            for(int i=0;i<24;i++) Point(1.5f,name=="eye full"?1:.675f,transform);
        if(name=="below capacity")
            for(int i=0;i<23;i++) {Point(1.5f,1,transform); Point(1.5f,.675f,transform);}
        Check(InteractionRay(eye,new Vector3(1,0),out var hit,DragAcquireRange,-1,
            QueryTriggerInteraction.Ignore) && hit.collider==limb,name+" limb hidden");
        _draggedCarcass=null;
        string LocalHint() {
            if(!proxy) return BodyHint(hit.collider,true,winch)??"";
            var hostCenter=body.Body.worldCenterOfMass;
            isServer=false;
            body.Body.isKinematic=true;
            body.proxyCenter=hostCenter;
            body.Body.worldCenterOfMass=new Vector3(3,1.25f);
            try { return BodyHint(hit.collider,true,winch)??""; }
            finally {
                body.Body.worldCenterOfMass=hostCenter;
                body.proxyCenter=null;
                body.Body.isKinematic=false;
                isServer=true;
            }
        }
        int start=Physics.queries;
        string text=LocalHint();
        if(Physics.queries-start!=2) mismatches.Add(name+" expected one eye and one hook ray");
        HookHoldProgress=.5f;
        start=Physics.queries;
        string pending=LocalHint();
        if(pending.Contains("50%")!=hook || Physics.queries-start!=(hook?1:2))
            mismatches.Add(name+" pending hook progress or ray count | "+pending);
        HookHoldProgress=0;
        bool dragOk=TryBeginDragging(body,hit.collider);
        // The exposed limb can be reachable even when a new grip is impossible.
        // Test a free hook independently from the existing hand claim below.
        body.ResetClaim();
        _draggedCarcass=null;
        bool hookOk=winch.TryAttach(body,transform);
        Check(dragOk==manual && hookOk==hook,name+" server drag="+dragOk+" hook="+hookOk);
        Check(body.transfers==0 && (hook ? body.claims==1 && body.IsClaimedBy(8) : !body.IsAttached),
              name+" free hook ownership");
        // A prior grip can move behind cover. Preserve the same truck transform
        // because the hook ray excludes its hierarchy, even in the truck case.
        winch.ResetTarget();
        body.ResetClaim();
        Check(body.TryClaim(DragClaimId),name+" setup hand claim");
        _draggedCarcass=body;
        start=Physics.queries;
        string held=LocalHint();
        if(held.Contains("to hook")!=hook || held.Contains("Grip") || Physics.queries-start!=1)
            mismatches.Add(name+" held transfer hint or ray count | "+held);
        _draggedCarcass=null;
        Check(!winch.TryAttach(body,transform) && !winch.Target && body.IsClaimedBy(DragClaimId),
              name+" default attach took a held body");
        Check(!winch.TryAttach(body,transform,DragClaimId+1) && !winch.Target && body.IsClaimedBy(DragClaimId),
              name+" wrong hand owner");
        int beforeClaims=body.claims, beforeTransfers=body.transfers;
        bool moved=winch.TryAttach(body,transform,DragClaimId);
        Check(moved==hook && body.claims==beforeClaims &&
              (hook ? winch.Target==body && body.IsClaimedBy(8) && body.transfers==beforeTransfers+1 :
                      !winch.Target && body.IsClaimedBy(DragClaimId) && body.transfers==beforeTransfers),
              name+" hand transfer or retention");
        bool tap=text.Contains("Tap",StringComparison.OrdinalIgnoreCase);
        bool hold=text.Contains("Hold [Drag]");
        bool attach=text.Contains("s hook") || (text.Contains("to hook") && text.Contains("Hold [Use]"));
        if(tap!=manual || hold!=manual || attach!=hook)
            mismatches.Add(name+" expected manual="+manual+" hook="+hook+" | "+text);
        cases++;
    }
    public string[] Run() {
        Test("clear",true,true);
        Test("eye blocked",false,true);
        Test("low blocked",true,false);
        Test("self",true,true);
        Test("target",true,true);
        Test("trigger",true,true);
        Test("truck",false,true);
        Test("attached rigidbody",true,false);
        Test("below capacity",true,true);
        Test("eye full",false,true);
        Test("low full",true,false);
        Test("both blocked",false,false);
        Test("clear",true,true,true);
        Test("eye blocked",false,true,true);
        Test("low blocked",true,false,true);
        Test("both blocked",false,false,true);
        int before=Physics.queries;
        _draggedCarcass=new PrototypeCarcass();
        _draggedCarcassNetId=_draggedCarcass.netId;
        Check(RecoveryHint(null,true).Contains("Tap [Use] to drop"),"held drop hint");
        GripLatched=false;
        Check(RecoveryHint(null,true).Contains("Let go of [Drag] to drop"),"alternate drag release hint");
        GripLatched=true;
        CmdBodyUse(_draggedCarcassNetId,false,true,0,0);
        Check(!IsDragging,"held drop rejected");
        CarryingCrew=true;
        CrewHint();
        Check(rows[620].Contains("Tap [Use] to put down") && TryCrewUse() && !CarryingCrew,
              "crew drop rejected");
        Check(Physics.queries==before,"drop must not need an aim or center ray");
        Console.WriteLine("PASS "+cases+" server path pairs and both drop priorities");
        Console.WriteLine("PASS "+cases+" hand transfer cases including wrong-owner and default rejection");
        return mismatches.ToArray();
    }
}
"@
Add-Type -TypeDefinition $source
$differences = [BlockedRecoveryProbe]::new().Run()
if ($CheckHud) {
    if ($differences.Length) {
        $differences | Write-Output
        throw "$($differences.Length) HUD action mismatches"
    }
    Write-Output 'PASS HUD action parity'
} else {
    Write-Output "$($differences.Length) HUD differences. Use -CheckHud to enforce parity."
}
