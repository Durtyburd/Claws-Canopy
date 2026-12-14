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
    public class Transform : Object { public string name; public Transform parent; }
    public class CharacterController : Component { }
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
            string stress=Directory.CreateDirectory(Path.Combine(path,"stress")).FullName;
            var target=Animal(28);
            using (var load=WildlifeContactRecorder.Attach(new[]{target},stress,101))
            {
                hit.controller=target.GetComponent<CharacterController>();
                hit.collider.transform.name=new string('x',300);
                var send=(Action<ControllerColliderHit>)Delegate.CreateDelegate(
                    typeof(Action<ControllerColliderHit>),target.GetComponent<WildlifeContactRecorder>(),"OnControllerColliderHit");
                for (int i=0;i<9000;i++) { Time.time+=1; send(hit); load.Flush(); }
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
    Write-Output 'PASS simulated contact recording, throttle, actor isolation, final flush, detach and byte budget'
}
finally {
    foreach ($name in 'night-contacts.csv','night-contacts-summary.csv','stress/night-contacts.csv','stress/night-contacts-summary.csv','stress') {
        $item = Join-Path $folder $name
        if (Test-Path -LiteralPath $item) { Remove-Item -LiteralPath $item }
    }
    Remove-Item -LiteralPath $folder
}
