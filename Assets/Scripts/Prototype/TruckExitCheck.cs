#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>Run a Windows graphics development player alone with -csdev -cs-truck-exit-check.
    /// Leave controls idle. Uses the scene truck and host controller, no host slot or remote peers.
    /// Read TruckExitChecks/result.json beside the executable with Tools/Controls/verify_truck_exit.py.
    /// Exit code zero means the observations completed. A hazardous exit is still a valid observation.</summary>
    public sealed class TruckExitCheck : MonoBehaviour
    {
        const string Flag="-cs-truck-exit-check";
        const float Deck=150f;
        [Serializable] sealed class Report
        {
            public int schema=2;
            public string run=DateTime.UtcNow.ToString("O"), detail="running";
            public bool complete, solo, slotless, listening;
            public float deck=Deck, step;
            public List<Trial> trials=new();
        }
        [Serializable] sealed class Trial
        {
            public string floor,scenario;
            public int roll, boxes, wheels;
            public bool obstruction, probeBlocked;
            public float boxSupport,wheelSupport;
            public Vector3 root,exit,localExit,probeBottom,probeTop;
            public Vector3 obstructionMin,obstructionMax;
            public Quaternion rotation;
            public float probeRadius=.28f;
            public string[] probeHits;
            public Pose candidate,driver,landing;
            public List<Pose> samples=new();
        }
        [Serializable] sealed class Pose
        {
            public int tick;
            public float time,radius,height,skin,deckGap;
            public bool attached,driven,enabled,grounded,alive,belowHit,deckHit;
            public Vector3 feet,localFeet,bottom,top,deckPoint,belowPoint;
            public Quaternion rotation;
            public string below;
            public string[] overlap;
        }
        readonly Report _report=new();
        PrototypeSessionManager _manager;
        PrototypePlayer _player;
        PrototypeTruck _truck;
        CharacterController _controller;
        Collider _floor;
        Mesh _mesh;
        GameObject _block;
        string _path;
        float _deadline;
        bool _finished;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void StartRequested()
        {
            var args=Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || Application.isBatchMode || !args.Contains("-csdev") || !args.Contains(Flag)) return;
            if (args.Any(a=>a.StartsWith("-cs-",StringComparison.OrdinalIgnoreCase) && a!=Flag))
            {
                Debug.LogError("Run the truck exit check without other fixtures.");
                return;
            }
            Application.runInBackground=true;
            var check=new GameObject("Truck exit capture").AddComponent<TruckExitCheck>();
            check._deadline=Time.realtimeSinceStartup+90;
            check.StartCoroutine(check.Guard(check.Run()));
        }

        static void Require(bool condition,string why)
        {
            if (!condition) throw new InvalidOperationException(why);
        }

        IEnumerator Guard(IEnumerator work)
        {
            while (!_finished)
            {
                object step;
                try
                {
                    if (!work.MoveNext()) break;
                    step=work.Current;
                }
                catch (Exception e) { Finish(false,e.ToString()); yield break; }
                yield return step;
            }
            Finish(true,"Captured sixteen exits. Review outcomes separately.");
        }

        void Update()
        {
            if (!_finished && Time.realtimeSinceStartup>_deadline) Finish(false,"Timeout");
        }
        void OnDisable() { if (!_finished) Finish(false,"Capture disabled"); }
        void Write() => File.WriteAllText(_path,JsonUtility.ToJson(_report,true));
        void Finish(bool valid,string reason)
        {
            if (_finished) return;
            _finished=true;
            _report.complete=valid;
            _report.detail=reason;
            try { if (_path!=null) Write(); }
            catch (Exception e) { valid=false; Debug.LogError(e); }
            if (!valid) Debug.LogError(reason);
            if (_floor) Destroy(_floor.gameObject);
            if (_block) Destroy(_block);
            if (_mesh) Destroy(_mesh);
            Application.Quit(valid ? 0 : 1);
        }

        void CheckHost()
        {
            _report.solo=NetworkServer.active && NetworkClient.ready && NetworkServer.connections.Count==1 &&
                _player && _player.isServer && _player.isLocalPlayer && PrototypePlayer.Active.Count==1;
            _report.slotless=_manager && _manager.ExitCheckSlotless;
            _report.listening=NetworkServer.listen;
            Require(_report.solo && _report.slotless && !_report.listening,"Expected isolated slotless host");
            Require(_player.ExitCheckIdle && Application.runInBackground,"Unexpected input or inactive host");
        }

        void MakeFloor(bool solid)
        {
            if (_floor) { _floor.enabled=false; Destroy(_floor.gameObject); }
            var go=new GameObject(solid ? "Solid deck" : "Thin deck");
            go.transform.position=Vector3.up*Deck;
            if (solid)
            {
                var box=go.AddComponent<BoxCollider>();
                box.size=new Vector3(32,6,32);
                box.center=Vector3.down*3;
                _floor=box;
            }
            else
            {
                _mesh=new Mesh { name="Exit test upward plane" };
                _mesh.vertices=new[] { new Vector3(-16,0,-16),new Vector3(-16,0,16),
                    new Vector3(16,0,16),new Vector3(16,0,-16) };
                _mesh.triangles=new[]{0,1,2,0,2,3};
                _mesh.RecalculateBounds();
                var plane=go.AddComponent<MeshCollider>();
                plane.sharedMesh=_mesh;
                _floor=plane;
            }
        }

        void Stage(Trial t)
        {
            _block.SetActive(false);
            // The deck normally starts at x=-16. For the ledge case its
            // edge at -2.8 still supports the truck but misses the driver.
            _floor.transform.position=new Vector3(t.scenario=="ledge" ? 13.2f : 0,Deck,0);
            var body=_truck.Body;
            var rotation=Quaternion.Euler(0,0,t.roll);
            body.transform.SetPositionAndRotation(Vector3.up*(Deck+6),rotation);
            Physics.SyncTransforms();
            // At quarter turns the world AABB minimum is the real support
            // height for the authored boxes and spherical wheel proxies.
            t.boxSupport=t.wheelSupport=float.NegativeInfinity;
            foreach (var col in _truck.GetComponentsInChildren<Collider>())
            {
                if (!col.enabled || col.isTrigger || col.attachedRigidbody!=body) continue;
                float drop=body.position.y-col.bounds.min.y;
                if (col is SphereCollider) { t.wheels++; t.wheelSupport=Mathf.Max(t.wheelSupport,drop); }
                else if (col is BoxCollider) { t.boxes++; t.boxSupport=Mathf.Max(t.boxSupport,drop); }
                else throw new InvalidOperationException("Unmeasured truck collider "+col.name);
            }
            Require(t.wheels>0 && t.boxes>0,"Missing hull or wheel proxies");
            body.transform.position=Vector3.up*(Deck+Mathf.Max(t.boxSupport,t.wheelSupport));
            Physics.SyncTransforms();
            t.root=body.position;
            t.rotation=body.rotation;
            t.exit=_truck.ExitPoint.position;
            t.localExit=_truck.transform.InverseTransformPoint(t.exit);
            if (t.obstruction)
            {
                bool ceiling=t.scenario=="ceiling";
                _block.GetComponent<BoxCollider>().size=new Vector3(1.4f,ceiling ? .2f : 2,1.4f);
                _block.transform.position=t.roll==0 ? t.exit+Vector3.up*.9f :
                    Landing(t)+Vector3.up*(ceiling ? 1.75f : .9f);
                _block.SetActive(true);
            }
            _player.StageExitDriver(_truck);
            Physics.SyncTransforms();
            if (t.obstruction)
            {
                var bounds=_block.GetComponent<BoxCollider>().bounds;
                t.obstructionMin=bounds.min;
                t.obstructionMax=bounds.max;
            }
        }

        // All fixture rotations are pure roll with zero yaw. Derive the
        // proposed standing point independently of the method under test.
        static Vector3 Landing(Trial t) => new Vector3(t.root.x+t.localExit.x,Deck+.10f,t.root.z+t.localExit.z);

        string[] Occupants(Vector3 a,Vector3 b,float r) =>
            Physics.OverlapCapsule(a,b,r,~0,QueryTriggerInteraction.Ignore)
                .Where(c=>!c.transform.IsChildOf(_player.transform))
                .Select(c=>c.name+"#"+c.GetInstanceID()).OrderBy(s=>s).ToArray();

        Pose Observe(int tick,Vector3 feet)
        {
            var c=_controller;
            var p=new Pose { tick=tick,time=Time.fixedTime,feet=feet,rotation=c.transform.rotation,
                localFeet=_truck.transform.InverseTransformPoint(feet),enabled=c.enabled,
                grounded=c.enabled && c.isGrounded,alive=_player.IsAlive,attached=_player.ExitCheckAttached,
                driven=_truck.IsDriven,radius=c.radius,height=c.height,skin=c.skinWidth };
            var center=feet+c.transform.TransformVector(c.center);
            var axis=c.transform.up*Mathf.Max(0,c.height*.5f-c.radius);
            p.bottom=center-axis;
            p.top=center+axis;
            p.overlap=Occupants(p.bottom,p.top,c.radius);
            // Ray from above the known deck also finds the floor when the
            // candidate is entirely below a one-sided mesh.
            p.deckHit=_floor.Raycast(new Ray(new Vector3(feet.x,Deck+12,feet.z),Vector3.down),
                out var surface,24);
            if (p.deckHit) p.deckPoint=surface.point;
            p.deckGap=feet.y-Deck;
            foreach (var hit in Physics.RaycastAll(feet+Vector3.up*.1f,Vector3.down,12,~0,
                         QueryTriggerInteraction.Ignore).OrderBy(h=>h.distance))
            {
                if (hit.collider.transform.IsChildOf(_player.transform)) continue;
                p.belowHit=true;
                p.below=hit.collider.name;
                p.belowPoint=hit.point;
                break;
            }
            return p;
        }

        IEnumerator Run()
        {
            var folder=Path.Combine(Directory.GetParent(Application.dataPath).FullName,"TruckExitChecks");
            Directory.CreateDirectory(folder);
            _path=Path.Combine(folder,"result.json");
            Write();
            yield return null;
            _manager=FindAnyObjectByType<PrototypeSessionManager>();
            Require(_manager && _manager.mode==NetworkManagerMode.Offline && _manager.ExitCheckSlotless &&
                !NetworkServer.active && !NetworkClient.active,"Expected offline lobby");
            NetworkServer.listen=false;
            _manager.StartHost();
            while (!NetworkClient.ready || !NetworkClient.localPlayer) yield return null;
            _player=NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            _controller=_player.GetComponent<CharacterController>();
            _truck=FindObjectsByType<PrototypeTruck>(FindObjectsSortMode.None).Single();
            yield return new WaitForFixedUpdate();
            CheckHost();
            Require(_player.InShip && _truck.isServer && !_truck.IsDriven &&
                _controller.transform.lossyScale==Vector3.one,"Unexpected initial pose or controller scale");
            Require(!Physics.CheckBox(Vector3.up*Deck,new Vector3(16,12,16),Quaternion.identity,~0,
                QueryTriggerInteraction.Ignore),"Elevated test area occupied");
            _report.step=Time.fixedDeltaTime;
            _truck.Body.interpolation=RigidbodyInterpolation.None;
            _truck.Body.isKinematic=true;
            _block=new GameObject("Exit obstruction");
            _block.AddComponent<BoxCollider>().size=new Vector3(1.4f,2,1.4f);
            var wait=new WaitForFixedUpdate();
            foreach (bool solid in new[]{false,true})
            {
                MakeFloor(solid);
                foreach (var setup in new[]{(0,"clear"),(90,"clear"),(-90,"clear"),(180,"clear"),
                             (0,"blocked"),(90,"blocked"),(90,"ceiling"),(90,"ledge")})
                {
                    var t=new Trial { floor=solid ? "solid" : "mesh",roll=setup.Item1,scenario=setup.Item2,
                        obstruction=setup.Item2=="blocked" || setup.Item2=="ceiling" };
                    Stage(t);
                    yield return wait;
                    CheckHost();
                    Require(_truck.IsDriven && _player.ExitCheckAttached && !_controller.enabled,"Driver staging failed");
                    t.driver=Observe(-1,_player.transform.position);
                    t.candidate=Observe(-1,t.exit);
                    t.landing=Observe(-1,Landing(t));
                    // Retain the original rotated probe for comparison only.
                    t.probeBottom=t.exit+Vector3.up*.35f;
                    t.probeTop=t.exit+Vector3.up*1.4f;
                    t.probeHits=Occupants(t.probeBottom,t.probeTop,t.probeRadius);
                    t.probeBlocked=Physics.CheckCapsule(t.probeBottom,t.probeTop,t.probeRadius,~0,QueryTriggerInteraction.Ignore);
                    _player.AttemptTruckExit();
                    Physics.SyncTransforms();
                    for (int tick=0;tick<=25;tick++)
                    {
                        if (tick!=0) yield return wait;
                        CheckHost();
                        Require(_truck.Body.isKinematic && Vector3.Distance(_truck.Body.position,t.root)<.001f &&
                            Quaternion.Angle(_truck.Body.rotation,t.rotation)<.1f,"Truck moved");
                        if (tick==0 || tick==1 || tick==5 || tick==25)
                            t.samples.Add(Observe(tick,_player.transform.position));
                    }
                    _report.trials.Add(t);
                    Write();
                }
            }
        }
    }

    public sealed partial class PrototypeSessionManager
    {
        internal bool ExitCheckSlotless => _slotLock==null && _slot==0 && _campPath==null;
    }

    public sealed partial class PrototypePlayer
    {
        internal bool ExitCheckAttached => _truck && truckId==_truck.netId;
        internal bool ExitCheckIdle => IsAlive && !Seated && !low && !debugFlight && !_jumpRequested &&
            !IsDragging && !CarryingCrew && !_holdingScreen && !_reel && _move.sqrMagnitude==0;
        internal void StageExitDriver(PrototypeTruck truck)
        {
            _controller.enabled=false;
            _truck=truck;
            truckId=truck.netId;
            truck.SetDriven(true);
            transform.position=truck.Seat.position;
            _vertical=0;
            _impact=Vector3.zero;
        }
        internal void AttemptTruckExit() => LeaveTruck();
    }
}
#endif
