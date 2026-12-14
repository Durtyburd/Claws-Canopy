#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Pre-night solo host survey. Run a graphical Windows development forest player with
    /// -csdev -cs-bank-egress-check only. No scene component, save selection or night start.
    /// Uses the existing TruckExitCheck staging helpers and the ordinary movement receiver.
    /// A completed capture can contain refusals, drift, blocked walks and immersed cameras.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    internal sealed class BankEgressCheck : MonoBehaviour
    {
        private const float Step = .02f;
        private const QueryTriggerInteraction Ignore = QueryTriggerInteraction.Ignore;
        private readonly WaitForFixedUpdate _physics = new WaitForFixedUpdate();
        private readonly WaitForEndOfFrame _render = new WaitForEndOfFrame();
        private PrototypeSessionManager _manager;
        private PrototypePlayer _player;
        private PrototypeTruck _truck;
        private CharacterController _motor;
        private Camera _camera;
        private Collider[] _shapes;
        private Action<Vector2,float,float,bool,bool,bool,bool,bool> _input;
        private FieldInfo _low;
        private string _folder;
        private bool _owns, _done;
        private float _deadline, _oldCapture;
        private bool _oldBackground;
        private readonly Report _report = new Report();

        [Serializable] private sealed class Report
        {
            public string run, scene, error;
            public bool complete, preNight, solo, slotless, listening;
            public float step;
            public List<Trial> trials = new List<Trial>();
        }

        [Serializable] private sealed class Trial
        {
            public string name, outcome, first;
            public Vector3 survey, rayStart, floor, normal, returned, actual;
            public bool allowed, detached;
            public Vector3[] route = Array.Empty<Vector3>();
            public List<Sample> ticks = new List<Sample>();
            public List<View> views = new List<View>();
        }

        [Serializable] private sealed class Sample
        {
            public string phase, support;
            public int tick, waypoint, flags;
            public float time, bottom, supportY, up, height;
            public Vector3 truck, velocity, feet;
            public Quaternion rotation;
            public bool attached, grounded, crouched, enabled, driven;
            public string[] truckIncursions, standingOverlaps;
        }

        [Serializable] private sealed class View
        {
            public string phase;
            public int tick, frame;
            public bool requestedLow, crouched;
            public float time, height, eyeHeight, immersion, calculated, requestedImmersion;
            public Vector3 feet, camera, expected, requested;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Requested()
        {
            const string flag = "-cs-bank-egress-check";
            var args = Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || Application.isBatchMode || args.Count(x=>x=="-csdev")!=1 ||
                args.Count(x=>x==flag)!=1 || args.Any(x=>x.StartsWith("-cs",StringComparison.OrdinalIgnoreCase)
                && x!="-csdev" && x!=flag)) return;
            var check = new GameObject("Bank egress capture").AddComponent<BankEgressCheck>();
            check.StartCoroutine(check.Guard());
        }

        private static void Require(bool ok,string why)
        {
            if (!ok) throw new InvalidOperationException(why);
        }

        private IEnumerator Guard()
        {
            _oldCapture = Time.captureDeltaTime;
            _oldBackground = Application.runInBackground;
            Application.runInBackground = true;
            Time.captureDeltaTime = Step;
            _deadline = Time.realtimeSinceStartup+90;
            _report.run = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")+"-UTC";
            _folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName,"BankEgressChecks",_report.run);
            var work = Run();
            while (!_done)
            {
                try
                {
                    if (!work.MoveNext()) { Finish(null); yield break; }
                }
                catch (Exception e) { Finish(e.ToString()); yield break; }
                yield return work.Current;
            }
        }

        private void Update()
        {
            if (!_done && Time.realtimeSinceStartup>_deadline) Finish("Capture timeout");
        }

        private void OnDisable()
        {
            if (!_done && _folder!=null) Finish("Capture disabled");
        }

        private void Write()
        {
            File.WriteAllText(Path.Combine(_folder,"result.json"),JsonUtility.ToJson(_report));
        }

        private void Finish(string error)
        {
            if (_done) return;
            _done = true;
            try
            {
                if (_owns && _player) _player.SetFixtureMovement(false);
                _report.complete = error==null;
                _report.error = error ?? "";
                Write();
                File.WriteAllText(Path.Combine(_folder,"result.txt"),
                    error==null ? "PASS capture only" : "FAIL "+error);
            }
            catch (Exception e) { error = e.ToString(); }
            finally
            {
                Time.captureDeltaTime = _oldCapture;
                Application.runInBackground = _oldBackground;
                if (error!=null) Debug.LogError(error);
                Application.Quit(error==null ? 0 : 1);
            }
        }

        private void CheckHost()
        {
            _report.step = Time.fixedDeltaTime;
            _report.solo = _player && _player.isOwned && _player.isLocalPlayer && _player.isServer &&
                NetworkServer.active && NetworkClient.ready && NetworkServer.connections.Count==1 &&
                PrototypePlayer.Active.Count==1;
            _report.slotless = _manager && _manager.ExitCheckSlotless;
            _report.preNight = _manager && _manager.Run && !_manager.Run.IsNightActive;
            _report.listening = NetworkServer.listen;
            Require(_report.solo && _report.slotless && _report.preNight && !_report.listening,
                "Expected pre-night solo slotless host without listener");
            Require(Mathf.Abs(_report.step-Step)<1e-6f && Time.timeScale==1 && _player.IsAlive &&
                !_player.DebugFlightActive && !_player.Seated && !_truck.Body.isKinematic,"Simulation changed");
        }

        // Match TruckExitCheck's pre-physics brake even if the local input queue is empty.
        private void FixedUpdate()
        {
            if (!_done && _owns && _player && _player.ExitCheckAttached) _player.BrakeExitFixture();
        }

        private IEnumerator Run()
        {
            Directory.CreateDirectory(_folder);
            _report.scene = SceneManager.GetActiveScene().name;
            Write();
            yield return null;
            _manager = FindAnyObjectByType<PrototypeSessionManager>();
            Require(_report.scene=="LoggingForestBlockout" && GameObject.Find("South sloping riverbank") &&
                GameObject.Find("River bed") && _manager && _manager.ExitCheckSlotless &&
                _manager.mode==NetworkManagerMode.Offline && !NetworkServer.active && !NetworkClient.active,
                "Expected offline forest lobby with bank and bed");
            NetworkServer.listen = false;
            _manager.StartHost();
            while (!NetworkClient.ready || !NetworkClient.localPlayer || !_manager.Run) yield return null;
            _player = NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            _motor = _player.GetComponent<CharacterController>();
            _truck = FindObjectsByType<PrototypeTruck>(FindObjectsSortMode.None).Single();
            yield return _physics;
            CheckHost();
            Require(_player.InShip && _truck.isServer && !_truck.IsDriven && _motor.transform.lossyScale==Vector3.one,
                "Unexpected initial crew or truck");
            _truck.Body.interpolation = RigidbodyInterpolation.None;
            _shapes = _truck.GetComponentsInChildren<Collider>().Where(c=>c.enabled && !c.isTrigger &&
                c.attachedRigidbody==_truck.Body).ToArray();
            Require(_shapes.Length==6 && _shapes.OfType<BoxCollider>().Count()==2 &&
                _shapes.OfType<SphereCollider>().Count()==4,"Truck envelope changed");
            _camera = _player.transform.Find("Local player view").GetComponent<Camera>();
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            _low = typeof(PrototypePlayer).GetField("low",flags);
            var method = typeof(PrototypePlayer).GetMethod("ReceiveMovement",flags);
            Require(_low!=null && _low.FieldType==typeof(bool) && method!=null,"Movement signature changed");
            _input = (Action<Vector2,float,float,bool,bool,bool,bool,bool>)Delegate.CreateDelegate(
                typeof(Action<Vector2,float,float,bool,bool,bool,bool,bool>),_player,method);
            _player.SetFixtureMovement(true);
            _owns = true;
            foreach (string name in new[]{"direct","southwest","bed"})
            {
                var trial = new Trial { name=name, survey=name=="bed" ?
                    new Vector3(-23.58128f,-2.75f,69) : new Vector3(-23.6f,-1.24071f,65.4f) };
                _report.trials.Add(trial);
                var routine = Observe(trial);
                while (routine.MoveNext()) yield return routine.Current;
                Write();
            }
        }

        private static string PathOf(Collider c)
        {
            string path=c.name;
            for (var p=c.transform.parent;p;p=p.parent) path=p.name+"/"+path;
            return path;
        }

        private RaycastHit Support(Vector3 origin,bool ignoreTruck)
        {
            return Physics.RaycastAll(origin,Vector3.down,12,~0,Ignore)
                .Where(h=>!h.transform.IsChildOf(_player.transform) && (!ignoreTruck || h.rigidbody!=_truck.Body))
                .OrderBy(h=>h.distance).FirstOrDefault();
        }

        // Placement only at a case boundary. Keep the dynamic body awake on the actual
        // bank, clearing the surveyed center and all four wheel supports by at least 8 cm.
        private void Stage(Trial trial)
        {
            var body = _truck.Body;
            _truck.SetDriven(false);
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            body.transform.SetPositionAndRotation(trial.survey+Vector3.up*6,Quaternion.identity);
            Physics.SyncTransforms();
            float drop = _shapes.Min(c=>c.bounds.min.y)-trial.survey.y;
            foreach (var wheel in _shapes.OfType<SphereCollider>())
            {
                var h=Support(wheel.bounds.center,true);
                if (h.collider) drop=Mathf.Min(drop,wheel.bounds.min.y-h.point.y);
            }
            body.transform.position+=Vector3.up*(.08f-drop);
            Physics.SyncTransforms();
            body.WakeUp();
            _player.StageExitDriver(_truck);
            _player.BrakeExitFixture();
            Physics.SyncTransforms();
        }

        private string[] Incursions()
        {
            var list=new List<string>();
            foreach (var c in _shapes)
            {
                foreach (var other in Physics.OverlapBox(c.bounds.center,c.bounds.extents,Quaternion.identity,~0,Ignore))
                {
                    if (other.attachedRigidbody==_truck.Body || other.transform.IsChildOf(_player.transform)) continue;
                    if (Physics.ComputePenetration(c,c.transform.position,c.transform.rotation,other,
                        other.transform.position,other.transform.rotation,out _,out float depth))
                        list.Add(FormattableString.Invariant($"{c.name}/{PathOf(other)} depth={depth:R}"));
                }
            }
            return list.ToArray();
        }

        private void Record(Trial t,string phase,int tick,int index=-1)
        {
            CheckHost();
            var p=_player.transform.position;
            var h=Support(p+Vector3.up*.35f,false);
            t.ticks.Add(new Sample {
                phase=phase,tick=tick,time=Time.fixedTime,waypoint=index,feet=p,
                truck=_truck.Body.position,velocity=_truck.Body.linearVelocity,rotation=_truck.Body.rotation,
                bottom=_shapes.Min(c=>c.bounds.min.y),truckIncursions=Incursions(),
                attached=_player.ExitCheckAttached,driven=_truck.IsDriven,enabled=_motor.enabled,
                grounded=_motor.enabled && _motor.isGrounded,flags=_motor.enabled ? (int)_motor.collisionFlags : 0,
                crouched=(bool)_low.GetValue(_player),height=_motor.height,
                support=h.collider ? PathOf(h.collider) : "",supportY=h.point.y,up=h.normal.y,
                standingOverlaps=Physics.OverlapCapsule(p+Vector3.up*.3f,p+Vector3.up*1.5f,.3f,~0,Ignore)
                    .Where(c=>!c.transform.IsChildOf(_player.transform)).Select(PathOf).ToArray()
            });
        }

        private void Probe(Trial t)
        {
            var root=_truck.transform;
            var local=root.InverseTransformPoint(_truck.ExitPoint.position);
            var facing=Vector3.ProjectOnPlane(root.forward,Vector3.up);
            if (facing.sqrMagnitude>=.01f)
            {
                t.rayStart=root.position+Quaternion.LookRotation(facing)*new Vector3(local.x,0,local.z);
                t.rayStart.y=t.ticks.Last().bottom+3.25f;
                if (Physics.Raycast(t.rayStart,Vector3.down,out var hit,4.5f,~0,Ignore))
                {
                    t.first=PathOf(hit.collider);
                    t.floor=hit.point;
                    t.normal=hit.normal;
                }
            }
            t.allowed=_truck.TryDriverExit(out t.returned);
            _player.AttemptTruckExit();
            Physics.SyncTransforms();
            t.detached=!_player.ExitCheckAttached;
            t.actual=_player.transform.position;
            Record(t,"exit",0);
        }

        // End-of-frame observes the real local view after LateUpdate. Retain both
        // expected views so a blocked stand is distinct from an incorrect camera.
        private void ReadView(Trial t,string phase,int tick,bool low)
        {
            CheckHost();
            Require(_camera && _camera.isActiveAndEnabled && _player.Weather!=null,"Missing local view");
            var feet=_player.transform.position;
            var eye=_camera.transform.position;
            var requested=feet+Vector3.up*(low ? .65f : 1.65f);
            t.views.Add(new View {
                phase=phase,tick=tick,frame=Time.frameCount,time=Time.fixedTime,feet=feet,camera=eye,
                requestedLow=low,crouched=(bool)_low.GetValue(_player),height=_motor.height,
                expected=_player.ViewPosition,eyeHeight=_player.EyeHeight,requested=requested,
                immersion=_player.Weather.Immersion,calculated=RiverNightView.Submerged(eye),
                requestedImmersion=RiverNightView.Submerged(requested)
            });
        }

        private IEnumerator Pose(Trial t,string phase,int ticks,bool low)
        {
            for (int i=1;i<=ticks;i++)
            {
                _input(Vector2.zero,180,0,false,low,false,false,false);
                yield return _physics;
                Record(t,phase,i);
            }
            yield return _render;
            ReadView(t,phase,ticks,low);
        }

        private static Vector3 Delta(Vector3 goal,Vector3 feet) =>
            Vector3.ProjectOnPlane(goal-feet,Vector3.up);

        private IEnumerator Observe(Trial t)
        {
            Stage(t);
            Record(t,"settle",0);
            for (int i=1;i<=50;i++)
            {
                yield return _physics;
                Record(t,"settle",i);
            }
            Require(_truck.IsDriven && _player.ExitCheckAttached && !_motor.enabled,"Driver staging lost");
            Probe(t);
            if (!t.detached)
            {
                t.outcome="refused";
                yield break;
            }
            foreach (string phase in new[]{"standing","crouch","standAgain"})
            {
                var pose=Pose(t,phase,phase=="standing" ? 50 : 25,phase=="crouch");
                while (pose.MoveNext()) yield return pose.Current;
            }
            if (t.name=="bed")
            {
                t.outcome="comparison";
                yield break;
            }

            t.route=t.name=="direct" ?
                new[]{new Vector3(t.actual.x,0,62),new Vector3(-26,0,61.5f),new Vector3(-26,0,58)} :
                new[]{new Vector3(-32,0,62),new Vector3(-32,0,58)};
            int next=0;
            for (int i=1;i<=300 && next<t.route.Length;i++)
            {
                var delta=Delta(t.route[next],_player.transform.position);
                float yaw=Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg;
                _input(Vector2.up,yaw,0,false,false,false,false,false);
                yield return _physics;
                Record(t,"walk",i,next);
                if (Delta(t.route[next],_player.transform.position).magnitude<=.12f) next++;
            }
            t.outcome=next==t.route.Length ? "reached" : "incomplete";
            var hold=Pose(t,"hold",25,false);
            while (hold.MoveNext()) yield return hold.Current;
        }
    }
}
#endif
