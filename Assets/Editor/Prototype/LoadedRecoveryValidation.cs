using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using ClawCanopy.Prototype;
using Mirror;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Editor-only loaded route check for the saved forest. Starts a host, kills and secures one
    /// small target, then drives the physical loaded truck across both bridges and through route
    /// turns to delivery. Requires the saved Recovery Forest scene and its configured network prefabs.
    /// This bounded check does not test repeated runs, large tows, or remote-client physics.
    /// </summary>
    [InitializeOnLoad]
    public static class LoadedRecoveryValidation
    {
        private const string Key = "ClawCanopy.LoadedRecoveryValidation";
        private static readonly Vector3[] Waypoints =
        {
            new Vector3(0f, 0f, 52f), ForestRidgeRoad.Centre(ForestRidgeRoad.West,105), new Vector3(0f, 0f, 137f),
            ForestRidgeRoad.Centre(ForestRidgeRoad.Ridge,30), new Vector3(62f, 0f, 140f), ForestRidgeRoad.Centre(ForestRidgeRoad.East,92),
            new Vector3(65f, 0f, 52f), new Vector3(65f, 0f, 43f), new Vector3(35f, 0f, 40f),
            new Vector3(4f, 0f, 40f), new Vector3(0f, 0f, 12f), new Vector3(11f, 0f, 0f)
        };

        static LoadedRecoveryValidation() { EditorApplication.playModeStateChanged += OnPlayState; }

        /// <summary>Runs the loaded small-cargo route in the already saved Recovery Forest scene.</summary>
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Already playing");
            RecoveryYardBuilder.Validate();
            var sceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(LoggingForestBlockoutBuilder.ScenePath);
            if (sceneAsset == null) throw new FileNotFoundException("Create and save the forest recovery scene first", LoggingForestBlockoutBuilder.ScenePath);
            var previous = EditorSceneManager.playModeStartScene;
            SessionState.SetString(Key + ".previous", previous == null ? "" : AssetDatabase.GetAssetPath(previous));
            SessionState.SetBool(Key, true);
            EditorSceneManager.playModeStartScene = sceneAsset;
            EditorApplication.isPlaying = true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartValidation()
        {
            if (!SessionState.GetBool(Key, false)) return;
            Application.runInBackground = true;
            new GameObject("Loaded forest route verification").AddComponent<LoadedRecoveryRunner>()
                .StartCoroutine(Execute());
        }

        private static IEnumerator Execute()
        {
            string failure = null;
            bool completed = false;
            PrototypeTruck truck = null;
            PrototypeWinch winch = null;
            try
            {
                var manager = UnityEngine.Object.FindAnyObjectByType<PrototypeSessionManager>();
                if (manager == null) { failure = "Missing session manager"; yield break; }
                // These checks have one local player. Leave the game port free for the standalone build.
                NetworkServer.listen=false;
                manager.StartHost();
                float deadline = Time.realtimeSinceStartup + 15f;
                while ((PrototypePlayer.Active.Count == 0 || !NetworkClient.ready) && Time.realtimeSinceStartup < deadline) yield return null;
                if (PrototypePlayer.Active.Count != 1) { failure = "Host player did not spawn before timeout"; yield break; }
                var player = PrototypePlayer.Active[0];
                if (!player.IsAtBase) { failure = "Host player did not spawn at base"; yield break; }
                manager.BeginOrEndNight(player);
                yield return new WaitForSeconds(0.5f);
                truck = UnityEngine.Object.FindAnyObjectByType<PrototypeTruck>();
                if (truck == null || !manager.Run.IsNightActive) { failure = "Host expedition or forest truck did not initialize"; yield break; }
                winch = truck.GetComponent<PrototypeWinch>();
                if (winch == null) { failure = "Forest truck has no winch"; yield break; }

                PrototypeCarcass cargo = null;
                foreach (var candidate in UnityEngine.Object.FindObjectsByType<PrototypeCarcass>(FindObjectsSortMode.None))
                    if (candidate.SpeciesKey=="Raptor" && candidate.GetComponent<PrototypeHuntTarget>() != null && !candidate.GetComponent<PrototypeHuntTarget>().IsDead)
                    { cargo = candidate; break; }
                if (cargo == null) { failure = "No living small target spawned for cargo test"; yield break; }
                var target = cargo.GetComponent<PrototypeHuntTarget>();
                target.TakeDamage(10000);
                if (!target.IsDead) { failure = "Small target survived lethal test damage"; yield break; }

                // Move the body beside the actual winch anchor, preserving the model's COM offset.
                truck.SetDriven(false);
                truck.Body.position = new Vector3(0f, 0.4f, 0f);
                truck.Body.rotation = Quaternion.identity;
                truck.Body.linearVelocity = Vector3.zero; truck.Body.angularVelocity = Vector3.zero;
                // Freeze and translate the full body hierarchy as a unit so articulated children
                // cannot lag behind the root while it is staged at the hook.
                var bodyParts = cargo.GetComponentsInChildren<Rigidbody>(true);
                foreach (var part in bodyParts)
                {
                    part.linearVelocity = Vector3.zero;
                    part.angularVelocity = Vector3.zero;
                    part.isKinematic = true;
                }
                Vector3 recoveryPoint = truck.WinchPoint.position - truck.transform.forward * 2.7f;
                cargo.transform.position += recoveryPoint - cargo.Body.worldCenterOfMass;
                Physics.SyncTransforms();
                var controller = player.GetComponent<CharacterController>();
                bool controllerEnabled = controller != null && controller.enabled;
                if (controller != null) controller.enabled = false;
                player.transform.position = cargo.Body.worldCenterOfMass + Vector3.right * 2f;
                Physics.SyncTransforms();
                bool attached = winch.TryAttach(cargo, player.transform);
                if (controller != null) controller.enabled = controllerEnabled;
                if (!attached) { failure = "Hook rejected eligible small body: " + winch.Status; yield break; }
                if (winch.TryAttach(cargo, player.transform)) { failure = "Duplicate hook accepted"; yield break; }
                if (!winch.TrySecure()) { failure = "Could not secure small cargo: " + winch.Status; yield break; }
                yield return new WaitForFixedUpdate();
                if (!cargo.IsSecured || winch.SecuredCount != 1) { failure = "Cargo was not secured exactly once"; yield break; }
                int cashBeforeDelivery = manager.Run.Cash;
                int value = cargo.Value;
                string receipt = cargo.CargoId;

                // Traverse the saved route with steering derived from the live Rigidbody heading.
                for (int i = 0; i < Waypoints.Length; i++)
                {
                    string driveFailure = null;
                    yield return DriveTo(truck, Waypoints[i], i == 1 || i == 6, error => driveFailure = error, i == Waypoints.Length - 1 ? 2f : 3.5f);
                    if (driveFailure != null) { failure = driveFailure; yield break; }
                    if (cargo != null && (!cargo.IsSecured || winch.SecuredCount != 1))
                    { failure = "Cargo detached during route leg " + i; yield break; }
                    if (cargo != null)
                    {
                        if (Vector3.Distance(cargo.Body.position, truck.Body.position) > 5)
                        { failure = "Secured cargo did not follow the truck on leg " + i; yield break; }
                        foreach (var part in cargo.GetComponentsInChildren<Rigidbody>())
                            if (!part.isKinematic || Vector3.Distance(part.position, cargo.Body.position) > 6)
                            { failure = "Secured articulated limb drifted on leg " + i + ": " + part.name; break; }
                        if (failure != null) yield break;
                    }
                }

                if (manager.Run.Cash != cashBeforeDelivery) { failure = "Pad paid before launch"; yield break; }
                winch.Release();
                yield return new WaitForSeconds(0.3f);
                truck.Body.position = new Vector3(0,0.3f,0);
                truck.Body.linearVelocity = Vector3.zero;
                yield return new WaitForSeconds(0.4f);
                PrototypeDeliveryBay.Current.Launch(manager.Run);
                // Mirror credits immediately. Unity destroys the local object at frame end.
                yield return null;
                deadline = Time.realtimeSinceStartup + 8f;
                while (cargo != null && manager.Run.Cash == cashBeforeDelivery && Time.realtimeSinceStartup < deadline) yield return null;
                if (manager.Run.Cash == cashBeforeDelivery) { failure = "Loaded truck reached base without delivery"; yield break; }
                if (cargo != null) { failure = "Delivered cargo object was not removed"; yield break; }
                if (manager.Run.Cash != cashBeforeDelivery + value)
                { failure = "Delivery ledger did not credit exactly the cargo value once"; yield break; }
                if (manager.Run.TryDeliver(receipt, value)) { failure = "Duplicate delivery receipt was accepted"; yield break; }
                if (manager.Run.Cash != cashBeforeDelivery + value) failure = "Duplicate receipt changed cash";
                if (failure == null) completed = true;
            }
            finally
            {
                if (truck != null) truck.SetDriven(false);
                if (!completed && failure == null) failure = "Validation interrupted before completion";
                Finish(failure);
            }
        }

        private static IEnumerator DriveTo(PrototypeTruck truck, Vector3 destination, bool bridge, Action<string> complete, float arrivalRange = 3.5f)
        {
            truck.SetDriven(true);
            float deadline = Time.realtimeSinceStartup + 24f;
            bool crossedBridge = false;
            bool enteredEastRiverSpan = false;
            float startZ = truck.Body.position.z;
            while (Time.realtimeSinceStartup < deadline)
            {
                Vector3 delta = destination - truck.Body.position;
                Vector3 flatDelta = Vector3.ProjectOnPlane(delta, Vector3.up);
                if (flatDelta.magnitude < arrivalRange)
                {
                    truck.SetDriven(false);
                    if (bridge && !crossedBridge) { complete("Loaded truck did not reach bridge waypoint " + destination); yield break; }
                    complete(null); yield break;
                }
                // Aim along the baked road rather than cutting across the inside of each bend.
                // Measure arrival against the real junction and never teleport past the crest.
                var here = truck.Body.position;
                bool curve = false;
                if (flatDelta.magnitude>6 && destination.z>=140 && destination.x>15 && here.x>4)
                {
                    flatDelta = ForestRidgeRoad.Centre(ForestRidgeRoad.Ridge,here.x+5)-here;
                    curve = true;
                }
                else if (flatDelta.magnitude>6 && destination.x<2 && destination.z>=105 && here.z>81)
                {
                    flatDelta = ForestRidgeRoad.Centre(ForestRidgeRoad.West,here.z+5)-here;
                    curve = true;
                }
                else if (flatDelta.magnitude>6 && destination.x>55 && destination.z<=92 && here.z>82 && here.z<136)
                {
                    flatDelta = ForestRidgeRoad.Centre(ForestRidgeRoad.East,here.z-5)-here;
                    curve = true;
                }
                flatDelta.y=0;
                Vector3 forward = Vector3.ProjectOnPlane(truck.transform.forward, Vector3.up).normalized;
                float angle = Vector3.SignedAngle(forward, flatDelta.normalized, Vector3.up);
                float steer = Mathf.Clamp(angle / 38f, -1f, 1f);
                // A loaded driver brakes before a tight junction. Coasting at full speed through
                // 90-degree waypoint changes tests a bad autopilot, not the road's haul clearance.
                float targetSpeed = Mathf.Min(6f, Mathf.Max(2f, flatDelta.magnitude * 0.45f));
                targetSpeed = Mathf.Min(targetSpeed, Mathf.Lerp(6f, 2f, Mathf.Clamp01(Mathf.Abs(angle) / 55f)));
                if (curve)
                {
                    steer = Mathf.Clamp(angle*0.067f-truck.Body.angularVelocity.y*1.6f,-1,1);
                    targetSpeed = 5.4f;
                }
                bool brake = truck.SpeedMetresPerSecond > targetSpeed + 0.4f;
                float throttle = brake ? 0 : Mathf.Clamp((targetSpeed - truck.SpeedMetresPerSecond) * 0.7f, 0.15f, 1f);
                truck.SetDriverInput(throttle, steer, brake);
                yield return new WaitForFixedUpdate();
                if (bridge && destination.z > 80f && startZ < 60f && truck.Body.position.z > 85f) crossedBridge = true;
                if (bridge && destination.x > 60f && truck.Body.position.x > 62f &&
                    truck.Body.position.z >= 62f && truck.Body.position.z <= 78f) enteredEastRiverSpan = true;
                if (bridge && destination.x > 60f && enteredEastRiverSpan && truck.Body.position.z < 60f) crossedBridge = true;
                if (truck.Body.position.y < -0.3f)
                { truck.SetDriven(false); complete("Loaded truck fell below the route surface near " + destination); yield break; }
                if (!truck.IsGroundedForDriving && truck.Body.position.y > 2f)
                { truck.SetDriven(false); complete("Loaded truck lost road support near " + destination); yield break; }
            }
            truck.SetDriven(false);
            Vector3 finalDelta = Vector3.ProjectOnPlane(destination - truck.Body.position, Vector3.up);
            Vector3 heading = Vector3.ProjectOnPlane(truck.transform.forward, Vector3.up).normalized;
            complete("Loaded truck timed out before waypoint " + destination +
                "; position=" + truck.Body.position + "; velocity=" + truck.Body.linearVelocity +
                "; grounded=" + truck.IsGroundedForDriving + "; heading=" + heading +
                "; remaining=" + finalDelta.magnitude.ToString("F2") + "m; blockers=" + DescribeNearbyColliders(truck));
        }

        private static string DescribeNearbyColliders(PrototypeTruck truck)
        {
            var names = new List<string>();
            foreach (Collider collider in Physics.OverlapSphere(truck.Body.worldCenterOfMass, 4f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (collider == null || collider.attachedRigidbody == truck.Body || collider.transform.IsChildOf(truck.transform)) continue;
                names.Add(collider.name + " @" + collider.transform.position.ToString("F1") +
                    (collider.GetComponentInParent<PrototypeHuntTarget>() != null ? " [hunt target]" : ""));
                if (names.Count >= 12) break;
            }
            return names.Count == 0 ? "none within 4m" : string.Join(", ", names);
        }

        private static void Finish(string failure)
        {
            File.WriteAllText("loaded-recovery-result.txt", failure == null
                ? "PASS: small corpse killed, hooked, secured and physically hauled across both forest bridges and route turns; delivery credited exactly once"
                : "FAIL: " + failure);
            File.WriteAllText("prototype-result.txt", "loaded-recovery " + (failure == null ? "PASS " : "FAIL ") + DateTime.UtcNow.ToString("O"));
            if (failure != null) Debug.LogError("Loaded recovery validation: " + failure);
            else Debug.Log("Loaded recovery validation passed");
            SessionState.SetBool(Key, false);
            EditorApplication.isPlaying = false;
        }

        private static void OnPlayState(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredEditMode) return;
            string path = SessionState.GetString(Key + ".previous", "");
            EditorSceneManager.playModeStartScene = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
        }
    }

    internal sealed class LoadedRecoveryRunner : MonoBehaviour { }
}
