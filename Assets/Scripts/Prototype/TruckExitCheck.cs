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
    /// Alternatively use -csdev -cs-truck-exit-terrain-check in the logging forest and read
    /// TruckExitTerrainChecks/result.json with Tools/Controls/verify_truck_exit_terrain.py.
    /// Exit code zero means the observations completed. A hazardous exit is still a valid observation.</summary>
    [DefaultExecutionOrder(-200)] // Apply the terrain-only brake before the truck and driver physics ticks.
    public sealed class TruckExitCheck : MonoBehaviour
    {
        const string Flag="-cs-truck-exit-check";
        const string TerrainFlag="-cs-truck-exit-terrain-check";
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
            bool terrain=args.Contains(TerrainFlag);
            if (!Debug.isDebugBuild || Application.isBatchMode || !args.Contains("-csdev") ||
                (!terrain && !args.Contains(Flag))) return;
            if (args.Any(a=>a.StartsWith("-cs-",StringComparison.OrdinalIgnoreCase) && a!=(terrain ? TerrainFlag : Flag)))
            {
                Debug.LogError("Run the truck exit check without other fixtures.");
                return;
            }
            Application.runInBackground=true;
            var check=new GameObject("Truck exit capture").AddComponent<TruckExitCheck>();
            if (terrain) check._terrain=new TerrainReport();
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
            Finish(true,_terrain==null ? "Captured sixteen exits. Review outcomes separately." :
                "Captured seven dynamic terrain attempts. Inspect support and drift separately.");
        }

        void Update()
        {
            if (!_finished && Time.realtimeSinceStartup>_deadline) Finish(false,"Timeout");
        }
        void OnDisable() { if (!_finished) Finish(false,"Capture disabled"); }
        void Write()
        {
            if (_terrain==null) File.WriteAllText(_path,JsonUtility.ToJson(_report,true));
            else
            {
                _terrain.run=_report.run;
                _terrain.step=_report.step;
                _terrain.complete=_report.complete;
                _terrain.detail=_report.detail;
                _terrain.solo=_report.solo;
                _terrain.slotless=_report.slotless;
                _terrain.listening=_report.listening;
                File.WriteAllText(_path,JsonUtility.ToJson(_terrain,true));
            }
        }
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

        // Terrain mode uses the unmodified level. Coordinates are the survey
        // centres from Tools/Ecosystem/ExitTerrain.md, never assumed landings.
        [Serializable] sealed class TerrainReport
        {
            public int schema=3;
            public string run,detail,scene;
            public bool complete,solo,slotless,listening;
            public float step;
            public Vector3 railMin,railMax;
            public List<Attempt> attempts=new();
        }
        [Serializable] sealed class Attempt
        {
            public string name;
            public Vector3 survey,localExit,projected,rayStart,returned;
            public float yaw;
            public bool allowed;
            public Vector3 legacyStart;
            public Surface first,reference,legacyFirst;
            public Vector3[] rimStarts;
            public Surface[] rims;
            public string[] overlaps,legacyOverlaps;
            public Surface[] footprint;
            public List<Reading> settling=new(),after=new();
        }
        [Serializable] sealed class Surface
        {
            public bool hit,body,controller,rail;
            public string path;
            public Vector3 point,normal;
        }
        [Serializable] sealed class Reading
        {
            public int tick;
            public float time,boxMin,wheelMin,waterGap;
            public Vector3 root,velocity,angular,feet,localFeet;
            public Quaternion rotation;
            public bool dynamicBody,attached,driven,enabled,grounded,alive;
            public string[] penetration,overlaps;
            public Surface[] footprint;
        }
        TerrainReport _terrain;
        Collider[] _solids;
        BoxCollider _rail;

        void FixedUpdate()
        {
            if (_terrain!=null && !_finished && _player && _player.ExitCheckAttached)
                _player.BrakeExitFixture();
        }

        static string PathOf(Collider c)
        {
            string path=c.name+"#"+c.GetInstanceID();
            for (var p=c.transform.parent;p;p=p.parent) path=p.name+"/"+path;
            return path;
        }

        Surface Describe(RaycastHit hit) => new Surface {
            hit=true,point=hit.point,normal=hit.normal,path=PathOf(hit.collider),
            rail=hit.collider==_rail,body=hit.rigidbody!=null,controller=hit.collider is CharacterController
        };

        Surface Support(Vector3 origin,bool reference)
        {
            foreach (var h in Physics.RaycastAll(origin,Vector3.down,12,~0,QueryTriggerInteraction.Ignore)
                         .OrderBy(x=>x.distance))
            {
                if (h.collider.transform.IsChildOf(_player.transform)) continue;
                if (reference && h.rigidbody==_truck.Body) continue;
                return Describe(h);
            }
            return new Surface();
        }

        Surface[] Footprint(Vector3 feet)
        {
            // Centre and four points on the controller rim. A downward hit
            // metres below the feet must not be read as current footing.
            var p=feet+Vector3.up*.35f;
            var x=Vector3.right*_controller.radius;
            var z=Vector3.forward*_controller.radius;
            return new[]{Support(p,false),Support(p+x,false),Support(p-x,false),
                Support(p+z,false),Support(p-z,false)};
        }

        string[] TerrainOverlaps(Vector3 feet) =>
            Physics.OverlapCapsule(feet+Vector3.up*.30f,feet+Vector3.up*1.50f,.30f,~0,QueryTriggerInteraction.Ignore)
                .Where(c=>!c.transform.IsChildOf(_player.transform)).Select(PathOf).OrderBy(s=>s).ToArray();

        string[] Penetrations()
        {
            var found=new List<string>();
            foreach (var shape in _solids)
            {
                var b=shape.bounds;
                foreach (var other in Physics.OverlapBox(b.center,b.extents,Quaternion.identity,~0,QueryTriggerInteraction.Ignore))
                {
                    if (other.attachedRigidbody==_truck.Body || other.transform.IsChildOf(_player.transform)) continue;
                    if (Physics.ComputePenetration(shape,shape.transform.position,shape.transform.rotation,
                        other,other.transform.position,other.transform.rotation,out _,out float depth))
                        found.Add(PathOf(shape)+" / "+PathOf(other)+" depth_m="+depth.ToString("R",System.Globalization.CultureInfo.InvariantCulture));
                }
            }
            return found.ToArray();
        }

        Reading ReadTerrain(int tick)
        {
            var b=_truck.Body;
            var feet=_player.transform.position;
            return new Reading {
                tick=tick,time=Time.fixedTime,root=b.position,rotation=b.rotation,
                velocity=b.linearVelocity,angular=b.angularVelocity,dynamicBody=!b.isKinematic,
                boxMin=_solids.OfType<BoxCollider>().Min(c=>c.bounds.min.y),
                wheelMin=_solids.OfType<SphereCollider>().Min(c=>c.bounds.min.y),
                penetration=Penetrations(),attached=_player.ExitCheckAttached,driven=_truck.IsDriven,
                enabled=_controller.enabled,grounded=_controller.enabled && _controller.isGrounded,
                alive=_player.IsAlive,feet=feet,localFeet=_truck.transform.InverseTransformPoint(feet),
                waterGap=feet.y+.62f,overlaps=TerrainOverlaps(feet),footprint=Footprint(feet)
            };
        }

        void StageTerrain(Attempt a)
        {
            var b=_truck.Body;
            _truck.SetDriven(false);
            b.linearVelocity=Vector3.zero;
            b.angularVelocity=Vector3.zero;
            b.transform.SetPositionAndRotation(a.survey+Vector3.up*6,Quaternion.Euler(0,a.yaw,0));
            Physics.SyncTransforms();
            // Start clear of the surveyed centre and local grade under each
            // actual wheel. A high obstruction or residual overlap is reported.
            float drop=_solids.Min(c=>c.bounds.min.y)-a.survey.y;
            foreach (var wheel in _solids.OfType<SphereCollider>())
            {
                var ground=Support(wheel.bounds.center,true);
                if (ground.hit) drop=Mathf.Min(drop,wheel.bounds.min.y-ground.point.y);
            }
            b.transform.position+=Vector3.up*(.08f-drop);
            Physics.SyncTransforms();
            b.WakeUp();
            _player.StageExitDriver(_truck);
            _player.BrakeExitFixture();
            Physics.SyncTransforms();
        }

        void ProbeTerrain(Attempt a)
        {
            var settled=a.settling.Last();
            var t=_truck.transform;
            a.projected=Vector3.ProjectOnPlane(t.forward,Vector3.up);
            a.localExit=t.InverseTransformPoint(_truck.ExitPoint.position);
            a.first=new Surface();
            a.legacyFirst=new Surface();
            a.legacyOverlaps=Array.Empty<string>();
            a.rimStarts=Array.Empty<Vector3>();
            a.rims=Array.Empty<Surface>();
            a.reference=new Surface();
            a.overlaps=Array.Empty<string>();
            a.footprint=Array.Empty<Surface>();
            if (a.projected.sqrMagnitude>=.01f)
            {
                var offset=new Vector3(a.localExit.x,0,a.localExit.z);
                a.rayStart=t.position+Quaternion.LookRotation(a.projected)*offset;
                float bottom=Mathf.Min(settled.wheelMin,settled.boxMin);
                a.rayStart.y=bottom+3.25f;
                a.legacyStart=a.rayStart;
                a.legacyStart.y=bottom+1.25f;
                if (Physics.Raycast(a.legacyStart,Vector3.down,out var oldHit,2.5f,~0,QueryTriggerInteraction.Ignore))
                {
                    a.legacyFirst=Describe(oldHit);
                    a.legacyOverlaps=TerrainOverlaps(oldHit.point+Vector3.up*.1f);
                }
                // LoggingForestBlockout groundLayers is all layers. Preserve
                // the first hit even if the production filter will reject it.
                if (Physics.Raycast(a.rayStart,Vector3.down,out var h,4.5f,~0,QueryTriggerInteraction.Ignore))
                {
                    a.first=Describe(h);
                    var feet=h.point+Vector3.up*.1f;
                    a.overlaps=TerrainOverlaps(feet);
                    a.footprint=Footprint(feet);
                }
                // Measure every raw first hit even if the production query
                // would short-circuit. Footprint() uses different origins.
                var x=Vector3.right*.30f;
                var z=Vector3.forward*.30f;
                a.rimStarts=new[]{a.rayStart+x,a.rayStart-x,a.rayStart+z,a.rayStart-z};
                a.rims=new Surface[4];
                for (int i=0;i<a.rims.Length;i++)
                    a.rims[i]=Physics.Raycast(a.rimStarts[i],Vector3.down,out var rim,4.8f,~0,
                        QueryTriggerInteraction.Ignore) ? Describe(rim) : new Surface();
                a.reference=Support(a.legacyStart+Vector3.up*4,true);
            }
            a.allowed=_truck.TryDriverExit(out a.returned);
            _player.AttemptTruckExit();
            Physics.SyncTransforms();
        }

        IEnumerator RunTerrain()
        {
            _terrain.scene=_truck.gameObject.scene.name;
            Require(_terrain.scene=="LoggingForestBlockout" && GameObject.Find("South sloping riverbank") &&
                GameObject.Find("Dirt route - North loop crossroad"),"Missing forest terrain");
            var bridge=GameObject.Find("Dirt route - East bridge");
            _rail=bridge.transform.Find("Timber trestle").GetComponents<BoxCollider>()
                .Single(c=>c.enabled && !c.isTrigger && Mathf.Abs(c.bounds.center.x-58.66f)<.02f);
            _terrain.railMin=_rail.bounds.min;
            _terrain.railMax=_rail.bounds.max;
            _solids=_truck.GetComponentsInChildren<Collider>().Where(c=>c.enabled &&
                !c.isTrigger && c.attachedRigidbody==_truck.Body).ToArray();
            Require(!_truck.Body.isKinematic && _solids.Length==6 && _solids.OfType<BoxCollider>().Count()==2 &&
                _solids.OfType<SphereCollider>().Count()==4,"Unexpected dynamic truck envelope");
            var wait=new WaitForFixedUpdate();
            foreach (var a in new[]{
                new Attempt { name="deck", survey=new Vector3(65,.14520f,70), yaw=0 },
                new Attempt { name="inside-rail", survey=new Vector3(62.4f,.14520f,70), yaw=0 },
                new Attempt { name="rail-top", survey=new Vector3(62.06f,.14520f,70), yaw=0 },
                new Attempt { name="ridge-up", survey=new Vector3(20,1.64152f,144), yaw=90 },
                new Attempt { name="ridge-down", survey=new Vector3(20,1.64152f,144), yaw=270 },
                new Attempt { name="bank-down", survey=new Vector3(-23.6f,-1.24071f,65.4f), yaw=0 },
                new Attempt { name="bank-across", survey=new Vector3(-26,-1.89376f,67.4f), yaw=270 }})
            {
                _terrain.attempts.Add(a);
                StageTerrain(a);
                for (int tick=0;tick<=50;tick++)
                {
                    if (tick>0) yield return wait;
                    CheckHost();
                    if (tick==0 || tick==25 || tick==50) a.settling.Add(ReadTerrain(tick));
                }
                Require(_truck.IsDriven && _player.ExitCheckAttached && !_controller.enabled,"Lost staged driver");
                ProbeTerrain(a);
                for (int tick=0;tick<=50;tick++)
                {
                    if (tick>0) yield return wait;
                    CheckHost();
                    if (tick==0 || tick==1 || tick==5 || tick==25 || tick==50) a.after.Add(ReadTerrain(tick));
                }
                Write();
            }
        }

        IEnumerator Run()
        {
            var folder=Path.Combine(Directory.GetParent(Application.dataPath).FullName,
                _terrain==null ? "TruckExitChecks" : "TruckExitTerrainChecks");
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
            _report.step=Time.fixedDeltaTime;
            _truck.Body.interpolation=RigidbodyInterpolation.None;
            if (_terrain!=null)
            {
                var work=RunTerrain();
                while (work.MoveNext()) yield return work.Current;
                yield break;
            }
            Require(!Physics.CheckBox(Vector3.up*Deck,new Vector3(16,12,16),Quaternion.identity,~0,
                QueryTriggerInteraction.Ignore),"Elevated test area occupied");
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
        internal void BrakeExitFixture()
        {
            _brake=true;
            _truck.SetDriverInput(0,0,true);
        }
    }
}
#endif
