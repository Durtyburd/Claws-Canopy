#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>Opt-in Windows player fixture. No scene setup. Runs a single local host,
    /// captures rendered HUD frames after IMGUI and exits. See Docs/hudHandoff.md.</summary>
    public sealed class HudCaptureCheck : MonoBehaviour
    {
        private string _folder, _prefix, _result;
        private int _width, _height, _count;
        private int Expected => !_menus && Array.IndexOf(Environment.GetCommandLineArgs(),"-cs-drive-check")>=0 ? 6 : 4;
        private float _deadline;
        private bool _finished, _menus;
        private string _files = "";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartRequested()
        {
            var args = Environment.GetCommandLineArgs();
            bool menus = Array.Exists(args, a => a == "-cs-menu-check");
            bool hud = Array.Exists(args, a => a == "-cs-hud-check");
            if (!Debug.isDebugBuild || Application.isBatchMode ||
                !Array.Exists(args, a => a == "-csdev") ||
                menus == hud) return;

            var check = new GameObject("HUD capture check").AddComponent<HudCaptureCheck>();
            check._menus = menus;
            check._folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, menus ? "MenuChecks" : "HudChecks");
            check._result = Path.Combine(check._folder, "result.txt");
            check._prefix = DateTime.UtcNow.ToString("yyyy-MM-dd_HH-mm-ss-fff") + (menus ? "_UTC_menu-" : "_UTC_hud-");
            check._deadline = Time.realtimeSinceStartup + 60;
            Application.runInBackground = true;
            check.StartCoroutine(check.Guard(check.Run(args)));
        }

        private void Update()
        {
            if (!_finished && Time.realtimeSinceStartup > _deadline) Finish(false, "60 second timeout");
        }

        // Keep staging in one iterator so exceptions after yields are reported to automation.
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
            Finish(_count == Expected, "Capture only. Review the pixels and physical inputs separately.");
        }

        private static int Dimension(string[] args, string flag, int fallback)
        {
            int index = Array.IndexOf(args, flag);
            if (index < 0) return fallback;
            if (index+1 >= args.Length || !int.TryParse(args[index+1], out int size) || size <= 0)
                throw new ArgumentException("Invalid " + flag);
            return size;
        }

        private IEnumerator Run(string[] args)
        {
            Directory.CreateDirectory(_folder);
            File.WriteAllText(_result, "RUNNING " + _prefix);
            _width = Dimension(args, "-screen-width", Screen.width);
            _height = Dimension(args, "-screen-height", Screen.height);
            yield return null;
            var manager = FindAnyObjectByType<PrototypeSessionManager>();
            Require(manager && manager.mode == NetworkManagerMode.Offline, "Expected offline prototype scene");
            if (_menus)
            {
                var pages = StageLobby(manager);
                while (pages.MoveNext()) yield return pages.Current;
            }
            NetworkServer.listen=false;
            manager.StartHost();
            float timeout = Time.realtimeSinceStartup + 15;
            while (!NetworkClient.ready || !NetworkClient.localPlayer)
            {
                Require(Time.realtimeSinceStartup < timeout, "Local host did not initialize");
                yield return null;
            }
            var player = NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            yield return new WaitForSecondsRealtime(.5f);
            Require(player && player.InShip && player.isLocalPlayer && player.isServer, "Expected host aboard ship");
            player.DeployForCheck();
            yield return new WaitForSecondsRealtime(.5f);
            Require(manager.Run && manager.Run.IsNightActive, "Deployment failed");
            var stages = _menus ? player.StageFieldMenu(this) : player.StageHudFrames(this);
            while (stages.MoveNext()) yield return stages.Current;
        }

        // The manager and its non-partial lobby expose no navigation API. Limit reflection
        // to this opt-in fixture and fail on renamed fields rather than falling back to clicks.
        private static FieldInfo PrivateField(object owner, string name)
        {
            return owner.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)
                ?? throw new MissingFieldException(owner.GetType().FullName, name);
        }

        private IEnumerator StageLobby(PrototypeSessionManager manager)
        {
            var lobby = (FieldMenu.Lobby)PrivateField(manager, "_lobby").GetValue(manager);
            var joining = PrivateField(lobby, "_joining");
            var focus = PrivateField(lobby, "_focusAddress");
            var row = PrivateField(lobby, "_row");
            var end = new WaitForEndOfFrame();
            string address = manager.networkAddress;
            foreach (string page in new[] { "start", "join", "back" })
            {
                // Match the existing selection and one-shot text focus. Do not submit an address.
                bool join = page == "join";
                if (join)
                {
                    row.SetValue(lobby, 1);
                    focus.SetValue(lobby, true);
                }
                if (page != "start") joining.SetValue(lobby, join);
                yield return new WaitForSecondsRealtime(.35f);
                yield return end;
                Require(manager.isActiveAndEnabled && manager.mode == NetworkManagerMode.Offline &&
                    !NetworkClient.active && !NetworkServer.active && PrototypePlayer.Active.Count == 0,
                    "Lobby must remain offline at " + page);
                Require((bool)joining.GetValue(lobby) == join && !(bool)focus.GetValue(lobby) &&
                    (int)row.GetValue(lobby) == (page == "start" ? 0 : 1) &&
                    manager.networkAddress == address && Cursor.visible && Cursor.lockState == CursorLockMode.None,
                    "Unexpected page, pointer or address at " + page);
                WriteFrame(page);
            }
        }

        internal static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        // Synchronous encoding avoids racing an asynchronous screenshot writer at shutdown.
        internal void SaveFrame(string context)
        {
            Require(PrototypePlayer.Active.Count == 1 && !PrototypeEnvironmentBuildCheck.HideInspectionHud,
                "Expected a single host with inspection suppression off");
            WriteFrame(context);
        }

        private void WriteFrame(string context)
        {
            Texture2D image = ScreenCapture.CaptureScreenshotAsTexture();
            Require(image, "Frame readback failed");
            try
            {
                Require(image.width == _width && image.height == _height,
                    $"Expected {_width}x{_height}, got {image.width}x{image.height}");
                byte[] bytes = image.EncodeToPNG();
                Require(bytes != null && bytes.Length > 0, "PNG encoding failed");
                string name = _prefix + context + ".png";
                using (var file = File.Open(Path.Combine(_folder, name), FileMode.CreateNew))
                    file.Write(bytes, 0, bytes.Length);
                _count++;
                _files += "\n" + name;
                File.AppendAllText(_result, "\n" + name);
            }
            finally { Destroy(image); }
        }

        private void Finish(bool passed, string detail)
        {
            if (_finished) return;
            _finished = true;
            string summary = $"{(passed ? "PASS" : "FAIL")} {_width}x{_height} {_count}/{Expected} {_prefix} {detail}";
            try
            {
                File.WriteAllText(_result, summary + _files);
            }
            catch (Exception error) { passed = false; Debug.LogError(error); }
            if (!passed) Debug.LogError(summary);
            Application.Quit(passed ? 0 : 1);
        }
    }

    // A partial keeps private player operations private and adds no Mirror fields or commands.
    public sealed partial class PrototypePlayer
    {
        internal IEnumerator StageFieldMenu(HudCaptureCheck check)
        {
            HudCaptureCheck.Require(_menu != null && !_menu.Open && !_debugMenu && _cursorLocked,
                "Expected normal player controls before field menu");
            _menu.Toggle();
            SetFieldCursor();
            _sendTimer = 0;
            yield return new WaitForSecondsRealtime(.35f);
            yield return new WaitForEndOfFrame();
            HudCaptureCheck.Require(isLocalPlayer && isServer && IsAlive && Session.Run.IsNightActive &&
                _menu.Open && !_debugMenu && !_cursorLocked && Cursor.visible && Cursor.lockState == CursorLockMode.None,
                "Expected active hunt with field menu and released pointer");
            check.SaveFrame("escape");
            _menu.Toggle();
            SetFieldCursor();
            yield return null;
            HudCaptureCheck.Require(!_menu.Open && _cursorLocked && Cursor.lockState == CursorLockMode.Locked &&
                !Cursor.visible, "Field menu did not restore the cursor lock");
        }

        internal void DeployForCheck() => CmdAction(4);

        // Reproduce deployment before any staging teleport. Exercise each chair through
        // the normal stand command and move the real controller past the hatch.
        private IEnumerator CheckHatch()
        {
            for(int seat=-1;seat<4;seat++)
            {
                if(seat>=0)
                {
                    var chair=GameObject.Find("OrbitalSeat"+seat);
                    HudCaptureCheck.Require(chair && UseStation(chair.GetComponent<Collider>()),"Missing pod seat");
                    // Simulate the sit action cooldown, then stand immediately.
                    _actionTime=Time.time+.12f;
                    CmdAction(8);
                    yield return new WaitForSeconds(.2f);
                }
                Vector3 start=transform.position-PrototypeDeliveryBay.Pod;
                HudCaptureCheck.Require(!Seated && !debugFlight && !low && _controller.enabled &&
                    start.z>0 && start.z<3 && Mathf.Abs(start.y)<.25f,"Unexpected pod start "+start);
                if(seat<0)
                {
                    yield return new WaitForEndOfFrame();
                    ScreenCapture.CaptureScreenshot(Path.Combine(Directory.GetParent(Application.dataPath).FullName,"HudChecks","departure.png"));
                }
                float until=Time.time+2;
                while(transform.position.z-PrototypeDeliveryBay.Pod.z<4.5f && Time.time<until)
                {
                    _sendTimer=.15f;
                    CmdInput(Vector2.up,0,0,false,false,false,false,false,false);
                    yield return null;
                }
                CmdInput(Vector2.zero,0,0,false,false,false,false,false,false);
                Vector3 finish=transform.position-PrototypeDeliveryBay.Pod;
                HudCaptureCheck.Require(finish.z>=4.5f && Mathf.Abs(finish.y)<.4f && !low && !debugFlight,
                    "Blocked pod lane "+seat+" from "+start+" to "+finish);
                Debug.Log("Pod walk passed "+seat+" from "+start+" to "+finish);
            }
        }

        internal IEnumerator StageHudFrames(HudCaptureCheck check)
        {
            HudCaptureCheck.Require(MayUseDevelopmentTools && _menu != null, "Host controls unavailable");
            var exit = CheckHatch();
            while(exit.MoveNext()) yield return exit.Current;
            var trucks = FindObjectsByType<PrototypeTruck>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            HudCaptureCheck.Require(trucks.Length == 1, "Expected one shared crew truck");
            var truck = trucks[0];
            int models = 0;
            foreach (var part in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                HudCaptureCheck.Require(part.name != "Abandoned tow truck - crouch shelter" && part.name != "Wreck visual", "Decorative truck found");
                if (part.name == "Supplied tow truck visual" && part.IsChildOf(truck.transform)) ++models;
            }
            HudCaptureCheck.Require(models == 1, "Expected one supplied crew truck model");
            HudCaptureCheck.Require(truck && !truck.IsDriven, "Unoccupied truck missing");
            MoveCrew(truck.ExitPoint.position);
            yield return new WaitForSecondsRealtime(.6f);
            var end = new WaitForEndOfFrame();
            // Imported art moves the driver anchor below the chassis collider.
            var chassis = truck.transform.Find("Chassis");
            HudCaptureCheck.Require(chassis, "Truck chassis missing");
            Vector3 aim = chassis.position - (transform.position + Vector3.up * EyeHeight);
            _yaw = Quaternion.LookRotation(aim).eulerAngles.y;
            _pitch = Mathf.DeltaAngle(0, Quaternion.LookRotation(aim).eulerAngles.x);
            yield return end;
            CaptureHudFrame(check, "foot", !InShip && !Seated && truckId == 0 && _controller.isGrounded);

            // Mirror dispatches the ordinary E action after the matching aim packet.
            CmdInput(Vector2.zero, _yaw, _pitch, false, false, false, false, true, false);
            CmdAction(0);
            yield return new WaitForSecondsRealtime(.5f);
            HudCaptureCheck.Require(Mathf.Abs(Mathf.DeltaAngle(truck.transform.eulerAngles.y,_yaw))<1,
                "Driver failed to face forward on entry");
            yield return new WaitForSecondsRealtime(.3f);
            yield return end;
            // Check the actual rendered eye, including truck movement since the
            // last physics tick. Crouching must never move the eye into the cab.
            HudCaptureCheck.Require(Vector3.Distance(_camera.transform.position, truck.DriverViewPosition)<.02f,
                "Driver camera not attached to truck view");
            CaptureHudFrame(check, "truck", truck.IsDriven && _truck == truck && truckId == truck.netId && truckId != 0);

            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-cs-drive-check")>=0)
            {
                var drive=CheckDriving(truck,check);
                while(drive.MoveNext()) yield return drive.Current;
                yield break;
            }
            LeaveTruck(true);
            var seat = GameObject.Find("OrbitalSeat1");
            HudCaptureCheck.Require(seat && UseStation(seat.GetComponent<Collider>()) && Seated, "Boarding failed");
            yield return new WaitForSecondsRealtime(.3f);
            float timeout = Time.realtimeSinceStartup + 4;
            while (_boarding < .35f)
            {
                HudCaptureCheck.Require(Time.realtimeSinceStartup < timeout, "Console hold did not advance");
                // Supply the same aim as the editor console fixture. Suppress competing
                // local neutral packets only while this fixture owns the hold.
                _sendTimer = .1f;
                _yaw = 0;
                _pitch = -27;
                CmdInput(Vector2.zero, _yaw, _pitch, false, false, false, false, true, true);
                yield return null;
            }
            yield return end;
            CaptureHudFrame(check, "pod", Seated && _boarding > 0 && _boarding < 1 && Session.Run.DepartureTime <= 0);
            SetDebugMenu(true);
            yield return new WaitForSecondsRealtime(.4f);
            yield return end;
            CaptureHudFrame(check, "f5", Seated && _boarding == 0 && Session.Run.DepartureTime <= 0 &&
                Cursor.lockState == CursorLockMode.None && Cursor.visible);
            SetDebugMenu(false);
        }

        // Same input receiver, Rigidbody and seated camera as normal play.
        // Exercise backing up at camp, then move to a clear pad for steering.
        private IEnumerator CheckDriving(PrototypeTruck truck,HudCaptureCheck check)
        {
            var tick=new WaitForFixedUpdate();
            var end=new WaitForEndOfFrame();
            _sendTimer=45f;
            void Drive(float gas,float turn,bool brake=false)
            {
                ReceiveMovement(new Vector2(turn,gas),_yaw,_pitch,false,false,false,false,brake);
            }
            float handCharge=charge;
            bool handPower=lightPowered;
            HudCaptureCheck.Require(truck.HeadlightsOn && !_light.enabled,"Initial cab lights");
            CmdLamp(false);
            yield return new WaitForSeconds(.2f);
            HudCaptureCheck.Require(!truck.HeadlightsOn && lightPowered==handPower,"Cab lights off");
            CmdLamp(false);
            yield return new WaitForSeconds(.2f);
            HudCaptureCheck.Require(truck.HeadlightsOn && handCharge==charge,"Cab lights on and hand charge retained");
            float ForwardSpeed()=>Vector3.Dot(truck.Body.linearVelocity,truck.transform.forward);
            float ViewError()=>Mathf.Abs(Mathf.DeltaAngle(truck.transform.eulerAngles.y,_camera.transform.eulerAngles.y));
            for(int i=0;i<55;i++){Drive(1,0); yield return tick;}
            float speed=ForwardSpeed();
            var start=truck.Body.position;
            for(int i=0;i<32;i++){Drive(1,0,true);yield return tick;}
            float distance=Vector3.Distance(start,truck.Body.position);
            Debug.Log($"DriveCheck forward={speed:F2} stop={distance:F2} residual={ForwardSpeed():F2}");
            HudCaptureCheck.Require(speed>3 && distance<2.6f && Mathf.Abs(ForwardSpeed())<.35f,"Brake or acceleration");
            for(int i=0;i<43;i++){Drive(-1,0);yield return tick;}
            yield return end;
            HudCaptureCheck.Require(ForwardSpeed() < -2 && ViewError()<1,"Backing at camp");
            CaptureHudFrame(check,"reverse",truck.IsDriven && _backup && _backup.enabled && _mirror.IsCreated());
            foreach(int x in new[]{0,65})
            {
                truck.Body.position=new Vector3(x,.42f,x==0?53:87);
                truck.Body.rotation=Quaternion.Euler(0,x==0?0:180,0);
                truck.Body.linearVelocity=truck.Body.angularVelocity=Vector3.zero;
                for(int i=0;i<40;i++){Drive(0,0,true);yield return tick;}
                yield return end;
                CaptureHudFrame(check,x==0?"west-bridge":"east-bridge",
                    truck.HeadlightsOn && ViewError()<1 && truck.Body.position.y>-.1f);
            }
            var pad=GameObject.CreatePrimitive(PrimitiveType.Cube);
            pad.transform.position=new Vector3(0,149.5f,0);
            pad.transform.localScale=new Vector3(90,1,90);
            pad.GetComponent<Renderer>().sharedMaterial=new Material(Shader.Find("Universal Render Pipeline/Lit"))
                {color=new Color(.22f,.25f,.26f)};
            foreach(int sign in new[]{1,-1})
            {
                truck.Body.position=new Vector3(0,150.4f,0);
                truck.Body.rotation=Quaternion.Euler(0,350,0);
                truck.Body.linearVelocity=truck.Body.angularVelocity=Vector3.zero;
                for(int i=0;i<32;i++){Drive(0,0,true);yield return tick;}
                float heading=truck.transform.eulerAngles.y;
                for(int i=0;i<58;i++){Drive(sign,1);yield return tick;}
                yield return end;
                float angle=Mathf.DeltaAngle(heading,truck.transform.eulerAngles.y);
                Debug.Log($"DriveCheck direction={sign} turn={angle:F2} cameraError={ViewError():F2} speed={ForwardSpeed():F2}");
                HudCaptureCheck.Require(sign*angle>32 && ViewError()<1 && sign*ForwardSpeed()>2,"Turn and view");
                if(sign>0) CaptureHudFrame(check,"turn",truck.IsDriven && !_backup.enabled);
                for(int i=0;i<24;i++){Drive(0,0,true);yield return tick;}
                HudCaptureCheck.Require(Mathf.Abs(truck.Body.angularVelocity.y)<.15f,"Steering did not settle");
            }
            _yaw+=27f;
            for(int i=0;i<35;i++){Drive(1,-1);yield return tick;}
            yield return end;
            HudCaptureCheck.Require(Mathf.Abs(ViewError()-27f)<1,"Lost relative free look");
            float expected=_footFov;
            LeaveTruck(true);
            yield return null;
            yield return end;
            HudCaptureCheck.Require(Mathf.Abs(_camera.fieldOfView-expected)<.01f,"Exit FOV");
            Debug.Log("DriveCheck free look and exit passed");
        }

        private void CaptureHudFrame(HudCaptureCheck check, string context, bool staged)
        {
            HudCaptureCheck.Require(staged && isLocalPlayer && MayUseDevelopmentTools && IsAlive && !debugFlight &&
                Session.Run.IsNightActive && !_menu.Open && _debugMenu == (context == "f5"),
                "Unexpected host state at " + context);
            check.SaveFrame(context);
        }
    }
}
#endif
