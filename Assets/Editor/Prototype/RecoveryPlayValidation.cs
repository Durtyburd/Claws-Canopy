using System;
using System.Collections;
using System.IO;
using ClawCanopy.Prototype;
using Mirror;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ClawCanopy.EditorTools
{
    /// <summary>Editor-only integration smoke: real host spawn, truck physics, hook/secure and delivery.</summary>
    [InitializeOnLoad]
    public static class RecoveryPlayValidation
    {
        private const string Key = "ClawCanopy.RecoverySmoke";
        private static SceneAsset _previousStartScene;
        static RecoveryPlayValidation() { EditorApplication.playModeStateChanged += OnPlayState; }

        [MenuItem("Claw & Canopy/Prototype/Run Host Recovery Smoke")]
        public static void Run()
        {
            RunScene(RecoveryYardBuilder.ScenePath);
        }

        /// <summary>Reuses the recovery assertions in the generated forest, with route/bridge checks.</summary>
        public static void RunForest()
        {
            RunScene(LoggingForestBlockoutBuilder.ScenePath);
        }

        private static void RunScene(string scenePath)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Already playing");
            RecoveryYardBuilder.Validate();
            var sceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath);
            if (sceneAsset == null) throw new FileNotFoundException("Create the validation scene first", scenePath);
            _previousStartScene = EditorSceneManager.playModeStartScene;
            SessionState.SetString(Key + ".previous", _previousStartScene == null ? "" : AssetDatabase.GetAssetPath(_previousStartScene));
            SessionState.SetBool(Key, true);
            SessionState.SetBool(Key + ".forest", scenePath == LoggingForestBlockoutBuilder.ScenePath);
            EditorSceneManager.playModeStartScene = sceneAsset;
            EditorApplication.isPlaying = true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartSmoke()
        {
            if (!SessionState.GetBool(Key, false)) return;
            Application.runInBackground = true;
            var runner = new GameObject("Editor recovery verification").AddComponent<RecoverySmokeRunner>();
            runner.StartCoroutine(Execute());
        }

        private static IEnumerator Execute()
        {
            string failure = null;
            var manager = UnityEngine.Object.FindAnyObjectByType<PrototypeSessionManager>();
            if (manager == null) { Finish("Missing session manager"); yield break; }
            try { manager.StartHost(); }
            catch (Exception error) { failure = "Host startup failed: " + error.Message; }
            if (failure != null) { Finish(failure); yield break; }
            float deadline = Time.realtimeSinceStartup + 15;
            while ((PrototypePlayer.Active.Count == 0 || !NetworkClient.ready) && Time.realtimeSinceStartup < deadline) yield return null;
            if (PrototypePlayer.Active.Count != 1) { Finish("Host player did not spawn"); yield break; }
            var player = PrototypePlayer.Active[0];
            if (!player.IsAtBase) { Finish("Player spawned outside base"); yield break; }
            string perceptionFailure = CheckSightAndMemory(player);
            if (perceptionFailure != null) { Finish(perceptionFailure); yield break; }
            manager.BeginOrEndNight(player);
            yield return new WaitForSeconds(0.5f);
            if (!player.ApplyDevelopmentAction(0) || !player.DebugFlightActive)
            { Finish("Development flight did not enable"); yield break; }
            if (!player.ApplyDevelopmentAction(0) || player.DebugFlightActive)
            { Finish("Development flight did not disable safely"); yield break; }
            int beforeSpawn = UnityEngine.Object.FindObjectsByType<PrototypeCarcass>(FindObjectsSortMode.None).Length;
            if (manager.DebugSpawnTarget(player, false, true, new Vector3(6, 0, 27)))
            { Finish("Development spawn accepted the edge of the low-clearance roof"); yield break; }
            if (!manager.DebugSpawnTarget(player, false, true, new Vector3(0, 0, 22)))
            { Finish("Development corpse spawn rejected clear ground"); yield break; }
            if (UnityEngine.Object.FindObjectsByType<PrototypeCarcass>(FindObjectsSortMode.None).Length != beforeSpawn + 1)
            { Finish("Development spawn count mismatch"); yield break; }
            var target = UnityEngine.Object.FindAnyObjectByType<PrototypeHuntTarget>();
            var truck = UnityEngine.Object.FindAnyObjectByType<PrototypeTruck>();
            if (target == null || truck == null || !manager.Run.IsNightActive) { Finish("Expedition failed to initialize"); yield break; }
            if (SessionState.GetBool(Key + ".forest", false))
            {
                string routeFailure = null;
                yield return ForestRouteValidation.Verify(truck, error => routeFailure = error);
                if (routeFailure != null) { Finish(routeFailure); yield break; }
            }
            // Move the physical truck, not its Transform, through several simulation steps.
            Vector3 initial = truck.Body.position; truck.SetDriven(true);
            for (int i = 0; i < 50; i++) { truck.SetDriverInput(1, 0, false); yield return new WaitForFixedUpdate(); }
            truck.SetDriven(false);
            if (Vector3.Distance(initial, truck.Body.position) < 0.5f) failure = "Truck failed to drive: moved " + Vector3.Distance(initial, truck.Body.position).ToString("F3") + "m, velocity=" + truck.Body.linearVelocity;
            truck.Body.linearVelocity = Vector3.zero; truck.Body.angularVelocity = Vector3.zero;
            truck.Body.position = new Vector3(0, 0.3f, 0); truck.Body.rotation = Quaternion.identity;
            yield return new WaitForSeconds(1);
            // Kill and recover a small body; choose by cargo class rather than FindAny ordering.
            PrototypeCarcass cargo = null;
            foreach (var candidate in UnityEngine.Object.FindObjectsByType<PrototypeCarcass>(FindObjectsSortMode.None))
                if (!candidate.IsLarge) { cargo = candidate; break; }
            if (cargo == null) { Finish("No small target"); yield break; }
            cargo.GetComponent<PrototypeHuntTarget>().TakeDamage(1000);
            var winch = truck.GetComponent<PrototypeWinch>();
            cargo.Body.position = truck.WinchPoint.position + Vector3.back * 1.5f;
            cargo.Body.linearVelocity = Vector3.zero; cargo.Body.angularVelocity = Vector3.zero;
            // Rigidbody teleport is applied by physics before Transform-based interaction distances are read.
            yield return new WaitForFixedUpdate();
            player.GetComponent<CharacterController>().enabled = false;
            player.transform.position = cargo.transform.position + Vector3.right * 2;
            Physics.SyncTransforms();
            if (!winch.TryAttach(cargo, player.transform))
            {
                Finish("Hook rejected eligible dead body: " + winch.Status + " actor/body distance=" + Vector3.Distance(player.transform.position, cargo.transform.position));
                yield break;
            }
            if (winch.TryAttach(cargo, player.transform)) failure = failure ?? "Duplicate hook accepted";
            if (!winch.TrySecure()) { Finish("Secure rejected close body: " + winch.Status); yield break; }
            yield return new WaitForFixedUpdate();
            if (!cargo.IsSecured || winch.SecuredCount != 1) failure = failure ?? "Cargo secure state mismatch";
            Directory.CreateDirectory("updates");
            ScreenCapture.CaptureScreenshot(Path.GetFullPath("updates/" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") +
                (SessionState.GetBool(Key + ".forest", false) ? "_forest-recovery.png" : "_recovery-prototype.png")));
            yield return new WaitForSeconds(0.2f);
            int beforeCash = manager.Run.Cash;
            int value = cargo.Value;
            string receipt = cargo.CargoId;
            // Secured load follows truck into the real delivery trigger.
            truck.Body.position = new Vector3(11, 0.3f, 0);
            truck.Body.linearVelocity = Vector3.zero;
            yield return new WaitForSeconds(0.6f);
            if (manager.Run.Cash != beforeCash + value) failure = failure ?? ("Delivery trigger did not pay exactly once (cash=" + manager.Run.Cash + ", expected=" + (beforeCash + value) + ")");
            if (manager.Run.Cash == beforeCash + value && manager.Run.TryDeliver(receipt, value)) failure = failure ?? "Duplicate delivery receipt accepted";
            Finish(failure);
        }

        private static void Finish(string failure)
        {
            bool forest = SessionState.GetBool(Key + ".forest", false);
            File.WriteAllText("prototype-play-result.txt", failure == null ? "PASS: host spawn, sight/cover/memory, night start, development flight toggle, corpse spawn, truck motion, kill, hook, secure, delivery, duplicate rejection" + (forest ? "; forest road clearance, road support, both physical bridge crossings" : "") : "FAIL: " + failure);
            if (forest) File.Copy("prototype-play-result.txt", "forest-play-result.txt", true);
            File.WriteAllText("prototype-result.txt", "smoke " + (failure == null ? "PASS " : "FAIL ") + DateTime.UtcNow.ToString("O"));
            if (failure != null) Debug.LogError("Recovery smoke: " + failure); else Debug.Log("Recovery host smoke passed");
            SessionState.SetBool(Key, false);
            EditorApplication.isPlaying = false;
        }

        private static string CheckSightAndMemory(PrototypePlayer player)
        {
            var observer = new GameObject("Sight verification observer");
            var cover = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Vector3 oldPosition = player.transform.position;
            bool controllerWasEnabled = player.GetComponent<CharacterController>().enabled;
            try
            {
                player.GetComponent<CharacterController>().enabled = false;
                observer.transform.position = new Vector3(500, 0, 500);
                player.transform.position = new Vector3(500, 0, 505);
                cover.transform.position = new Vector3(500, 1.2f, 502.5f); cover.transform.localScale = new Vector3(3, 3, 0.5f);
                Physics.SyncTransforms();
                var eye = observer.transform.position + Vector3.up * 1.2f;
                if (PrototypeSight.CanSee(observer.transform, eye, player, 12, 80)) return "Sight saw through solid cover";
                cover.GetComponent<Collider>().isTrigger = true;
                Physics.SyncTransforms();
                if (!PrototypeSight.CanSee(observer.transform, eye, player, 12, 80)) return "Sight treated trigger as solid cover";
                cover.GetComponent<Collider>().isTrigger = false;
                cover.transform.localScale = new Vector3(3, 0.5f, 0.5f); cover.transform.position = new Vector3(500, 0.4f, 502.5f);
                Physics.SyncTransforms();
                if (!PrototypeSight.CanSee(observer.transform, eye, player, 12, 80)) return "Sight failed to detect exposed upper body";
                var memory = new PerceptionMemory(); memory.SetSight(player.transform.position, 10);
                Vector3 remembered = memory.LastKnownPosition; player.transform.position += Vector3.right * 10;
                if (memory.LastKnownPosition != remembered || !memory.HasRecentEvidence(12, 4) || memory.HasRecentEvidence(15, 4)) return "Perception memory tracked hidden movement or failed expiry";
                return null;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(cover); UnityEngine.Object.DestroyImmediate(observer);
                player.transform.position = oldPosition; player.GetComponent<CharacterController>().enabled = controllerWasEnabled;
                Physics.SyncTransforms();
            }
        }

        private static void OnPlayState(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredEditMode) return;
            string path = SessionState.GetString(Key + ".previous", "");
            EditorSceneManager.playModeStartScene = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
        }
    }

    internal sealed class RecoverySmokeRunner : MonoBehaviour { }
}
