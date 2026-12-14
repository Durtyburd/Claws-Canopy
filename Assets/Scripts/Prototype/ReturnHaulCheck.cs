#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Graphical development forest, -csdev -cs-return-haul-check. One slotless local
    /// night. Use -csdev -cs-rex-return-check separately for a dynamic adult tow.
    /// Like RexBridgeHaulCheck the observer stays out of the driving simulation.
    /// Tests server transport APIs directly, bypassing operator proximity after pickup,
    /// mapped inputs, cab interaction and the launch switch. Never edits the saved world.
    /// </summary>
    internal sealed partial class ReturnHaulCheck : MonoBehaviour
    {
        private const float Step=.02f;
        private const QueryTriggerInteraction Ignore=QueryTriggerInteraction.Ignore;
        private readonly WaitForEndOfFrame _end=new WaitForEndOfFrame();
        private readonly Report _report=new Report();
        private PrototypeSessionManager _manager;
        private PrototypeRun _run;
        private PrototypePlayer _operator;
        private PrototypeTruck _truck;
        private PrototypeWinch _winch;
        private PrototypeDeliveryBay _bay;
        private PrototypeCarcass _cargo;
        private PrototypeHuntTarget _target;
        private PrototypeCreatureRagdoll _rig;
        private Rigidbody[] _parts;
        private ConfigurableJoint[] _joints;
        private SkinnedMeshRenderer _skin;
        private BoxCollider[] _boxes;
        private readonly List<PrototypeHuntTarget> _paused=new List<PrototypeHuntTarget>();
        private ReturnHaulContacts _truckHits, _loadHits;
        private Camera _camera;
        private Mesh _mesh;
        private RenderTexture _image;
        private Texture2D _pixels;
        private StreamWriter _trace;
        private string _folder;
        private bool _done, _ownedInput, _host;
        private float _oldStep, _deadline, _lastTime;
        private bool _bedFit;
        private int _stable;
        private Vector3 _pad;

        [Serializable] private sealed class Report
        {
            public int launchTextVersion=2;
            public string run, outcome, error, detail, cargoId, first, second;
            public string scope="Direct host transport only. No mapped input, cab, operating range after pickup, or switch ray.";
            public bool complete, setup, hooked, hookClear, cableClear, secured, unloaded, loose, clear,
                onPad, contract, destroyed, duplicateTested, duplicateAccepted, credited, secondClean;
            public uint netId;
            public int ticks, reelTicks, joints, parts, cash, quota, value, bonusPercent, expected,
                firstCash, firstQuota, secondCash, secondQuota, finalCash, finalQuota;
            public float hookDistance, initialCable, secureCable, hookSpeed, dockYaw, dockSpeed, maxOperatorDrift;
            public double firstTime, secondTime, firstLock, secondLock, realDelay;
            public Vector3 observer, pickup, dock, releaseTarget, released, settled, pad, clearPosition;
            public List<Photo> photos=new List<Photo>();
        }

        [Serializable] private sealed class Photo
        {
            public string label;
            public int tick, vertices, belowFloor, insideTruck, sampled, supported;
            public float lowest, floorY, maxDepth;
            public Vector3 root;
        }

        // Route in world XZ. Two tangent quarter circles lead onto the eastbound pad line.
        private static readonly Vector3[] Route = {
            new Vector3(20,0,40), new Vector3(10,0,40), new Vector3(6.1732f,0,39.2388f),
            new Vector3(2.9289f,0,37.0711f), new Vector3(.7612f,0,33.8268f), new Vector3(0,0,30),
            new Vector3(0,0,12), new Vector3(.609f,0,8.9385f), new Vector3(2.3431f,0,5.8431f),
            new Vector3(4.9385f,0,4.109f), new Vector3(8,0,3.5f), new Vector3(12,0,3.5f),
            new Vector3(21,0,3.5f)
        };


        // The large load trails on a slack line. No bed placement or post-release drive.
        [Serializable] private sealed class TowReport
        {
            public int campTick, overlapPairs;
            public float campHullNorth, campSkinNorth, campSkinSouth;
            public bool routeComplete, docked, dockClear, releaseContinuous;
        }

        private TowReport _tow;
        private bool Rex => _tow!=null;
        private Collider[] _hulls;
        private readonly List<Vector3> _vertices=new List<Vector3>();
        private static readonly Vector3[] TowRoute = {
            Route[0], Route[1], Route[2], Route[3], Route[4], Route[5], Route[6],
            new Vector3(0,0,8), new Vector3(.609f,0,4.9385f), new Vector3(2.3431f,0,2.3431f),
            new Vector3(4.9385f,0,.609f), new Vector3(8,0,0), new Vector3(12,0,-.379f),
            new Vector3(16,0,-1.515f), new Vector3(19,0,-2.864f), new Vector3(21,0,-4)
        };

        private void CheckPickupHulls()
        {
            _hulls=_cargo.GetComponentsInChildren<Collider>().Where(c=>c.enabled && !c.isTrigger &&
                c.attachedRigidbody && !(c is CharacterController)).ToArray();
            Require(_hulls.Length>0 && _parts.Length==15 && _joints.Length==14,"Unexpected T. rex rig");
            foreach (var hull in _hulls)
                foreach (var box in _boxes)
                    if (Physics.ComputePenetration(hull,hull.transform.position,hull.transform.rotation,
                        box,box.transform.position,box.transform.rotation,out _,out _)) _tow.overlapPairs++;
        }

        private float Lag() => Flat(_truck.Body.position-_cargo.Body.worldCenterOfMass).magnitude;

        private string TowSample()
        {
            var p=Flat(_cargo.Body.worldCenterOfMass);
            float cut=float.PositiveInfinity;
            for (int i=1;i<TowRoute.Length;i++)
            {
                var start=TowRoute[i-1];
                var delta=TowRoute[i]-start;
                float fraction=Mathf.Clamp01(Vector3.Dot(p-start,delta)/delta.sqrMagnitude);
                cut=Mathf.Min(cut,(p-start-fraction*delta).magnitude);
            }
            Bounds bounds=_hulls[0].bounds;
            foreach (var hull in _hulls) bounds.Encapsulate(hull.bounds);
            return F($",{Lag():R},{Lag()-9.5f:R},{cut:R},{V(bounds.min)},{V(bounds.max)}");
        }

        private void MeasureJunction()
        {
            _tow.campTick=_report.ticks;
            _tow.campHullNorth=_hulls.Max(c=>c.bounds.max.z);
            _skin.BakeMesh(_mesh,false);
            _mesh.GetVertices(_vertices);
            Require(_vertices.Count>0,"No skin at camp");
            _tow.campSkinNorth=float.NegativeInfinity;
            _tow.campSkinSouth=float.PositiveInfinity;
            var world=_skin.transform.localToWorldMatrix;
            foreach (var vertex in _vertices)
            {
                float z=world.MultiplyPoint3x4(vertex).z;
                _tow.campSkinNorth=Mathf.Max(z,_tow.campSkinNorth);
                _tow.campSkinSouth=Mathf.Min(z,_tow.campSkinSouth);
            }
            _tow.routeComplete=Mathf.Max(_tow.campSkinNorth,_tow.campHullNorth)<33.5f;
            PhotoAt("camp");
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Requested()
        {
            var args=Environment.GetCommandLineArgs();
            bool rex=args.Contains("-cs-rex-return-check");
            bool delivery=args.Contains("-cs-player-delivery-check");
            int live=args.Count(x=>x=="-cs-live-wildlife");
            int close=args.Count(x=>x=="-cs-close-encounter");
            bool dock=delivery || args.Contains("-cs-player-dock-check");
            bool player=dock || args.Contains("-cs-player-return-check");
            string flag=delivery ? "-cs-player-delivery-check" : dock ? "-cs-player-dock-check" : player ? "-cs-player-return-check" :
                rex ? "-cs-rex-return-check" : "-cs-return-haul-check";
            int bedFit=args.Count(x=>x=="-cs-bed-fit");
            int rexBind=args.Count(x=>x=="-cs-rex-bind");
            if (!Debug.isDebugBuild || Application.isBatchMode || args.Count(x=>x==flag)!=1 ||
                live>(delivery ? 1 : 0) || close>(delivery && live==1 ? 1 : 0) ||
                (player && (rex || bedFit!=0 || rexBind!=0)) ||
                bedFit>(rex ? 0 : 1) || rexBind>(rex ? 1 : 0) ||
                args.Count(x=>x=="-csdev")!=1 || args.Any(x=>x.StartsWith("-cs",StringComparison.OrdinalIgnoreCase)
                    && x!=flag && x!="-csdev" && x!="-cs-bed-fit" && x!="-cs-rex-bind" &&
                    x!="-cs-live-wildlife" && x!="-cs-close-encounter")) return;
            var check=new GameObject("Return haul capture").AddComponent<ReturnHaulCheck>();
            check._playerRoute=player;
            check._playerDock=dock;
            check._playerDelivery=delivery;
            check._liveWildlife=live==1;
            check._closeEncounter=close==1;
            check._bedFit=bedFit==1;
            if (rex) check._tow=new TowReport();
            check.StartCoroutine(check.Guard());
        }

        private static void Require(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        private static string F(FormattableString s) => FormattableString.Invariant(s);
        private static string V(Vector3 p) => F($"{p.x:R},{p.y:R},{p.z:R}");
        private static string Clean(string s) => (s??"").Replace(',',' ').Replace('\r',' ').Replace('\n',' ');
        private static Vector3 Flat(Vector3 p) => new Vector3(p.x,0,p.z);

        private IEnumerator Guard()
        {
            _oldStep=Time.captureDeltaTime;
            // Keep the standalone check ticking until Unity processes Quit even when hidden.
            Application.runInBackground=true;
            Time.captureDeltaTime=Step;
            _deadline=Time.realtimeSinceStartup+180;
            _report.run=DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")+"-UTC";
            _folder=Path.Combine(Directory.GetParent(Application.dataPath).FullName,
                _closeEncounter ? "PlayerCloseDeliveryChecks" :
                _liveWildlife ? "PlayerLiveDeliveryChecks" : _playerDelivery ? "PlayerDeliveryChecks" : _playerDock ? "PlayerDockChecks" : _playerRoute ? "PlayerReturnChecks" :
                Rex ? "RexReturnChecks" : "ReturnHaulChecks",_report.run);
            var work=Run();
            while (!_done)
            {
                try
                {
                    if (_host) Require(_manager && (_manager.SaveCheckClosed && !NetworkServer.listen),"Isolation lost");
                    if (_liveWildlife && _exposure!=null && _operator && !_operator.IsAlive)
                    {
                        Outcome("operator-down","Lost operator after "+_wildPhase);
                        Finish(null);
                        yield break;
                    }
                    if (!work.MoveNext())
                    {
                        Require(!string.IsNullOrEmpty(_report.outcome),"No terminal outcome");
                        Finish(null);
                        yield break;
                    }
                }
                catch (Exception e) { Finish(e.ToString()); yield break; }
                yield return work.Current;
            }
        }

        private void Update()
        {
            if (!_done && _liveWildlife && _exposure!=null && _wildTick==0)
            {
                try { SampleExposure("setup"); }
                catch (Exception e) { Finish(e.ToString()); return; }
            }
            if (!_done && Time.realtimeSinceStartup>_deadline) Finish("180 s capture watchdog");
        }
        private void OnDisable()
        {
            if (!_done && _folder!=null) Finish("Capture disabled");
        }

        private void Finish(string error)
        {
            if (_done) return;
            _done=true;
            try
            {
                if (_liveWildlife && _exposure!=null && _operator && _truck)
                {
                    try { SampleExposure("terminal"); }
                    catch (Exception e) { error+=" terminal observation "+e; }
                }
                _trace?.Dispose();
                if (_playerRoute) EndPlayerCapture();
                else
                {
                    if (_winch) _winch.Reel(false);
                    if (_truck) { _truck.SetDriverInput(0,0,true); _truck.SetDriven(false); }
                }
                if (_ownedInput && _operator) _operator.SetFixtureMovement(false);
                foreach (var target in _paused) if (target) target.enabled=true;
                if (_truckHits) Destroy(_truckHits);
                if (_camera) { _camera.targetTexture=null; Destroy(_camera.gameObject); }
                if (_parts!=null) foreach (var body in _parts)
                    if (body && body.TryGetComponent<ReturnHaulContacts>(out var hit)) Destroy(hit);
                if (_image) { _image.Release(); Destroy(_image); }
                if (_pixels) Destroy(_pixels);
                if (_mesh) Destroy(_mesh);
                if (_host && _manager && NetworkServer.active) _manager.StopHost();
            }
            catch (Exception e) { error+=" cleanup "+e; }
            finally
            {
                Time.captureDeltaTime=_oldStep;
            }
            try
            {
                _report.error=error??"";
                _report.complete=error==null;
                if (_liveWildlife) WriteWildResult();
                if (_playerDelivery) File.WriteAllText(Path.Combine(_folder,"delivery.json"),JsonUtility.ToJson(_delivery,true));
                if (Rex) File.WriteAllText(Path.Combine(_folder,"tow.json"),JsonUtility.ToJson(_tow,true));
                File.WriteAllText(Path.Combine(_folder,"result.json"),JsonUtility.ToJson(_report,true));
                File.WriteAllText(Path.Combine(_folder,"result.txt"),error==null ?
                    "PASS capture only "+_report.outcome : "FAIL "+error);
            }
            catch (Exception e) { error=e.ToString(); }
            if (error!=null) Debug.LogError(error);
            Application.Quit(error==null ? 0 : 1);
        }

        private void Outcome(string result,string detail)
        {
            _report.outcome=result;
            _report.detail=detail;
        }

        private void CheckNight()
        {
            Require(NetworkServer.active && NetworkClient.ready && !NetworkServer.listen &&
                NetworkServer.connections.Count==1 && _manager.SaveCheckClosed && _operator &&
                _operator.isLocalPlayer && _operator.isServer && _operator.IsAlive && _run && _run.IsNightActive &&
                Mathf.Abs(Time.fixedDeltaTime-Step)<1e-6f && Time.timeScale==1,"Solo active night required");
        }

        private IEnumerator Run()
        {
            Directory.CreateDirectory(_folder);
            File.WriteAllText(Path.Combine(_folder,"result.txt"),"RUNNING "+_report.run);
            _trace=new StreamWriter(Path.Combine(_folder,"motion.csv"));
            _trace.WriteLine("tick,time,phase,segment,gas,steer,brake,x,y,z,yaw,speed,grounded,road,rootX,rootY,rootZ,comX,comY,comZ,id,net,attached,owned,secured,count,frozen,partsFrozen,cable,slotGap,jointGap,truckContacts,loadContacts,truckOther,loadOther,cash,quota,status"+
                (Rex ? ",lag,extension,routeOffset,minX,minY,minZ,maxX,maxY,maxZ" : ""));
            yield return null;
            _manager=FindAnyObjectByType<PrototypeSessionManager>();
            Require(SceneManager.GetActiveScene().name=="LoggingForestBlockout" && _manager &&
                _manager.SaveCheckClosed && _manager.mode==NetworkManagerMode.Offline &&
                !NetworkServer.active && !NetworkClient.active,"Expected offline forest");
            NetworkServer.listen=false;
            _host=true;
            _manager.StartHost();
            while (!NetworkClient.ready || !NetworkClient.localPlayer || !_manager.Run) yield return null;
            _operator=NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            _run=_manager.Run;
            Require(_operator && _operator.InShip && _manager.SaveCheckClosed && !NetworkServer.listen,"Initial crew");
            _manager.BeginOrEndNight(_operator);
            if (_liveWildlife)
            {
                _truck=FindObjectsByType<PrototypeTruck>(FindObjectsSortMode.None).Single();
                BeginExposure();
            }
            yield return new WaitForSeconds(.65f);
            CheckNight();
            if (!_liveWildlife) _truck=FindObjectsByType<PrototypeTruck>(FindObjectsSortMode.None).Single();
            _winch=_truck.GetComponent<PrototypeWinch>();
            _bay=PrototypeDeliveryBay.Current;
            Require(_bay && _winch && !_winch.Target && _winch.SecuredCount==0 && !_truck.IsDriven,"Empty truck");
            _pad=new Vector3(_bay.transform.position.x,.16f,_bay.transform.position.z);
            _report.pad=_pad;
            Require(Vector3.Distance(_pad,new Vector3(11,.16f,0))<.001f,"Pad moved");
            var roster=FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None);
            foreach (var animal in roster)
            {
                if (!_liveWildlife && animal.enabled) { animal.enabled=false; _paused.Add(animal); }
                var item=animal.GetComponent<PrototypeCarcass>();
                if (item && !animal.IsDead && item.SpeciesKey==(Rex ? "TRex" : "Raptor") && (!_cargo || item.netId<_cargo.netId))
                { _cargo=item; _target=animal; }
            }
            Require(_cargo && _cargo.IsLarge==Rex && _cargo.netId!=0 && !string.IsNullOrEmpty(_cargo.CargoId),"Missing live cargo");
            if (Rex) Require(Mathf.Abs(_cargo.BodyLengthMetres-12)<.001f &&
                Mathf.Abs(_cargo.FittedDimensionsMetres.z-12)<.01f,"Expected adult T. rex");
            _report.cargoId=_cargo.CargoId;
            _report.netId=_cargo.netId;
            if (_liveWildlife)
            {
                BeginWildCapture(roster);
                if (_target.enabled) { _target.enabled=false; _paused.Add(_target); }
            }
            _report.cash=_run.Cash;
            _report.quota=_run.QuotaCredit;
            var yaw=Quaternion.Euler(0,270,0);
            _truck.ResetAtBase(Route[0]+Vector3.up*.4656f,yaw);
            _truck.Body.interpolation=RigidbodyInterpolation.None;
            var motor=_cargo.GetComponent<CharacterController>();
            motor.enabled=false;
            _cargo.transform.SetPositionAndRotation(new Vector3(Rex ? 30 : 28,.2356f,40),yaw);
            Physics.SyncTransforms();
            motor.enabled=true;
            _skin=_cargo.GetComponentsInChildren<SkinnedMeshRenderer>().First(s=>s.enabled);
            _skin.updateWhenOffscreen=true;
            yield return new WaitForSeconds(.6f);
            yield return _end;
            _target.TakeDamage(10000);
            _rig=_cargo.GetComponent<PrototypeCreatureRagdoll>();
            _parts=_cargo.GetComponentsInChildren<Rigidbody>();
            _joints=_cargo.GetComponentsInChildren<ConfigurableJoint>();
            _boxes=_truck.GetComponentsInChildren<BoxCollider>().Where(x=>x.enabled && !x.isTrigger &&
                x.attachedRigidbody==_truck.Body).ToArray();
            Require(_target.IsDead && _rig && _rig.IsActive && _joints.Length>0 &&
                _joints.Length==_rig.ArticulatedBodyCount && _parts.Length==_joints.Length+1 &&
                _skin.sharedMesh.name.StartsWith("Fallen ") && _boxes.Length==2,"Unexpected cargo or truck rig");
            _report.joints=_joints.Length;
            _report.parts=_parts.Length;
            if (Rex && RexReturnPair.BindEnabled) RexReturnPair.Death(_folder,_cargo,_joints,_skin);
            yield return new WaitForSeconds(2);
            var center=_cargo.Body.worldCenterOfMass;
            // Last operator placement, before the pickup. Keep the local crew off the cable.
            if (_playerRoute) BeginPlayerCapture(center);
            else
            {
                Require(_operator.ApplyDevelopmentAction(0),"Stage local observer");
                _operator.SetFixtureMovement(true);
                _ownedInput=true;
                Require(_operator.StageDevelopmentView(Rex ? center+Vector3.forward*3 : new Vector3(center.x,.20f,center.z+2),center),"Actor staging");
            }
            Physics.SyncTransforms();
            if (_playerRoute) yield return new WaitForSeconds(.5f);
            yield return _end;
            CheckNight();
            _report.observer=_operator.transform.position;
            if (_closeEncounter) StageCloseRaptor();
            _report.pickup=_cargo.Body.worldCenterOfMass;
            _report.hookDistance=Vector3.Distance(_report.observer,_report.pickup);
            _report.initialCable=Cable();
            _report.hookSpeed=_truck.Body.linearVelocity.magnitude;
            _report.hookClear=_winch.HasClearHookPath(_cargo,_operator.transform);
            _report.cableClear=!Physics.RaycastAll(_report.pickup,(_truck.WinchPoint.position-_report.pickup).normalized,
                _report.initialCable,~0,Ignore).Any(h=>!h.collider.transform.IsChildOf(_truck.transform) &&
                    !h.collider.transform.IsChildOf(_cargo.transform));
            if (!_playerRoute) SetupCamera();
            _truckHits=_truck.gameObject.AddComponent<ReturnHaulContacts>();
            foreach (var part in _parts)
            {
                var contact=part.gameObject.AddComponent<ReturnHaulContacts>();
                if (!_loadHits) _loadHits=contact;
                contact.group=_loadHits;
            }
            if (_playerRoute)
            {
                var playerSteps=PlayerGate();
                while (playerSteps.MoveNext()) yield return playerSteps.Current;
                yield break;
            }
            if (Rex) CheckPickupHulls();
            Sample("pickup",-1,0,0,true);
            PhotoAt("pickup");
            if (Rex && _tow.overlapPairs!=0)
            { Outcome("pickup-setup","Fallen hull intersects truck"); yield break; }
            if (_report.hookDistance>4 || _report.initialCable<=3.5f || _report.initialCable>30 ||
                _report.hookSpeed>1 || !_report.hookClear || !_report.cableClear ||
                Vector3.Distance(Flat(_truck.Body.position),Route[0])>.25f ||
                _report.maxOperatorDrift>.05f || _cargo.IsAttached || _cargo.IsSecured)
            { Outcome("pickup-setup","Check reach, clear paths and out-of-secure-range initial cable"); yield break; }
            _report.setup=true;
            _report.hooked=_winch.TryAttach(_cargo,_operator.transform);
            if (!_report.hooked) { Outcome("hook",_winch.Status); yield break; }
            bool pulled=false;
            for (int i=0;i<700;i++)
            {
                _winch.Reel(true);
                yield return _end;
                Sample("reel",-1,0,0,true);
                _report.reelTicks++;
                if (_winch.Target!=_cargo || !_cargo.IsClaimedBy(_winch.netId))
                { Outcome("hook-lost",_winch.Status); yield break; }
                pulled|=_winch.Status=="Reeling";
                if (Cable()>3.5f) continue;
                if (!pulled) { Outcome("unverified-pull","Crossed before a confirmed pull"); yield break; }
                _report.secureCable=Cable();
                if (_bedFit) BedFitCapture.BeforeSecure(_folder,_report.ticks,_truck,_cargo,_skin,_mesh);
                if (!_winch.TrySecure()) continue;
                _report.secured=true;
                break;
            }
            _winch.Reel(false);
            if (!_report.secured) { Outcome("reel-timeout",_winch.Status); yield break; }
            for (int i=0;i<25;i++)
            {
                yield return _end;
                Sample(Rex ? "tow" : "bed",-1,0,0,true);
                if (Rex && !DynamicTow())
                { Outcome("transport-state","Lost dynamic tow after securing"); yield break; }
            }
            PhotoAt("secured");
            _truck.SetDriven(true);
            var drive=Drive(false);
            while (drive.MoveNext()) yield return drive.Current;
            if (!string.IsNullOrEmpty(_report.outcome)) yield break;
            var unload=Unload();
            while (unload.MoveNext()) yield return unload.Current;
            if (!string.IsNullOrEmpty(_report.outcome)) yield break;
            if (!Rex)
            {
                var clear=Drive(true);
                while (clear.MoveNext()) yield return clear.Current;
                if (!string.IsNullOrEmpty(_report.outcome)) yield break;
            }
            var launch=Launch();
            while (launch.MoveNext()) yield return launch.Current;
        }

        private bool DynamicTow() => _cargo.IsSecured && _cargo.IsClaimedBy(_winch.netId) &&
            _winch.SecuredCount==1 && !_winch.Target && _parts.All(b=>!b.isKinematic);

        private float Cable() => Vector3.Distance(_cargo.Body.worldCenterOfMass,_truck.WinchPoint.position);
        private bool Loose() => !_cargo.IsAttached && !_cargo.IsSecured && !_winch.Target &&
            _winch.SecuredCount==0 && _parts.All(p=>!p.isKinematic);

        private static bool Floor(Vector3 p,out float y)
        {
            y=-100;
            foreach (var h in Physics.RaycastAll(new Vector3(p.x,5,p.z),Vector3.down,10,~0,Ignore))
                if (!h.rigidbody && h.normal.y>.5f && !h.collider.GetComponentInParent<PrototypePlayer>())
                    y=Mathf.Max(y,h.point.y);
            return y>-100;
        }

        private void Sample(string phase,int segment,float gas,float steer,bool brake)
        {
            if (_liveWildlife) SampleWildlife(_report.ticks+1,phase);
            CheckNight();
            Require(_cargo && _cargo.CargoId==_report.cargoId && _cargo.netId==_report.netId &&
                NetworkServer.spawned.TryGetValue(_report.netId,out var id) && id==_cargo.netIdentity &&
                _target.IsDead && _rig.IsActive,"Cargo identity or rig lost");
            float now=Time.fixedTime;
            Require(_report.ticks==0 || Mathf.Abs(now-_lastTime-Step)<.0001f,"Physics tick gap");
            _lastTime=now;
            _report.maxOperatorDrift=Mathf.Max(_report.maxOperatorDrift,
                Vector3.Distance(_operator.transform.position,_report.observer));
            var p=_truck.Body.position;
            Floor(p,out var road);
            var com=_cargo.Body.worldCenterOfMass;
            // slotGap is a bed-only quantity. For a T. rex use planar lag and signed extension.
            float gap=Rex ? 0 : Vector3.Distance(com,_truck.transform.TransformPoint(new Vector3(-.65f,1.1f,-1.25f)));
            float joint=_joints.Max(j=>Vector3.Distance(j.transform.TransformPoint(j.anchor),
                j.connectedBody.transform.TransformPoint(j.connectedAnchor)));
            _trace.WriteLine(F($"{++_report.ticks},{now:R},{phase},{segment},{gas:R},{steer:R},{brake},{V(p)},{_truck.transform.eulerAngles.y:R},{_truck.Body.linearVelocity.magnitude:R},{_truck.IsGroundedForDriving},{road:R},")+
                F($"{V(_cargo.transform.position)},{V(com)},{_cargo.CargoId},{_cargo.netId},{_cargo.IsAttached},{_cargo.IsClaimedBy(_winch.netId)},{_cargo.IsSecured},{_winch.SecuredCount},{_cargo.Body.isKinematic},{_parts.Count(b=>b.isKinematic)},{Cable():R},{gap:R},{joint:R},")+
                F($"{_truckHits.count},{_loadHits.count},{Clean(_truckHits.last)},{Clean(_loadHits.last)},{_run.Cash},{_run.QuotaCredit},{Clean(_winch.Status)}")+
                (Rex ? TowSample() : ""));
            _truckHits.ResetHits();
            _loadHits.ResetHits();
        }

        // Advance a lookahead point along the polyline, without changing truck pose.
        private static Vector3 RouteAim(Vector3[] path,int end,Vector3 p,ref int s,out float distance)
        {
            while (s<end && (Vector3.Dot(p-path[s],path[s]-path[s-1])>=0 ||
                Vector3.Distance(p,path[s])<.35f)) s++;
            var direction=(path[s]-path[s-1]).normalized;
            var closest=path[s-1]+direction*Mathf.Clamp(Vector3.Dot(p-path[s-1],direction),0,
                Vector3.Distance(path[s-1],path[s]));
            distance=Vector3.Distance(p,closest);
            var aim=closest;
            float look=3.3f;
            for (int i=s;i<=end && look>0;i++)
            {
                float d=Vector3.Distance(aim,path[i]);
                aim=Vector3.MoveTowards(aim,path[i],look);
                look-=d;
            }
            return aim;
        }

        private IEnumerator Drive(bool clearing)
        {
            var path=Rex ? TowRoute : Route;
            int end=Rex ? path.Length-1 : clearing ? 12 : 11;
            int stationary=0;
            bool tensionSeen=false;
            var lastCom=Flat(_cargo.Body.worldCenterOfMass);
            int s=clearing ? 12 : 1;
            _stable=0;
            bool turn=false, camp=false;
            for (int tick=0;tick<(Rex ? 3750 : clearing ? 750 : 3000);tick++)
            {
                var p=Flat(_truck.Body.position);
                var aim=RouteAim(path,end,p,ref s,out var distance);
                if (distance>3)
                { Outcome("route-departure","Segment "+s); yield break; }
                float left=Vector3.Dot(path[end]-p,(path[end]-path[end-1]).normalized);
                float speed=Flat(_truck.Body.linearVelocity).magnitude;
                bool stop=s==end && left<=.30f;
                float desired=s==end ? Mathf.Clamp(left*1.45f,.8f,3) : 3;
                if (Rex) desired=Mathf.Min(desired,Mathf.Clamp(14-Lag(),0,3));
                bool brake=stop || speed>desired+.4f;
                float gas=brake ? 0 : Mathf.Clamp01((desired-speed)*.55f+.06f*desired);
                float steer=stop ? 0 : Mathf.Clamp(Vector3.SignedAngle(Flat(_truck.transform.forward),aim-p,Vector3.up)/38,-1,1);
                _truck.SetDriverInput(gas,steer,brake);
                yield return _end;
                Sample(clearing ? "clear" : "drive",s,gas,steer,brake);
                if (_truck.Body.linearVelocity.magnitude>5)
                { Outcome("speed","Exceeded controlled approach speed"); yield break; }
                if (Rex ? !DynamicTow() : clearing ? !Loose() : (!_cargo.IsSecured || !_cargo.IsClaimedBy(_winch.netId) ||
                    _winch.SecuredCount!=1 || !_parts.All(b=>b.isKinematic)))
                { Outcome("transport-state","Segment "+s); yield break; }
                if (!clearing && !turn && s>=4) { turn=true; PhotoAt("turn"); }
                if (Rex)
                {
                    if (_tow.campTick==0 && s>=6 && _truck.Body.position.z<=12)
                        MeasureJunction();
                    var com=Flat(_cargo.Body.worldCenterOfMass);
                    tensionSeen|=Lag()>9.5f;
                    if (!tensionSeen || (com-lastCom).magnitude>.15f)
                    { lastCom=com; stationary=0; }
                    else if (++stationary>=300)
                    {
                        PhotoAt("stall");
                        Outcome("tow-stall","COM stayed within 0.15 m for six seconds after tension, segment "+s);
                        yield break;
                    }
                }
                else if (!clearing && !camp && s>=8) { camp=true; PhotoAt("camp"); }
                _stable=stop && _truck.Body.linearVelocity.magnitude<.15f ? _stable+1 : 0;
                if (_stable<(Rex ? 50 : 10)) continue;
                if (Vector3.Distance(Flat(_truck.Body.position),path[end])>1 ||
                    Mathf.Abs(Mathf.DeltaAngle(_truck.transform.eulerAngles.y,Rex ? 122 : 90))>15)
                    Outcome("stop-miss","Segment "+s);
                else if (Rex) _tow.docked=true;
                yield break;
            }
            Outcome(clearing ? "clear-timeout" : "route-timeout","Segment "+s);
        }

        private IEnumerator Unload()
        {
            _report.dock=_truck.Body.position;
            _report.dockYaw=_truck.transform.eulerAngles.y;
            _report.dockSpeed=_truck.Body.linearVelocity.magnitude;
            _report.releaseTarget=Rex ? _cargo.Body.position : _truck.transform.TransformPoint(new Vector3(3.5f,.5f,-1));
            PhotoAt("dock");
            if (Rex)
            {
                _tow.dockClear=ClearPad();
                if (!_tow.dockClear) { Outcome("pad-blocked","Truck overlaps pad before release"); yield break; }
            }
            var intent=_winch.ObservedIntent(false);
            _report.unloaded=intent==PrototypeWinch.Intent.Unload &&
                _winch.TryOperate((byte)intent,_winch.OperationRevision);
            if (!_report.unloaded) { Outcome("unload-refused",_winch.Status); yield break; }
            _report.released=_cargo.Body.position;
            if (Rex) _tow.releaseContinuous=Vector3.Distance(_report.releaseTarget,_report.released)<.001f;
            if (!Loose() || (Rex ? !_tow.releaseContinuous : Vector3.Distance(_report.releaseTarget,_report.released)>.01f))
            { Outcome("release-mismatch","Check released pose and dynamic parts"); yield break; }
            for (int i=0;i<(Rex ? 100 : 50);i++)
            {
                _truck.SetDriverInput(0,0,true);
                yield return _end;
                Sample("release",Rex ? TowRoute.Length-1 : 11,0,0,true);
                if (Rex && !Loose()) { Outcome("unload-state","Loose state lost"); yield break; }
                if (Rex && i==49) PhotoAt("release");
            }
            _report.loose=Loose();
            if (!Rex) PhotoAt("release");
            if (!_report.loose) Outcome("unload-state","Still restrained");
        }

        private bool OnPad(Vector3 point)
        {
            var d=point-_pad;
            return Mathf.Abs(d.x)<=5 && Mathf.Abs(d.z)<=5 && d.y>=-.5f && d.y<5;
        }

        private bool ClearPad() => !Physics.OverlapBox(_pad+Vector3.up*2.5f,new Vector3(5,2.6f,5),
            Quaternion.identity,~0,Ignore).Any(c=>c.GetComponentInParent<PrototypeTruck>());

        private IEnumerator Launch()
        {
            var r=_report;
            _truck.SetDriven(false);
            r.clearPosition=_truck.Body.position;
            r.settled=_cargo.transform.position;
            r.clear=ClearPad();
            r.onPad=OnPad(r.settled);
            PhotoAt("pad");
            if (!r.clear) { Outcome("pad-blocked","Truck collider on pad"); yield break; }
            if (!r.onPad || !Loose()) { Outcome("delivery-miss","Loose root required on pad"); yield break; }
            Require(!OnPad(_operator.transform.position) && r.maxOperatorDrift<.05f &&
                !FindObjectsByType<PrototypeCarcass>(FindObjectsSortMode.None).Any(c=>c!=_cargo &&
                !c.IsAttached && !c.IsSecured && OnPad(c.transform.position)),"Contaminated pad or observer");
            if (_run.Cash!=r.cash || _run.QuotaCredit!=r.quota)
            { Outcome("early-credit","Balance changed before launch"); yield break; }
            if (Rex && (!ClearPad() || !OnPad(_cargo.transform.position) || !Loose() ||
                _truck.Body.linearVelocity.magnitude>=.15f))
            { Outcome("launch-blocked","Recheck truck, loose root and stop"); yield break; }
            r.value=_cargo.Value;
            r.contract=_run.MatchesContract(_cargo.SpeciesKey);
            r.bonusPercent=_run.BonusPercent;
            r.expected=checked(r.value+(r.contract ? r.value*r.bonusPercent/100 : 0));
            r.firstTime=NetworkTime.time;
            r.first=_bay.Launch(_run);
            double start=Time.realtimeSinceStartupAsDouble;
            r.firstLock=_run.LaunchTime;
            r.firstCash=_run.Cash;
            r.firstQuota=_run.QuotaCredit;
            r.credited=r.firstCash-r.cash==r.expected && r.firstQuota-r.quota==r.expected;
            yield return null;
            yield return _end;
            CheckNight();
            r.destroyed=!_cargo && !NetworkServer.spawned.ContainsKey(r.netId);
            if (r.first!="Launched 1 specimen" || r.firstLock<=0 || !r.destroyed)
            { Outcome("first-launch",r.first); yield break; }
            while (Time.realtimeSinceStartupAsDouble-start<4.05 || NetworkTime.time-r.firstLock<4.05)
            {
                Require(Time.realtimeSinceStartupAsDouble-start<5,"Launch clocks failed to advance");
                yield return null;
            }
            CheckNight();
            r.realDelay=Time.realtimeSinceStartupAsDouble-start;
            Require(r.realDelay<=5 && ClearPad() && !OnPad(_operator.transform.position),"Repeat window or pad invalid");
            r.secondTime=NetworkTime.time;
            r.second=_bay.Launch(_run);
            r.secondLock=_run.LaunchTime;
            r.secondCash=_run.Cash;
            r.secondQuota=_run.QuotaCredit;
            r.secondClean=r.second=="Place a loose carcass or fallen crewmate on the pad" &&
                r.secondLock==r.firstLock && r.secondCash==r.firstCash && r.secondQuota==r.firstQuota;
            if (!r.credited) { Outcome("first-credit","Incorrect initial balance change"); yield break; }
            r.duplicateTested=true;
            r.duplicateAccepted=_run.TryDeliver(r.cargoId,r.value,r.contract);
            r.finalCash=_run.Cash;
            r.finalQuota=_run.QuotaCredit;
            if (!r.secondClean || r.duplicateAccepted || r.finalCash!=r.firstCash || r.finalQuota!=r.firstQuota)
                Outcome("repeat-launch",r.second);
            else Outcome("delivered-once","Review sampled skin, contact and joint evidence separately");
        }

        private void SetupCamera()
        {
            _mesh=new Mesh();
            _camera=new GameObject("Return haul inspection").AddComponent<Camera>();
            _camera.enabled=false;
            _camera.useOcclusionCulling=false;
            _camera.clearFlags=CameraClearFlags.SolidColor;
            _camera.backgroundColor=Color.gray;
            _camera.fieldOfView=55;
            _image=new RenderTexture(960,540,24,RenderTextureFormat.ARGB32);
            Require(_image.Create(),"Camera target unavailable");
            _camera.targetTexture=_image;
            _pixels=new Texture2D(960,540,TextureFormat.RGB24,false);
            var key=_camera.gameObject.AddComponent<Light>();
            key.type=LightType.Directional;
            key.intensity=1.45f;
        }

        private void PhotoAt(string label)
        {
            var photo=new Photo { label=label, tick=_report.ticks, root=_cargo.transform.position,
                lowest=float.PositiveInfinity };
            Floor(photo.root,out photo.floorY);
            _skin.BakeMesh(_mesh,false);
            var vertices=_mesh.vertices;
            if (_bedFit) BedFitCapture.Write(_folder,label,_report.ticks,_truck,_cargo,_skin,vertices);
            photo.vertices=vertices.Length;
            Require(vertices.Length>0,"Empty cargo mesh");
            // Sparse static surface samples. Truck counts use actual solid boxes,
            // including intentional bed contact. Neither metric certifies visual fit.
            int stride=Mathf.Max(1,vertices.Length/1024);
            int strideWorst=-1;
            for (int i=0;i<vertices.Length;i+=stride)
            {
                var v=_skin.transform.TransformPoint(vertices[i]);
                photo.sampled++;
                photo.lowest=Mathf.Min(photo.lowest,v.y);
                if (Floor(v,out var y))
                {
                    photo.supported++;
                    if (v.y<y)
                    {
                        photo.belowFloor++;
                        if (Rex && y-v.y>photo.maxDepth) strideWorst=i;
                        photo.maxDepth=Mathf.Max(photo.maxDepth,y-v.y);
                    }
                }
                foreach (var box in _boxes)
                    if ((box.ClosestPoint(v)-v).sqrMagnitude<1e-8f) { photo.insideTruck++; break; }
            }
            if (Rex && (label=="pickup" || label=="pad"))
                RexReturnPair.Write(_folder,label,_report.ticks,_cargo,_joints,_hulls,_skin,vertices,strideWorst);
            var focus=_cargo.Body.worldCenterOfMass;
            _camera.transform.position=Rex
                ? focus+Vector3.up*10+_truck.transform.right*12-_truck.transform.forward*4
                : focus+Vector3.up*3.5f+_truck.transform.right*6-_truck.transform.forward*2;
            _camera.transform.LookAt(focus);
            var old=RenderTexture.active;
            try
            {
                _camera.Render();
                RenderTexture.active=_image;
                _pixels.ReadPixels(new Rect(0,0,960,540),0,0);
                _pixels.Apply();
                File.WriteAllBytes(Path.Combine(_folder,label+".png"),_pixels.EncodeToPNG());
                if (_bedFit && label=="secured") BedFitCapture.ShellOff(_folder,_report.ticks,_truck,_cargo,_skin,_camera,_image,_pixels);
            }
            finally { RenderTexture.active=old; }
            _report.photos.Add(photo);
        }
    }

    internal sealed class ReturnHaulContacts : MonoBehaviour
    {
        internal ReturnHaulContacts group;
        internal int count;
        internal string last;
        internal void ResetHits() { count=0; last=null; }
        private void OnCollisionEnter(Collision hit) => Record(hit);
        private void OnCollisionStay(Collision hit) => Record(hit);
        private void Record(Collision hit)
        {
            var sink=group ? group : this;
            if (hit.rigidbody && hit.rigidbody.TryGetComponent<ReturnHaulContacts>(out var other) &&
                (other==sink || other.group==sink)) return;
            sink.count++;
            sink.last=hit.collider.name;
        }
    }
}
#endif
