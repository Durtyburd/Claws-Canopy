"""Run the actual guest center selection offline, independently of the hook mocks."""
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest

if __package__:
    from .test_controls import ROOT, block, read
else:
    from test_controls import ROOT, block, read


def center_source():
    source = read("PrototypeCarcass.cs")
    hull = read("PrototypeCorpseHull.cs")
    return HARNESS.replace("// MEMBERS", "\n".join((
        block(source, "internal Vector3 RecoveryCenter"),
        block(source, "public override void OnStartClient()"),
        block(source, "internal void CacheRecoveryCenter()"),
    ))).replace("// HULL", "\n".join((
        block(hull, "public void Activate()"),
        block(hull, "private void SetEnabled("),
    )))


HARNESS = r"""
using System;

record struct Vector3(float x, float y, float z);
class Rigidbody
{
    public bool isKinematic;
    public Vector3 worldCenterOfMass = new(1,2,3);
    public void ResetCenterOfMass() {}
    public void ResetInertiaTensor() {}
}
class Transform
{
    public float shift = 10;
    // Nonidentity scale, quarter turn and translation.
    public Vector3 TransformPoint(Vector3 p) => new(shift + 2*p.z, 20 + 3*p.y, 30 - 2*p.x);
}
class Collider
{
    public Rigidbody attachedRigidbody;
    public bool enabled=true, activeInHierarchy=true, isTrigger, destroyed;
    public Collider gameObject => this;
    public Transform transform = new();
    public static implicit operator bool(Collider c) => c != null && !c.destroyed;
}
class CharacterController : Collider {}
class CapsuleCollider : Collider { public Vector3 center = new(2,3,4); }
class NetworkBehaviour { public virtual void OnStartClient() {} }

class PrototypeCorpseHull
{
    public Collider[] corpseColliders;
    public PrototypeCarcass cargo;
    public Rigidbody _body;
    bool _active;
    T GetComponent<T>() where T:class => cargo as T ?? _body as T;
    bool TryGetComponent<T>(out T value) where T:class => (value=GetComponent<T>())!=null;
    // HULL
}

class PrototypeCarcass : NetworkBehaviour
{
    bool isClient=true, isServer;
    readonly Rigidbody Body=new();
    Collider[] shapes;
    CapsuleCollider _remoteRootCapsule;
    T[] GetComponentsInChildren<T>(bool includeInactive=false) =>
        (T[])(object)(includeInactive ? shapes : Array.FindAll(shapes, c=>c.activeInHierarchy));

    // MEMBERS

    void Check(Vector3 expected, string label)
    {
        var actual=RecoveryCenter;
        if (actual!=expected) throw new Exception($"{label}: expected {expected}, got {actual}");
    }
    void Connect(params Collider[] group)
    {
        shapes=group;
        OnStartClient();
        if (isClient && !isServer && !Body.isKinematic) throw new Exception("guest not kinematic");
        Check(Body.worldCenterOfMass,"no discovery during OnStartClient");
    }
    void Start(params Collider[] group)
    {
        Connect(group);
        CacheRecoveryCenter();
    }
    CapsuleCollider Capsule() => new() { attachedRigidbody=Body };

    void Run(string scenario)
    {
        var c=Capsule();
        var child=new Rigidbody();
        var box=new Collider { attachedRigidbody=Body };
        var controller=new CharacterController { attachedRigidbody=Body };
        Vector3 transformed=new(18,29,26);
        switch (scenario)
        {
            case "guest":
                Start(controller, new CapsuleCollider { attachedRigidbody=child }, c,
                      new Collider { attachedRigidbody=child }, new Collider { attachedRigidbody=Body, isTrigger=true });
                Check(transformed,"single root capsule");
                c.transform.shift=13;
                Check(new(21,29,26),"live transform");
                if (child.isKinematic) throw new Exception("child body changed");
                break;
            case "placeholder":
                // Dinosaur placeholder remains disabled but can still report the root body.
                var placeholder=Capsule();
                placeholder.enabled=false;
                placeholder.center=new(9,9,9);
                c.enabled=false;
                var limb=new CapsuleCollider { enabled=false, attachedRigidbody=child };
                Connect(placeholder,controller,limb,c);
                var hull=new PrototypeCorpseHull { cargo=this, _body=Body, corpseColliders=new Collider[]{limb,c} };
                hull.Activate();
                if (!limb.enabled || !c.enabled || placeholder.enabled) throw new Exception("wrong active hull");
                Check(transformed,"Root_M after hull activation");
                break;
            case "reclassify":
                var other=Capsule();
                other.enabled=false;
                Start(c,other);
                Check(transformed,"single active");
                other.enabled=true;
                CacheRecoveryCenter();
                Check(Body.worldCenterOfMass,"became compound");
                c.enabled=false;
                other.center=new(1,1,1);
                CacheRecoveryCenter();
                Check(new(12,23,28),"replacement active");
                other.attachedRigidbody=child;
                CacheRecoveryCenter();
                other.attachedRigidbody=Body;
                Check(Body.worldCenterOfMass,"no eligible shapes cleared cache");
                break;
            case "disabled":
                c.enabled=false;
                c.attachedRigidbody=null;
                Start(c);
                Check(Body.worldCenterOfMass,"disabled at startup");
                c.attachedRigidbody=Body;
                Check(Body.worldCenterOfMass,"disabled with attachment");
                c.enabled=true;
                Check(Body.worldCenterOfMass,"requires activation scan");
                CacheRecoveryCenter();
                Check(transformed,"enabled after death");
                break;
            case "inactive":
                c.activeInHierarchy=false;
                Start(c);
                Check(Body.worldCenterOfMass,"inactive");
                c.activeInHierarchy=true;
                Check(Body.worldCenterOfMass,"inactive ignored at scan");
                CacheRecoveryCenter();
                Check(transformed,"reactivated then rescanned");
                break;
            case "trigger":
                c.isTrigger=true;
                Start(c);
                c.isTrigger=false;
                Check(Body.worldCenterOfMass,"ignored trigger never cached");
                Start(c);
                Check(transformed,"rescanned solid");
                c.isTrigger=true;
                Check(Body.worldCenterOfMass,"became trigger");
                break;
            case "compound":
                Start(c, Capsule());
                Check(Body.worldCenterOfMass,"two capsules");
                Start(c, box);
                Check(Body.worldCenterOfMass,"capsule then box");
                Start(box, c);
                Check(Body.worldCenterOfMass,"box then capsule");
                box.activeInHierarchy=false;
                Start(c, box);
                Check(transformed,"inactive second collider");
                break;
            case "attachment":
                Start(c);
                Check(transformed,"before loss");
                c.attachedRigidbody=null;
                Check(Body.worldCenterOfMass,"lost attachment");
                c.attachedRigidbody=child;
                Check(Body.worldCenterOfMass,"wrong body");
                c.attachedRigidbody=Body;
                Check(transformed,"restored");
                c.destroyed=true;
                Check(Body.worldCenterOfMass,"destroyed");
                break;
            case "restart":
                Start(c);
                Check(transformed,"first startup");
                Connect(controller);
                Check(Body.worldCenterOfMass,"stale cache after empty restart");
                Start(box);
                Check(Body.worldCenterOfMass,"noncapsule");
                var replacement=Capsule();
                replacement.center=new(1,1,1);
                Start(replacement);
                Check(new(12,23,28),"replacement capsule");
                break;
            case "host":
                isServer=true;
                Start(c);
                if (Body.isKinematic) throw new Exception("host made kinematic");
                Check(Body.worldCenterOfMass,"host");
                isServer=false;
                Start(c);
                Check(transformed,"guest");
                isServer=true;
                Check(Body.worldCenterOfMass,"authority with cached capsule");
                break;
            case "offline":
                isClient=false;
                shapes=new Collider[]{c};
                CacheRecoveryCenter();
                Check(Body.worldCenterOfMass,"offline");
                isClient=true;
                Start(c);
                Check(transformed,"connected");
                isClient=false;
                Body.worldCenterOfMass=new(7,8,9);
                Check(new(7,8,9),"disconnected with cached capsule");
                break;
            default: throw new Exception(scenario);
        }
    }
    static int Main(string[] args)
    {
        try { new PrototypeCarcass().Run(args[0]); return 0; }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
"""


class RecoveryCenterTests(unittest.TestCase):
    def test_recovery_center(self):
        version = (ROOT / "ProjectSettings/ProjectVersion.txt").read_text().split()[1]
        data = Path(os.getenv("UNITY_DATA", f"C:/Program Files/Unity/Hub/Editor/{version}/Editor/Data"))
        runtime = data / "NetCoreRuntime"
        roslyn = data / "DotNetSdkRoslyn"
        libs, = (runtime / "shared/Microsoft.NETCore.App").iterdir()
        dotnet = runtime / "dotnet.exe"
        with tempfile.TemporaryDirectory() as cwd:
            Path(cwd, "Center.cs").write_text(center_source(), encoding="utf-8")
            shutil.copy(roslyn / "csc.runtimeconfig.json", Path(cwd, "Center.runtimeconfig.json"))
            subprocess.run([dotnet, roslyn / "csc.dll", "/nologo", "/out:Center.dll",
                            *(f"/r:{libs / (name + '.dll')}" for name in
                              ("System.Private.CoreLib", "System.Runtime", "System.Console")),
                            "Center.cs"], cwd=cwd, check=True)
            for case in ("guest", "placeholder", "reclassify", "disabled", "inactive", "trigger", "compound", "attachment",
                         "restart", "host", "offline"):
                with self.subTest(case=case):
                    subprocess.run([dotnet, "Center.dll", case], cwd=cwd, check=True)
