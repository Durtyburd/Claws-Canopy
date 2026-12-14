#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Mirror;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// One local Windows host per trial. Launch the isolated forest preview with
    /// -csdev -cs-rex-bridge-check -cs-crossing west-north (also west-south,
    /// east-north or east-south). No listener, prefab changes or replacement road.
    /// Stage only before hauling. The physical truck, winch, carcass and rails do
    /// all movement and collision work. Inspect images as well as the numeric result.
    /// </summary>
    public sealed class RexBridgeHaulCheck : MonoBehaviour
    {
        private const float Dt = .02f;
        // Provisional technical gate. The trace retains all sub-threshold penetrations.
        private const float DeckTolerance = .05f;
        private PrototypeTruck _truck;
        private PrototypeWinch _winch;
        private PrototypeCarcass _cargo;
        private SkinnedMeshRenderer _skin;
        private ConfigurableJoint[] _joints;
        private Collider[] _hulls;
        private bool _trialHead;

        // Opt-in comparison only. Fit overlapping spheres to the forward
        // silhouette in the actual death pose, then let the head carry them.
        private void FitTrialHead()
        {
            var head=Array.Find(_cargo.GetComponentsInChildren<Rigidbody>(),part=>part.name=="Head_M");
            Require(head,"Missing head body");
            var root=_cargo.transform;
            var forward=root.forward;
            var origin=head.transform.position;
            var vertices=_baked.vertices;
            var world=_skin.transform.localToWorldMatrix;
            float end=0;
            for(int i=0;i<vertices.Length;i++)
            {
                vertices[i]=world.MultiplyPoint3x4(vertices[i]);
                end=Mathf.Max(end,Vector3.Dot(vertices[i]-origin,forward));
            }
            Require(end>.5f && end<5,"Unexpected muzzle extent "+end);
            var scale=head.transform.lossyScale;
            float unit=Mathf.Max(Mathf.Abs(scale.x),Mathf.Abs(scale.y),Mathf.Abs(scale.z));
            var previous=_cargo.GetComponentsInChildren<Collider>();
            int sections=Mathf.CeilToInt(end/.50f);
            for(int i=0;i<sections;i++)
            {
                float depth=end*(i+.5f)/sections;
                var bounds=new Bounds();
                int count=0;
                foreach(var v in vertices)
                {
                    if(Mathf.Abs(Vector3.Dot(v-origin,forward)-depth)>end*.55f/sections) continue;
                    if(count++==0) bounds=new Bounds(v,Vector3.zero);
                    else bounds.Encapsulate(v);
                }
                if(count==0) continue;
                float radius=0;
                foreach(var v in vertices)
                    if(Mathf.Abs(Vector3.Dot(v-origin,forward)-depth)<=end*.55f/sections)
                        radius=Mathf.Max(radius,Vector3.Distance(v,bounds.center));
                var sphere=head.gameObject.AddComponent<SphereCollider>();
                sphere.center=head.transform.InverseTransformPoint(bounds.center);
                sphere.radius=Mathf.Clamp(radius+.05f,.25f,1.05f)/unit;
                foreach(var other in previous)
                    if(other.enabled && other.attachedRigidbody!=head) Physics.IgnoreCollision(sphere,other,true);
                Debug.Log($"Head trial section={i} depth={depth:F3} count={count} radius={sphere.radius*unit:F3}");
            }
            head.ResetCenterOfMass();
            head.ResetInertiaTensor();
        }
        private BoxCollider[] _rails;
        private Vector3 _center, _forward;
        private float _halfSpan;
        private float _flatHalfWidth, _maxDepth;
        private int _deckFrames, _belowFrames, _maxBelow, _depthStep = -1, _depthVertex = -1;
        private string _trial, _folder;
        private float _deadline, _previousDt;
        private bool _done;
        private int _ticks, _samples, _photos;
        private Mesh _baked;
        private readonly List<Vector3> _points = new List<Vector3>();
        private int[] _indices;
        private float[] _baseline;
        private float _maxGap, _maxGrowth, _maxRatio, _minMargin = float.PositiveInfinity;
        private int _peakTriangle, _peakTick, _maxStretched, _railFrames;
        private int _skinFrames, _hullFrames, _blank;
        private float _minSkin = float.PositiveInfinity, _minHull = float.PositiveInfinity;
        private string _closest;
        private float _rear, _nose, _furthest, _lastProgress;
        private StreamWriter _trace;
        private Camera _camera;
        private RenderTexture _image;
        private Texture2D _pixels;
        private RexRailObserver _observer;
        private DeckPair _pair;
        private bool _exportPoses, _crossed;
        private BinaryWriter _poses;
        private bool _trialEnvelope;
        private TowEnvelope _envelope;
        private bool _traceContacts;
        private ContactTrace _contacts;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartRequested()
        {
            var args = Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || !Array.Exists(args, a => a == "-csdev") ||
                !Array.Exists(args, a => a == "-cs-rex-bridge-check")) return;
            foreach (var a in args)
                if (a.StartsWith("-cs", StringComparison.OrdinalIgnoreCase) && a != "-csdev" &&
                    a != "-cs-rex-bridge-check" && a != "-cs-head-fit" && a != "-cs-crossing" &&
                    a != "-cs-tow-pose-sweep" && a != "-cs-tow-envelope" && a != "-cs-tow-contact-trace") return;
            bool envelope = Array.IndexOf(args, "-cs-tow-envelope") >= 0;
            if (envelope && Array.IndexOf(args, "-cs-head-fit") >= 0)
            {
                Debug.LogError("Head fit and envelope are separate trials");
                Application.Quit(2);
                return;
            }
            int index = Array.IndexOf(args, "-cs-crossing");
            string trial = index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
            bool contacts = Array.IndexOf(args, "-cs-tow-contact-trace") >= 0;
            if (contacts && (!envelope || trial != "west-north"))
            {
                Debug.LogError("Contact trace requires -cs-tow-envelope -cs-crossing west-north");
                Application.Quit(2);
                return;
            }
            if (index != Array.LastIndexOf(args, "-cs-crossing") ||
                (trial != "west-north" && trial != "west-south" && trial != "east-north" && trial != "east-south") ||
                Application.isBatchMode)
            {
                Debug.LogError("Expected one valid crossing in a graphical development player");
                Application.Quit(2);
                return;
            }
            var test = new GameObject("Local Rex crossing").AddComponent<RexBridgeHaulCheck>();
            test._trialHead=Array.IndexOf(args,"-cs-head-fit")>=0;
            test._trialEnvelope = envelope;
            test._traceContacts = contacts;
            test._exportPoses = envelope || Array.IndexOf(args, "-cs-tow-pose-sweep") >= 0;
            test._trial = trial;
            test._folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, test._trialHead ? "RexHeadFitChecks" : "RexBridgeChecks", trial);
            if (envelope)
                test._folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName,
                    contacts ? "RexTowContactChecks" : "RexEnvelopeChecks", trial);
            else if (test._exportPoses)
                test._folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName,
                    "RexTowPoseChecks", test._trialHead ? "head-fit" : "baseline", trial);
            test._deadline = Time.realtimeSinceStartup + 155;
            test._previousDt = Time.captureDeltaTime;
            test.StartCoroutine(test.Guard(test.Run()));
        }

        private static void Require(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException(detail);
        }

        private void FixedUpdate()
        {
            _ticks++;
            _contacts?.BeginStep();
        }

        private void Update()
        {
            if (!_done && Time.realtimeSinceStartup > _deadline) Finish(false, "Wall timeout");
        }

        private IEnumerator Guard(IEnumerator work)
        {
            while (!_done)
            {
                object next;
                try
                {
                    if (!work.MoveNext()) break;
                    next = work.Current;
                }
                catch (Exception ex) { Finish(false, ex.ToString()); yield break; }
                yield return next;
            }
            if (!_done) Finish(true, "Full load clear and stopped");
        }

        private IEnumerator Run()
        {
            Directory.CreateDirectory(_folder);
            if (_traceContacts) _contacts = new ContactTrace(this);
            if (_exportPoses)
                _poses = new BinaryWriter(new FileStream(Path.Combine(_folder, "towPose.bin"),
                    FileMode.Create, FileAccess.Write, FileShare.Read, 65536));
            File.WriteAllText(Path.Combine(_folder, "deckPair.txt"), "Awaiting peak deck sample");
            File.WriteAllText(Path.Combine(_folder, "result.txt"), "RUNNING " + DateTime.UtcNow.ToString("O"));
            yield return null;
            var manager = FindAnyObjectByType<PrototypeSessionManager>();
            Require(manager && manager.mode == NetworkManagerMode.Offline &&
                !NetworkServer.active && !NetworkClient.active, "Expected offline session");
            NetworkServer.listen = false;
            manager.StartHost();
            float timeout = Time.realtimeSinceStartup + 20;
            while (!NetworkClient.ready || !NetworkClient.localPlayer)
            {
                Require(Time.realtimeSinceStartup < timeout, "No local host");
                yield return null;
            }
            var player = NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            Require(player && !NetworkServer.listen && PrototypePlayer.Active.Count == 1, "Local host required");
            manager.BeginOrEndNight(player);
            yield return new WaitForSeconds(.65f);
            Require(manager.Run.IsNightActive && player.ApplyDevelopmentAction(0), "Cannot stage observer");
            _truck = FindAnyObjectByType<PrototypeTruck>();
            _winch = _truck.GetComponent<PrototypeWinch>();
            SelectSpan();
            // Freeze wildlife decisions only. All original geometry and physics remain.
            foreach (var animal in FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None))
            {
                animal.enabled = false;
                var body = animal.GetComponent<PrototypeCarcass>();
                if (body.SpeciesKey == "TRex" && !animal.IsDead) _cargo = body;
            }
            Require(_cargo && _cargo.IsLarge && Mathf.Abs(_cargo.BodyLengthMetres - 12) < .001f &&
                Mathf.Abs(_cargo.FittedDimensionsMetres.z - 12) < .01f, "No full-size 12 m adult");
            Require(Mathf.Approximately(Time.fixedDeltaTime, Dt) && Mathf.Approximately(Time.timeScale, 1), "Expected 50 Hz");
            Time.captureDeltaTime = Dt;
            var rotation = Quaternion.LookRotation(_forward);
            var truckStart = _center - _forward * (_halfSpan + 6);
            _truck.ResetAtBase(truckStart + Vector3.up * .35f, rotation);
            var motor = _cargo.GetComponent<CharacterController>();
            motor.enabled = false;
            _cargo.transform.SetPositionAndRotation(truckStart - 10 * _forward + Vector3.up * .12f, rotation);
            Physics.SyncTransforms();
            motor.enabled = true;
            _skin = Array.Find(_cargo.GetComponentsInChildren<SkinnedMeshRenderer>(), s => s.enabled);
            Require(_skin, "Missing T. rex skin");
            _skin.updateWhenOffscreen = true;
            yield return new WaitForSeconds(.6f);
            var end = new WaitForEndOfFrame();
            yield return end;
            _baked = new Mesh();
            _skin.BakeMesh(_baked, false);
            _indices = _baked.triangles;
            _baseline = EdgeLengths(_baked.vertices);
            _cargo.GetComponent<PrototypeHuntTarget>().TakeDamage(10000);
            var rig = _cargo.GetComponent<PrototypeCreatureRagdoll>();
            _joints = _cargo.GetComponentsInChildren<ConfigurableJoint>();
            if (_trialHead) FitTrialHead();
            _hulls = _cargo.GetComponentsInChildren<Collider>();
            Require(rig && rig.IsActive && _joints.Length == 14 && rig.ArticulatedBodyCount == 14 &&
                _skin.sharedMesh.name.StartsWith("Fallen "), "Missing adult articulated skin");
            _pair = new DeckPair(this);
            if (_trialEnvelope)
            {
                _envelope = new TowEnvelope(this);
                _pair.InstallEnvelope(this, _envelope);
                _hulls = _cargo.GetComponentsInChildren<Collider>();
            }
            if (_exportPoses) _pair.WriteHeader(this, _poses);
            _observer = _rails[0].gameObject.AddComponent<RexRailObserver>();
            _observer.Load = _cargo.transform;
            _observer.Truck = _truck.transform;
            yield return new WaitForSeconds(2f);
            _envelope?.Check(false);
            var com = _cargo.Body.worldCenterOfMass;
            Require(player.StageDevelopmentView(com + Vector3.right * 2, com), "Cannot position observer");
            Physics.SyncTransforms();
            Require(_winch.TryAttach(_cargo, player.transform), "Hook: " + _winch.Status);
            Require(player.StageDevelopmentView(_center + Vector3.up * 16, _center), "Cannot clear observer");
            float until = Time.time + 14;
            while (!_winch.TrySecure())
            {
                Require(_winch.Target == _cargo && Time.time < until,
                    $"Secure failed {_winch.Status} distance={Vector3.Distance(_truck.WinchPoint.position, _cargo.Body.worldCenterOfMass)}");
                _winch.Reel(true);
                yield return null;
            }

            _envelope?.Check(true);
            _envelope?.Save();
            SetupCamera();
            _truck.SetDriven(true);
            _trace = new StreamWriter(Path.Combine(_folder, "tow.csv"), false);
            _trace.WriteLine("step,time_s,truck_m,cargo_m,rear_m,nose_m,speed_mps,rail_margin_m,gap_m,growth_m,ratio,triangles_gt3x,truck_hits,rex_hits,skin_margin,hull_bounds_margin,inside_vertices,penetrating_hulls,deck_vertices,below_deck,depth_m,deepest_vertex");
            _furthest = Progress(_cargo.Body.worldCenterOfMass);
            _lastProgress = Time.time;
            bool entered = false, passed = false, stopping = false;
            int stopped = 0, previous = _ticks;
            if (_traceContacts) _pair.AttachContacts(_contacts);
            for (int i = 0; i < 2300; i++)
            {
                // Start the first measured sample on the next frame even if
                // securing succeeded directly inside an end-of-frame callback.
                yield return null;
                yield return end;
                Require(_ticks == previous + 1, $"Physics step discontinuity {previous} to {_ticks}");
                previous = _ticks;
                _contacts?.EndStep();
                Require(_cargo.IsSecured && _winch.SecuredCount == 1 && !_cargo.Body.isKinematic &&
                    _truck.CanDrive && manager.Run.IsNightActive, "Lost dynamic tow or driver");
                _envelope?.Check(true);
                Sample();
                if (_exportPoses && (_samples - 1) % 10 == 0) _pair.WritePose(this, _poses);
                float at = Progress(_cargo.Body.worldCenterOfMass);
                if (i == 0)
                {
                    Require(_nose < -_halfSpan, "Load did not start fully before approach");
                    Capture("start");
                }
                if (!entered && _nose >= -_halfSpan) { entered = true; Capture("entry"); }
                if (!passed && at >= 0) { passed = true; Capture("middle"); }
                if (!stopping && _rear > _halfSpan + .5f)
                {
                    stopping = true;
                    Capture("exit");
                }
                if (stopping)
                {
                    _truck.SetDriverInput(0, 0, true);
                    if (_truck.SpeedMetresPerSecond < .15f && ++stopped >= 50) break;
                }
                else
                {
                    if (at > _furthest + .15f) { _lastProgress = Time.time; _furthest = at; }
                    Require(Time.time - _lastProgress < 6, "No load progress for 6 s");
                    Drive(at);
                }
            }
            if (_exportPoses && (_samples - 1) % 10 != 0) _pair.WritePose(this, _poses);
            Capture("stop");
            Require(entered && passed && stopped >= 50 && _rear > _halfSpan, "Incomplete crossing");
            _crossed = true;
            Require(_deckFrames > 0, "No skin sampled over the flat bridge deck");
            Require(_maxDepth <= DeckTolerance, "Skin below bridge deck by more than 5 cm");
            Require(_observer.LoadHits == 0 && _observer.TruckHits == 0 && _railFrames == 0, "Rail contact or overlap");
            Require(_maxGap < .08f && _maxGrowth < .10f * _cargo.BodyLengthMetres, "Exceeded existing haul bounds");
            Require(_blank == 0, "Blank camera capture");
        }

        private void SelectSpan()
        {
            string side = _trial.StartsWith("west") ? "West" : "East";
            var road = GameObject.Find("Dirt route - " + side + " bridge");
            var deck = road.GetComponent<MeshCollider>();
            _rails = road.transform.Find("Timber trestle").GetComponents<BoxCollider>();
            Require(deck.enabled && _rails.Length == 2 && _rails[0].enabled && _rails[1].enabled &&
                !_rails[0].isTrigger && !_rails[1].isTrigger, "Missing bridge support or rails");
            _center = deck.bounds.center;
            _center.y = deck.bounds.max.y;
            _halfSpan = deck.bounds.extents.z;
            // ForestGroundArt.BuildRoadMesh adds a sloped 1.5 m shoulder per side.
            // Only the flat collision surface at bounds.max.y is a reference plane.
            _flatHalfWidth = deck.bounds.extents.x - 1.5f;
            Require(Mathf.Abs(_flatHalfWidth - 6.5f) < .001f, "Unexpected deck width");
            _forward = _trial.EndsWith("north") ? Vector3.forward : Vector3.back;
            Require(Mathf.Abs(_halfSpan - 10.5f) < .1f, "Unexpected bridge span");
        }

        private float Progress(Vector3 point) => Vector3.Dot(point - _center, _forward);

        private void Drive(float at)
        {
            // Hold a modest tow speed. Ease off if the truck gets ahead of
            // the line. Steering can only act through normal vehicle controls.
            Vector3 point = _truck.Body.position;
            Vector3 aim = _center + _forward * (Progress(point) + 6);
            float steer = Mathf.Clamp(Vector3.SignedAngle(_truck.transform.forward, aim - point, Vector3.up) / 32, -1, 1);
            float speed = Vector3.Dot(_truck.Body.linearVelocity, _forward);
            float lag = Progress(point) - at;
            float target = Mathf.Clamp(3 - Mathf.Max(0, lag - 11), 0, 3);
            _truck.SetDriverInput(Mathf.Clamp01((target - speed) * .9f), steer, speed > target + .4f);
        }

        private int Next(int i) => i % 3 == 2 ? i - 2 : i + 1;

        private float[] EdgeLengths(Vector3[] vertices)
        {
            var lengths = new float[_indices.Length];
            for (int i = 0; i < lengths.Length; i++)
                lengths[i] = Vector3.Distance(vertices[_indices[i]], vertices[_indices[Next(i)]]);
            return lengths;
        }

        private void Sample()
        {
            float gap = 0;
            foreach (var j in _joints)
                gap = Mathf.Max(gap, Vector3.Distance(j.transform.TransformPoint(j.anchor),
                    j.connectedBody.transform.TransformPoint(j.connectedAnchor)));
            _maxGap = Mathf.Max(_maxGap, gap);
            _skin.BakeMesh(_baked, false);
            _baked.GetVertices(_points);
            Require(_points.Count > 0 && float.IsFinite(gap), "Invalid pose");
            _rear = float.PositiveInfinity;
            _nose = float.NegativeInfinity;
            float margin = float.PositiveInfinity;
            float skinMargin = margin, hullMargin = margin;
            int inside = 0, penetrating = 0, vertex = -1;
            int onDeck = 0, below = 0, deepest = -1;
            float depth = 0;
            var matrix = _skin.transform.localToWorldMatrix;
            var left = _rails[0].bounds;
            var right = _rails[1].bounds;
            if (left.center.x > right.center.x) (left, right) = (right, left);
            foreach (var v in _points)
            {
                vertex++;
                Vector3 p = matrix.MultiplyPoint3x4(v);
                Require(float.IsFinite(p.sqrMagnitude), "Nonfinite vertex");
                float z = Progress(p);
                _rear = Mathf.Min(_rear, z);
                _nose = Mathf.Max(_nose, z);
                if (Mathf.Abs(z) <= _halfSpan && Mathf.Abs(p.x - _center.x) <= _flatHalfWidth)
                {
                    onDeck++;
                    float penetration = _center.y - p.y;
                    if (penetration > 0) below++;
                    if (penetration > depth) { depth = penetration; deepest = vertex; }
                }
                if (p.z < left.min.z || p.z > left.max.z) continue;
                float distance = Mathf.Min(p.x - left.max.x, right.min.x - p.x);
                skinMargin = Mathf.Min(skinMargin, distance);
                if (distance < _minSkin)
                {
                    _minSkin = distance;
                    _closest = $"tick={_samples} vertex={vertex} world={p:F3}";
                }
                if (left.Contains(p) || right.Contains(p)) inside++;
            }
            foreach (var hull in _hulls)
            {
                if (!hull.enabled || hull.isTrigger) continue;
                var bounds = hull.bounds;
                _rear = Mathf.Min(_rear, Progress(bounds.center) - bounds.extents.z);
                _nose = Mathf.Max(_nose, Progress(bounds.center) + bounds.extents.z);
                if (bounds.min.z > left.max.z || bounds.max.z < left.min.z) continue;
                hullMargin = Mathf.Min(hullMargin, Mathf.Min(bounds.min.x - left.max.x, right.min.x - bounds.max.x));
                foreach (var rail in _rails)
                    if (bounds.Intersects(rail.bounds) && Physics.ComputePenetration(rail, rail.transform.position,
                        rail.transform.rotation, hull, hull.transform.position, hull.transform.rotation, out _, out _))
                        penetrating++;
            }
            margin = Mathf.Min(skinMargin, hullMargin);
            _minHull = Mathf.Min(_minHull, hullMargin);
            if (onDeck > 0) _deckFrames++;
            if (below > 0) _belowFrames++;
            _maxBelow = Mathf.Max(_maxBelow, below);
            if (depth > _maxDepth)
            {
                _maxDepth = depth;
                _depthStep = _samples;
                _depthVertex = deepest;
                _pair.Record(this, matrix);
            }
            if (inside > 0) _skinFrames++;
            if (penetrating > 0) _hullFrames++;
            if (inside + penetrating > 0 && ++_railFrames == 1) Capture("overlap");
            if (skinMargin < 0 && skinMargin < _minMargin) Capture("deepest");
            _minMargin = Mathf.Min(_minMargin, margin);
            float growth = 0, ratio = 0;
            int stretched = 0;
            for (int i = 0; i < _indices.Length; i += 3)
            {
                float face = 0;
                for (int k = i; k < i + 3; k++)
                {
                    float after = Vector3.Distance(_points[_indices[k]], _points[_indices[Next(k)]]);
                    growth = Mathf.Max(growth, after - _baseline[k]);
                    if (_baseline[k] >= .001f) face = Mathf.Max(face, after / _baseline[k]);
                }
                if (face > 3) stretched++;
                ratio = Mathf.Max(ratio, face);
                if (face > _maxRatio)
                {
                    _maxRatio = face;
                    _peakTriangle = i / 3;
                    _peakTick = _samples;
                }
            }
            _maxGrowth = Mathf.Max(_maxGrowth, growth);
            _maxStretched = Mathf.Max(_maxStretched, stretched);
            _trace.WriteLine(FormattableString.Invariant($"{_samples},{_samples*Dt:F3},{Progress(_truck.Body.position):F3},{Progress(_cargo.Body.worldCenterOfMass):F3},{_rear:F3},{_nose:F3},{_truck.SpeedMetresPerSecond:F3},{margin:F4},{gap:F5},{growth:F6},{ratio:F4},{stretched},{_observer.TruckHits},{_observer.LoadHits},{skinMargin:F4},{hullMargin:F4},{inside},{penetrating},{onDeck},{below},{depth:F6},{deepest}"));
            _samples++;
        }

        // Fixture-only collision experiment. TOWPOSE1 stays byte-compatible:
        // its supports remain authored primitives, the sidecar adds body-local hulls.
        private sealed class TowEnvelope
        {
            [Serializable]
            private sealed class Hull
            {
                public int slot, regionVertices;
                public string owner;
                public Vector3[] vertices;
                public int[] triangles;
                public Vector3 com, inertia;
                public Quaternion inertiaRotation;
                public float mass;
            }

            [Serializable]
            private sealed class Evidence
            {
                public string format = "TOWENVELOPE1";
                public string coordinates = "Unshrunk input mesh in TOWPOSE1 body slot source space. Cooked faces may differ.";
                public string metrics = "Binary and signed deck distances use authored primitives only. Rail gates and live closest gap include added hulls.";
                public string trial;
                public int originalPairs, selfIgnores, truckIgnores, checks, initialGroundPairs;
                public float initialGroundMax, maxComDelta, maxInertiaDelta, maxRotationDelta;
                public List<string> initialOverlaps = new List<string>();
                public List<Hull> hulls = new List<Hull>();
            }

            private readonly Evidence _data = new Evidence();
            private readonly MeshCollider[] _added = new MeshCollider[15];
            private readonly List<(Collider a, Collider b, bool ignored)> _pairs = new List<(Collider, Collider, bool)>();
            private readonly List<(Collider a, Collider b)> _ignored = new List<(Collider, Collider)>();
            private readonly string _path;
            private Rigidbody[] _bodies;
            private Collider[] _truckSolids;

            internal TowEnvelope(RexBridgeHaulCheck test)
            {
                _data.trial = test._trial;
                _path = Path.Combine(test._folder, "envelope.json");
                Save();
            }

            internal void Save() => File.WriteAllText(_path, JsonUtility.ToJson(_data, true));

            private static bool Finite(Vector3 v) => float.IsFinite(v.sqrMagnitude);

            // Incremental convex hull of at most 26 directional extrema. Seed with
            // a noncoplanar tetrahedron, replace visible faces along their horizon.
            private static int[] Triangulate(Vector3[] v)
            {
                Require(v.Length >= 4, "Too few support points");
                int Farthest(Func<Vector3, float> score)
                {
                    float best = -1;
                    int id = -1;
                    for (int i = 0; i < v.Length; ++i)
                    {
                        float value = score(v[i]);
                        if (value > best) { best = value; id = i; }
                    }
                    Require(best > 1e-6f, "Degenerate envelope");
                    return id;
                }
                int b = Farthest(p => (p-v[0]).magnitude);
                int c = Farthest(p => Vector3.Cross(v[b]-v[0], p-v[0]).magnitude);
                var normal = Vector3.Cross(v[b]-v[0], v[c]-v[0]).normalized;
                int d = Farthest(p => Mathf.Abs(Vector3.Dot(normal, p-v[0])));
                var inside = (v[0]+v[b]+v[c]+v[d])*.25f;
                var faces = new List<(int i, int j, int k, Vector3 n)>();
                void Face(int x, int y, int z)
                {
                    var n = Vector3.Cross(v[y]-v[x], v[z]-v[x]);
                    Require(n.magnitude > 1e-7f, "Degenerate support face");
                    n /= n.magnitude;
                    if (Vector3.Dot(n, inside-v[x]) > 0) { (y,z) = (z,y); n = -n; }
                    faces.Add((x,y,z,n));
                }
                Face(0,b,c); Face(0,c,d); Face(0,d,b); Face(b,c,d);
                var edges = new List<(int,int)>();
                void Edge(int x, int y)
                {
                    if (!edges.Remove((y,x))) edges.Add((x,y));
                }
                for (int i = 1; i < v.Length; ++i)
                {
                    if (i == b || i == c || i == d) continue;
                    edges.Clear();
                    for (int j = faces.Count-1; j >= 0; --j)
                    {
                        var f = faces[j];
                        if (Vector3.Dot(f.n, v[i]-v[f.i]) <= 1e-6f) continue;
                        Edge(f.i,f.j); Edge(f.j,f.k); Edge(f.k,f.i);
                        faces.RemoveAt(j);
                    }
                    foreach (var e in edges) Face(e.Item1, e.Item2, i);
                }
                var indices = new List<int>();
                edges.Clear();
                foreach (var f in faces)
                {
                    foreach (var p in v) Require(Vector3.Dot(f.n, p-v[f.i]) < .0001f, "Nonconvex support");
                    Edge(f.i,f.j); Edge(f.j,f.k); Edge(f.k,f.i);
                    indices.Add(f.i); indices.Add(f.j); indices.Add(f.k);
                }
                Require(edges.Count == 0 && faces.Count >= 4 && faces.Count <= 48, "Open or invalid support");
                return indices.ToArray();
            }

            private static Vector3[] Extrema(List<Vector3> region, Matrix4x4 local)
            {
                Require(region.Count > 0, "Empty dominant region");
                var points = new List<Vector3>();
                for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                for (int z = -1; z <= 1; z++)
                {
                    if (x == 0 && y == 0 && z == 0) continue;
                    var direction = new Vector3(x,y,z);
                    float best = float.NegativeInfinity;
                    Vector3 chosen = default;
                    foreach (var p in region)
                    {
                        float score = Vector3.Dot(p, direction);
                        if (score > best) { chosen = p; best = score; }
                    }
                    var vertex = local.MultiplyPoint3x4(chosen);
                    Require(Finite(vertex), "Nonfinite support point");
                    if (!points.Exists(p => (p-vertex).sqrMagnitude < 1e-10f)) points.Add(vertex);
                }
                return points.ToArray();
            }

            internal void Install(RexBridgeHaulCheck test, Rigidbody[] bodies, Collider[] solids,
                Matrix4x4[] bind, Vector3[] rest, BoneWeight[] weights)
            {
                Require(bodies.Length == _added.Length && solids.Length == bodies.Length, "Unexpected envelope baseline");
                _bodies = bodies;
                _truckSolids = Array.FindAll(test._truck.GetComponentsInChildren<Collider>(),
                    h => h.enabled && !h.isTrigger);
                Require(_truckSolids.Length > 0, "Missing truck colliders");
                for (int i = 0; i < solids.Length; i++)
                for (int j = 0; j < i; j++)
                    _pairs.Add((solids[i], solids[j], Physics.GetIgnoreCollision(solids[i], solids[j])));
                _data.originalPairs = _pairs.Count;

                var groups = new List<Vector3>[bodies.Length];
                for (int i = 0; i < groups.Length; i++) groups[i] = new List<Vector3>();
                for (int i = 0; i < weights.Length; i++)
                {
                    var w = weights[i];
                    Require(Finite(rest[i]) && float.IsFinite(w.weight0+w.weight1+w.weight2+w.weight3),
                        "Nonfinite fallen binding");
                    int slot = w.boneIndex0;
                    float best = w.weight0;
                    if (w.weight1 > best) { slot = w.boneIndex1; best = w.weight1; }
                    if (w.weight2 > best) { slot = w.boneIndex2; best = w.weight2; }
                    if (w.weight3 > best) slot = w.boneIndex3;
                    groups[slot].Add(bind[0].MultiplyPoint3x4(rest[i]));
                }
                // Freeze the original numerical properties before registering any
                // new shape. Automatic recomputation would move the cable endpoint.
                var inverse = bind[0].inverse;
                for (int i = 0; i < bodies.Length; i++)
                {
                    var body = bodies[i];
                    var h = new Hull { slot=i, owner=body.name, regionVertices=groups[i].Count,
                        vertices=Extrema(groups[i], bind[i]*inverse), mass=body.mass, com=body.centerOfMass,
                        inertia=body.inertiaTensor, inertiaRotation=body.inertiaTensorRotation };
                    h.triangles = Triangulate(h.vertices);
                    Require(!body.isKinematic && Finite(h.com) && Finite(h.inertia) &&
                        h.inertia.x > 0 && h.inertia.y > 0 && h.inertia.z > 0 &&
                        float.IsFinite(h.mass) && h.mass > 0 && float.IsFinite(Quaternion.Dot(h.inertiaRotation,h.inertiaRotation)),
                        "Invalid original rigidbody " + body.name);
                    _data.hulls.Add(h);
                }
                Save();
                foreach (var h in _data.hulls)
                {
                    var body = bodies[h.slot];
                    body.automaticCenterOfMass = false;
                    body.automaticInertiaTensor = false;
                    body.centerOfMass = h.com;
                    body.inertiaTensorRotation = h.inertiaRotation;
                    body.inertiaTensor = h.inertia;
                }
                foreach (var h in _data.hulls)
                {
                    var body = bodies[h.slot];
                    var template = Array.Find(solids, item => item.attachedRigidbody == body);
                    var go = new GameObject("Envelope_" + body.name) { layer = template.gameObject.layer };
                    go.transform.SetParent(body.transform, false);
                    var mesh = new Mesh { name = go.name, vertices = h.vertices, triangles = h.triangles };
                    mesh.RecalculateBounds();
                    var added = go.AddComponent<MeshCollider>();
                    added.convex = true;
                    added.sharedMaterial = template.sharedMaterial;
                    added.contactOffset = template.contactOffset;
                    added.sharedMesh = mesh;
                    _added[h.slot] = added;
                }
                Physics.SyncTransforms();
                void Ignore(Collider a, Collider b)
                {
                    if (a.attachedRigidbody == b.attachedRigidbody) return;
                    Physics.IgnoreCollision(a, b, true);
                    _ignored.Add((a,b));
                }
                for (int i = 0; i < _added.Length; i++)
                {
                    foreach (var old in solids) Ignore(_added[i], old);
                    for (int j = 0; j < i; j++) Ignore(_added[i], _added[j]);
                }
                _data.selfIgnores = _ignored.Count;
                Check(false);
                bool unexpected = false;
                foreach (var h in _added)
                {
                    // Probe the cooked solid along a line through an interior point.
                    Vector3 center = Vector3.zero;
                    var vertices = _data.hulls[Array.IndexOf(_added,h)].vertices;
                    foreach (var v in vertices) center += h.transform.TransformPoint(v);
                    center /= vertices.Length;
                    Require(h.Raycast(new Ray(center+Vector3.up*12, Vector3.down), out var hit, 24) &&
                        hit.collider == h && Finite(hit.point), "No cooked convex support " + h.name);
                    var bounds = h.bounds;
                    foreach (var other in Physics.OverlapBox(bounds.center, bounds.extents, Quaternion.identity,
                                 ~0, QueryTriggerInteraction.Ignore))
                    {
                        if (other.transform.IsChildOf(test._cargo.transform)) continue;
                        if (!Physics.ComputePenetration(h,h.transform.position,h.transform.rotation,
                            other,other.transform.position,other.transform.rotation,out _,out float depth)) continue;
                        Require(float.IsFinite(depth), "Invalid initial penetration");
                        bool ground = other is MeshCollider && (other.name.StartsWith("Dirt route - ") ||
                            other.name.EndsWith("shaped forest terrain"));
                        _data.initialOverlaps.Add(FormattableString.Invariant(
                            $"{h.name} other={other.name} ground={ground} depth={depth:F6}"));
                        if (!ground) unexpected = true;
                        else
                        {
                            _data.initialGroundPairs++;
                            _data.initialGroundMax = Mathf.Max(_data.initialGroundMax, depth);
                        }
                    }
                }
                Save();
                Require(!unexpected, "Unexpected initial non-ground penetration, see envelope.json");
            }

            internal void Check(bool secured)
            {
                foreach (var pair in _pairs)
                    Require(Physics.GetIgnoreCollision(pair.a,pair.b) == pair.ignored, "Authored self pair changed");
                foreach (var pair in _ignored)
                    Require(Physics.GetIgnoreCollision(pair.a,pair.b), "Added self filter lost");
                int truckPairs = 0;
                foreach (var h in _data.hulls)
                {
                    var body = _bodies[h.slot];
                    var collider = _added[h.slot];
                    Require(collider && collider.attachedRigidbody == body && collider.transform.parent == body.transform &&
                        collider.convex && collider.sharedMesh && !collider.isTrigger && collider.enabled &&
                        collider.gameObject.activeInHierarchy && Finite(collider.bounds.center) &&
                        Finite(collider.bounds.size) && collider.bounds.size.sqrMagnitude > 0 &&
                        Finite(body.position) && Finite(body.linearVelocity) && Finite(body.angularVelocity) &&
                        float.IsFinite(Quaternion.Dot(body.rotation,body.rotation)), "Invalid envelope owner or geometry");
                    float com = Vector3.Distance(h.com,body.centerOfMass);
                    float inertia = Vector3.Distance(h.inertia,body.inertiaTensor);
                    float angle = Quaternion.Angle(h.inertiaRotation,body.inertiaTensorRotation);
                    Require(com < .00001f && inertia < .00001f * Mathf.Max(1,h.inertia.magnitude) &&
                        angle < .1f && h.mass == body.mass && !body.automaticCenterOfMass &&
                        !body.automaticInertiaTensor, "Envelope changed mass properties on " + h.owner);
                    _data.maxComDelta = Mathf.Max(_data.maxComDelta,com);
                    _data.maxInertiaDelta = Mathf.Max(_data.maxInertiaDelta,inertia);
                    _data.maxRotationDelta = Mathf.Max(_data.maxRotationDelta,angle);
                    if (!secured) continue;
                    foreach (var truck in _truckSolids)
                    {
                        Require(Physics.GetIgnoreCollision(collider,truck), "Missing winch truck ignore");
                        truckPairs++;
                    }
                }
                _data.truckIgnores = truckPairs;
                _data.checks++;
            }

            internal void Closest(Vector3 vertex, ref float nearest, ref string name)
            {
                foreach (var collider in _added)
                {
                    float gap = Vector3.Distance(vertex,collider.ClosestPoint(vertex));
                    Require(float.IsFinite(gap), "Invalid envelope clearance");
                    if (gap < nearest) { nearest = gap; name = collider.name; }
                }
            }

            internal string Summary() => FormattableString.Invariant(
                $"envelope.json added={_data.hulls.Count} initialGroundPairs={_data.initialGroundPairs} initialGroundMax={_data.initialGroundMax:F6} truckIgnores={_data.truckIgnores} checks={_data.checks}");
        }


        // Hold only the worst deck frame. All poses, collider queries and baked
        // vertices come from the same post-Follow sample, before the next solver step.
        private sealed class DeckPair
        {
            private readonly Transform[] _render, _source;
            private readonly Rigidbody[] _body;
            private readonly Matrix4x4[] _bind, _physical, _visible;
            private readonly Vector3[] _rest, _bakedWorld;
            private readonly BoneWeight[] _weights;
            private readonly Collider[] _solid;
            private readonly Vector3[] _start, _end;
            private readonly float[] _radius;
            private readonly System.Text.StringBuilder _rows = new System.Text.StringBuilder(8192);
            private float _nearest, _maxPivot;
            private string _nearestName;
            private int _step = -1, _vertex;

            internal DeckPair(RexBridgeHaulCheck test)
            {
                var skin = test._skin;
                _render = skin.bones;
                _bind = skin.sharedMesh.bindposes;
                _weights = skin.sharedMesh.boneWeights;
                _rest = skin.sharedMesh.vertices;
                _bakedWorld = new Vector3[_rest.Length];
                int count = _render.Length;
                Require(count == test._joints.Length + 1 && _render[0] == test._cargo.transform &&
                    _bind.Length == count && _weights.Length == _rest.Length, "Unexpected fallen binding");
                _source = new Transform[count];
                _body = new Rigidbody[count];
                _physical = new Matrix4x4[count];
                _visible = new Matrix4x4[count];
                _source[0] = _render[0];
                _body[0] = test._cargo.Body;
                // CarcassSkin.Copy prefixes each source name. Match uniquely,
                // never assume GetComponentsInChildren uses serialized rig order.
                var used = new HashSet<Transform>();
                for (int i = 1; i < count; i++)
                {
                    foreach (var joint in test._joints)
                    {
                        if (_render[i].name != "Skin " + joint.name) continue;
                        Require(!_source[i], "Ambiguous physics joint " + joint.name);
                        _source[i] = joint.transform;
                    }
                    Require(_source[i] && used.Add(_source[i]), "Unpaired skin pivot " + _render[i].name);
                    _body[i] = _source[i].GetComponent<Rigidbody>();
                    Require(_body[i], "Missing source body");
                }
                _solid = Array.FindAll(test._hulls, h => h.enabled && !h.isTrigger && h.gameObject.activeInHierarchy);
                foreach (var body in _body)
                    Require(Array.Exists(_solid, h => h.attachedRigidbody == body), "Missing active hull on " + body.name);
                _start = new Vector3[_solid.Length];
                _end = new Vector3[_solid.Length];
                _radius = new float[_solid.Length];
            }

            // tow_pose.py reads this little-endian stream. Reuse the paired source
            // mapping and exact post-Follow bake from Sample, without a second bake.
            internal int Frames { get; private set; }

            internal void InstallEnvelope(RexBridgeHaulCheck test, TowEnvelope envelope) =>
                envelope.Install(test, _body, _solid, _bind, _rest, _weights);

            private static void Point(BinaryWriter w, Vector3 p)
            {
                w.Write(p.x); w.Write(p.y); w.Write(p.z);
            }

            private static void Affine(BinaryWriter w, Matrix4x4 m)
            {
                for (int row = 0; row < 3; row++)
                    for (int col = 0; col < 4; col++) w.Write(m[row, col]);
            }

            private static void Label(BinaryWriter w, string text)
            {
                var bytes = System.Text.Encoding.UTF8.GetBytes(text);
                w.Write(bytes.Length);
                w.Write(bytes);
            }

            internal void WriteHeader(RexBridgeHaulCheck t, BinaryWriter w)
            {
                w.Write(System.Text.Encoding.ASCII.GetBytes("TOWPOSE1"));
                Label(w, t._trial);
                w.Write(t._trialHead ? 1 : 0);
                w.Write(Dt); w.Write(10);
                w.Write(_body.Length); w.Write(_solid.Length);
                w.Write(_rest.Length); w.Write(t._indices.Length);
                for (int i = 0; i < _body.Length; i++)
                {
                    Label(w, _body[i].name);
                    Affine(w, _bind[i]);
                }
                foreach (var hull in _solid)
                {
                    int slot = Array.IndexOf(_body, hull.attachedRigidbody);
                    Require(slot >= 0, "Unmapped support " + hull.name);
                    Label(w, hull.name);
                    w.Write(slot);
                    if (hull is CapsuleCollider c)
                    {
                        w.Write(c.direction); Point(w, c.center);
                        w.Write(c.radius); w.Write(c.height);
                    }
                    else if (hull is SphereCollider s)
                    {
                        w.Write(-1); Point(w, s.center);
                        w.Write(s.radius); w.Write(0f);
                    }
                    else throw new InvalidOperationException("Unknown tow support " + hull.GetType().Name);
                }
                foreach (var p in _rest) Point(w, p);
                foreach (var b in _weights)
                {
                    w.Write(b.boneIndex0); w.Write(b.boneIndex1); w.Write(b.boneIndex2); w.Write(b.boneIndex3);
                    w.Write(b.weight0); w.Write(b.weight1); w.Write(b.weight2); w.Write(b.weight3);
                }
                foreach (int index in t._indices) w.Write(index);
            }

            internal void AttachContacts(ContactTrace trace) => trace.Attach(_body);

            internal void WritePose(RexBridgeHaulCheck t, BinaryWriter w)
            {
                Require(t._points.Count == _rest.Length, "Tow topology changed");
                int step = t._samples - 1;
                w.Write(step); w.Write(step * Dt);
                Point(w, t._center); w.Write(t._flatHalfWidth); w.Write(t._halfSpan);
                foreach (var rail in t._rails)
                {
                    var bounds = rail.bounds;
                    Point(w, bounds.min); Point(w, bounds.max);
                }
                var local = t._cargo.transform.worldToLocalMatrix;
                for (int i = 0; i < _body.Length; i++)
                {
                    var q = _body[i].rotation;
                    Point(w, _body[i].position);
                    w.Write(q.x); w.Write(q.y); w.Write(q.z); w.Write(q.w);
                    Affine(w, _source[i].localToWorldMatrix);
                    Affine(w, local * _render[i].localToWorldMatrix);
                }
                foreach (var hull in _solid)
                {
                    Require(hull && hull.enabled && !hull.isTrigger && hull.gameObject.activeInHierarchy,
                        "Inactive tow support");
                    var transform = hull.transform;
                    Affine(w, transform.localToWorldMatrix);
                    var scale = transform.lossyScale;
                    scale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
                    Vector3 center, half = Vector3.zero;
                    float radius;
                    if (hull is CapsuleCollider c)
                    {
                        int axis = c.direction;
                        center = transform.TransformPoint(c.center);
                        radius = c.radius * Mathf.Max(scale[(axis + 1) % 3], scale[(axis + 2) % 3]);
                        half[axis] = Mathf.Max(0, c.height * scale[axis] * .5f - radius);
                        half = transform.TransformDirection(half);
                    }
                    else
                    {
                        var sphere = (SphereCollider)hull;
                        center = transform.TransformPoint(sphere.center);
                        radius = sphere.radius * Mathf.Max(scale.x, Mathf.Max(scale.y, scale.z));
                    }
                    Point(w, center - half); Point(w, center + half); w.Write(radius);
                }
                var toLocal = local * t._skin.transform.localToWorldMatrix;
                foreach (var p in t._points) Point(w, toLocal.MultiplyPoint3x4(p));
                Frames++;
            }


            private static string V(Vector3 v) => FormattableString.Invariant($"({v.x:F6} {v.y:F6} {v.z:F6})");

            internal void Record(RexBridgeHaulCheck test, Matrix4x4 world)
            {
                _step = -1;
                _vertex = test._depthVertex;
                Require(_rest.Length == test._points.Count, "Baked vertex order unavailable");
                for (int i = 0; i < _rest.Length; i++)
                    _bakedWorld[i] = world.MultiplyPoint3x4(test._points[i]);
                Vector3 worst = _bakedWorld[_vertex];
                _rows.Clear();
                _rows.AppendLine(FormattableString.Invariant($"trial={test._trial} step={test._samples} time_s={test._samples * Dt:F3} deckY={test._center.y:F6} vertex={_vertex} baked={V(worst)}"));
                _rows.AppendLine("slot name bodyPosition sourcePivot skinPivot skinMinusSource pivotGapM rotationDeg bodySourceGapM bodySourceDeg");
                _maxPivot = 0;
                for (int i = 0; i < _source.Length; i++)
                {
                    var s = _source[i];
                    var r = _render[i];
                    var b = _body[i];
                    _physical[i] = s.localToWorldMatrix * _bind[i];
                    _visible[i] = r.localToWorldMatrix * _bind[i];
                    var delta = r.position - s.position;
                    _maxPivot = Mathf.Max(_maxPivot, delta.magnitude);
                    _rows.AppendLine(FormattableString.Invariant($"{i} {s.name} {V(b.position)} {V(s.position)} {V(r.position)} {V(delta)} {delta.magnitude:F6} {Quaternion.Angle(s.rotation,r.rotation):F4} {Vector3.Distance(b.position,s.position):F6} {Quaternion.Angle(b.rotation,s.rotation):F4}"));
                }

                // Root_M is the compound pelvis shape, distinct from the cargo
                // root pivot. ClosestPoint uses the actual solid, including its scale.
                _nearest = float.PositiveInfinity;
                _rows.AppendLine("slot shape name centre radiusM axisStart axisEnd closestToVertex outsideM boundsBottomMinusDeckM entireBoundsOverFlatDeck");
                for (int index = 0; index < _solid.Length; index++)
                {
                    var h = _solid[index];
                    Require(h.enabled && !h.isTrigger && h.gameObject.activeInHierarchy, "Hull state changed during haul");
                    int slot = Array.IndexOf(_body, h.attachedRigidbody);
                    Require(slot >= 0, "Unpaired collider " + h.name);
                    var t = h.transform;
                    Vector3 scale = t.lossyScale;
                    scale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
                    Vector3 centre, half = Vector3.zero;
                    float radius;
                    if (h is CapsuleCollider capsule)
                    {
                        int axis = capsule.direction;
                        centre = t.TransformPoint(capsule.center);
                        radius = capsule.radius * Mathf.Max(scale[(axis+1)%3], scale[(axis+2)%3]);
                        half[axis] = Mathf.Max(0, capsule.height * scale[axis] * .5f - radius);
                        half = t.TransformDirection(half);
                    }
                    else if (h is SphereCollider sphere)
                    {
                        centre = t.TransformPoint(sphere.center);
                        radius = sphere.radius * Mathf.Max(scale.x, Mathf.Max(scale.y, scale.z));
                    }
                    else throw new InvalidOperationException("Unknown hull shape " + h.GetType().Name);
                    _start[index] = centre - half;
                    _end[index] = centre + half;
                    _radius[index] = radius;
                    var bounds = h.bounds;
                    bool flat = Mathf.Abs(bounds.center.x - test._center.x) + bounds.extents.x <= test._flatHalfWidth &&
                        Mathf.Abs(test.Progress(bounds.center)) + bounds.extents.z <= test._halfSpan;
                    var closest = h.ClosestPoint(worst);
                    float gap = Vector3.Distance(closest, worst);
                    if (gap < _nearest) { _nearest = gap; _nearestName = h.name; }
                    _rows.AppendLine(FormattableString.Invariant($"{slot} {h.GetType().Name} {h.name} {V(centre)} {radius:F6} {V(centre-half)} {V(centre+half)} {V(closest)} {gap:F6} {bounds.min.y-test._center.y:F6} {flat}"));
                }
                if (test._envelope != null)
                {
                    _rows.AppendLine("Signed clearances and outsideHullBelow use authored primitives only. nearestHull and outsideM include live convex supports in envelope.json.");
                    test._envelope.Closest(worst, ref _nearest, ref _nearestName);
                }
                _step = test._samples;
            }

            private Vector3 Skin(int i, Matrix4x4[] matrices)
            {
                var w = _weights[i];
                var v = _rest[i];
                return matrices[w.boneIndex0].MultiplyPoint3x4(v) * w.weight0 +
                    matrices[w.boneIndex1].MultiplyPoint3x4(v) * w.weight1 +
                    matrices[w.boneIndex2].MultiplyPoint3x4(v) * w.weight2 +
                    matrices[w.boneIndex3].MultiplyPoint3x4(v) * w.weight3;
            }

            // Signed distance to the union of recorded sphere/capsule shapes.
            // Compare the exterior gap at the deepest vertex to live ClosestPoint.
            private float Clearance(Vector3 vertex)
            {
                float nearest = float.PositiveInfinity;
                for (int i = 0; i < _radius.Length; i++)
                {
                    var segment = _end[i] - _start[i];
                    var delta = vertex - _start[i];
                    float t = segment.sqrMagnitude > 0 ?
                        Mathf.Clamp01(Vector3.Dot(delta, segment) / segment.sqrMagnitude) : 0;
                    nearest = Mathf.Min(nearest, (delta - segment * t).magnitude - _radius[i]);
                }
                return nearest;
            }

            // Resolve the counterfactual mesh once, from frozen matrices only.
            // Identical bind poses and weights isolate the effect of the copied pivots.
            internal string Write(RexBridgeHaulCheck test)
            {
                string path = Path.Combine(test._folder, "deckPair.txt");
                if (_step < 0 || _step != test._depthStep)
                {
                    File.WriteAllText(path, "No complete deck penetration snapshot");
                    return "pairedStep=none";
                }
                int sourceBelow = 0, bakedBelow = 0, outside = 0;
                float sourceDepth = 0, maxError = 0;
                for (int i = 0; i < _rest.Length; i++)
                {
                    var source = Skin(i, _physical);
                    var visible = _bakedWorld[i];
                    if (Mathf.Abs(test.Progress(visible)) <= test._halfSpan &&
                        Mathf.Abs(visible.x - test._center.x) <= test._flatHalfWidth && visible.y < test._center.y)
                    {
                        bakedBelow++;
                        if (Clearance(visible) > 0) outside++;
                    }
                    maxError = Mathf.Max(maxError, Vector3.Distance(Skin(i, _visible), _bakedWorld[i]));
                    if (Mathf.Abs(test.Progress(source)) > test._halfSpan ||
                        Mathf.Abs(source.x - test._center.x) > test._flatHalfWidth || source.y >= test._center.y) continue;
                    sourceBelow++;
                    sourceDepth = Mathf.Max(sourceDepth, test._center.y - source.y);
                }
                var w = _weights[_vertex];
                var paired = Skin(_vertex, _physical);
                _rows.AppendLine(FormattableString.Invariant($"bakedBelow={bakedBelow} outsideHullBelow={outside} vertexSignedHullM={Clearance(_bakedWorld[_vertex]):F6} sourceSignedHullM={Clearance(paired):F6}"));
                _rows.AppendLine(FormattableString.Invariant($"weights={w.boneIndex0}:{w.weight0:F7} {w.boneIndex1}:{w.weight1:F7} {w.boneIndex2}:{w.weight2:F7} {w.boneIndex3}:{w.weight3:F7}"));
                _rows.AppendLine($"sourceVertex={V(paired)} reconstructedSkin={V(Skin(_vertex, _visible))} skinMinusSource={V(_bakedWorld[_vertex]-paired)}");
                string summary = FormattableString.Invariant($"pairedStep={_step} maxPivotM={_maxPivot:F6} nearestHull={_nearestName} outsideM={_nearest:F6} sourceBelow={sourceBelow} sourceDepthM={sourceDepth:F6} maxBakeErrorM={maxError:F7}");
                _rows.AppendLine(summary);
                File.WriteAllText(path, _rows.ToString());
                return summary;
            }
        }

        private void SetupCamera()
        {
            _camera = gameObject.AddComponent<Camera>();
            _camera.enabled = false;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(.3f,.4f,.5f);
            _camera.useOcclusionCulling = false;
            _image = new RenderTexture(960, 540, 24, RenderTextureFormat.ARGB32);
            Require(_image.Create(), "No camera target");
            _camera.targetTexture = _image;
            _camera.fieldOfView = 58;
            _camera.farClipPlane = 170;
            _pixels = new Texture2D(960, 540, TextureFormat.RGB24, false);
            var key = gameObject.AddComponent<Light>();
            key.type = LightType.Directional;
            key.intensity = 1.45f;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.62f,.65f,.70f);
            RenderSettings.fog = false;
        }

        private void LateUpdate()
        {
            if (!_camera || !_cargo) return;
            var focus = _cargo.Body.worldCenterOfMass + _forward * 3;
            transform.position = focus + Vector3.up * 12 + Vector3.right * 9 - _forward * 9;
            transform.LookAt(focus);
        }

        private void Capture(string label)
        {
            // Save the actual deformed world mesh alongside the image for rail inspection.
            using (var writer = new BinaryWriter(File.Create(Path.Combine(_folder, label + ".bin"))))
            {
                void Point(Vector3 p) { writer.Write(p.x); writer.Write(p.y); writer.Write(p.z); }
                writer.Write(_samples);
                foreach (var rail in _rails) { Point(rail.bounds.min); Point(rail.bounds.max); }
                writer.Write(_points.Count);
                foreach (var p in _points) Point(_skin.transform.TransformPoint(p));
                foreach (var i in _indices) writer.Write(i);
            }
            var old = RenderTexture.active;
            try
            {
                _camera.Render();
                RenderTexture.active = _image;
                _pixels.ReadPixels(new Rect(0, 0, 960, 540), 0, 0, false);
                _pixels.Apply(false);
                var data = _pixels.GetRawTextureData<byte>();
                int min = 255, max = 0;
                for (int i = 1; i < data.Length; i += 213)
                {
                    min = Math.Min(min, data[i]);
                    max = Math.Max(max, data[i]);
                }
                if (max - min < 8) _blank++;
                File.WriteAllBytes(Path.Combine(_folder, label + ".jpg"), _pixels.EncodeToJPG(92));
                _photos++;
            }
            finally { RenderTexture.active = old; }
        }

        // Opt-in measured haul only. All coordinates are world metres except the
        // original mesh vertices in the envelope sidecar. Step zero matches tow.csv.
        private sealed class ContactTrace : IDisposable
        {
            [Serializable] private sealed class Shape
            {
                public string kind = "shape", name, type, role;
                public int id, owner, layer;
                public bool enabled, trigger;
                public Vector3 initialMin, initialMax;
                public float contactOffset;
            }

            [Serializable] private sealed class Motion
            {
                public int id;
                public string name, mode;
                public bool asleep;
                public Vector3 position, com, velocity, angularVelocity, transformPosition;
                public Quaternion rotation, transformRotation;

                public Motion(Rigidbody body)
                {
                    id = body.GetInstanceID();
                    name = body.name;
                    mode = body.collisionDetectionMode.ToString();
                    asleep = body.IsSleeping();
                    position = body.position;
                    rotation = body.rotation;
                    com = body.worldCenterOfMass;
                    velocity = body.linearVelocity;
                    angularVelocity = body.angularVelocity;
                    transformPosition = body.transform.position;
                    transformRotation = body.transform.rotation;
                }
            }

            [Serializable] private sealed class Support
            {
                public int id;
                public Vector3 position, scale, min, max, low, high, lowVelocity, originVelocity;
                public Quaternion rotation;
                public Matrix4x4 world;

                public Support(Collider c)
                {
                    id = c.GetInstanceID();
                    position = c.transform.position;
                    rotation = c.transform.rotation;
                    scale = c.transform.lossyScale;
                    world = c.transform.localToWorldMatrix;
                    var bounds = c.bounds;
                    min = bounds.min;
                    max = bounds.max;
                    originVelocity = c.attachedRigidbody.GetPointVelocity(position);
                }
            }

            [Serializable] private sealed class Snapshot
            {
                public string kind;
                public int step, tick;
                public float fixedTime, truckProgress, loadProgress;
                public Motion ankle, truck, load;
                public Support primitive, hull;
                public Vector3 capsuleCenter, capsuleA, capsuleB, capsuleVelocity, inputMin, inputMax;
                public float radius;
                public int callbacks, points;
            }

            [Serializable] private struct Hit
            {
                public int thisId, otherId;
                public Vector3 point, normal, impulse;
                public float separation;
            }

            [Serializable] private sealed class Pair
            {
                public string kind, ownerName;
                public int step, tick, owner, incoming, count;
                public Vector3 impulse, relativeVelocity;
                public Hit[] contacts;
            }

            private readonly RexBridgeHaulCheck _test;
            private readonly StreamWriter _writer;
            private readonly HashSet<int> _known = new HashSet<int>();
            private readonly List<RexTowContactObserver> _listeners = new List<RexTowContactObserver>();
            private Rigidbody _ankle;
            private CapsuleCollider _primitive;
            private MeshCollider _hull;
            private Vector3[] _vertices;
            private Exception _error;
            private bool _active, _open;
            private int _steps, _events, _points, _stepEvents, _stepPoints;

            internal ContactTrace(RexBridgeHaulCheck test)
            {
                _test = test;
                _writer = new StreamWriter(Path.Combine(test._folder, "contacts.jsonl"), false);
            }

            internal void Attach(Rigidbody[] bodies)
            {
                Require(bodies.Length == 15, "Expected 15 contact owners");
                _ankle = Array.Find(bodies, b => b.name == "Ankle_L");
                Require(_ankle, "Missing left ankle");
                foreach (var c in _test._hulls)
                {
                    if (!c.enabled || c.isTrigger) continue;
                    Register(c, c is MeshCollider ? "envelope" : "primitive");
                    if (c.attachedRigidbody != _ankle) continue;
                    if (c is CapsuleCollider capsule) _primitive = capsule;
                    if (c is MeshCollider mesh) _hull = mesh;
                }
                Require(_primitive && _hull && _hull.convex && _hull.name == "Envelope_Ankle_L",
                    "Missing ankle capsule or convex envelope");
                _vertices = _hull.sharedMesh.vertices;
                Require(_vertices.Length >= 4, "Empty ankle mesh");
                foreach (var rail in _test._rails) Register(rail, "rail");
                Register(_test._rails[0].transform.parent.GetComponent<MeshCollider>(), "road");
                // Inventory the separate support even if it sends no callbacks.
                foreach (var box in UnityEngine.Object.FindObjectsByType<BoxCollider>(FindObjectsSortMode.None))
                    if (box.name == "West bridge") Register(box, "bridgeBox");
                foreach (var body in bodies)
                {
                    var listener = body.gameObject.AddComponent<RexTowContactObserver>();
                    listener.Owner = body;
                    listener.Receive = Receive;
                    _listeners.Add(listener);
                }
                _active = true;
            }

            // Keep the exact collider ID even for the two boxes sharing a rail object.
            private int Register(Collider c, string role = null)
            {
                if (!c) return 0;
                int id = c.GetInstanceID();
                if (_known.Add(id))
                {
                    var bounds = c.bounds;
                    _writer.WriteLine(JsonUtility.ToJson(new Shape
                    {
                        id = id, name = c.name, type = c.GetType().Name,
                        owner = c.attachedRigidbody ? c.attachedRigidbody.GetInstanceID() : 0,
                        role = role ?? (c is BoxCollider && c.name == "West bridge" ? "bridgeBox" : "external"),
                        enabled = c.enabled, trigger = c.isTrigger, layer = c.gameObject.layer,
                        initialMin = bounds.min, initialMax = bounds.max,
                        contactOffset = c.contactOffset
                    }));
                }
                return id;
            }

            // Collision.impulse belongs to the whole callback. Preserve raw
            // this/other order and point impulses without duplicating that total.
            // A zero-point exit has no confirmed local shape. Never guess one.
            private void Receive(Rigidbody owner, string kind, Collision collision)
            {
                if (!_open || _error != null) return;
                try
                {
                    var other = collision.collider;
                    if (other && other.transform.IsChildOf(_test._cargo.transform)) return;
                    var pair = new Pair
                    {
                        kind = kind, ownerName = owner.name, owner = owner.GetInstanceID(),
                        incoming = Register(other), step = _steps, tick = _test._ticks,
                        impulse = collision.impulse, relativeVelocity = collision.relativeVelocity,
                        count = collision.contactCount, contacts = new Hit[collision.contactCount]
                    };
                    for (int i = 0; i < pair.count; i++)
                    {
                        var p = collision.GetContact(i);
                        pair.contacts[i] = new Hit
                        {
                            thisId = Register(p.thisCollider), otherId = Register(p.otherCollider),
                            point = p.point, normal = p.normal, impulse = p.impulse, separation = p.separation
                        };
                    }
                    _writer.WriteLine(JsonUtility.ToJson(pair));
                    _stepEvents++;
                    _stepPoints += pair.count;
                }
                catch (Exception ex) { _error = ex; }
            }

            // Pre is this fixture's FixedUpdate, not a guarantee of ordering
            // relative to other scripts. Post follows the existing one-tick gate.
            internal void BeginStep()
            {
                if (!_active || _error != null) return;
                try
                {
                    Require(!_open && _steps == _test._samples, "Contact trace step discontinuity");
                    _stepEvents = _stepPoints = 0;
                    SnapshotStep("pre");
                    _open = true;
                }
                catch (Exception ex) { _error = ex; }
            }

            internal void EndStep()
            {
                if (_error != null) throw new InvalidOperationException("Contact trace failed", _error);
                Require(_open && _steps == _test._samples, "Missing contact pre-step");
                _open = false;
                SnapshotStep("post");
                _events += _stepEvents;
                _points += _stepPoints;
                if (++_steps % 50 == 0) _writer.Flush();
            }

            private void SnapshotStep(string kind)
            {
                var s = new Snapshot
                {
                    kind = kind, step = _steps, tick = _test._ticks, fixedTime = Time.fixedTime,
                    ankle = new Motion(_ankle), truck = new Motion(_test._truck.Body),
                    load = new Motion(_test._cargo.Body), primitive = new Support(_primitive),
                    hull = new Support(_hull), callbacks = _stepEvents, points = _stepPoints
                };
                s.truckProgress = _test.Progress(s.truck.position);
                s.loadProgress = _test.Progress(s.load.com);
                var c = s.primitive;
                int axis = _primitive.direction;
                var scale = c.scale;
                s.radius = _primitive.radius * Mathf.Max(Mathf.Abs(scale[(axis + 1) % 3]),
                    Mathf.Abs(scale[(axis + 2) % 3]));
                var unit = axis == 0 ? Vector3.right : axis == 1 ? Vector3.up : Vector3.forward;
                var half = c.rotation * unit * Mathf.Max(0f, _primitive.height * Mathf.Abs(scale[axis]) * .5f - s.radius);
                s.capsuleCenter = c.world.MultiplyPoint3x4(_primitive.center);
                s.capsuleVelocity = _ankle.GetPointVelocity(s.capsuleCenter);
                s.capsuleA = s.capsuleCenter - half;
                s.capsuleB = s.capsuleCenter + half;
                c.low = (half.y >= 0 ? s.capsuleA : s.capsuleB) - Vector3.up * s.radius;
                c.high = (half.y >= 0 ? s.capsuleB : s.capsuleA) + Vector3.up * s.radius;
                c.lowVelocity = _ankle.GetPointVelocity(c.low);

                // Transformed input extrema are independent of cooked shape
                // bounds and actual contact witnesses. Retain all three.
                var h = s.hull;
                s.inputMin = s.inputMax = h.low = h.high = h.world.MultiplyPoint3x4(_vertices[0]);
                for (int i = 1; i < _vertices.Length; i++)
                {
                    var v = h.world.MultiplyPoint3x4(_vertices[i]);
                    if (v.y < h.low.y) h.low = v;
                    if (v.y > h.high.y) h.high = v;
                    s.inputMin = Vector3.Min(s.inputMin, v);
                    s.inputMax = Vector3.Max(s.inputMax, v);
                }
                h.lowVelocity = _ankle.GetPointVelocity(h.low);
                _writer.WriteLine(JsonUtility.ToJson(s));
            }

            internal string Summary() =>
                $"contacts.jsonl owners={_listeners.Count} steps={_steps} callbacks={_events} points={_points} incomplete={_open}";

            public void Dispose()
            {
                _active = false;
                foreach (var listener in _listeners)
                    if (listener) listener.Receive = null;
                _writer.Dispose();
            }
        }

        private void Finish(bool ok, string message)
        {
            _done = true;
            Time.captureDeltaTime = _previousDt;
            try
            {
                try
                {
                    if (_poses != null)
                    {
                        using (_poses)
                        {
                            _poses.Write(_crossed ? -1 : -2);
                            _poses.Write(_pair?.Frames ?? 0);
                            _poses.Write(_samples);
                        }
                    }
                }
                finally
                {
                    try { _trace?.Dispose(); }
                    finally { _contacts?.Dispose(); }
                }
                string report = (ok ? "PASS " : "FAIL ") + DateTime.UtcNow.ToString("O") + " " + _trial + "\n" +
                    message + "\n" + FormattableString.Invariant($"samples={_samples} photos={_photos} rear={_rear:F3} minMargin={_minMargin:F4} railFrames={_railFrames} truckHits={_observer?.TruckHits} rexHits={_observer?.LoadHits} gap={_maxGap:F5} growth={_maxGrowth:F6} ratio={_maxRatio:F4} triangle={_peakTriangle} peakTick={_peakTick} stretched={_maxStretched}");
                report += FormattableString.Invariant($"\nskinFrames={_skinFrames} hullFrames={_hullFrames} skinMargin={_minSkin:F4} hullBoundsMargin={_minHull:F4} blank={_blank} {_closest}");
                report += FormattableString.Invariant($"\ndeckY={_center.y:F5} deckFrames={_deckFrames} belowFrames={_belowFrames} maxBelow={_maxBelow} maxDepth={_maxDepth:F6} depthStep={_depthStep} depthVertex={_depthVertex}");
                if (_pair != null)
                {
                    try { report += "\n" + _pair.Write(this); }
                    catch (Exception error)
                    {
                        ok = false;
                        report = "FAIL " + report.Substring(5) + "\nDeck comparison failed: " + error;
                    }
                }
                if (_exportPoses)
                    report += $"\ntowPose.bin frames={_pair?.Frames ?? 0} crossingComplete={_crossed}";
                if (_envelope != null)
                {
                    _envelope.Save();
                    report += "\n" + _envelope.Summary();
                }
                if (_contacts != null) report += "\n" + _contacts.Summary();
                File.WriteAllText(Path.Combine(_folder, "result.txt"), report);
                Debug.Log(report);
            }
            catch (Exception error) { Debug.LogException(error); ok = false; }
            Application.Quit(ok ? 0 : 1);
        }
    }

    internal sealed class RexTowContactObserver : MonoBehaviour
    {
        internal Rigidbody Owner;
        internal Action<Rigidbody, string, Collision> Receive;
        private void OnCollisionEnter(Collision hit) => Receive?.Invoke(Owner, "enter", hit);
        private void OnCollisionStay(Collision hit) => Receive?.Invoke(Owner, "stay", hit);
        private void OnCollisionExit(Collision hit) => Receive?.Invoke(Owner, "exit", hit);
    }

    // Both solid rail boxes share a static object. Contact callbacks complement
    // the post-solver overlap checks, which can miss contacts already resolved.
    internal sealed class RexRailObserver : MonoBehaviour
    {
        internal Transform Truck, Load;
        internal int TruckHits, LoadHits;
        private void OnCollisionEnter(Collision hit)
        {
            if (hit.collider.transform.IsChildOf(Truck)) TruckHits++;
            if (hit.collider.transform.IsChildOf(Load)) LoadHits++;
        }
    }
}
#endif
