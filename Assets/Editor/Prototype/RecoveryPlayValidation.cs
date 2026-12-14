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
            SessionState.SetBool(Key + ".animated", false);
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
            // These checks have one local player. Leave the game port free for the standalone build.
            NetworkServer.listen=false;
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
            // Default red, off and white must have distinct stealth and energy costs.
            float redVisibility = player.Visibility;
            player.StageLampKey(false);
            yield return new WaitForSeconds(0.18f);
            float savedCharge = player.FlashlightCharge;
            float darkVisibility = player.Visibility;
            player.StageLampKey(true);
            yield return new WaitForSeconds(0.45f);
            if (player.BeamActive || player.FlashlightCharge != savedCharge || darkVisibility >= redVisibility)
            { Finish("Off lamp consumed charge or lens change enabled light"); yield break; }
            player.StageLampKey(false);
            yield return new WaitForSeconds(0.5f);
            if (!player.BeamActive || player.FlashlightCharge >= savedCharge || player.Visibility<=redVisibility)
            { Finish("White beam did not resume with higher exposure"); yield break; }
            player.StageLampKey(true);
            yield return new WaitForSeconds(0.18f);
            if (Mathf.Abs(player.Visibility-redVisibility)>0.001f)
            { Finish("Red lens exposure not restored"); yield break; }
            Debug.Log("Host flashlight power, charge and red/white exposure passed.");
            manager.BeginOrEndNight(player);
            yield return new WaitForSeconds(0.5f);
            var crewVisual = player.GetComponentInChildren<PrototypeCrewVisual>(true);
            if (crewVisual != null)
            {
                var crewAnimator = crewVisual.GetComponentInChildren<Animator>(true);
                if (crewAnimator == null || !crewAnimator.isInitialized || crewAnimator.runtimeAnimatorController == null || crewAnimator.applyRootMotion)
                { Finish("Supplied crew model did not initialize its in-place Animator"); yield break; }
                foreach (var clip in crewAnimator.runtimeAnimatorController.animationClips)
                    if (clip.legacy) { Finish("Crew controller contains a legacy-only clip"); yield break; }
            }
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
            yield return null; // Newly spawned debug actors need their first Animator evaluation.
            int animatedTargets = 0;
            foreach (var visual in UnityEngine.Object.FindObjectsByType<PrototypeDinosaurVisual>(FindObjectsSortMode.None))
            {
                var animator = visual.GetComponentInChildren<Animator>();
                if (animator == null || !animator.isInitialized || animator.runtimeAnimatorController == null ||
                    animator.runtimeAnimatorController.animationClips.Length == 0 || animator.applyRootMotion)
                { Finish("Dinosaur visual has no initialized, in-place animation rig"); yield break; }
                animatedTargets++;
            }
            SessionState.SetBool(Key + ".animated", animatedTargets > 0);
            if (SessionState.GetBool(Key + ".forest", false))
            {
                // Random night rosters need not start a Raptor in cover. Stage the
                // initial positions only and let normal perception and stalking run.
                var control = player.GetComponent<CharacterController>();
                var home = player.transform.position;
                void Observer(Vector3 at, bool crouch)
                {
                    control.enabled = false;
                    player.transform.position = at;
                    control.enabled = true;
                    player.StageCoverPose(crouch);
                }
                player.SetFixtureMovement(true);
                var pocket = System.Array.Find(UnityEngine.Object.FindObjectsByType<PrototypeGrass>(FindObjectsSortMode.None),
                    g => g.name.StartsWith("Tall grass ") && g.GetComponent<BoxCollider>().size.x<4);
                if (!pocket) { Finish("No crouching pocket"); yield break; }
                Observer(pocket.transform.position + Vector3.up*0.18f,true);
                yield return new WaitForSeconds(0.48f);
                if (player.Visibility>0.15f) { Finish("Crouching pocket did not conceal host: "+player.Visibility); yield break; }
                var patches = UnityEngine.Object.FindObjectsByType<PrototypeGrass>(FindObjectsSortMode.None);
                var existing = new System.Collections.Generic.HashSet<uint>(NetworkServer.spawned.Keys);
                PrototypeHuntTarget hidden = null;
                foreach (string name in new[] { "Tall grass 83", "Tall grass 48" })
                {
                    var bed = Array.Find(patches, p => p.name == name);
                    if (!bed) continue;
                    var at = bed.transform.position;
                    if (!Physics.Raycast(at + Vector3.forward * 8 + Vector3.up * 5, Vector3.down,
                        out var ground, 10, ~0, QueryTriggerInteraction.Ignore) || ground.normal.y < .9f ||
                        !ground.collider.name.Contains("shaped forest terrain")) continue;
                    Observer(ground.point + Vector3.up * .1f, false);
                    Physics.SyncTransforms();
                    yield return new WaitForFixedUpdate();
                    if (!manager.DebugSpawnTarget(player, false, false, at)) continue;
                    hidden = Array.Find(UnityEngine.Object.FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None),
                        t => !existing.Contains(t.netId) && !t.IsDead &&
                        t.GetComponent<PrototypeCarcass>().SpeciesKey == "Raptor" &&
                        PrototypeGrass.FindAmbushPatch(t.GetComponent<PrototypeCarcass>()) == bed);
                    break;
                }
                if (!hidden) { Finish("Could not stage a living Raptor in a clear ambush bed"); yield break; }
                var origin = hidden.transform.position;
                yield return new WaitForSeconds(1.1f);
                float stalk=hidden.transform.position.z-origin.z;
                if (!hidden.WaitingInCover || stalk<0.1f || stalk>1f)
                { Finish("Raptor stalk failed at "+origin+" advance "+stalk+" host "+player.transform.position); yield break; }
                Debug.Log("Crouch and ambush verified, raptor advanced "+stalk+" m.");
                Observer(home,false);
                player.SetFixtureMovement(false);
                yield return new WaitForSeconds(0.3f);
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
                if (candidate.SpeciesKey=="Raptor" && candidate.GetComponent<PrototypeHuntTarget>() != null &&
                    !candidate.GetComponent<PrototypeHuntTarget>().IsDead) { cargo = candidate; break; }
            if (cargo == null) { Finish("No living small target to kill"); yield break; }
            cargo.GetComponent<PrototypeHuntTarget>().TakeDamage(1000);
            if (!cargo.GetComponent<PrototypeHuntTarget>().IsDead) { Finish("Damage did not kill the living target"); yield break; }
            var deathAnimator = cargo.GetComponentInChildren<Animator>();
            var ragdoll = cargo.GetComponent<PrototypeCreatureRagdoll>();
            if (ragdoll != null)
            {
                if (!ragdoll.IsActive || ragdoll.ArticulatedBodyCount < 8 || deathAnimator == null || deathAnimator.enabled)
                { Finish("Articulated death failed controller/Animator handoff"); yield break; }
                var articulatedCargo = new System.Collections.Generic.List<PrototypeCarcass> { cargo };
                foreach (var candidate in UnityEngine.Object.FindObjectsByType<PrototypeCarcass>(FindObjectsSortMode.None))
                {
                    if (!candidate.IsLarge || candidate.GetComponent<PrototypeHuntTarget>() == null ||
                        candidate.GetComponent<PrototypeHuntTarget>().IsDead) continue;
                    candidate.GetComponent<PrototypeHuntTarget>().TakeDamage(10000);
                    articulatedCargo.Add(candidate);
                    break;
                }
                if (articulatedCargo.Count != 2) { Finish("No living large rig for settling coverage"); yield break; }
                yield return new WaitForSeconds(2.5f);
                foreach (var checkedCargo in articulatedCargo)
                {
                    var checkedRig = checkedCargo.GetComponent<PrototypeCreatureRagdoll>();
                    var checkedAnimator = checkedCargo.GetComponentInChildren<Animator>();
                    if (checkedRig == null || !checkedRig.IsActive || checkedRig.ArticulatedBodyCount < 8 || checkedAnimator.enabled)
                    { Finish("Articulated death handoff failed for " + checkedCargo.name); yield break; }
                    foreach (var limb in checkedCargo.GetComponentsInChildren<Rigidbody>())
                    {
                        Vector3 p = limb.position;
                        if (limb.isKinematic || !float.IsFinite(p.x) || !float.IsFinite(p.y) || !float.IsFinite(p.z) ||
                            p.y < -5 || Vector3.Distance(p, checkedCargo.Body.position) > 10 || limb.linearVelocity.magnitude > 20)
                        { Finish("Articulated corpse did not settle within bounded physical limits: " + checkedCargo.name + "/" + limb.name); yield break; }
                    }
                    foreach (var joint in checkedCargo.GetComponentsInChildren<ConfigurableJoint>())
                    {
                        float gap = Vector3.Distance(joint.transform.TransformPoint(joint.anchor),
                            joint.connectedBody.transform.TransformPoint(joint.connectedAnchor));
                        if (gap > 0.35f) { Finish("Ragdoll joint separated: " + checkedCargo.name + "/" + joint.name + " gap=" + gap); yield break; }
                    }
                }
            }
            else if (deathAnimator != null)
            {
                yield return new WaitForSeconds(0.35f);
                if (!deathAnimator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Velociraptor_Death"))
                { Finish("Killed small target did not enter its death animation"); yield break; }
                yield return new WaitForSeconds(Mathf.Clamp(deathAnimator.GetCurrentAnimatorStateInfo(0).length, 0.5f, 5));
            }
            var winch = truck.GetComponent<PrototypeWinch>();
            if (SessionState.GetBool(Key + ".forest", false) && ragdoll != null)
            {
                // Stage the settled raptor just inside the hunting pocket. Only the
                // initial placement is teleported. The pull must move it through the gap.
                player.SetFixtureMovement(true);
                var start = new Vector3(-58, 0.72f, 38);
                var playerController = player.GetComponent<CharacterController>();
                playerController.enabled = false;
                player.transform.position = new Vector3(-56.3f, 0.2f, 38);
                playerController.enabled = true;
                // The 2.3 m opening tests lengthwise recovery. Preserve the fallen pose
                // and roll, rotating the whole assembly about its COM only at setup.
                var parts = cargo.GetComponentsInChildren<Rigidbody>();
                var head = Array.Find(parts, part => part.name == "Head_M");
                var tail = Array.Find(parts, part => part.name == "Tail5_M");
                if (!head || !tail) { Finish("Missing Raptor drag landmarks"); yield break; }
                var axis = Vector3.ProjectOnPlane(head.position - tail.position, Vector3.up);
                if (axis.sqrMagnitude < .01f) { Finish("Invalid Raptor drag axis"); yield break; }
                var yaw = Quaternion.AngleAxis(Vector3.SignedAngle(axis, Vector3.right, Vector3.up), Vector3.up);
                ragdoll.Relocate(start + yaw * (cargo.Body.position - cargo.Body.worldCenterOfMass),
                    yaw * cargo.Body.rotation);
                yield return new WaitForSeconds(0.45f);
                if (!player.ServerTryBeginDrag(cargo))
                { Finish("Cannot start west pocket drag: " + player.DragStatus); yield break; }
                if (cargo.TryClaim(99999))
                { Finish("Concurrent claim succeeded during manual drag"); yield break; }
                float deadlineDrag = Time.time + 7;
                int dragTicks = 0, blockedTicks = 0;
                var extent = new Bounds(cargo.Body.worldCenterOfMass, Vector3.zero);
                foreach (var shape in cargo.GetComponentsInChildren<Collider>())
                    if (shape.enabled && !shape.isTrigger) extent.Encapsulate(shape.bounds);
                Debug.Log($"West drag setup z={extent.min.z:F3}..{extent.max.z:F3}, COM={cargo.Body.worldCenterOfMass}, yaw correction={yaw.eulerAngles.y:F1}");
                while (player.IsDragging && cargo.Body.worldCenterOfMass.x < -53 && Time.time < deadlineDrag)
                {
                    player.StageDragWalk(true, 1);
                    yield return new WaitForFixedUpdate();
                    dragTicks++;
                    if (player.DragStatus.StartsWith("Blocked", StringComparison.Ordinal)) blockedTicks++;
                }
                Debug.Log($"West drag ticks={dragTicks}, blocked={blockedTicks}, COM={cargo.Body.worldCenterOfMass}, player={player.transform.position}, status={player.DragStatus}");
                if (cargo.Body.worldCenterOfMass.x < -53)
                { Finish("Raptor stopped in west gap at " + cargo.Body.worldCenterOfMass + " player " + player.transform.position + " " + player.DragStatus); yield break; }
                player.StageDragWalk(false, 0);
                yield return new WaitForFixedUpdate();
                if (cargo.IsAttached || player.IsDragging)
                { Finish("Grip persisted after release"); yield break; }
                // Withhold further input on a second claim and verify the production
                // timeout independently of render-frame timing during the walk.
                if (!player.ServerTryBeginDrag(cargo))
                { Finish("Could not reacquire released raptor"); yield break; }
                yield return new WaitForSeconds(0.36f);
                player.SetFixtureMovement(false);
                if (player.IsDragging || cargo.IsAttached)
                { Finish("Stale input kept a manual cargo claim"); yield break; }
            }
            // The anatomical hull moves center of mass away from the old capsule's root origin.
            // Stage the actual recovery point behind the truck rather than assuming COM == root.
            Vector3 recoveryPoint = truck.WinchPoint.position - truck.transform.forward * 2.7f;
            Vector3 recoveryPosition = cargo.Body.position + recoveryPoint - cargo.Body.worldCenterOfMass;
            if (ragdoll != null) ragdoll.Relocate(recoveryPosition, cargo.Body.rotation);
            else cargo.Body.position = recoveryPosition;
            cargo.Body.linearVelocity = Vector3.zero; cargo.Body.angularVelocity = Vector3.zero;
            // Rigidbody teleport is applied by physics before Transform-based interaction distances are read.
            yield return new WaitForFixedUpdate();
            player.GetComponent<CharacterController>().enabled = false;
            // A collapsed rig's original feet-origin can lie below ground. Place the test actor
            // beside the physical torso, not below the surface beside that obsolete root origin.
            player.transform.position = cargo.Body.worldCenterOfMass + Vector3.right * 2;
            Physics.SyncTransforms();
            if (!winch.TryAttach(cargo, player.transform))
            {
                Finish("Hook rejected eligible dead body: " + winch.Status + " actor/body distance=" + Vector3.Distance(player.transform.position, cargo.transform.position));
                yield break;
            }
            if (winch.TryAttach(cargo, player.transform)) failure = failure ?? "Duplicate hook accepted";
            if (!winch.TrySecure()) { Finish("Secure rejected close body: " + winch.Status + "; COM distance=" + Vector3.Distance(truck.WinchPoint.position, cargo.Body.worldCenterOfMass)); yield break; }
            yield return new WaitForFixedUpdate();
            if (!cargo.IsSecured || winch.SecuredCount != 1) failure = failure ?? "Cargo secure state mismatch";
            if (ragdoll != null)
                foreach (var limb in cargo.GetComponentsInChildren<Rigidbody>())
                    if (!limb.isKinematic) failure = failure ?? "Secured small ragdoll retained a dynamic limb";
            Directory.CreateDirectory("updates");
            if (crewVisual != null)
            {
                // A non-networked visual fixture shows the supplied crew art in the real game
                // camera. It is not a fake remote connection or multiplayer acceptance evidence.
                var display = new GameObject("Crew model inspection fixture - not a network player");
                display.transform.position = new Vector3(-3, 0.15f, -1);
                display.transform.rotation = Quaternion.Euler(0, 180, 0);
                var prefabVisual = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Prototype/Player.prefab").transform.Find("SuppliedCrewVisual");
                UnityEngine.Object.Instantiate(prefabVisual.gameObject, display.transform);
                var raptorDisplay = new GameObject("Raptor model inspection fixture - not a network actor");
                raptorDisplay.SetActive(false);
                raptorDisplay.transform.position = new Vector3(3, 0.15f, 1);
                raptorDisplay.transform.rotation = Quaternion.Euler(0, 180, 0);
                var raptorVisual = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Prototype/SmallTarget.prefab").transform.Find("DinosaurVisual");
                UnityEngine.Object.Instantiate(raptorVisual.gameObject, raptorDisplay.transform);
                foreach (var collider in raptorDisplay.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
                foreach (var joint in raptorDisplay.GetComponentsInChildren<Joint>(true)) UnityEngine.Object.DestroyImmediate(joint);
                foreach (var body in raptorDisplay.GetComponentsInChildren<Rigidbody>(true)) UnityEngine.Object.DestroyImmediate(body);
                raptorDisplay.SetActive(true);
                player.transform.position = new Vector3(-2, 0.2f, -10);
                yield return new WaitForSeconds(0.3f);
            }
            ScreenCapture.CaptureScreenshot(Path.GetFullPath("updates/" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") +
                (SessionState.GetBool(Key + ".forest", false) ? "_forest-recovery.png" : "_recovery-prototype.png")));
            yield return new WaitForSeconds(0.2f);
            int beforeCash = manager.Run.Cash;
            int value = cargo.Value;
            string receipt = cargo.CargoId;
            // No automatic credit. Unload on the pad, drive clear and press the launch switch.
            truck.Body.position = new Vector3(11, 0.3f, 0);
            truck.Body.linearVelocity = Vector3.zero;
            yield return new WaitForSeconds(0.6f);
            var bay = PrototypeDeliveryBay.Current;
            if (!bay || manager.Run.Cash != beforeCash || !bay.Launch(manager.Run).Contains("truck"))
            { Finish("Drive-through credit or missing truck interlock"); yield break; }
            winch.Release();
            yield return new WaitForSeconds(0.3f);
            truck.Body.position = new Vector3(0,0.3f,0);
            yield return new WaitForSeconds(0.3f);
            var message = bay.Launch(manager.Run);
            if (manager.Run.Cash != beforeCash+value)
            { Finish("Launch failed: "+message+" cargo "+(cargo ? cargo.transform.position.ToString() : "gone")); yield break; }
            if (!bay.Launch(manager.Run).Contains("progress")) { Finish("Launch repeated"); yield break; }
            if (manager.Run.Cash != beforeCash + value) failure = failure ?? ("Delivery trigger did not pay exactly once (cash=" + manager.Run.Cash + ", expected=" + (beforeCash + value) + ")");
            if (manager.Run.Cash == beforeCash + value && manager.Run.TryDeliver(receipt, value)) failure = failure ?? "Duplicate delivery receipt accepted";
            var seat = GameObject.Find("OrbitalSeat1");
            if (!seat || !player.TestBoard(seat.GetComponent<Collider>())) { Finish("Boarding failed"); yield break; }
            for (int i=0;i<30;i++) player.TestConsoleTick(true);
            player.TestConsoleTick(false);
            if (manager.Run.BoardingWarning) { Finish("Partial hold launched pod"); yield break; }
            for (int i=0;i<160;i++) player.TestConsoleTick(true);
            yield return new WaitForSeconds(0.5f);
            if (manager.Run.IsNightActive || !player.InShip || player.Seated)
            { Finish("Console hold failed to return the crew to orbit"); yield break; }
            if (failure == null)
            {
                manager.BeginOrEndNight(player);
                yield return new WaitForSeconds(0.3f);
                if (!manager.DebugSpawnTarget(player,false,true,new Vector3(11,0,0)))
                { Finish("Could not stage pad hazard"); yield break; }
                yield return new WaitForSeconds(0.3f);
                player.GetComponent<CharacterController>().enabled = false;
                player.transform.position = new Vector3(8,0.4f,2);
                string result = bay.Launch(manager.Run);
                if (player.IsAlive) { Finish("Pad occupant survived: "+result); yield break; }
            }
            Finish(failure);
        }

        private static void Finish(string failure)
        {
            bool forest = SessionState.GetBool(Key + ".forest", false);
            File.WriteAllText("prototype-play-result.txt", failure == null ? "PASS: host spawn, sight/cover/memory, night start, development flight toggle, corpse spawn, truck motion, living-target kill, hook, secure, pad truck interlock, manual payout, duplicate rejection, console hold and return to ship" + (forest ? "; forest road clearance, road support, both physical bridge crossings" : "") + (SessionState.GetBool(Key + ".animated", false) ? "; initialized animated targets and death handoff (articulated rigs checked for bounded settling, joint separation and secured freeze when present)" : "") : "FAIL: " + failure);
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
