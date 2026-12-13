#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using Mirror;
using UnityEngine;
using static ClawCanopy.Prototype.InspectorCaptureCheck;

namespace ClawCanopy.Prototype
{
    /// <summary>Standalone Windows development player only. Pass -csdev -cs-inspector-check
    /// alone to deploy a local host, capture F5 after repaint and exit. No scene setup.</summary>
    public sealed class InspectorCaptureCheck : MonoBehaviour
    {
        private string _folder, _report = "";
        private float _deadline;
        private bool _done;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartRequested()
        {
            var args = Environment.GetCommandLineArgs();
            const string flag = "-cs-inspector-check";
            if (!Debug.isDebugBuild || Application.isBatchMode || !Array.Exists(args, a => a == "-csdev") ||
                !Array.Exists(args, a => a == flag) ||
                Array.Exists(args, a => a.StartsWith("-cs-", StringComparison.OrdinalIgnoreCase) && a != flag)) return;

            Application.runInBackground = true;
            var check = new GameObject("F5 inspection capture").AddComponent<InspectorCaptureCheck>();
            check._folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "InspectorChecks");
            check._deadline = Time.realtimeSinceStartup + 60;
            check.StartCoroutine(check.Guard(check.Run()));
        }

        private void Update()
        {
            if (!_done && Time.realtimeSinceStartup > _deadline) Finish(false, "Timeout");
        }

        private IEnumerator Guard(IEnumerator steps)
        {
            while (!_done)
            {
                object next;
                try
                {
                    if (!steps.MoveNext()) break;
                    next = steps.Current;
                }
                catch (Exception error) { Finish(false, error.ToString()); yield break; }
                yield return next;
            }
            Finish(true, "Closed, selection cleared and cursor restored");
        }

        private void Finish(bool success, string detail)
        {
            if (_done) return;
            _done = true;
            string summary = (success ? "PASS" : "FAIL") + _report + "\n" + detail;
            try { File.WriteAllText(Path.Combine(_folder, "result.txt"), summary); }
            catch (Exception error) { success = false; Debug.LogError(error); }
            if (!success) Debug.LogError(summary);
            Application.Quit(success ? 0 : 1);
        }

        internal static void RequireInspection(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException(detail);
        }

        internal void Record(string line) => _report += "\n" + line;

        private IEnumerator Run()
        {
            Directory.CreateDirectory(_folder);
            File.WriteAllText(Path.Combine(_folder, "result.txt"), "RUNNING");
            yield return null;
            var manager = FindAnyObjectByType<PrototypeSessionManager>();
            RequireInspection(manager && manager.mode == NetworkManagerMode.Offline &&
                !NetworkServer.active && !NetworkClient.active, "Expected offline scene");
            NetworkServer.listen = false;
            manager.StartHost();
            while (!NetworkClient.ready || !NetworkClient.localPlayer) yield return null;
            yield return new WaitForSecondsRealtime(.5f);
            var player = NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            RequireInspection(player && player.isLocalPlayer && player.isServer && player.InShip &&
                !NetworkServer.listen && NetworkServer.connections.Count == 1, "Expected isolated ship host");
            Record("Local host, listen=false");
            var steps = player.CheckInspector(this);
            while (steps.MoveNext()) yield return steps.Current;
        }

        internal void Capture()
        {
            var frame = ScreenCapture.CaptureScreenshotAsTexture();
            RequireInspection(frame && frame.width == Screen.width && frame.height == Screen.height, "Invalid frame");
            try
            {
                string name = DateTime.UtcNow.ToString("yyyy-MM-dd_HH-mm-ss-fff") + "_UTC_inspector.png";
                byte[] png = frame.EncodeToPNG();
                RequireInspection(png != null && png.Length > 0, "PNG encoding failed");
                using (var file = new FileStream(Path.Combine(_folder, name), FileMode.CreateNew))
                    file.Write(png, 0, png.Length);
                Record($"{name} {frame.width}x{frame.height}");
            }
            finally { Destroy(frame); }
        }
    }

    // Keep the production camera, F5 selection and menu state private to the player.
    public sealed partial class PrototypePlayer
    {
        internal IEnumerator CheckInspector(InspectorCaptureCheck check)
        {
            CmdAction(4);
            yield return new WaitForSecondsRealtime(.5f);
            RequireInspection(Session && Session.Run && Session.Run.IsNightActive &&
                _menu != null && !_menu.Open && !_debugMenu && _cursorLocked && _camera &&
                !PrototypeEnvironmentBuildCheck.HideInspectionHud && !debugFlight && ApplyDevelopmentAction(0),
                "Expected deployed development host with a usable camera and HUD");

            var end = new WaitForEndOfFrame();
            // Snapshot before yielding. Only accept the actual camera's first solid hit.
            var spawns = new System.Collections.Generic.List<NetworkIdentity>(NetworkServer.spawned.Values);
            PrototypeHuntTarget animal = null;
            foreach (var spawn in spawns)
            {
                if (!spawn || !spawn.TryGetComponent<PrototypeHuntTarget>(out var candidate) ||
                    !candidate.isActiveAndEnabled || candidate.IsDead || candidate.WaitingInCover ||
                    candidate.Animal == null || !candidate.TryGetComponent<CharacterController>(out var body) ||
                    !body.enabled) continue;
                Vector3 center = body.bounds.center;
                RequireInspection(StageDevelopmentView(center + new Vector3(0, 3 - EyeHeight, -7), center),
                    "Could not stage host camera");
                yield return null;
                yield return end;
                var view = _camera.transform;
                if (!candidate || candidate.IsDead || candidate.WaitingInCover ||
                    !Physics.Raycast(view.position, view.forward, out var hit, 100f, ~0, QueryTriggerInteraction.Ignore) ||
                    hit.collider.GetComponentInParent<PrototypeHuntTarget>() != candidate) continue;
                animal = candidate;
                check.Record($"First hit {hit.distance:F2} m, {animal.GetComponent<PrototypeCarcass>().SpeciesKey}, netId {animal.netId}, seed {Wildlife.NightSeed}");
                break;
            }
            RequireInspection(animal && animal.netId != 0, "No live spawn visible under crosshair");
            uint id = animal.netId;
            SetDebugMenu(true);
            string Sample()
            {
                RequireInspection(_debugMenu && !_menu.Open && !_cursorLocked && Cursor.visible &&
                    Cursor.lockState == CursorLockMode.None && animal && !animal.IsDead && !animal.WaitingInCover &&
                    InspectedAnimal() == animal && _inspectedId == id, "Inspection lost host, cursor or subject");
                var brain = animal.Animal;
                return $"{brain.State} hunger={brain.Hunger:F3} thirst={brain.Thirst:F3} xyz={InspectionPoint(animal.transform.position)}";
            }
            yield return null;
            yield return end;
            string initial = Sample();
            check.Record("Open " + initial);
            yield return new WaitForSecondsRealtime(.6f);
            yield return end;
            string live = Sample();
            check.Record("Live " + live);
            RequireInspection(live != initial, "No visible change in sampled data");
            check.Capture();
            SetDebugMenu(false);
            yield return null;
            RequireInspection(!_debugMenu && ReferenceEquals(_inspectedAnimal, null) && _inspectedId == 0 &&
                _cursorLocked && !Cursor.visible && Cursor.lockState == CursorLockMode.Locked &&
                NetworkServer.active && !NetworkServer.listen, "Close or isolation check failed");
        }
    }
}
#endif
