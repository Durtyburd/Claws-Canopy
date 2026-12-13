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
        private bool _allSuppliedAssets;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartRequestedCheck()
        {
            if (Application.isEditor || !Debug.isDebugBuild || !PrototypePlayer.DevelopmentCheatsEnabled) return;
            bool allAssets = Array.Exists(Environment.GetCommandLineArgs(), arg => string.Equals(arg, "-cs-assets-check", StringComparison.OrdinalIgnoreCase));
            bool requested = allAssets || Array.Exists(Environment.GetCommandLineArgs(), arg => string.Equals(arg, "-cs-model-check", StringComparison.OrdinalIgnoreCase));
            if (!requested) return;
            var runner = new GameObject("Explicit standalone model validation").AddComponent<PrototypeModelBuildCheck>();
            runner._output = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "ModelChecks");
            runner._allSuppliedAssets = allAssets;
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
            Finish(true, (_allSuppliedAssets ? "Six accepted supplied models: truck, crew and four dinosaurs; each dinosaur animation startup, living capture and articulated death checked. Rejected camp compound absent. " : "Supplied crew/raptor animation startup and articulated death checked. ") + "Real Windows host/night. Prototype AI/art; keyboard and remote co-op unverified.");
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
                if (candidate.GetComponent<PrototypeCarcass>().SpeciesKey=="Raptor") { target = candidate; break; }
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
            if (!_allSuppliedAssets) yield break;
            foreach (string species in new[] { "Iguanodon", "Parasaurolophus", "TRex" })
            {
                PrototypeHuntTarget creature = null;
                foreach (var candidate in FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None))
                    if (candidate.GetComponent<PrototypeCarcass>().SpeciesKey == species) { creature = candidate; break; }
                Require(creature != null && !creature.IsDead, "Missing live supplied species: " + species);
                var cargo = creature.GetComponent<PrototypeCarcass>();
                var animator = creature.GetComponentInChildren<Animator>();
                Require(animator != null && animator.isInitialized, "Animator startup failed: " + species);
                bool supplied = false;
                foreach (var skin in creature.GetComponentsInChildren<SkinnedMeshRenderer>())
                    if (skin.enabled && (skin.name == "SuppliedIguanodonSkin" || skin.transform.parent.name == "SuppliedSpeciesSkin"))
                    {
                        supplied = true;
                        Require(skin.sharedMesh != null && skin.sharedMesh.vertexCount > 500, "Supplied mesh missing: " + species);
                        foreach (var material in skin.sharedMaterials) Require(material != null && material.shader.isSupported, "Unsupported supplied material: " + species);
                    }
                Require(supplied, "Package fallback is still visible instead of supplied skin: " + species);
                origin = creature.transform.position;
                creature.GetComponent<NetworkTransformBase>().ServerTeleport(origin, Quaternion.Euler(0, 90, 0));
                float distance = Mathf.Max(7, cargo.BodyLengthMetres * 0.8f + 3);
                Require(player.StageDevelopmentView(origin + Vector3.back * distance, origin + Vector3.up * (cargo.FittedDimensionsMetres.y * 0.5f)), "Could not stage " + species);
                fixture.transform.position = origin + Vector3.right * (cargo.BodyLengthMetres * 0.65f);
                yield return new WaitForSeconds(0.6f);
                ScreenCapture.CaptureScreenshot(Path.Combine(_output, species + "_living.png"));
                yield return new WaitForSeconds(0.4f);
                creature.TakeDamage(10000);
                yield return new WaitForSeconds(2.5f);
                var articulated = creature.GetComponent<PrototypeCreatureRagdoll>();
                Require(creature.IsDead && articulated != null && articulated.IsActive && articulated.ArticulatedBodyCount >= 8, "No articulated death: " + species);
                foreach (var body in creature.GetComponentsInChildren<Rigidbody>())
                    Require(!body.isKinematic && Finite(body.position) && Vector3.Distance(body.position, creature.transform.position) < cargo.BodyLengthMetres * 2, "Invalid articulated body: " + species + "/" + body.name);
                ScreenCapture.CaptureScreenshot(Path.Combine(_output, species + "_ragdoll.png"));
                yield return new WaitForSeconds(0.4f);
            }
            var camp = GameObject.Find("Supplied camp compound");
            Require(camp == null, "Rejected camp.glb compound is still present in the packaged forest");
            var border = GameObject.Find("Distant redwoods");
            Require(border != null, "Forest tree/jungle border missing from the package");
            Require(border.GetComponentsInChildren<Collider>().Length == 0 && border.GetComponentsInChildren<Light>().Length == 0,
                "Distant visual border unexpectedly adds physics or lights");
            foreach (var filter in border.GetComponentsInChildren<MeshFilter>())
                Require(filter.sharedMesh != null && filter.sharedMesh.vertexCount > 0, "Generated border mesh did not survive scene serialization");
            var truck = FindAnyObjectByType<PrototypeTruck>();
            Require(truck != null && truck.transform.Find("Supplied tow truck visual") != null, "Supplied truck visual missing");
            Require(player.StageDevelopmentView(new Vector3(28, 10, -21), new Vector3(0, 2, 0)), "Could not frame the retained base yard");
            yield return new WaitForSeconds(0.6f);
            ScreenCapture.CaptureScreenshot(Path.Combine(_output, "forest-base.png"));
            yield return new WaitForSeconds(0.4f);
            Require(player.StageDevelopmentView(new Vector3(0, 5, 134), new Vector3(0, 17, 193)), "Could not frame the north forest border");
            yield return new WaitForSeconds(0.5f);
            ScreenCapture.CaptureScreenshot(Path.Combine(_output, "forest-border-north.png"));
            yield return new WaitForSeconds(0.4f);
            Require(player.StageDevelopmentView(new Vector3(-132, 6, 44), new Vector3(-183, 15, 44)), "Could not frame the west forest border");
            yield return new WaitForSeconds(0.5f);
            ScreenCapture.CaptureScreenshot(Path.Combine(_output, "forest-border-west.png"));
            yield return new WaitForSeconds(0.4f);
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
