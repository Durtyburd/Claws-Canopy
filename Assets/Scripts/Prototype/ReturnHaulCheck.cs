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
    /// night. Like RexBridgeHaulCheck the observer stays out of the driving simulation.
    /// Tests server transport APIs directly, bypassing operator proximity after pickup,
    /// mapped inputs, cab interaction and the launch switch. Never edits the saved world.
    /// </summary>
    internal sealed class ReturnHaulCheck : MonoBehaviour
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
        private bool _background;
        private int _stable;
        private Vector3 _pad;

        [Serializable] private sealed class Report
        {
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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Requested()
        {
            const string flag="-cs-return-haul-check";
            var args=Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || Application.isBatchMode || args.Count(x=>x==flag)!=1 ||
                args.Count(x=>x=="-csdev")!=1 || args.Any(x=>x.StartsWith("-cs",StringComparison.OrdinalIgnoreCase)
                    && x!=flag && x!="-csdev")) return;
            var check=new GameObject("Return haul capture").AddComponent<ReturnHaulCheck>();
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
            _background=Application.runInBackground;
            Application.runInBackground=true;
            Time.captureDeltaTime=Step;
            _deadline=Time.realtimeSinceStartup+180;
            _report.run=DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")+"-UTC";
            _folder=Path.Combine(Directory.GetParent(Application.dataPath).FullName,"ReturnHaulChecks",_report.run);
            var work=Run();
            while (!_done)
            {
                try
                {
                    if (_host) Require(_manager && (_manager.SaveCheckClosed && !NetworkServer.listen),"Isolation lost");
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
                _trace?.Dispose();
                if (_winch) _winch.Reel(false);
                if (_truck) { _truck.SetDriverInput(0,0,true); _truck.SetDriven(false); }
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
                Application.runInBackground=_background;
            }
            try
            {
                _report.error=error??"";
                _report.complete=error==null;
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
            _trace.WriteLine("tick,time,phase,segment,gas,steer,brake,x,y,z,yaw,speed,grounded,road,rootX,rootY,rootZ,comX,comY,comZ,id,net,attached,owned,secured,count,frozen,partsFrozen,cable,slotGap,jointGap,truckContacts,loadContacts,truckOther,loadOther,cash,quota,status");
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
            yield return new WaitForSeconds(.65f);
            CheckNight();
            _truck=FindObjectsByType<PrototypeTruck>(FindObjectsSortMode.None).Single();
            _winch=_truck.GetComponent<PrototypeWinch>();
            _bay=PrototypeDeliveryBay.Current;
            Require(_bay && _winch && !_winch.Target && _winch.SecuredCount==0 && !_truck.IsDriven,"Empty truck");
            _pad=new Vector3(_bay.transform.position.x,.16f,_bay.transform.position.z);
            _report.pad=_pad;
            Require(Vector3.Distance(_pad,new Vector3(11,.16f,0))<.001f,"Pad moved");
            foreach (var animal in FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None))
            {
                if (animal.enabled) { animal.enabled=false; _paused.Add(animal); }
                var item=animal.GetComponent<PrototypeCarcass>();
                if (item && !animal.IsDead && item.SpeciesKey=="Raptor" && (!_cargo || item.netId<_cargo.netId))
                { _cargo=item; _target=animal; }
            }
            Require(_cargo && !_cargo.IsLarge && _cargo.netId!=0 && !string.IsNullOrEmpty(_cargo.CargoId),"No live Raptor");
            _report.cargoId=_cargo.CargoId;
            _report.netId=_cargo.netId;
            _report.cash=_run.Cash;
            _report.quota=_run.QuotaCredit;
            var yaw=Quaternion.Euler(0,270,0);
            _truck.ResetAtBase(Route[0]+Vector3.up*.4656f,yaw);
            _truck.Body.interpolation=RigidbodyInterpolation.None;
            var motor=_cargo.GetComponent<CharacterController>();
            motor.enabled=false;
            _cargo.transform.SetPositionAndRotation(new Vector3(28,.2356f,40),yaw);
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
                _skin.sharedMesh.name.StartsWith("Fallen ") && _boxes.Length==2,"Unexpected Raptor or truck rig");
            _report.joints=_joints.Length;
            _report.parts=_parts.Length;
            yield return new WaitForSeconds(2);
            var center=_cargo.Body.worldCenterOfMass;
            // Last actor placement, before the pickup. Keep the local crew off the cable.
            Require(_operator.ApplyDevelopmentAction(0),"Stage local observer");
            _operator.SetFixtureMovement(true);
            _ownedInput=true;
            Require(_operator.StageDevelopmentView(new Vector3(center.x,.20f,center.z+2),center),"Actor staging");
            Physics.SyncTransforms();
            yield return _end;
            CheckNight();
            _report.observer=_operator.transform.position;
            _report.pickup=_cargo.Body.worldCenterOfMass;
            _report.hookDistance=Vector3.Distance(_report.observer,_report.pickup);
            _report.initialCable=Cable();
            _report.hookSpeed=_truck.Body.linearVelocity.magnitude;
            _report.hookClear=_winch.HasClearHookPath(_cargo,_operator.transform);
            _report.cableClear=!Physics.RaycastAll(_report.pickup,(_truck.WinchPoint.position-_report.pickup).normalized,
                _report.initialCable,~0,Ignore).Any(h=>!h.collider.transform.IsChildOf(_truck.transform) &&
                    !h.collider.transform.IsChildOf(_cargo.transform));
            SetupCamera();
            _truckHits=_truck.gameObject.AddComponent<ReturnHaulContacts>();
            foreach (var part in _parts)
            {
                var contact=part.gameObject.AddComponent<ReturnHaulContacts>();
                if (!_loadHits) _loadHits=contact;
                contact.group=_loadHits;
            }
            Sample("pickup",-1,0,0,true);
            PhotoAt("pickup");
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
                if (!_winch.TrySecure()) continue;
                _report.secured=true;
                break;
            }
            _winch.Reel(false);
            if (!_report.secured) { Outcome("reel-timeout",_winch.Status); yield break; }
            for (int i=0;i<25;i++)
            {
                yield return _end;
                Sample("bed",-1,0,0,true);
            }
            PhotoAt("secured");
            _truck.SetDriven(true);
            var drive=Drive(false);
            while (drive.MoveNext()) yield return drive.Current;
            if (!string.IsNullOrEmpty(_report.outcome)) yield break;
            var unload=Unload();
            while (unload.MoveNext()) yield return unload.Current;
            if (!string.IsNullOrEmpty(_report.outcome)) yield break;
            var clear=Drive(true);
            while (clear.MoveNext()) yield return clear.Current;
            if (!string.IsNullOrEmpty(_report.outcome)) yield break;
            var launch=Launch();
            while (launch.MoveNext()) yield return launch.Current;
        }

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
            float gap=Vector3.Distance(com,_truck.transform.TransformPoint(new Vector3(-.65f,1.1f,-1.25f)));
            float joint=_joints.Max(j=>Vector3.Distance(j.transform.TransformPoint(j.anchor),
                j.connectedBody.transform.TransformPoint(j.connectedAnchor)));
            _trace.WriteLine(F($"{++_report.ticks},{now:R},{phase},{segment},{gas:R},{steer:R},{brake},{V(p)},{_truck.transform.eulerAngles.y:R},{_truck.Body.linearVelocity.magnitude:R},{_truck.IsGroundedForDriving},{road:R},")+
                F($"{V(_cargo.transform.position)},{V(com)},{_cargo.CargoId},{_cargo.netId},{_cargo.IsAttached},{_cargo.IsClaimedBy(_winch.netId)},{_cargo.IsSecured},{_winch.SecuredCount},{_cargo.Body.isKinematic},{_parts.Count(b=>b.isKinematic)},{Cable():R},{gap:R},{joint:R},")+
                F($"{_truckHits.count},{_loadHits.count},{Clean(_truckHits.last)},{Clean(_loadHits.last)},{_run.Cash},{_run.QuotaCredit},{Clean(_winch.Status)}"));
            _truckHits.ResetHits();
            _loadHits.ResetHits();
        }

        // Advance a lookahead point along the polyline, without changing truck pose.
        private IEnumerator Drive(bool clearing)
        {
            int end=clearing ? 12 : 11;
            int s=clearing ? 12 : 1;
            _stable=0;
            bool turn=false, camp=false;
            for (int tick=0;tick<(clearing ? 750 : 3000);tick++)
            {
                var p=Flat(_truck.Body.position);
                while (s<end && (Vector3.Dot(p-Route[s],Route[s]-Route[s-1])>=0 ||
                    Vector3.Distance(p,Route[s])<.35f)) s++;
                var direction=(Route[s]-Route[s-1]).normalized;
                var closest=Route[s-1]+direction*Mathf.Clamp(Vector3.Dot(p-Route[s-1],direction),0,
                    Vector3.Distance(Route[s-1],Route[s]));
                if (Vector3.Distance(p,closest)>3)
                { Outcome("route-departure","Segment "+s); yield break; }
                var aim=closest;
                float look=3.3f;
                for (int i=s;i<=end && look>0;i++)
                {
                    float d=Vector3.Distance(aim,Route[i]);
                    aim=Vector3.MoveTowards(aim,Route[i],look);
                    look-=d;
                }
                float left=Vector3.Dot(Route[end]-p,(Route[end]-Route[end-1]).normalized);
                float speed=Flat(_truck.Body.linearVelocity).magnitude;
                bool stop=s==end && left<=.30f;
                float desired=s==end ? Mathf.Clamp(left*1.45f,.8f,3) : 3;
                bool brake=stop || speed>desired+.4f;
                float gas=brake ? 0 : Mathf.Clamp01((desired-speed)*.55f+.06f*desired);
                float steer=stop ? 0 : Mathf.Clamp(Vector3.SignedAngle(Flat(_truck.transform.forward),aim-p,Vector3.up)/38,-1,1);
                _truck.SetDriverInput(gas,steer,brake);
                yield return _end;
                Sample(clearing ? "clear" : "drive",s,gas,steer,brake);
                if (_truck.Body.linearVelocity.magnitude>5)
                { Outcome("speed","Exceeded controlled approach speed"); yield break; }
                if (clearing ? !Loose() : (!_cargo.IsSecured || !_cargo.IsClaimedBy(_winch.netId) ||
                    _winch.SecuredCount!=1 || !_parts.All(b=>b.isKinematic)))
                { Outcome("transport-state","Segment "+s); yield break; }
                if (!clearing && !turn && s>=4) { turn=true; PhotoAt("turn"); }
                if (!clearing && !camp && s>=8) { camp=true; PhotoAt("camp"); }
                _stable=stop && _truck.Body.linearVelocity.magnitude<.15f ? _stable+1 : 0;
                if (_stable<10) continue;
                if (Vector3.Distance(Flat(_truck.Body.position),Route[end])>1 ||
                    Mathf.Abs(Mathf.DeltaAngle(_truck.transform.eulerAngles.y,90))>15)
                    Outcome("stop-miss","Segment "+s);
                yield break;
            }
            Outcome(clearing ? "clear-timeout" : "route-timeout","Segment "+s);
        }

        private IEnumerator Unload()
        {
            _report.dock=_truck.Body.position;
            _report.dockYaw=_truck.transform.eulerAngles.y;
            _report.dockSpeed=_truck.Body.linearVelocity.magnitude;
            _report.releaseTarget=_truck.transform.TransformPoint(new Vector3(3.5f,.5f,-1));
            PhotoAt("dock");
            var intent=_winch.ObservedIntent(false);
            _report.unloaded=intent==PrototypeWinch.Intent.Unload &&
                _winch.TryOperate((byte)intent,_winch.OperationRevision);
            if (!_report.unloaded) { Outcome("unload-refused",_winch.Status); yield break; }
            _report.released=_cargo.Body.position;
            if (!Loose() || Vector3.Distance(_report.releaseTarget,_report.released)>.01f)
            { Outcome("release-mismatch","Check released pose and dynamic parts"); yield break; }
            for (int i=0;i<50;i++)
            {
                _truck.SetDriverInput(0,0,true);
                yield return _end;
                Sample("release",11,0,0,true);
            }
            _report.loose=Loose();
            PhotoAt("release");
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
            if (r.first!="Launched 1 specimens" || r.firstLock<=0 || !r.destroyed)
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
            photo.vertices=vertices.Length;
            Require(vertices.Length>0,"Empty Raptor mesh");
            // Sparse static surface samples. Truck counts use actual solid boxes,
            // including intentional bed contact. Neither metric certifies visual fit.
            int stride=Mathf.Max(1,vertices.Length/1024);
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
                        photo.maxDepth=Mathf.Max(photo.maxDepth,y-v.y);
                    }
                }
                foreach (var box in _boxes)
                    if ((box.ClosestPoint(v)-v).sqrMagnitude<1e-8f) { photo.insideTruck++; break; }
            }
            var focus=_cargo.Body.worldCenterOfMass;
            _camera.transform.position=focus+Vector3.up*3.5f+_truck.transform.right*6-_truck.transform.forward*2;
            _camera.transform.LookAt(focus);
            var old=RenderTexture.active;
            try
            {
                _camera.Render();
                RenderTexture.active=_image;
                _pixels.ReadPixels(new Rect(0,0,960,540),0,0);
                _pixels.Apply();
                File.WriteAllBytes(Path.Combine(_folder,label+".png"),_pixels.EncodeToPNG());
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
