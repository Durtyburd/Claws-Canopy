# Exercise the actual recorder with simulated callbacks in memory. No player or scene.
$ErrorActionPreference = 'Stop'
$source = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '../../Assets/Scripts/Prototype/WildlifeContactRecorder.cs')
$stubs = @'
namespace Mirror { public static class NetworkServer { public static bool active; } }
namespace UnityEngine
{
    public static class Debug { public static bool isDebugBuild = true; }
    public static class Time { public static float time; public static int frameCount; }
    public struct Vector3 { public float x,y,z; }
    public class Object
    {
        public bool destroyed;
        public static implicit operator bool(Object o) => o != null && !o.destroyed;
        public static void Destroy(Object o) => o.destroyed = true;
    }
    public class GameObject
    {
        public int layer;
        private System.Collections.Generic.Dictionary<Type, Component> items =
            new System.Collections.Generic.Dictionary<Type, Component>();
        public T AddComponent<T>() where T:Component,new()
        {
            var o = new T { gameObject=this };
            items.Add(typeof(T), o);
            return o;
        }
        public T Get<T>() where T:Component => items.TryGetValue(typeof(T), out var o) ? (T)o : null;
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public T GetComponent<T>() where T:Component => gameObject.Get<T>();
    }
    public class MonoBehaviour : Component { public bool enabled=true; }
    public class Transform : Object { public string name; public Transform parent; public Vector3 position; }
    public enum CollisionFlags { None=0, Sides=1, Below=4 }
    public static class Mathf { public static float Sqrt(float f) => (float)Math.Sqrt(f); }
    public class CharacterController : Component
    {
        public Transform transform = new Transform();
        public Action during;
        public int calls, lookups;
        public Vector3 request;
        public new T GetComponent<T>() where T:Component { lookups++; return base.GetComponent<T>(); }
        public CollisionFlags Move(Vector3 v)
        {
            calls++;
            request=v;
            during?.Invoke();
            transform.position.x+=.125f;
            return CollisionFlags.Sides | CollisionFlags.Below;
        }
    }
    public class Collider : Component
    {
        public Transform transform;
        public GameObject root;
        public int id;
        public int GetInstanceID() => id;
        public T GetComponentInParent<T>() where T:Component => root?.Get<T>();
    }
    public class ControllerColliderHit
    {
        public Collider collider;
        public CharacterController controller;
        public Vector3 point, normal, moveDirection;
        public float moveLength;
    }
}
namespace ClawCanopy.Prototype
{
    public static class Wildlife { public static int NightSeed = -123; }
    public static class PrototypePlayer { public static bool DevelopmentCheatsEnabled = true; }
    public class PrototypeHuntTarget : Component { public bool isServer=true, IsDead; public uint netId; }

    public static class ContactChecks
    {
        private static PrototypeHuntTarget Animal(uint id)
        {
            var obj = new GameObject();
            obj.AddComponent<CharacterController>();
            var target = obj.AddComponent<PrototypeHuntTarget>();
            target.netId = id;
            return target;
        }

        private static void Moves(string path)
        {
            var a=Animal(18);
            var b=Animal(22);
            var motor=a.GetComponent<CharacterController>();
            var request=new Vector3 { x=.25f, y=-.1f };
            var heading=new Vector3 { z=1 };
            WildlifeContactRecorder.Move(motor,request,null);
            if (motor.lookups!=0 || motor.calls!=1) throw new Exception("Dormant path");
            Time.time=200;
            using (var session=WildlifeContactRecorder.Attach(new[]{a,b},path,200,true))
            {
                var send=(Action<ControllerColliderHit>)Delegate.CreateDelegate(
                    typeof(Action<ControllerColliderHit>),a.GetComponent<WildlifeContactRecorder>(),"OnControllerColliderHit");
                var hit=new ControllerColliderHit {controller=motor,collider=new Collider {
                    gameObject=new GameObject(),transform=new Transform {name="rock"},root=b.gameObject }};
                Time.time=200.25f;
                Time.frameCount=42;
                motor.during=()=>{
                    hit.collider.id=1; hit.normal=new Vector3{x=-.6f,z=.8f}; send(hit);
                    hit.collider.id=2; hit.normal=new Vector3{x=-1}; send(hit);
                    hit.collider.id=3; hit.normal=new Vector3{x=-.5f,y=.8f}; send(hit);
                };
                var flags=WildlifeContactRecorder.Move(motor,request,heading);
                if ((int)flags!=5 || !motor.request.Equals(request) || motor.calls!=2)
                    throw new Exception("Move changed");
                motor.during=()=>{hit.collider.id=4; hit.normal=new Vector3{x=-1}; send(hit);};
                WildlifeContactRecorder.Move(motor,new Vector3{x=2},null);
                motor.during=null;
                WildlifeContactRecorder.Move(motor,new Vector3{x=3},null);
                send(hit);
                session.Flush();
                Time.time=201;
                session.Flush();
                motor.during=()=>{send(hit);throw new InvalidOperationException();};
                try { WildlifeContactRecorder.Move(motor,request,heading); throw new Exception("Swallowed exception"); }
                catch (InvalidOperationException) { }
                send(hit);
                motor.during=null;
                WildlifeContactRecorder.Move(motor,new Vector3{y=-1},null);
                WildlifeContactRecorder.Move(motor,request,null);
                Time.time=201.5f;
            }
            int before=motor.lookups;
            WildlifeContactRecorder.Move(motor,request,null);
            if (motor.lookups!=before) throw new Exception("Still tracing after disposal");
        }

        public static void Run(string path)
        {
            Time.time = 100;
            var a = Animal(22);
            var b = Animal(17);
            var roster = new[] { a, b };
            if (WildlifeContactRecorder.Attach(roster,path,100) != null || Directory.GetFiles(path).Length != 0)
                throw new Exception("Inactive host produced output");
            NetworkServer.active = true;
            var session = WildlifeContactRecorder.Attach(roster,path,100);
            var probe = a.GetComponent<WildlifeContactRecorder>();
            var callback = (Action<ControllerColliderHit>)Delegate.CreateDelegate(
                typeof(Action<ControllerColliderHit>), probe, "OnControllerColliderHit");
            var hit = new ControllerColliderHit {
                controller = a.GetComponent<CharacterController>(),
                collider = new Collider { id=-42, root=b.gameObject, gameObject=new GameObject(),
                    transform=new Transform { name="Jaw,\"end\"", parent=new Transform {name="Root"} } },
                normal=new Vector3 {y=1}, moveDirection=new Vector3 {z=-1}, moveLength=.09f
            };
            Time.time=100.25f;
            callback(hit);
            Time.time=100.5f;
            hit.point.x=7;
            callback(hit);
            session.Flush(); // too early, both events must remain in the same group
            hit.normal=new Vector3 {x=1};
            callback(hit);
            hit.collider.root=null;
            for(int i=0;i<9;i++) { hit.collider.id=i+1; callback(hit); }
            Time.time=101;
            session.Flush();
            Time.time=101.125f;
            hit.collider.id=50;
            callback(hit);
            session.Dispose();
            session.Dispose();
            if (!probe.destroyed || probe.enabled || !b.GetComponent<WildlifeContactRecorder>().destroyed)
                throw new Exception("Probe not detached");
            callback(hit); // stale callback after disposal
            if (File.Exists(Path.Combine(path,"night-moves.csv"))) throw new Exception("Moves enabled by default");
            Moves(Directory.CreateDirectory(Path.Combine(path,"moves")).FullName);
            string stress=Directory.CreateDirectory(Path.Combine(path,"stress")).FullName;
            var target=Animal(28);
            using (var load=WildlifeContactRecorder.Attach(new[]{target},stress,Time.time,true))
            {
                hit.controller=target.GetComponent<CharacterController>();
                hit.collider.transform.name=new string('x',300);
                var send=(Action<ControllerColliderHit>)Delegate.CreateDelegate(
                    typeof(Action<ControllerColliderHit>),target.GetComponent<WildlifeContactRecorder>(),"OnControllerColliderHit");
                for (int i=0;i<9000;i++) {
                    Time.time+=1;
                    send(hit);
                    WildlifeContactRecorder.Move(hit.controller,new Vector3{z=1},null);
                    load.Flush();
                }
            }
        }
    }
}
'@
$code = "#define UNITY_STANDALONE_WIN`n#define DEVELOPMENT_BUILD`n" + $source + "`n" + $stubs
Add-Type -TypeDefinition $code -Language CSharp
$folder = [IO.Directory]::CreateTempSubdirectory('wildlife-contact-check-').FullName
try {
    [ClawCanopy.Prototype.ContactChecks]::Run($folder)
    $samples = @(Import-Csv -LiteralPath (Join-Path $folder 'night-contacts.csv'))
    $summary = @(Import-Csv -LiteralPath (Join-Path $folder 'night-contacts-summary.csv'))
    if ($samples.Count -ne 9 -or $summary.Count -ne 2) { throw 'Wrong number of samples or actors' }
    $row = $samples[0]
    if ($row.id -ne '22' -or $row.otherId -ne '17' -or $row.colliderId -ne '-42' -or
        $row.path -ne 'Root/Jaw,"end"' -or $row.hits -ne '2' -or $row.firstSeconds -ne '0.2500' -or
        $row.lastSeconds -ne '0.5000' -or $row.pointX -ne '7.0000' -or $row.normalY -ne '1.0000' -or
        $row.moveZ -ne '-1.0000' -or $row.moveLength -ne '0.0900') { throw 'Incorrect callback fields' }
    if ($samples[1].normalX -ne '1.0000' -or $samples[8].otherId -or $samples[8].colliderId -ne '50') {
        throw 'Normal grouping, unidentified collider or final flush failed'
    }
    if ($summary[0].observedHits -ne '13' -or $summary[0].writtenHits -ne '10' -or
        $summary[0].groupDrops -ne '3' -or $summary[1].observedHits -ne '0' -or
        ($samples | Where-Object id -eq '17')) { throw 'Drop accounting or empty actor failed' }
    $budget = Import-Csv -LiteralPath (Join-Path $folder 'stress/night-contacts-summary.csv')
    $actual = (Get-Item -LiteralPath (Join-Path $folder 'stress/night-contacts.csv')).Length
    if ([int]$budget.bytes -gt 2MB -or $actual -gt (2MB + 256) -or [int]$budget.byteDrops -le 0 -or
        ([int]$budget.writtenHits + [int]$budget.byteDrops) -ne 9000) { throw 'Output budget failed' }
    $trace = Join-Path $folder 'moves/night-moves.csv'
    $rows = @(Import-Csv -LiteralPath $trace)
    foreach ($line in Get-Content -LiteralPath $trace) {
        if ($line.Split(',').Length -ne 37) { throw 'Move column mismatch' }
    }
    $m = $rows[0]
    if ($rows.Count -ne 4 -or $m.id -ne '18' -or $m.calls -ne '3' -or $m.horizontalCalls -ne '3' -or
        $m.hits -ne '4' -or $m.lateralCalls -ne '2' -or $m.opposingCalls -ne '2' -or $m.selectedHits -ne '3' -or
        $m.selection -ne 'minDotXZ' -or $m.colliderId -ne '2' -or $m.otherId -ne '22' -or
        $m.dotXZ -ne '-1.000000' -or $m.normalX -ne '-1.000000' -or $m.flags -ne '5' -or
        $m.headingZ -ne '1.000000' -or $m.requestX -ne '0.25000000' -or $m.beforeX -ne '0.12500000' -or
        $m.afterX -ne '0.25000000' -or $m.deltaX -ne '0.12500000' -or $m.seconds -ne '0.250000' -or
        $m.frame -ne '42') { throw 'Incorrect same-Move sample or counters' }
    $m = $rows[2]
    if ($rows[1].selection -ne 'none' -or $rows[1].frame -or $m.selection -ne 'maxRequestXZ' -or
        $m.calls -ne '2' -or $m.horizontalCalls -ne '1' -or $m.errors -ne '1' -or $m.hits -ne '0' -or
        $m.colliderId -or $m.headingZ -or $m.requestX -ne '0.25000000' -or $m.toSeconds -ne '1.500000') {
        throw 'Move scope cleanup, empty interval or fallback failed'
    }
    $stress = @(Import-Csv -LiteralPath (Join-Path $folder 'stress/night-moves.csv'))
    if ($stress.Count -ne 1501 -or $stress[-1].overflow -ne 'True' -or $stress[-1].calls -ne '7500') {
        throw 'Move budget or tail accounting failed'
    }
    Write-Output 'PASS simulated contacts and same-Move scope, selection, throttle, detach, final flush and budgets'
}
finally {
    foreach ($name in 'night-contacts.csv','night-contacts-summary.csv','moves/night-contacts.csv','moves/night-contacts-summary.csv','moves/night-moves.csv','moves','stress/night-contacts.csv','stress/night-contacts-summary.csv','stress/night-moves.csv','stress') {
        $item = Join-Path $folder $name
        if (Test-Path -LiteralPath $item) { Remove-Item -LiteralPath $item }
    }
    Remove-Item -LiteralPath $folder
}
