using System;
using System.IO;
using ClawCanopy.Prototype;
using Mirror;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Builds an isolated, reproducible recovery yard and saved network prefabs.
    /// Original scenes and build settings are left intact. Explicit menu commands are also available.
    /// A project-root .prototype-request file supports controlled local build verification in an open Editor.
    /// </summary>
    [InitializeOnLoad]
    public static class RecoveryYardBuilder
    {
        public const string ScenePath = "Assets/Scenes/RecoveryYard.unity";
        private const string PrefabFolder = "Assets/Prefabs/Prototype";
        private static readonly string Request = Path.GetFullPath(".prototype-request");
        private static double _nextPoll;
        static RecoveryYardBuilder() { EditorApplication.update += Poll; }

        private static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _nextPoll) return;
            _nextPoll = EditorApplication.timeSinceStartup + 2;
            if (!File.Exists(Request) || EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            string command = File.ReadAllText(Request).Trim();
            File.Delete(Request);
            try
            {
                File.WriteAllText("prototype-result.txt", command + " RUNNING " + DateTime.UtcNow.ToString("O"));
                if (command == "refresh")
                {
                    PrototypeAutomationStatus.RequestCompilation();
                    return;
                }
                if (command == "create") Create();
                else if (command == "build") Build();
                else if (command == "validate") Validate();
                else if (command == "smoke") RecoveryPlayValidation.Run();
                else if (command == "forest-smoke") RecoveryPlayValidation.RunForest();
                else if (command == "loaded-smoke") LoadedRecoveryValidation.Run();
                else if (command == "tune") TuneYard();
                else if (command == "network") RecoveryNetworkValidation.Run();
                else if (command == "forest") LoggingForestBlockoutBuilder.Create();
                else if (command == "forest-art") ForestAssetWorldBuilder.Build();
                else if (command == "models") SuppliedModelIntake.Inspect();
                else if (command == "model-previews") ImportedModelPreview.CaptureAll();
                else if (command == "forest-audit") ForestSceneAudit.Inspect();
                else if (command == "forest-overview") ForestOverviewCapture.Capture();
                else if (command == "forest-hunts") ForestHuntPlacement.Apply();
                else if (command == "timber-bridges") LoggingBridgeArt.Fit();
                else if (command == "truck-visuals") ImportedTruckVisuals.Apply();
                else if (command == "terrain-reference") OriginalTerrainInspection.Inspect();
                else if (command == "dinosaur-visuals") ExistingDinosaurVisualBuilder.Build();
                else if (command == "raptor-inspect") SuppliedRaptorInspection.Inspect();
                else if (command == "player-visuals") SuppliedPlayerVisualBuilder.Build();
                else if (command == "raptor-visuals") SuppliedRaptorVisualBuilder.Build();
                else if (command == "supplied-visuals-check") SuppliedVisualValidation.InspectAndCapture();
                else if (command == "creature-scales") CreatureScaleLibrary.EnsureDefaults();
                else if (command == "scale-previews") CreatureScalePreview.CaptureAll();
                else if (command == "remove-camp") SuppliedAssetRosterBuilder.RemoveRejectedCamp();
                else if (command == "supplied-vegetation") SuppliedAssetRosterBuilder.ApplyPerimeter(true);
                else if (command == "forest-border") SuppliedAssetRosterBuilder.ApplyPerimeter();
                else if (command == "forest-hero") ForestHeroEnvironmentBuilder.Apply();
                else if (command == "supplied-creatures") SuppliedAssetRosterBuilder.Build();
                else if (command == "supplied-roster-check") SuppliedRosterValidation.InspectAndCapture();
                else if (command == "forest-build") BuildForest();
                else if (command == "wildlife-art") AdditionalSpeciesBuilder.Build();
                // Keep the active night recording and playable install untouched during UI/crew QA.
                else if (command == "crew-build") BuildScene(LoggingForestBlockoutBuilder.ScenePath,"Builds/CrewPreview");
                else if (command == "wildlife-build") BuildScene(LoggingForestBlockoutBuilder.ScenePath,"Builds/WildlifePreview");
                else throw new InvalidOperationException("Unknown prototype command");
                // Starting Play Mode schedules work; only the runner can report the final outcome.
                File.WriteAllText("prototype-result.txt", command + (command == "smoke" || command == "forest-smoke" || command == "loaded-smoke" || command == "network" ? " RUNNING " : " PASS ") + DateTime.UtcNow.ToString("O"));
            }
            catch (Exception error)
            {
                File.WriteAllText("prototype-result.txt", command + " FAIL " + error);
                Debug.LogException(error);
            }
        }

        [MenuItem("Claw & Canopy/Prototype/Create Recovery Yard")]
        public static void Create()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
            // Rebuilding should be deliberate, never silently overwrite a user's edited prototype scene.
            if (File.Exists(ScenePath)) throw new InvalidOperationException("RecoveryYard already exists; use its saved scene. Generator does not overwrite scenes.");
            Directory.CreateDirectory(PrefabFolder);
            Directory.CreateDirectory("Assets/Art/Prototype");
            AssetDatabase.Refresh();
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            try
            {
                var asphalt = Material("Road", new Color(0.15f, 0.14f, 0.13f));
                var earth = Material("Earth", new Color(0.12f, 0.17f, 0.11f));
                var bark = Material("Redwood", new Color(0.25f, 0.12f, 0.08f));
                var leaves = Material("Fern", new Color(0.1f, 0.25f, 0.14f));
                var steel = Material("Truck", new Color(0.7f, 0.42f, 0.12f));
                var dark = Material("Rubber", new Color(0.035f, 0.035f, 0.04f));
                var flesh = Material("Target", new Color(0.32f, 0.43f, 0.29f));
                var bay = Material("Delivery", new Color(0.2f, 0.55f, 0.42f));
                Cube("Ground", new Vector3(0, -0.5f, 35), new Vector3(150, 1, 160), earth);
                Cube("Logging road", new Vector3(0, 0.015f, 35), new Vector3(13, 0.03f, 110), asphalt);
                Cube("Camp yard", new Vector3(0, 0.035f, -3), new Vector3(36, 0.04f, 30), asphalt);
                Cube("Processing platform", new Vector3(11, 0.09f, 0), new Vector3(9, 0.12f, 11), bay);
                var delivery = new GameObject("Delivery volume"); delivery.transform.position = new Vector3(11, 2.5f, 0);
                var volume = delivery.AddComponent<BoxCollider>(); volume.isTrigger = true; volume.size = new Vector3(9, 5, 11);
                delivery.AddComponent<PrototypeDeliveryBay>();
                Label("DELIVERY / DRIVE THROUGH", new Vector3(11, 4.6f, 4), 0.16f);
                Label("BASE: N START / END NIGHT\nJ CHARGE + REPAIR | B $40 HEAL", new Vector3(-8, 3.6f, -3), 0.12f);
                Cube("Camp shelter roof", new Vector3(-11, 3.8f, -6), new Vector3(10, 0.5f, 10), steel);
                foreach (float x in new[] { -15f, -7f }) Cube("Shelter post", new Vector3(x, 1.8f, -8), new Vector3(0.3f, 3.6f, 0.3f), bark);

                var random = new System.Random(3817);
                for (int i = 0; i < 40; i++)
                {
                    float x = (i % 2 == 0 ? -1 : 1) * (20 + (float)random.NextDouble() * 42);
                    float z = 18 + (float)random.NextDouble() * 90;
                    float radius = 2 + (float)random.NextDouble() * 1.5f;
                    var tree = GameObject.CreatePrimitive(PrimitiveType.Cylinder); tree.name = "Giant redwood trunk";
                    tree.transform.position = new Vector3(x, 22, z); tree.transform.localScale = new Vector3(radius * 2, 22, radius * 2);
                    tree.GetComponent<Renderer>().sharedMaterial = bark;
                    // Primitive cylinder mesh collision is acceptable for this small yard; final trees need optimized colliders.
                    for (int j = 0; j < 2; j++)
                    {
                        var fern = GameObject.CreatePrimitive(PrimitiveType.Sphere); fern.name = "Vegetation placeholder";
                        fern.transform.position = new Vector3(x + j * 4 - 2, 0.5f, z + 4);
                        fern.transform.localScale = new Vector3(2, 1, 2);
                        UnityEngine.Object.DestroyImmediate(fern.GetComponent<Collider>());
                        fern.GetComponent<Renderer>().sharedMaterial = leaves;
                    }
                }
                Cube("Rock cover", new Vector3(-8, 1.4f, 23), new Vector3(4, 2.8f, 3), asphalt);
                Cube("Low hiding roof", new Vector3(9, 1.15f, 24), new Vector3(5, 0.35f, 4), steel);
                Label("LOW CLEARANCE / HOLD C", new Vector3(9, 2.6f, 22), 0.1f);
                var grass = Cube("Grass concealment test", new Vector3(-10, 0.6f, 16), new Vector3(6, 1.2f, 5), leaves);
                grass.GetComponent<Collider>().isTrigger = true;
                grass.AddComponent<PrototypeGrass>();

                RenderSettings.ambientLight = new Color(0.13f, 0.16f, 0.2f); RenderSettings.ambientIntensity = 1;
                RenderSettings.fog = true; RenderSettings.fogColor = new Color(0.025f, 0.035f, 0.055f); RenderSettings.fogDensity = 0.009f;
                var moon = new GameObject("Moon").AddComponent<Light>(); moon.type = LightType.Directional; moon.intensity = 0.35f;
                moon.color = new Color(0.6f, 0.7f, 1); moon.transform.rotation = Quaternion.Euler(45, -35, 0);
                foreach (int x in new[] { -10, 10 })
                {
                    var lamp = new GameObject("Camp floodlight").AddComponent<Light>(); lamp.type = LightType.Spot;
                    lamp.transform.position = new Vector3(x, 8, -4); lamp.transform.rotation = Quaternion.Euler(65, 0, 0);
                    lamp.intensity = 25; lamp.range = 35; lamp.spotAngle = 100; lamp.color = new Color(1, 0.8f, 0.5f);
                }

                var player = new GameObject("PrototypePlayer");
                var cc = player.AddComponent<CharacterController>(); cc.height = 1.8f; cc.center = Vector3.up * 0.9f; cc.radius = 0.3f;
                player.AddComponent<NetworkIdentity>();
                var crew = new SerializedObject(player.AddComponent<PrototypePlayer>());
                crew.FindProperty("fieldModel").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(
                    "Assets/Free-Low Poly Stylized Weapons-Hand Painted/Prefabs/Weapon_2.prefab");
                crew.ApplyModifiedPropertiesWithoutUndo();
                NetworkPose(player);
                var torso = Cube("Player visual", new Vector3(0, 0.9f, 0), new Vector3(0.45f, 1.6f, 0.4f), steel);
                torso.transform.SetParent(player.transform, false); UnityEngine.Object.DestroyImmediate(torso.GetComponent<Collider>());
                var playerPrefab = SavePrefab(player, "Player");

                var small = Target("Small hunt target", flesh, false);
                var large = Target("Large hunt target", flesh, true);
                var run = new GameObject("Quota and expedition clock"); run.AddComponent<NetworkIdentity>(); run.AddComponent<PrototypeRun>();
                var managerObject = new GameObject("Prototype LAN session");
                var transport = managerObject.AddComponent<kcp2k.KcpTransport>();
                var manager = managerObject.AddComponent<PrototypeSessionManager>(); manager.transport = transport;
                manager.maxConnections = 4; manager.playerPrefab = playerPrefab; manager.spawnPrefabs.Add(small); manager.spawnPrefabs.Add(large);
                manager.ConfigureTargets(small, large);

                var truck = new GameObject("Recovery truck placeholder"); truck.transform.position = new Vector3(0, 0.3f, 0);
                truck.AddComponent<NetworkIdentity>(); truck.AddComponent<Rigidbody>();
                var vehicle = truck.AddComponent<PrototypeTruck>(); truck.AddComponent<PrototypeWinch>(); NetworkPose(truck);
                var chassis = Cube("Chassis", Vector3.zero, new Vector3(2.6f, 0.6f, 5.2f), steel);
                chassis.transform.SetParent(truck.transform, false); chassis.transform.localPosition = new Vector3(0, 1.3f, 0);
                var cab = Cube("Cab front", Vector3.zero, new Vector3(2.6f, 0.7f, 0.4f), steel);
                cab.transform.SetParent(truck.transform, false); cab.transform.localPosition = new Vector3(0, 1.85f, 2.2f);
                foreach (int side in new[] { -1, 1 }) foreach (float z in new[] { -1.7f, 1.7f })
                {
                    var wheel = GameObject.CreatePrimitive(PrimitiveType.Sphere); wheel.name = "Wheel collider proxy";
                    wheel.transform.SetParent(truck.transform, false); wheel.transform.localPosition = new Vector3(side * 1.35f, 0.5f, z);
                    wheel.transform.localScale = new Vector3(0.55f, 1, 1); wheel.GetComponent<Renderer>().sharedMaterial = dark;
                }
                Transform seat = Anchor(truck.transform, "Driver feet", new Vector3(0, 1, 1));
                Transform exit = Anchor(truck.transform, "Exit", new Vector3(-3.4f, 0.4f, 1));
                Transform hook = Anchor(truck.transform, "Rear winch", new Vector3(0, 1.3f, -2.9f));
                vehicle.Configure(seat, exit, hook);
                foreach (int side in new[] { -1, 1 })
                {
                    var head = new GameObject("Headlight").AddComponent<Light>(); head.transform.SetParent(truck.transform, false);
                    head.transform.localPosition = new Vector3(side * 0.9f, 1.7f, 2.5f); head.type = LightType.Spot;
                    head.intensity = 12; head.range = 45; head.spotAngle = 60;
                }
                var preview = new GameObject("Lobby camera").AddComponent<Camera>(); preview.tag = "MainCamera";
                preview.transform.position = new Vector3(-15, 10, -17); preview.transform.LookAt(new Vector3(0, 1, 12));
                preview.backgroundColor = new Color(0.015f, 0.025f, 0.045f); preview.clearFlags = CameraClearFlags.SolidColor;
                preview.gameObject.AddComponent<AudioListener>();
                EditorSceneManager.SaveScene(scene, ScenePath);
                AssetDatabase.SaveAssets();
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene, true);
            }
            Debug.Log("Recovery yard created at " + ScenePath);
        }

        private static GameObject Target(string name, Material material, bool large)
        {
            var root = new GameObject(name); root.AddComponent<NetworkIdentity>();
            var body = root.AddComponent<Rigidbody>(); body.mass = large ? 300 : 55; body.isKinematic = true;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var cc = root.AddComponent<CharacterController>(); cc.center = Vector3.up; cc.height = 2; cc.radius = 0.65f;
            var cargo = root.AddComponent<PrototypeCarcass>(); cargo.Configure(large ? 240 : 90, large);
            root.AddComponent<PrototypeHuntTarget>(); NetworkPose(root);
            var visual = GameObject.CreatePrimitive(PrimitiveType.Capsule); visual.name = "Dinosaur placeholder";
            visual.transform.SetParent(root.transform, false); visual.transform.localPosition = new Vector3(0, 1, 0);
            visual.transform.localScale = large ? new Vector3(2, 1, 3) : new Vector3(0.8f, 0.65f, 1.8f);
            visual.GetComponent<Renderer>().sharedMaterial = material;
            var tail = Cube("Tail visual", Vector3.zero, new Vector3(0.25f, 0.25f, large ? 3 : 1.6f), material);
            tail.transform.SetParent(root.transform, false); tail.transform.localPosition = new Vector3(0, 0.9f, large ? -2.3f : -1.4f);
            UnityEngine.Object.DestroyImmediate(tail.GetComponent<Collider>());
            return SavePrefab(root, large ? "LargeTarget" : "SmallTarget");
        }

        private static void NetworkPose(GameObject root)
        {
            var pose = root.AddComponent<NetworkTransformReliable>(); pose.target = root.transform;
            pose.coordinateSpace = CoordinateSpace.World; pose.syncDirection = SyncDirection.ServerToClient;
        }
        private static GameObject SavePrefab(GameObject source, string name)
        {
            var prefab = PrefabUtility.SaveAsPrefabAsset(source, PrefabFolder + "/" + name + ".prefab");
            UnityEngine.Object.DestroyImmediate(source); return prefab;
        }
        private static Material Material(string name, Color color)
        {
            string path = "Assets/Art/Prototype/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(Shader.Find("Universal Render Pipeline/Lit")); material.color = color;
            AssetDatabase.CreateAsset(material, path); return material;
        }
        private static GameObject Cube(string name, Vector3 position, Vector3 scale, Material material)
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube); cube.name = name;
            cube.transform.position = position; cube.transform.localScale = scale; cube.GetComponent<Renderer>().sharedMaterial = material; return cube;
        }
        private static Transform Anchor(Transform parent, string name, Vector3 position)
        {
            var anchor = new GameObject(name).transform; anchor.SetParent(parent, false); anchor.localPosition = position; return anchor;
        }
        private static void Label(string text, Vector3 position, float size)
        {
            var label = new GameObject("Sign").AddComponent<TextMesh>(); label.text = text; label.characterSize = size;
            label.fontSize = 42; label.anchor = TextAnchor.MiddleCenter; label.transform.position = position;
            label.transform.rotation = Quaternion.Euler(0, 180, 0);
        }

        [MenuItem("Claw & Canopy/Prototype/Validate Recovery Yard")]
        public static void Validate()
        {
            if (!File.Exists(ScenePath)) throw new InvalidOperationException("Create yard first");
            foreach (string name in new[] { "Player", "SmallTarget", "LargeTarget" })
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + "/" + name + ".prefab");
                if (prefab == null || prefab.GetComponent<NetworkIdentity>() == null || prefab.GetComponent<NetworkTransformReliable>() == null)
                    throw new InvalidOperationException("Invalid network prefab " + name);
                // Mirror lazily derives IDs in the Editor. Persist them so standalone clients do not see zero IDs.
                var identity = prefab.GetComponent<NetworkIdentity>();
                if (identity.assetId == 0) throw new InvalidOperationException("Missing spawn asset ID " + name);
                EditorUtility.SetDirty(identity);
            }
            AssetDatabase.SaveAssets();
            // Meaningful ledger invariants run without entering Play Mode.
            var ledger = new QuotaLedger(200, 3, 100, 50);
            if (!ledger.TryRecordDelivery("body-a", 90) || ledger.TryRecordDelivery("body-a", 90)) throw new Exception("Duplicate delivery invariant");
            if (!ledger.TryPurchase("purchase-a", 40) || ledger.QuotaCredit != 90 || ledger.Cash != 150) throw new Exception("Cash/credit separation invariant");
            Debug.Log("Recovery yard asset and ledger validation passed.");
        }

        [MenuItem("Claw & Canopy/Prototype/Update Yard Night Lighting")]
        public static void TuneYard()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first");
            Scene previous = SceneManager.GetActiveScene();
            var scene = SceneManager.GetSceneByPath(ScenePath);
            bool alreadyLoaded = scene.IsValid() && scene.isLoaded;
            if (alreadyLoaded && scene.isDirty) throw new InvalidOperationException("Save recovery yard edits before tuning");
            if (!alreadyLoaded) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            try
            {
                RenderSettings.skybox = null;
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.07f, 0.085f, 0.11f);
                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var sign in root.GetComponentsInChildren<TextMesh>(true)) sign.transform.rotation = Quaternion.identity;
                    foreach (var run in root.GetComponentsInChildren<PrototypeRun>(true))
                    {
                        var serialized = new SerializedObject(run);
                        serialized.FindProperty("nightSeconds").floatValue = 1200;
                        serialized.ApplyModifiedPropertiesWithoutUndo();
                    }
                }
                EditorSceneManager.SaveScene(scene);
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                if (!alreadyLoaded) EditorSceneManager.CloseScene(scene, true);
            }
        }

        [MenuItem("Claw & Canopy/Prototype/Build Recovery Yard")]
        public static void Build()
        {
            BuildScene(ScenePath);
        }

        [MenuItem("Claw & Canopy/Prototype/Build Logging Forest")]
        public static void BuildForest()
        {
            BuildScene(LoggingForestBlockoutBuilder.ScenePath);
        }

        private static void BuildScene(string scenePath,string output="Builds/RecoveryPrototype")
        {
            PrototypeAutomationStatus.EnsureBuildReady();
            Validate(); Directory.CreateDirectory(output);
            if (!File.Exists(scenePath)) throw new FileNotFoundException("Create the scene first", scenePath);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { scenePath }, locationPathName = Path.Combine(output,"ClawCanopyPrototype.exe"),
                target = BuildTarget.StandaloneWindows64, options = BuildOptions.Development
            });
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                throw new InvalidOperationException("Prototype build failed: " + report.summary.result);
            File.WriteAllText(Path.Combine(output,"BUILD_INFO.txt"),
                "Built UTC: " + DateTime.UtcNow.ToString("O") + "\nScene: " + scenePath +
                "\nLaunch normally for play. Developer shortcut adds -csdev for F5/flight tools.\n" +
                "Prototype limitations and verification: PROTOTYPE_GUIDE.md and IMPLEMENTATION_STATUS.md\n");
        }
    }
}
