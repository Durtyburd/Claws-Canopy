#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ClawCanopy.Prototype
{
    /// <summary>Standalone Windows development player only. Launch with
    /// -csdev -cs-controls-check -screen-fullscreen 0 -screen-width 1280 -screen-height 720
    /// and leave input idle. No scene setup. ControlsChecks beside the executable receives
    /// result.txt and four frames. PASS checks resolver values, projected text bounds,
    /// matching camera poses within each pair and restoration.
    /// Review the actual IMGUI text, occlusion and readability in the PNGs separately.</summary>
    public sealed class ControlsCaptureCheck : MonoBehaviour
    {
        private const string Preference = "FieldMenu.Keys.v1";
        private Key[] _live, _original;
        private bool _hadPreference, _finished;
        private string _stored, _folder, _prefix, _log = "";
        private float _deadline;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartRequested()
        {
            var args = Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || Application.isBatchMode ||
                !Array.Exists(args, a => a == "-csdev") ||
                !Array.Exists(args, a => a == "-cs-controls-check")) return;
            if (Array.Exists(args, a => a.StartsWith("-cs-",StringComparison.OrdinalIgnoreCase)
                && a != "-cs-controls-check"))
            {
                Debug.LogError("Run -cs-controls-check alone with -csdev, without other fixtures.");
                return;
            }

            var check = new GameObject("Local controls capture").AddComponent<ControlsCaptureCheck>();
            check._folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName,"ControlsChecks");
            check._prefix = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-";
            check._deadline = Time.realtimeSinceStartup + 60;
            Application.runInBackground = true;
            check.StartCoroutine(check.Guard(check.Run()));
        }

        private static void Require(bool condition, string reason)
        {
            if (!condition) throw new InvalidOperationException(reason);
        }

        private void Update()
        {
            if (!_finished && Time.realtimeSinceStartup > _deadline) Finish(false,"Timeout");
        }

        private IEnumerator Guard(IEnumerator work)
        {
            try
            {
                while (!_finished)
                {
                    object step;
                    try
                    {
                        if (!work.MoveNext()) break;
                        step = work.Current;
                    }
                    catch (Exception error) { Finish(false,error.ToString()); yield break; }
                    yield return step;
                }
            }
            finally { Restore(); }
            Finish(true,"Review rendered HUD and sign readability in PNGs.");
        }

        private void Restore()
        {
            if (_original != null) _original.CopyTo(_live,0);
        }

        private void OnDisable()
        {
            Restore();
            if (!_finished) Finish(false,"Check disabled before completion");
        }

        private void Finish(bool passed, string detail)
        {
            if (_finished) return;
            _finished = true;
            Restore();
            try
            {
                if (_original != null)
                {
                    bool intact = _hadPreference == PlayerPrefs.HasKey(Preference) &&
                        _stored == PlayerPrefs.GetString(Preference,"");
                    for (int i=0; i<_original.Length; i++)
                        intact &= FieldKeys.For((FieldAction)i) == _original[i];
                    passed &= intact;
                    _log += "\nBindings and stored preference unchanged: " + intact;
                }
                string report = (passed ? "PASS " : "FAIL ") + detail + _log;
                File.WriteAllText(Path.Combine(_folder,"result.txt"),report);
                if (!passed) Debug.LogError(report);
            }
            catch (Exception error) { Debug.LogError(error); passed=false; }
            Application.Quit(passed ? 0 : 1);
        }

        private IEnumerator Run()
        {
            Directory.CreateDirectory(_folder);
            File.WriteAllText(Path.Combine(_folder,"result.txt"),"RUNNING " + _prefix);
            yield return null;
            var manager = FindAnyObjectByType<PrototypeSessionManager>();
            Require(manager && manager.mode == NetworkManagerMode.Offline &&
                !NetworkClient.active && !NetworkServer.active,"Expected offline scene");
            Require(Keyboard.current != null,"A keyboard is required for real key display names");
            NetworkServer.listen = false;
            manager.StartHost();
            while (!NetworkClient.ready || !NetworkClient.localPlayer) yield return null;
            var player = NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            yield return new WaitForSecondsRealtime(.5f);
            Require(player && player.InShip && player.isServer && player.isLocalPlayer &&
                !NetworkServer.listen,"Expected isolated host aboard ship");

            // Never invoke the saving setters. Only borrow the existing array in this process.
            _hadPreference = PlayerPrefs.HasKey(Preference);
            _stored = PlayerPrefs.GetString(Preference,"");
            var field = typeof(FieldKeys).GetField("Current", BindingFlags.Static | BindingFlags.NonPublic);
            _live = field?.GetValue(null) as Key[];
            Require(_live != null,"FieldKeys.Current unavailable");
            _original = (Key[])_live.Clone();
            var defaults = FieldKeys.Load("");
            var remap = (Key[])defaults.Clone();
            // Windows can expose only short glyphs on the numpad. Rank real names across
            // the keyboard and leave the hidden pod's original key out of the candidates.
            var candidates = Keyboard.current.allKeys
                .Where(k => k.keyCode >= Key.Space && k.keyCode <= Key.OEM5 &&
                    k.keyCode != Key.Escape && k.keyCode != Key.F5 &&
                    k.keyCode != Key.LeftMeta && k.keyCode != Key.RightMeta &&
                    k.keyCode != FieldKeys.For(FieldAction.Use) && !string.IsNullOrWhiteSpace(k.displayName))
                .OrderByDescending(k => k.displayName.Length)
                .ThenByDescending(k => k.keyCode >= Key.NumpadEnter && k.keyCode <= Key.Numpad9)
                .GroupBy(k => k.displayName,StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First()).ToArray();
            var actions = new[]{FieldAction.Deploy, FieldAction.Use, FieldAction.Brake,
                FieldAction.Buy, FieldAction.Service};
            _log += $"\n{candidates.Length} distinct keyboard labels";
            Require(candidates.Length >= actions.Length,"Insufficient distinct keyboard labels");
            for (int i=0; i<actions.Length; i++)
            {
                int slot = (int)actions[i];
                var key = candidates[i].keyCode;
                int previous = Array.IndexOf(remap,key);
                if (previous >= 0) remap[previous] = remap[slot];
                remap[slot] = key;
                _log += $"\n{actions[i]} {key} [{candidates[i].displayName}] length={candidates[i].displayName.Length}";
            }
            // Round-trip the temporary layout through the real validator without saving it.
            Require(FieldKeys.Load(string.Join(",",remap.Select(k => (int)k))).SequenceEqual(remap),
                "Temporary layout failed binding validation");

            var bay = PrototypeDeliveryBay.Current;
            Require(bay,"Delivery bay missing");
            var signs = bay.GetComponentsInChildren<OrbitalArt>(true);
            Require(signs.Length == 4,"Expected four bound signs");
            var end = new WaitForEndOfFrame();
            Pose reference = default;
            player.PositionForShopCapture();
            foreach (string stage in new[]{"shop-long","shop-reset","pod-long","pod-reset"})
            {
                bool seated = stage.StartsWith("pod",StringComparison.Ordinal);
                bool mapped = stage.EndsWith("long",StringComparison.Ordinal);
                var layout = mapped ? remap : defaults;
                layout.CopyTo(_live,0);
                if (stage == "pod-long")
                {
                    // The hidden pod must pick up a change made while its objects were inactive.
                    Require(!Sign(signs,"LAUNCH").gameObject.activeInHierarchy,"Pod was not culled");
                    manager.BeginOrEndNight(player);
                    Require(manager.Run && manager.Run.IsNightActive,"Deployment failed");
                    player.SeatForControlsCapture();
                    // The host receives FaceHatch and then FaceConsole through Mirror.
                    // Wait for the latter's actual pose before writing our own framing.
                    float until = Time.realtimeSinceStartup + 5;
                    while (!player.ControlsConsoleAligned)
                    {
                        Require(Time.realtimeSinceStartup < until,"FaceConsole pose never arrived");
                        yield return null;
                    }
                    _log += "\nFaceConsole pose observed";
                }
                var rotation = new Vector2(seated ? -32f : -3f, seated ? 12f : 0f);
                float settle = Time.realtimeSinceStartup + .5f;
                do
                {
                    player.FrameControlsCapture(rotation);
                    yield return null;
                } while (Time.realtimeSinceStartup < settle);
                player.FrameControlsCapture(rotation);
                yield return end;
                Require(player.ControlsCaptureReady(seated) && PrototypePlayer.Active.Count == 1 &&
                    !PrototypeEnvironmentBuildCheck.HideInspectionHud,"Unexpected HUD state at " + stage);
                _log += "\n" + stage;
                var camera = Camera.main.transform;
                Require(Quaternion.Angle(camera.rotation,Quaternion.Euler(rotation.x,rotation.y,0)) < .1f,
                    "Camera did not reach requested angle at " + stage);
                if (mapped) reference = new Pose(camera.position,camera.rotation);
                float metres = Vector3.Distance(camera.position,reference.position);
                float degrees = Quaternion.Angle(camera.rotation,reference.rotation);
                _log += $" eye={camera.position:F3} angles={camera.eulerAngles:F2} delta={metres:F4}m/{degrees:F3}deg";
                Require(metres < .001f && degrees < .1f,"Mismatched camera pose at " + stage);
                if (seated)
                {
                    var heading = Sign(signs,"LAUNCH").transform.parent.Find("RETURN TO ORBIT");
                    Require(heading && heading.gameObject.activeInHierarchy,"Pod heading hidden");
                    CheckCorners(heading.GetComponent<MeshRenderer>(),"RETURN TO ORBIT");
                }
                CheckSign(signs,"DEPLOY",FieldAction.Deploy,layout,!seated,3.54f,.96f);
                CheckSign(signs,"HEALTH   $40",FieldAction.Buy,layout,!seated,3.96f,.74f);
                CheckSign(signs,"RECHARGE",FieldAction.Service,layout,!seated,3.96f,.74f);
                CheckSign(signs,"LAUNCH",FieldAction.Use,layout,seated,5.7f,.54f);
                CheckName(FieldAction.Brake,layout);
                Save(stage);
            }
        }

        private static TextMesh Sign(OrbitalArt[] signs, string caption)
        {
            var sign = Array.Find(signs,s => s && s.name == caption);
            Require(sign,"Missing sign " + caption);
            return sign.GetComponent<TextMesh>();
        }

        private string CheckName(FieldAction action, Key[] layout)
        {
            Key key = layout[(int)action];
            var keyboard = Keyboard.current;
            Require(keyboard != null && FieldKeys.For(action)==key,"Unexpected key for " + action);
            string nameOnKey = keyboard[key].displayName;
            if (string.IsNullOrWhiteSpace(nameOnKey)) nameOnKey = key.ToString();
            Require(PrototypePlayer.ControlsCaptureName(action)==nameOnKey,"HUD key mismatch for " + action);
            _log += " " + action + "=" + nameOnKey;
            return nameOnKey;
        }

        private void CheckSign(OrbitalArt[] signs, string caption, FieldAction action,
            Key[] layout, bool visible, float width, float height)
        {
            var text = Sign(signs,caption);
            Require(text.gameObject.activeInHierarchy == visible,"Culling mismatch: " + caption);
            if (!visible) return;
            string key = CheckName(action,layout);
            string hint = action == FieldAction.Use ? $"[ HOLD {key} ]" : $"[ {key} ]";
            Require(text.text == hint+"   "+caption || text.text == hint+"\n"+caption,
                "Stale sign: " + text.text);
            var renderer = text.GetComponent<MeshRenderer>();
            Vector3 size = renderer.bounds.size;
            Require(renderer.enabled && size.x>0 && size.y>0 &&
                size.x<=width+.01f && size.y<=height+.01f,caption+" bounds "+size);
            CheckCorners(renderer,caption);
        }

        // Keep the complete rendered caption between the top status panels and bottom
        // prompt rails. A frustum intersection alone can pass with a clipped last letter.
        private void CheckCorners(MeshRenderer renderer, string caption)
        {
            var camera = Camera.main;
            var box = renderer.localBounds;
            var min = Vector2.one;
            var max = Vector2.zero;
            for (int i=0; i<8; i++)
            {
                var local = new Vector3((i&1)==0 ? box.min.x : box.max.x,
                    (i&2)==0 ? box.min.y : box.max.y, (i&4)==0 ? box.min.z : box.max.z);
                Vector3 point = camera.WorldToViewportPoint(renderer.transform.TransformPoint(local));
                Require(point.z > camera.nearClipPlane && point.z < camera.farClipPlane &&
                    point.x >= .03f && point.x <= .97f && point.y >= .18f && point.y <= .85f,
                    $"{caption} outside safe viewport at corner {i}: {point:F3}");
                min = Vector2.Min(min,point);
                max = Vector2.Max(max,point);
            }
            _log += $" {caption}={min:F3}..{max:F3}";
        }

        private void Save(string stage)
        {
            var image = ScreenCapture.CaptureScreenshotAsTexture();
            Require(image,"Frame readback failed");
            try
            {
                string file = _prefix + stage + ".png";
                var bytes = image.EncodeToPNG();
                Require(bytes != null && bytes.Length>0,"PNG encoding failed");
                File.WriteAllBytes(Path.Combine(_folder,file),bytes);
                _log += $" {file} {image.width}x{image.height}";
            }
            finally { Destroy(image); }
        }
    }

    // Keep access to existing private HUD and station methods inside this test-only partial.
    public sealed partial class PrototypePlayer
    {
        internal static string ControlsCaptureName(FieldAction action) => KeyName(action);

        internal void SeatForControlsCapture()
        {
            var seat = GameObject.Find("OrbitalSeat1");
            if (!seat || !UseStation(seat.GetComponent<Collider>()) || !Seated)
                throw new InvalidOperationException("Could not board pod");
        }

        internal bool ControlsConsoleAligned => Seated && Mathf.Approximately(_yaw,0f) &&
            Mathf.Approximately(_pitch,-10f);

        internal void PositionForShopCapture() =>
            MoveCrew(PrototypeDeliveryBay.Ship + new Vector3(0,.25f,-2));

        internal void FrameControlsCapture(Vector2 rotation)
        {
            _yaw = rotation.y;
            _pitch = rotation.x;
        }

        internal bool ControlsCaptureReady(bool seated) =>
            isActiveAndEnabled && IsAlive && _menu != null && !_menu.Open && !_debugMenu &&
            _cursorLocked && Seated == seated && InShip != seated && _camera == Camera.main;
    }
}
#endif
