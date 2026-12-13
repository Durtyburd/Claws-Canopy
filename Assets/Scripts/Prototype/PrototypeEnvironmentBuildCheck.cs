using System;
using System.Collections;
using System.IO;
using Mirror;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Explicit development-player environment review: -csdev -cs-environment-check. Starts a real
    /// host and captures the hero section using normal night lighting and the white flashlight.
    /// A separately labelled neutral-light inspection exposes geometry/color defects hidden by night.
    /// Never runs in the Editor or normal play; output is EnvironmentChecks beside the executable.
    /// Numerical PASS proves startup/capture/reference integrity, not visual or frame-rate acceptance.
    /// </summary>
    public sealed class PrototypeEnvironmentBuildCheck : MonoBehaviour
    {
        private string _output;
        private bool _neutral;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartRequested()
        {
            if (Application.isEditor || !Debug.isDebugBuild || !PrototypePlayer.DevelopmentCheatsEnabled ||
                !Array.Exists(Environment.GetCommandLineArgs(), arg => string.Equals(arg, "-cs-environment-check", StringComparison.OrdinalIgnoreCase))) return;
            var check = new GameObject("Explicit environment inspection").AddComponent<PrototypeEnvironmentBuildCheck>();
            check._output = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "EnvironmentChecks");
            Directory.CreateDirectory(check._output);
            File.WriteAllText(Path.Combine(check._output, "result.txt"), "RUNNING " + DateTime.UtcNow.ToString("O"));
            Application.runInBackground = true;
            check.StartCoroutine(check.Guarded());
        }

        private IEnumerator Guarded()
        {
            var work = Execute();
            while (true)
            {
                object next;
                try { if (!work.MoveNext()) break; next = work.Current; }
                catch (Exception error) { Finish(false, error.ToString()); yield break; }
                yield return next;
            }
            Finish(true, "Real Windows host/night; persistent hero/border meshes; night trail/ferns/river captures and separately labelled neutral-light art inspection. Visual quality and FPS require review.");
        }

        private IEnumerator Execute()
        {
            var manager = FindAnyObjectByType<PrototypeSessionManager>(); Require(manager != null, "Session manager missing");
            manager.StartHost(); float timeout = Time.realtimeSinceStartup + 15;
            while ((PrototypePlayer.Active.Count == 0 || !NetworkClient.ready) && Time.realtimeSinceStartup < timeout) yield return null;
            Require(PrototypePlayer.Active.Count == 1, "Host player did not initialize");
            var player = PrototypePlayer.Active[0]; manager.BeginOrEndNight(player);
            yield return new WaitForSeconds(0.5f);
            Require(manager.Run.IsNightActive, "Night did not start");
            Require(player.ApplyDevelopmentAction(0) && player.SetDevelopmentFlashlight(true), "Inspection flight/light unavailable");
            player.ApplyDevelopmentAction(1);
            var hero = GameObject.Find("Approved redwood and fern forest");
            Require(hero != null && GameObject.Find("Distant redwoods") != null, "Hero section or perimeter missing from package");
            var batches = hero.GetComponent<ForestInstances>();
            Require(batches != null && batches.TreesDrawn > 0 && batches.FernsDrawn > 0, "Missing instanced redwoods or ferns");
            int geometry = 0;
            foreach (var filter in hero.GetComponentsInChildren<MeshFilter>())
            {
                Require(filter.sharedMesh != null && filter.sharedMesh.vertexCount > 0, "Hero mesh was lost in serialization"); geometry++;
            }
            Require(geometry >= 8, "Hero vegetation batching is unexpectedly empty");
            Require(GameObject.Find("Supplied camp compound") == null, "Rejected camp still present");
            var positions = new[] { new Vector3(4, 0.35f, 18), new Vector3(-8, 0.35f, 23), new Vector3(3, 0.35f, 48) };
            var aims = new[] { new Vector3(-2, 2.1f, 55), new Vector3(-15, 1.4f, 29), new Vector3(0, 2.1f, 72) };
            var names = new[] { "environment-night-trail.png", "environment-night-ferns.png", "environment-night-river.png" };
            for (int i = 0; i < names.Length; i++)
            {
                Require(player.StageDevelopmentView(positions[i], aims[i]), "Could not stage " + names[i]);
                yield return new WaitForSeconds(0.65f);
                ScreenCapture.CaptureScreenshot(Path.Combine(_output, names[i]));
                yield return new WaitForSeconds(0.4f);
                Require(File.Exists(Path.Combine(_output, names[i])), "Capture was not written: " + names[i]);
            }
            // Neutral inspection is explicitly labelled and is never saved into the playable scene.
            _neutral = true;
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.52f, 0.56f, 0.6f);
            RenderSettings.ambientIntensity = 1; RenderSettings.fogColor = new Color(0.3f, 0.39f, 0.46f); RenderSettings.fogDensity = 0.003f;
            foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (light.type == LightType.Directional) { light.color = new Color(1, 0.94f, 0.83f); light.intensity = 1.2f; }
            foreach (var camera in FindObjectsByType<Camera>(FindObjectsSortMode.None))
                if (camera.enabled) camera.backgroundColor = new Color(0.35f, 0.45f, 0.55f);
            player.SetDevelopmentFlashlight(false);
            Require(player.StageDevelopmentView(positions[0], aims[0]), "Could not stage neutral inspection");
            yield return new WaitForSeconds(0.8f);
            ScreenCapture.CaptureScreenshot(Path.Combine(_output, "environment-neutral-inspection.png"));
            yield return new WaitForSeconds(0.4f);
            Require(File.Exists(Path.Combine(_output, "environment-neutral-inspection.png")), "Neutral inspection capture was not written");
        }

        private void OnGUI()
        {
            if (_neutral) GUI.Label(new Rect(18, Screen.height - 48, 900, 32), "NEUTRAL ART INSPECTION — DEVELOPMENT CAPTURE, NOT NIGHT LIGHTING");
        }
        private void Finish(bool passed, string detail)
        {
            File.WriteAllText(Path.Combine(_output, "result.txt"), (passed ? "PASS " : "FAIL ") + DateTime.UtcNow.ToString("O") + "\n" + detail);
            if (!passed) Debug.LogError(detail);
            Application.Quit(passed ? 0 : 1);
        }
        private static void Require(bool condition, string detail) { if (!condition) throw new InvalidOperationException(detail); }
    }
}
