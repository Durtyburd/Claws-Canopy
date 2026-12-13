using System;
using System.Collections;
using System.IO;
using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Opt-in packaged asset smoke check: launch a development player with -csdev -cs-model-check.
    /// Starts a real local host/night, inspects supplied models, captures their runtime appearance,
    /// then checks raptor physics and exits. Never runs in ordinary play or the Editor. A visual-only
    /// crew fixture is explicitly not a remote player. Does not claim keyboard or co-op acceptance.
    /// Results/captures stay in ModelChecks beside the executable; sources/settings are untouched.
    /// </summary>
    public sealed class PrototypeModelBuildCheck : MonoBehaviour
    {
        private string _output;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartRequestedCheck()
        {
            if (Application.isEditor || !Debug.isDebugBuild || !PrototypePlayer.DevelopmentCheatsEnabled) return;
            bool requested = Array.Exists(Environment.GetCommandLineArgs(), arg => string.Equals(arg, "-cs-model-check", StringComparison.OrdinalIgnoreCase));
            if (!requested) return;
            var runner = new GameObject("Explicit standalone model validation").AddComponent<PrototypeModelBuildCheck>();
            runner._output = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "ModelChecks");
            Directory.CreateDirectory(runner._output);
            File.WriteAllText(Path.Combine(runner._output, "result.txt"), "RUNNING " + DateTime.UtcNow.ToString("O"));
            Application.runInBackground = true;
            runner.StartCoroutine(runner.GuardedCheck());
        }

        private IEnumerator GuardedCheck()
        {
            var check = Execute();
            while (true)
            {
                object step;
                try { if (!check.MoveNext()) break; step = check.Current; }
                catch (Exception error) { Finish(false, error.ToString()); yield break; }
                yield return step;
            }
            Finish(true, "Real Windows host/night; supplied crew Animator and raptor skin/materials initialized; living model capture; raptor articulated death and finite bodies. Keyboard and remote co-op unverified.");
        }

        private IEnumerator Execute()
        {
            var manager = FindAnyObjectByType<PrototypeSessionManager>();
            Require(manager != null, "Missing packaged session manager");
            manager.StartHost();
            float deadline = Time.realtimeSinceStartup + 15;
            while ((PrototypePlayer.Active.Count == 0 || !NetworkClient.ready) && Time.realtimeSinceStartup < deadline) yield return null;
            Require(PrototypePlayer.Active.Count == 1, "Packaged host player did not initialize");
            var player = PrototypePlayer.Active[0];
            manager.BeginOrEndNight(player);
            yield return new WaitForSeconds(0.5f);
            Require(manager.Run.IsNightActive, "Packaged expedition did not start");
            var crew = player.GetComponentInChildren<PrototypeCrewVisual>(true);
            Require(crew != null, "Supplied soldier not present on packaged player");
            var crewAnimator = crew.GetComponentInChildren<Animator>();
            Require(crewAnimator != null && crewAnimator.isInitialized && !crewAnimator.applyRootMotion, "Crew Animator did not initialize in player");
            PrototypeHuntTarget target = null;
            foreach (var candidate in FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None))
                if (!candidate.GetComponent<PrototypeCarcass>().IsLarge) { target = candidate; break; }
            Require(target != null, "Packaged small hunt target missing");
            var sourceSkin = target.transform.Find("DinosaurVisual/SuppliedRaptorSkin")?.GetComponent<SkinnedMeshRenderer>();
            Require(sourceSkin != null && sourceSkin.sharedMesh != null && sourceSkin.sharedMesh.vertexCount > 1000, "Supplied raptor mesh missing in package");
            foreach (var material in sourceSkin.sharedMaterials)
                Require(material != null && material.shader != null && material.shader.isSupported, "Raptor material unsupported in packaged player");
            Require(target.GetComponentInChildren<Animator>().isInitialized, "Packaged raptor Animator uninitialized");
            // Explicit developer flight disables the host controller while staging a stable inspection view.
            Require(player.ApplyDevelopmentAction(0), "Could not enable validation flight");
            Vector3 origin = target.transform.position;
            target.transform.rotation = Quaternion.Euler(0, 180, 0);
            // Clear Mirror interpolation history as well as moving the host transform. A raw
            // transform assignment can be restored to the spawn snapshots before capture.
            var networkTransform = player.GetComponent<NetworkTransformBase>();
            Require(networkTransform != null, "Packaged player network transform missing");
            networkTransform.ServerTeleport(origin + Vector3.back * 6, Quaternion.identity);
            var fixture = new GameObject("Crew visual fixture - not a network player");
            fixture.transform.position = origin + Vector3.right * 2.2f;
            fixture.transform.rotation = Quaternion.Euler(0, 180, 0);
            var visual = manager.playerPrefab.transform.Find("SuppliedCrewVisual");
            Require(visual != null, "Packaged crew source fixture missing");
            Instantiate(visual.gameObject, fixture.transform);
            yield return new WaitForSeconds(0.6f);
            Require(Vector3.Distance(player.transform.position, origin + Vector3.back * 6) < 1,
                "Inspection player staging was overwritten before capture");
            ScreenCapture.CaptureScreenshot(Path.Combine(_output, "supplied-models-living.png"));
            yield return new WaitForSeconds(0.4f);
            Require(File.Exists(Path.Combine(_output, "supplied-models-living.png")), "Living model capture was not written");
            target.TakeDamage(10000);
            yield return new WaitForSeconds(2.5f);
            var ragdoll = target.GetComponent<PrototypeCreatureRagdoll>();
            Require(target.IsDead && ragdoll != null && ragdoll.IsActive && ragdoll.ArticulatedBodyCount >= 8, "Packaged raptor ragdoll did not activate");
            foreach (var body in target.GetComponentsInChildren<Rigidbody>())
                Require(!body.isKinematic && Finite(body.position) && Vector3.Distance(body.position, target.transform.position) < 10, "Packaged ragdoll body invalid: " + body.name);
            ScreenCapture.CaptureScreenshot(Path.Combine(_output, "supplied-models-ragdoll.png"));
            yield return new WaitForSeconds(0.4f);
            Require(File.Exists(Path.Combine(_output, "supplied-models-ragdoll.png")), "Ragdoll capture was not written");
        }

        private void Finish(bool passed, string detail)
        {
            File.WriteAllText(Path.Combine(_output, "result.txt"), (passed ? "PASS " : "FAIL ") + DateTime.UtcNow.ToString("O") + "\n" + detail);
            if (passed) Debug.Log("Packaged model check passed: " + detail); else Debug.LogError("Packaged model check failed: " + detail);
            Application.Quit(passed ? 0 : 1);
        }
        private static bool Finite(Vector3 value) => float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
        private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    }
}
