using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ClawCanopy.Prototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Authors one reference-driven trail section before rolling its art across the map. Existing
    /// palette-mapped prefabs are combined into small material batches; only substantial rocks and
    /// framing trunks add collision. A saved baseline makes the owned terrain grading repeatable.
    /// Source terrain/vendor assets, road collision and original scenes are never modified.
    /// </summary>
    public static class ForestHeroEnvironmentBuilder
    {
        public const string RootName = "Reference forest hero section";
        private const string Folder = "Assets/Art/ForestEnvironment/HeroSection";
        private const string Prefabs = "Assets/lineAcross_ENV.forest/Prefabs/";
        private static readonly Vector2[] FernPatches = { new Vector2(-12, 27), new Vector2(14, 36), new Vector2(-15, 52) };

        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
            var previous = SceneManager.GetActiveScene();
            var scene = SceneManager.GetSceneByPath(LoggingForestBlockoutBuilder.ScenePath);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            if (!opened && scene.isDirty) throw new InvalidOperationException("Save forest edits before authoring the hero section.");
            if (opened) scene = EditorSceneManager.OpenScene(LoggingForestBlockoutBuilder.ScenePath, OpenSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(scene); Directory.CreateDirectory(Folder); AssetDatabase.Refresh();
                foreach (var old in scene.GetRootGameObjects()) if (old.name == RootName) UnityEngine.Object.DestroyImmediate(old);
                var root = new GameObject(RootName);
                var terrain = TerrainColliders(scene);
                GradeVerge(terrain); Physics.SyncTransforms();
                var grass = new Dictionary<Vector2Int, ForestPrefabBatcher>();
                var solid = new Dictionary<Vector2Int, ForestPrefabBatcher>();
                var random = new System.Random(614733);
                var grassSources = Load("GrassFlowersPreFabs/grass_1a.prefab", "GrassFlowersPreFabs/grass_1b.prefab");
                var plants = Load("GrassFlowersPreFabs/Plant_1a.prefab", "GrassFlowersPreFabs/Plant_2a.prefab", "GrassFlowersPreFabs/Plant_3a.prefab");
                var bushes = Load("GrassFlowersPreFabs/Bush_1a.prefab", "GrassFlowersPreFabs/Bush_2a.prefab", "GrassFlowersPreFabs/Bush_3a.prefab");
                var rocks = Load("RocksPreFabs/rock_1a.prefab", "RocksPreFabs/rock_2a.prefab", "RocksPreFabs/rock_3a.prefab");
                int grassCount = 0, plantCount = 0;
                // Dense overlapping masses and irregular trail shoulders, never a uniform sparse grid.
                for (float z = 13; z < 61; z += 0.68f)
                    for (float x = -28; x < 28; x += 0.7f)
                    {
                        float px = x + Range(random, -0.3f, 0.3f), pz = z + Range(random, -0.3f, 0.3f);
                        float shoulder = 5.3f + Mathf.PerlinNoise(1.1f, pz * 0.18f) * 1.1f;
                        if (Mathf.Abs(px) < shoulder || random.NextDouble() < 0.1) continue;
                        if (!Ground(terrain, px, pz, out Vector3 point)) continue;
                        float patch = Mathf.PerlinNoise((px + 80) * 0.14f, pz * 0.14f);
                        float height = Mathf.Lerp(0.28f, 0.62f, patch) * Range(random, 0.8f, 1.16f);
                        Add(grass, grassSources[random.Next(grassSources.Length)], point, height, random, 1.15f); grassCount++;
                    }
                foreach (var patch in FernPatches)
                {
                    for (int i = 0; i < 34; i++)
                    {
                        float angle = Range(random, 0, Mathf.PI * 2), radius = Mathf.Sqrt((float)random.NextDouble()) * 3.8f;
                        if (!Ground(terrain, patch.x + Mathf.Cos(angle) * radius, patch.y + Mathf.Sin(angle) * radius, out var point)) continue;
                        Add(grass, plants[random.Next(plants.Length)], point, Range(random, 0.65f, 1.25f), random, 1.05f); plantCount++;
                    }
                    if (Ground(terrain, patch.x, patch.y, out var centre))
                    {
                        var concealment = new GameObject("Dense fern concealment"); concealment.transform.SetParent(root.transform, false);
                        concealment.transform.position = centre + Vector3.up * 0.65f;
                        var volume = concealment.AddComponent<BoxCollider>(); volume.isTrigger = true; volume.size = new Vector3(6, 1.3f, 6);
                        concealment.AddComponent<PrototypeGrass>();
                    }
                }
                for (int i = 0; i < 94; i++)
                {
                    float x = (i % 2 == 0 ? -1 : 1) * Range(random, 9, 27), z = Range(random, 15, 60);
                    if (Ground(terrain, x, z, out var point)) Add(grass, bushes[random.Next(bushes.Length)], point, Range(random, 0.7f, 1.5f), random);
                }
                foreach (var cluster in new[] { new Vector2(-18, 28), new Vector2(-23, 40), new Vector2(19, 35), new Vector2(23, 53) })
                    for (int i = 0; i < 4; i++)
                        if (Ground(terrain, cluster.x + Range(random, -2.4f, 2.4f), cluster.y + Range(random, -2, 2), out var point))
                            Add(solid, rocks[random.Next(rocks.Length)], point - Vector3.up * 0.12f, Range(random, 0.8f, 2.1f), random);
                for (int i = 0; i < 90; i++)
                    if (Ground(terrain, (i % 2 == 0 ? -1 : 1) * Range(random, 4.8f, 7.1f), Range(random, 15, 60), out var point))
                        Add(grass, rocks[i % rocks.Length], point, Range(random, 0.045f, 0.15f), random);

                // Dress the existing cover block while retaining its authoritative gameplay collider.
                foreach (var item in scene.GetRootGameObjects()) if (item.name == "Rock cover")
                {
                    var renderer = item.GetComponent<Renderer>(); if (renderer != null) renderer.enabled = false;
                    if (Ground(terrain, -8, 23, out var point)) Add(solid, rocks[0], point, 3.15f, random, 1.25f);
                }
                AddRedwood(root.transform, solid, terrain, new Vector2(-14, 35), 37, 5.1f, 17);
                AddRedwood(root.transform, solid, terrain, new Vector2(17, 56), 43, 5.8f, 143);
                Save(grass, root.transform, "Groundcover", false, false);
                Save(solid, root.transform, "Rock and crown", true, true);
                SetNightFill(scene);
                AssetDatabase.SaveAssets(); EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
                File.WriteAllText("hero-environment-result.txt", "Generated reference hero section: " + grassCount + " grass clumps, " + plantCount + " large plants; three dense concealment volumes. Actual neutral/night visual review and route checks remain required.");
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
        }

        /// <summary>Short grass forms decorative patches around the southern trail.
        /// The separate fern triggers own gameplay concealment.</summary>
        public static void PlantVerge(Scene scene, Transform parent)
        {
            var terrain = TerrainColliders(scene);
            var routes = new List<Bounds>();
            foreach (var root in scene.GetRootGameObjects())
                foreach (var road in root.GetComponentsInChildren<Renderer>())
                    if (road.name.StartsWith("Dirt route", StringComparison.Ordinal)) routes.Add(road.bounds);
            var sources = Load("GrassFlowersPreFabs/grass_1a.prefab", "GrassFlowersPreFabs/grass_1b.prefab");
            var cells = new Dictionary<Vector2Int, ForestPrefabBatcher>();
            var rng = new System.Random(8181);
            for (int i = 0; i < 12000; i++)
            {
                float x = Range(rng, -30, 30), z = Range(rng, 13, 61);
                float patch = Mathf.PerlinNoise(x * 0.23f + 30, z * 0.23f);
                if (patch < 0.32f || !Ground(terrain, x, z, out var point)) continue;
                bool onRoad = false;
                foreach (var road in routes)
                    if (x >= road.min.x && x <= road.max.x && z >= road.min.z && z <= road.max.z)
                    { onRoad = true; break; }
                if (!onRoad) Add(cells, sources[rng.Next(sources.Length)], point,
                    Range(rng, 0.22f, 0.56f) * (0.5f + patch), rng, 1.45f);
            }
            Save(cells, parent, "TrailGrass", false, false);
        }

        private static void Add(Dictionary<Vector2Int, ForestPrefabBatcher> batches, GameObject prefab, Vector3 point, float height, System.Random random, float width = 1)
        {
            var key = new Vector2Int(Mathf.FloorToInt(point.x / 12), Mathf.FloorToInt(point.z / 12));
            if (!batches.TryGetValue(key, out var batch)) batches[key] = batch = new ForestPrefabBatcher(Folder + "/Batches");
            batch.Add(prefab, ForestPrefabBatcher.Placement(prefab, point, height, Range(random, 0, 360), width));
        }

        private static void Save(Dictionary<Vector2Int, ForestPrefabBatcher> batches, Transform root, string label, bool shadows, bool collision)
        {
            foreach (var pair in batches)
            {
                var group = new GameObject(label + " " + pair.Key).transform; group.SetParent(root, false);
                foreach (var renderer in pair.Value.Save(group, label + "_" + pair.Key.x + "_" + pair.Key.y, shadows))
                    if (collision) { var collider = renderer.gameObject.AddComponent<MeshCollider>(); collider.sharedMesh = renderer.GetComponent<MeshFilter>().sharedMesh; }
            }
        }

        private static void AddRedwood(Transform root, Dictionary<Vector2Int, ForestPrefabBatcher> batches, Collider[] terrain, Vector2 point, float height, float diameter, float yaw)
        {
            if (!Ground(terrain, point.x, point.y, out var ground)) return;
            var log = Load("LogsPreFabs/treelog_1a.prefab")[0]; var bounds = ForestPrefabBatcher.LocalBounds(log);
            Vector3 axis = bounds.size.x >= bounds.size.y && bounds.size.x >= bounds.size.z ? Vector3.right : bounds.size.z >= bounds.size.y ? Vector3.forward : Vector3.up;
            Quaternion upright = Quaternion.FromToRotation(axis, Vector3.up);
            Vector3 rotated = Abs(upright * new Vector3(bounds.size.x, 0, 0)) + Abs(upright * new Vector3(0, bounds.size.y, 0)) + Abs(upright * new Vector3(0, 0, bounds.size.z));
            var matrix = Matrix4x4.TRS(ground + Vector3.up * (height * 0.5f), Quaternion.Euler(0, yaw, 0), new Vector3(diameter / rotated.x, height / rotated.y, diameter / rotated.z)) * Matrix4x4.Rotate(upright) * Matrix4x4.Translate(-bounds.center);
            // Column vectors rotate before the world-aligned scale in TRS * upright. Verify the
            // transformed source bounds rather than relying on an assumed importer long axis.
            float low = float.MaxValue, high = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = bounds.center + Vector3.Scale(bounds.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                float y = matrix.MultiplyPoint3x4(corner).y; low = Mathf.Min(low, y); high = Mathf.Max(high, y);
            }
            if (Mathf.Abs(high - low - height) > 0.05f || Mathf.Abs(low - ground.y) > 0.05f)
                throw new InvalidOperationException("Framing redwood fit failed its measured height/grounding check.");
            var batch = new ForestPrefabBatcher(Folder + "/Trees"); batch.Add(log, matrix);
            var crown = Load("TreesPreFabs/tree_5a.prefab")[0]; batch.Add(crown, ForestPrefabBatcher.Placement(crown, ground + Vector3.up * (height - 12), 25, yaw, 1.1f));
            batch.Save(root, "Redwood_" + point.x + "_" + point.y, true);
            var trunk = new GameObject("Framing redwood collision"); trunk.transform.SetParent(root, false); trunk.transform.position = ground;
            var collider = trunk.AddComponent<CapsuleCollider>(); collider.radius = diameter * 0.45f; collider.height = height; collider.center = Vector3.up * (height * 0.5f);
        }

        private static Vector3 Abs(Vector3 value) => new Vector3(Mathf.Abs(value.x), Mathf.Abs(value.y), Mathf.Abs(value.z));
        private static float Range(System.Random random, float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());
        private static GameObject[] Load(params string[] names)
        {
            var result = new GameObject[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                result[i] = AssetDatabase.LoadAssetAtPath<GameObject>(Prefabs + names[i]);
                if (result[i] == null) throw new FileNotFoundException("Missing existing forest prefab", names[i]);
            }
            return result;
        }
        private static Collider[] TerrainColliders(Scene scene)
        {
            var result = new List<Collider>();
            foreach (var root in scene.GetRootGameObjects()) foreach (var collider in root.GetComponentsInChildren<MeshCollider>())
                if (collider.name.IndexOf("shaped forest terrain", StringComparison.OrdinalIgnoreCase) >= 0) result.Add(collider);
            if (result.Count == 0) throw new InvalidOperationException("Generated terrain is missing.");
            return result.ToArray();
        }
        private static bool Ground(Collider[] terrain, float x, float z, out Vector3 point)
        {
            foreach (var collider in terrain) if (collider.Raycast(new Ray(new Vector3(x, 100, z), Vector3.down), out var hit, 150)) { point = hit.point; return true; }
            point = default; return false;
        }
        private static void GradeVerge(Collider[] terrain)
        {
            var roadBounds = new List<Bounds>();
            foreach (var root in terrain[0].gameObject.scene.GetRootGameObjects())
                foreach (var road in root.GetComponentsInChildren<Collider>(true))
                    if (road.name.StartsWith("Dirt route -", StringComparison.Ordinal))
                    {
                        var bounds = road.bounds; bounds.Expand(new Vector3(5, 2, 5)); roadBounds.Add(bounds);
                    }
            foreach (var collider in terrain)
            {
                if (!collider.name.StartsWith("South", StringComparison.Ordinal)) continue;
                var filter = collider.GetComponent<MeshFilter>(); var mesh = filter.sharedMesh;
                string path = Folder + "/SouthTerrainBaseline.asset";
                var baseline = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (baseline == null) { baseline = UnityEngine.Object.Instantiate(mesh); AssetDatabase.CreateAsset(baseline, path); }
                if (baseline.vertexCount != mesh.vertexCount) throw new InvalidOperationException("Hero terrain baseline topology changed; review regeneration deliberately.");
                var vertices = baseline.vertices;
                for (int i = 0; i < vertices.Length; i++)
                {
                    Vector3 v = vertices[i]; float x = Mathf.Abs(v.x);
                    if (x < 8.5f || x > 29 || v.z < 12 || v.z > 62) continue;
                    bool besideRoad = false;
                    foreach (var road in roadBounds)
                        if (road.Contains(new Vector3(v.x, road.center.y, v.z))) { besideRoad = true; break; }
                    if (besideRoad) continue;
                    float verge = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(8.5f, 18, x));
                    float edge = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(12, 20, v.z)) * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(62, 54, v.z));
                    vertices[i].y += verge * edge * (0.2f + Mathf.PerlinNoise(v.x * 0.16f + 80, v.z * 0.14f) * 0.85f);
                }
                mesh.vertices = vertices; mesh.RecalculateNormals(); mesh.RecalculateBounds(); EditorUtility.SetDirty(mesh);
                var meshCollider = (MeshCollider)collider; meshCollider.sharedMesh = null; meshCollider.sharedMesh = mesh;
            }
        }
        private static void SetNightFill(Scene scene)
        {
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.105f, 0.13f, 0.18f); RenderSettings.ambientIntensity = 1;
            foreach (var root in scene.GetRootGameObjects()) foreach (var light in root.GetComponentsInChildren<Light>())
                if (light.type == LightType.Directional) { light.intensity = 0.48f; light.color = new Color(0.62f, 0.74f, 0.94f); }
        }
    }
}
