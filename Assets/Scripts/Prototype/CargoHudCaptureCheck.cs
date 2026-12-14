#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using Mirror;
using UnityEngine;
using static ClawCanopy.Prototype.CargoHudCaptureCheck;

namespace ClawCanopy.Prototype
{
    /// <summary>Rendered Windows development player only. Use -csdev -cs-cargo-hud-check
    /// alone. No scene setup. Stage one local host without using the switch, capture four
    /// frames in CargoHudChecks beside the executable, restore the pose and exit.</summary>
    public sealed class CargoHudCaptureCheck : MonoBehaviour
    {
        private string _folder, _prefix, _report = "";
        private float _deadline;
        private IEnumerator _steps;
        private bool _finished;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartRequested()
        {
            const string flag = "-cs-cargo-hud-check";
            var args = Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || Application.isBatchMode || !Array.Exists(args,a => a == "-csdev") ||
                !Array.Exists(args,a => a == flag) ||
                Array.Exists(args,a => a.StartsWith("-cs-",StringComparison.OrdinalIgnoreCase) && a != flag)) return;

            var check = new GameObject("Cargo HUD capture").AddComponent<CargoHudCaptureCheck>();
            check._folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName,"CargoHudChecks");
            check._prefix = DateTime.UtcNow.ToString("yyyy-MM-dd_HH-mm-ss-fff") + "_UTC_";
            check._deadline = Time.realtimeSinceStartup + 60;
            check._steps = check.Run();
            check.StartCoroutine(check.Guard());
        }

        private void Update()
        {
            if (!_finished && Time.realtimeSinceStartup > _deadline) Finish(false,"Capture timeout");
        }

        private IEnumerator Guard()
        {
            while (!_finished)
            {
                object next;
                try
                {
                    if (!_steps.MoveNext()) break;
                    next = _steps.Current;
                }
                catch (Exception error) { Finish(false,error.ToString()); yield break; }
                yield return next;
            }
            Finish(true,"Restored deployed pose. Review warning wording in PNGs.");
        }

        private void Finish(bool passed,string detail)
        {
            if (_finished) return;
            _finished = true;
            // Dispose even on a stalled end-of-frame wait to unwind the pose guard.
            try { (_steps as IDisposable)?.Dispose(); }
            catch (Exception error) { passed = false; detail += "\n" + error; }
            string result = (passed ? "PASS" : "FAIL") + _report + "\n" + detail;
            try { File.WriteAllText(Path.Combine(_folder,"result.txt"),result); }
            catch (Exception error) { passed = false; Debug.LogError(error); }
            if (!passed) Debug.LogError(result);
            Application.Quit(passed ? 0 : 1);
        }

        internal static void RequireCargoHud(bool ok,string error)
        {
            if (!ok) throw new InvalidOperationException(error);
        }

        private IEnumerator Run()
        {
            Directory.CreateDirectory(_folder);
            File.WriteAllText(Path.Combine(_folder,"result.txt"),"RUNNING " + _prefix);
            yield return null;
            var manager = FindAnyObjectByType<PrototypeSessionManager>();
            RequireCargoHud(manager && manager.mode == NetworkManagerMode.Offline &&
                !NetworkServer.active && !NetworkClient.active,"Expected offline scene");
            NetworkServer.listen = false;
            manager.StartHost();
            while (!NetworkClient.ready || !NetworkClient.localPlayer) yield return null;
            yield return new WaitForSecondsRealtime(.5f);
            var player = NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            RequireCargoHud(player && player.isLocalPlayer && player.isServer && player.InShip &&
                !NetworkServer.listen && NetworkServer.connections.Count == 1,"Expected isolated host aboard ship");
            _report += "\nLocal host, listen=false";
            foreach (var step in player.StageCargoHud(this)) yield return step;
        }

        // Prompt draws a 3 x 33 stripe. Sample inside its edges using
        // BeginView's centered reference space and the texture's bottom-left origin.
        private static bool HasStripe(Texture2D frame,int top,Color32 expected)
        {
            float scale = Mathf.Min(frame.width/1280f,frame.height/720f);
            int x = Mathf.FloorToInt(frame.width*.5f + (339.5f-640)*scale);
            int matches = 0;
            for (int y = top+4; y <= top+28; y += 4)
            {
                int row = frame.height-1-Mathf.FloorToInt(frame.height*.5f + (y-360)*scale);
                Color32 pixel = frame.GetPixel(x,row);
                if (Math.Abs(pixel.r-expected.r)<=12 && Math.Abs(pixel.g-expected.g)<=12 &&
                    Math.Abs(pixel.b-expected.b)<=12) matches++;
            }
            return matches >= 6;
        }

        internal void Capture(string stage,bool occupant,bool aimed)
        {
            var frame = ScreenCapture.CaptureScreenshotAsTexture();
            RequireCargoHud(frame,"No rendered frame");
            try
            {
                string name = _prefix + stage + ".png";
                var png = frame.EncodeToPNG();
                RequireCargoHud(png != null && png.Length > 0,"PNG encoding failed");
                using (var file = new FileStream(Path.Combine(_folder,name),FileMode.CreateNew))
                    file.Write(png,0,png.Length);
                bool stripe = HasStripe(frame,503,FieldMenu.Coral);
                bool hint = HasStripe(frame,620,FieldMenu.Amber);
                _report += $"\n{name} {frame.width}x{frame.height} onPad={occupant} aimed={aimed} stripe={stripe} hint={hint}";
                RequireCargoHud(hint,"Missing normal HUD prompt at " + stage);
                RequireCargoHud(stripe == (occupant || aimed),"Unexpected warning stripe at " + stage);
            }
            finally { Destroy(frame); }
        }
    }

    public sealed partial class PrototypePlayer
    {
        internal IEnumerable StageCargoHud(CargoHudCaptureCheck check)
        {
            RequireCargoHud(MayUseDevelopmentTools && IsAlive,"Development host unavailable");
            CmdAction(4); // Deploy only. Never submit the Use action.
            yield return new WaitForSecondsRealtime(.5f);
            var run = Session.Run;
            var bay = PrototypeDeliveryBay.Current;
            var button = GameObject.Find("OrbitalButton");
            RequireCargoHud(run && run.IsNightActive && bay && button &&
                button.GetComponentInParent<PrototypeDeliveryBay>() == bay && _camera &&
                !InShip && !Seated && !OnCargoPad() && !debugFlight && _controller.enabled,
                "Expected deployed crew, pad and switch");

            var start = transform.position;
            var rotation = transform.rotation;
            float yaw = _yaw, pitch = _pitch, serverYaw = _serverYaw, serverPitch = _serverPitch;
            float initialHealth = health;
            int cash = run.Cash, credit = run.QuotaCredit;
            var outside = button.transform.position + Vector3.back*2.5f;
            outside.y = .35f;
            var inside = bay.transform.position;
            inside.y = .35f;
            var end = new WaitForEndOfFrame();
            try
            {
                foreach (string stage in new[] { "01-operator","02-occupant","03-clear","04-reentry" })
                {
                    bool aim = stage == "01-operator";
                    bool onPad = stage == "02-occupant" || stage == "04-reentry";
                    MoveCrew(onPad ? inside : outside);
                    yield return new WaitForFixedUpdate();
                    while (!_controller.isGrounded) yield return null;
                    yield return null;
                    var direction = aim ? button.transform.position-ViewPosition : Vector3.right;
                    var angles = Quaternion.LookRotation(direction).eulerAngles;
                    _yaw = _serverYaw = angles.y;
                    _pitch = _serverPitch = Mathf.DeltaAngle(0,angles.x);
                    yield return end;

                    RequireCargoHud(IsAlive && health == initialHealth && !Seated && !InShip && truckId == 0 &&
                        !IsDragging && _controller.isGrounded && !debugFlight && !_debugMenu && _menu != null &&
                        !_menu.Open && !PrototypeEnvironmentBuildCheck.HideInspectionHud && MayUseDevelopmentTools &&
                        !NetworkServer.listen && NetworkServer.connections.Count == 1 && run.IsNightActive &&
                        run.LaunchTime == 0 && run.DepartureTime == 0 && run.Cash == cash && run.QuotaCredit == credit &&
                        string.IsNullOrEmpty(_launchNotice),"Unexpected host or expedition state at " + stage);
                    var view = _camera.transform;
                    bool hitButton = Physics.Raycast(view.position,view.forward,out var hit,4,~0,
                        QueryTriggerInteraction.Ignore) && hit.collider.gameObject == button;
                    bool occupant = OnCargoPad();
                    RequireCargoHud(occupant == onPad && hitButton == aim,"Wrong pad position or first hit at " + stage);
                    check.Capture(stage,occupant,hitButton);
                }
            }
            finally
            {
                MoveCrew(start);
                transform.rotation = rotation;
                _yaw = yaw;
                _pitch = pitch;
                _serverYaw = serverYaw;
                _serverPitch = serverPitch;
                _camera.transform.SetPositionAndRotation(ViewPosition,Quaternion.Euler(pitch,yaw,0));
            }
            RequireCargoHud(Vector3.Distance(transform.position,start)<.01f && !OnCargoPad() &&
                Quaternion.Angle(_camera.transform.rotation,Quaternion.Euler(pitch,yaw,0))<.1f,
                "Could not restore deployed pose");
        }
    }
}
#endif
