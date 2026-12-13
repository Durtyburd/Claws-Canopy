#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.Globalization;
using System.IO;
using Mirror;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// One Windows development process per directional crew fall. Opt in with -csdev
    /// -cs-fall-check -cs-fall-direction right -cs-fall-view side (see animatorHandoff).
    /// A private camera records the actual local CrewRagdoll after player LateUpdate.
    /// No scene setup required. PASS covers recording and reset, not anatomical quality.
    /// </summary>
    public sealed class CrewFallCaptureCheck : MonoBehaviour
    {
        private static readonly int[] Limbs = { 4, 6, 8, 10 };
        private static readonly string[] Names = { "left_elbow", "right_elbow", "left_knee", "right_knee" };
        private readonly Vector3[] _axes = new Vector3[4];
        private readonly float[] _peak = new float[4], _settled = new float[4];
        private readonly int[] _peakStep = new int[4];
        private PrototypePlayer _player;
        private Transform _parts;
        private Camera _camera;
        private RenderTexture _target;
        private Texture2D _pixels;
        private SkinnedMeshRenderer[] _skins;
        private bool[] _visibility;
        private StreamWriter _csv;
        private string _folder, _result, _view;
        private int _step, _count, _rendered = -1;
        private float _previousDelta, _deadline, _maxGap;
        private bool _recording, _finished, _framing;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartRequested()
        {
            var args = Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || !Array.Exists(args, a => a == "-csdev") ||
                !Array.Exists(args, a => a == "-cs-fall-check")) return;
            // Leave other explicit checks alone. Reject aliases and duplicate selectors
            // before turning any input into a directory component.
            foreach (string arg in args)
                if (arg.StartsWith("-cs", StringComparison.OrdinalIgnoreCase) &&
                    arg != "-csdev" && arg != "-cs-fall-check" && arg != "-cs-fall-direction" && arg != "-cs-fall-view")
                    return;
            string direction = Value(args, "-cs-fall-direction");
            string view = Value(args, "-cs-fall-view");
            Vector3 impulse = direction switch
            {
                "right" => Vector3.right * 3,
                "left" => Vector3.left * 3,
                "forward" => Vector3.forward * 3,
                "back" => Vector3.back * 3,
                "control" => new Vector3(1, 0, 2),
                _ => Vector3.zero
            };
            if (impulse == Vector3.zero || (view != "side" && view != "quarter") ||
                !Unique(args, "-csdev") || !Unique(args, "-cs-fall-check") || Application.isBatchMode)
            {
                Debug.LogError("Invalid crew fall arguments or missing graphical player.");
                Application.Quit(2);
                return;
            }

            var check = new GameObject("Development crew fall inspection").AddComponent<CrewFallCaptureCheck>();
            check._view = view;
            check._folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "FallChecks", direction, view);
            check._result = Path.Combine(check._folder, "result.txt");
            check._previousDelta = Time.captureDeltaTime;
            check._deadline = Time.realtimeSinceStartup + 110;
            check.StartCoroutine(check.Guard(check.Run(impulse)));
        }

        private static bool Unique(string[] args, string flag) =>
            Array.IndexOf(args, flag) >= 0 && Array.IndexOf(args, flag) == Array.LastIndexOf(args, flag);

        private static string Value(string[] args, string flag)
        {
            int i = Array.IndexOf(args, flag);
            return Unique(args, flag) && i + 1 < args.Length ? args[i + 1] : null;
        }

        private static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        private void Update()
        {
            if (!_finished && Time.realtimeSinceStartup > _deadline) Finish(false, "110 s wall timeout");
        }

        private void FixedUpdate()
        {
            if (_recording) _step++;
        }

        private IEnumerator Guard(IEnumerator work)
        {
            while (!_finished)
            {
                object next;
                try
                {
                    if (!work.MoveNext()) break;
                    next = work.Current;
                }
                catch (Exception error) { Finish(false, error.ToString()); yield break; }
                yield return next;
            }
            if (!_finished) Finish(true, "11-body fall and reset verified");
        }

        private IEnumerator Run(Vector3 impulse)
        {
            Directory.CreateDirectory(_folder);
            File.WriteAllText(_result, "RUNNING " + DateTime.UtcNow.ToString("O"));
            yield return null;
            var manager = FindAnyObjectByType<PrototypeSessionManager>();
            Require(manager && manager.mode == NetworkManagerMode.Offline && !NetworkServer.active &&
                !NetworkClient.active, "Expected a fresh offline process");
            // No remote peers are involved. Keep the wildlife test port available.
            NetworkServer.listen=false;
            manager.StartHost();
            Require(!NetworkServer.listen,"Fall fixture must remain local");
            float timeout = Time.realtimeSinceStartup + 20;
            while (!NetworkClient.ready || !NetworkClient.localPlayer)
            {
                Require(Time.realtimeSinceStartup < timeout, "Host not ready");
                yield return null;
            }
            _player = NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            yield return new WaitForSeconds(.6f);
            Require(_player && _player.InShip && _player.IsAlive && PrototypePlayer.Active.Count == 1, "Expected one crew member");
            manager.BeginOrEndNight(_player);
            yield return new WaitForSeconds(.65f);
            Require(manager.Run.IsNightActive && _player.ApplyDevelopmentAction(0), "Night or flight unavailable");
            Require(_player.StageDevelopmentView(new Vector3(0, .25f, 12), new Vector3(0, 1, 18)) &&
                _player.ApplyDevelopmentAction(0) && !_player.DebugFlightActive, "Unable to stage the control position");

            float dt = Time.fixedDeltaTime;
            Require(Mathf.Approximately(dt, .02f) && Mathf.Approximately(Time.timeScale, 1), "Expected normal 50 Hz physics");
            Time.captureDeltaTime = dt;
            yield return new WaitForSeconds(.4f);
            SetupCamera();
            _csv = new StreamWriter(Path.Combine(_folder, "samples.csv"), false) { AutoFlush = true };
            _csv.WriteLine("filename,simulation_time_s,physics_step,unity_frame,left_elbow_deg,right_elbow_deg,left_knee_deg,right_knee_deg,max_gap_m,peak_reverse_deg,settled_reverse_deg");
            var end = new WaitForEndOfFrame();
            _recording = true;
            _player.ReceiveImpact(999, impulse);
            // Tick(false) creates the bodies this LateUpdate. Frame zero is the handoff,
            // before the first integration, then exactly 100 further physics steps.
            for (int i = 0; i <= 100; i++)
            {
                yield return end;
                Require(_step == i && _rendered == Time.frameCount, "Missing physics step or camera frame at " + i);
                Require(_player.Fall != null && _player.Fall.Active && _player.Fall.BodyCount == 11, "Missing 11-body fall");
                if (i == 0) BindAxes();
                Sample(dt);
            }
            _recording = false;
            _camera.enabled = false;
            Time.captureDeltaTime = _previousDelta;
            timeout = Time.realtimeSinceStartup + 15;
            while (!_player.IsAlive || !_player.InShip || _player.Fall.Active)
            {
                Require(Time.realtimeSinceStartup < timeout, "Crew did not return to ship");
                yield return null;
            }
            Require(_player.Fall.BodyCount == 11 && !_parts.gameObject.activeSelf &&
                _player.GetComponent<CharacterController>().enabled && _player.GetComponentInChildren<Animator>().enabled,
                "Player controller, animator or proxy reset failed");
            var resetBodies = _parts.GetComponentsInChildren<Rigidbody>(true);
            Require(resetBodies.Length == 11, "Missing crew proxies after reset");
            foreach (var body in resetBodies)
                Require(body.isKinematic, "Dynamic body retained on reset");
        }

        private void SetupCamera()
        {
            _target = new RenderTexture(960, 540, 24, RenderTextureFormat.ARGB32);
            Require(_target.Create(), "Cannot allocate camera target");
            _pixels = new Texture2D(960, 540, TextureFormat.RGB24, false);
            _camera = gameObject.AddComponent<Camera>();
            _camera.targetTexture = _target;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = Color.black;
            _camera.nearClipPlane = .05f;
            _camera.farClipPlane = 40;
            _camera.fieldOfView = 55;
            var light = gameObject.AddComponent<Light>();
            light.type = LightType.Spot;
            light.spotAngle = 100;
            light.range = 10;
            light.intensity = 15;
            _skins = _player.GetComponentInChildren<PrototypeCrewVisual>(true).GetComponentsInChildren<SkinnedMeshRenderer>(true);
            Require(_skins.Length > 0, "Crew skin missing");
            _visibility = new bool[_skins.Length];
            RenderPipelineManager.beginCameraRendering += FrameFall;
            RenderPipelineManager.endCameraRendering += EndFrame;
        }

        // The local first-person camera hides the body near the eye. Override only
        // during the inspection camera pass and retain the normal player camera state.
        private void FrameFall(ScriptableRenderContext context, Camera camera)
        {
            if (camera != _camera || !_recording || _player.Fall == null || !_player.Fall.Active) return;
            var centre = _player.Fall.PelvisPosition;
            var offset = _view == "side" ? new Vector3(2.8f, .65f, 0) : new Vector3(2, 1.55f, -1.5f);
            camera.transform.position = centre + offset;
            camera.transform.LookAt(centre);
            _framing = true;
            for (int i = 0; i < _skins.Length; i++)
            {
                _visibility[i] = _skins[i].enabled;
                _skins[i].enabled = true;
            }
        }

        private void EndFrame(ScriptableRenderContext context, Camera camera)
        {
            if (camera != _camera || !_framing) return;
            RestoreSkins();
            _rendered = Time.frameCount;
        }

        private void RestoreSkins()
        {
            if (!_framing) return;
            for (int i = 0; i < _skins.Length; i++)
                if (_skins[i]) _skins[i].enabled = _visibility[i];
            _framing = false;
        }

        // Match RigMotionAudit. The starting bend plane follows the proximal body.
        // Positive angles indicate flexion, negative angles indicate reverse bending.
        private void BindAxes()
        {
            _parts = _player.transform.Find("Crew death physics");
            Require(_parts && _parts.childCount == 11, "Crew proxy layout changed");
            for (int n = 0; n < Limbs.Length; n++)
            {
                int i = Limbs[n];
                var upper = _parts.GetChild(i - 1);
                var lower = _parts.GetChild(i);
                var expected = _player.transform.right * (i < 7 ? -1 : 1);
                var axis = Vector3.Cross(upper.up, lower.up);
                if (axis.sqrMagnitude < .000001f) axis = Vector3.ProjectOnPlane(expected, lower.up);
                Require(axis.sqrMagnitude > .000001f, "Undefined bend axis");
                if (Vector3.Dot(axis, expected) < 0) axis = -axis;
                _axes[n] = upper.InverseTransformDirection(axis.normalized);
            }
        }

        private void Sample(float dt)
        {
            string file = $"frame_{_step:D4}.jpg";
            var previous = RenderTexture.active;
            try
            {
                RenderTexture.active = _target;
                _pixels.ReadPixels(new Rect(0, 0, 960, 540), 0, 0, false);
                _pixels.Apply(false);
            }
            finally { RenderTexture.active = previous; }
            var jpg = _pixels.EncodeToJPG(90);
            Require(jpg != null && jpg.Length > 0 && jpg.Length <= 1024 * 1024, "Invalid JPEG size");
            File.WriteAllBytes(Path.Combine(_folder, file), jpg);

            string row = FormattableString.Invariant($"{file},{_step * dt:F4},{_step},{Time.frameCount}");
            float peak = 0, settled = 0;
            for (int n = 0; n < Limbs.Length; n++)
            {
                var upper = _parts.GetChild(Limbs[n] - 1);
                var lower = _parts.GetChild(Limbs[n]);
                var axis = upper.TransformDirection(_axes[n]);
                float bend = Vector3.SignedAngle(upper.up, Vector3.ProjectOnPlane(lower.up, axis), axis);
                Require(float.IsFinite(bend), "Invalid bend");
                row += "," + bend.ToString("F4", CultureInfo.InvariantCulture);
                if (-bend > _peak[n]) { _peak[n] = -bend; _peakStep[n] = _step; }
                if (_step >= 90) _settled[n] = Mathf.Max(_settled[n], -bend);
                peak = Mathf.Max(peak, _peak[n]);
                settled = Mathf.Max(settled, _settled[n]);
            }
            float gap = _player.Fall.MaxJointError;
            _maxGap = Mathf.Max(_maxGap, gap);
            _csv.WriteLine(row + FormattableString.Invariant($",{gap:F6},{peak:F4},{settled:F4}"));
            _count++;
            Require(gap < .25f && Vector3.Distance(_player.Fall.PelvisPosition, _player.transform.position) < 6, "Detached crew rig");
        }

        private void Cleanup()
        {
            _recording = false;
            Time.captureDeltaTime = _previousDelta;
            RenderPipelineManager.beginCameraRendering -= FrameFall;
            RenderPipelineManager.endCameraRendering -= EndFrame;
            RestoreSkins();
            if (_camera) { _camera.enabled = false; _camera.targetTexture = null; }
            if (_target) _target.Release();
            if (_pixels) Destroy(_pixels);
            _csv?.Dispose();
        }

        private void OnDestroy()
        {
            if (!_finished) Cleanup();
        }

        private void Finish(bool success, string message)
        {
            _finished = true;
            try
            {
                Cleanup();
                string summary = (success ? "PASS " : "FAIL ") + DateTime.UtcNow.ToString("O") + "\n" + message +
                    FormattableString.Invariant($"\nframes={_count} max_gap_m={_maxGap:F6} reset_verified={success}\n");
                for (int n = 0; n < Limbs.Length; n++)
                    summary += FormattableString.Invariant($"{Names[n]} peak_reverse_deg={_peak[n]:F4} step={_peakStep[n]} settled_reverse_deg={_settled[n]:F4}\n");
                File.WriteAllText(_result, summary);
            }
            catch (Exception error) { Debug.LogException(error); success = false; }
            Application.Quit(success ? 0 : 1);
        }
    }
}
#endif
