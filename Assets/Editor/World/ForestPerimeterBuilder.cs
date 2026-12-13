using System;
using System.Collections.Generic;
using System.IO;
using ClawCanopy.EditorTools;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Builds the distant forest boundary from the project's tree, timber, fern, bush, grass and plant
    /// prefabs. Apply requires a loaded LoggingForestBlockout and changes only its generated perimeter
    /// root. It creates static, spatially bounded combined render meshes; source prefabs are never edited.
    /// There are no individual colliders, lights or runtime scripts on perimeter vegetation.
    /// </summary>
    public static class ForestPerimeterBuilder
    {
        private const string ScenePath = "Assets/Scenes/LoggingForestBlockout.unity";
        private const string RootName = "Generated Forest Perimeter";
        private const string OutputFolder = "Assets/Art/ForestEnvironment/Perimeter";
        private const string ForestPrefabs = "Assets/lineAcross_ENV.forest/Prefabs/";
        private const string Nature = "Assets/polyperfect/Low Poly Animated Dinosaurs/- Prefabs/Nature/";
        private const float SectorSize = 55f;
        private const float CrownLift = 25f;
        private const int Seed = 73912;

        private static readonly string[] TreePaths =
        {
            ForestPrefabs + "TreesPreFabs/tree_1a.prefab",
            ForestPrefabs + "TreesPreFabs/tree_2a.prefab",
            ForestPrefabs + "TreesPreFabs/tree_3a.prefab",
            ForestPrefabs + "TreesPreFabs/tree_5a.prefab",
            ForestPrefabs + "TreesPreFabs/tree_6a.prefab"
        };
        private static readonly string TrunkPath = ForestPrefabs + "LogsPreFabs/treelog_1a.prefab";
        private static readonly string[] CoverPaths =
        {
            Nature + "Fern_Prehistoric.prefab",
            Nature + "Bush_Prehistoric.prefab",
            Nature + "Bush_Cycad_Prehistoric.prefab",
            ForestPrefabs + "GrassFlowersPreFabs/Bush_1a.prefab",
            ForestPrefabs + "GrassFlowersPreFabs/Bush_2a.prefab",
            ForestPrefabs + "GrassFlowersPreFabs/Bush_3a.prefab",
            ForestPrefabs + "GrassFlowersPreFabs/grass_1a.prefab",
            ForestPrefabs + "GrassFlowersPreFabs/grass_1b.prefab",
            ForestPrefabs + "GrassFlowersPreFabs/Plant_1a.prefab",
            ForestPrefabs + "GrassFlowersPreFabs/Plant_2a.prefab",
            ForestPrefabs + "GrassFlowersPreFabs/Plant_3a.prefab"
        };

        private sealed class Sector
        {
            public readonly ForestPrefabBatcher batch = new ForestPrefabBatcher(OutputFolder);
            public bool castShadows;
            public int sourceInstances;
        }

        private struct TreeSite
        {
            public Vector3 ground;
            public float yaw;
        }

        /// <summary>
        /// Populates the perimeter root in an already loaded, clean destination scene. Saving and scene
        /// lifetime are left to the caller; the RecoveryYard source is never opened or modified here.
        /// </summary>
        public static void Apply()
        {
            Scene scene = SceneManager.GetSceneByPath(ScenePath);
            if (!scene.IsValid() || !scene.isLoaded)
                throw new InvalidOperationException("Load LoggingForestBlockout additively before applying its forest perimeter.");
            if (scene.isDirty)
                throw new InvalidOperationException("Save or discard LoggingForestBlockout edits before rebuilding its generated perimeter.");

            GameObject old = FindRoot(scene);
            if (old != null) UnityEngine.Object.DestroyImmediate(old);
            var root = new GameObject(RootName);
            SceneManager.MoveGameObjectToScene(root, scene);

            Directory.CreateDirectory(OutputFolder);
            AssetDatabase.Refresh();
            var trees = LoadAll(TreePaths);
            var trunk = Load(TrunkPath);
            var cover = LoadAll(CoverPaths);
            AddSupportBands(root.transform);
            ValidatePrefabs(trees, trunk, cover);
            var sectors = new Dictionary<Vector2Int, Sector>();
            int treeCount = BuildTreeRing(sectors, trees, trunk);
            int coverCount = BuildUnderstory(sectors, cover);

            foreach (var pair in sectors)
                pair.Value.batch.Save(root.transform, "Perimeter_" + pair.Key.x + "_" + pair.Key.y, pair.Value.castShadows);

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("Prefab forest perimeter built: " + treeCount + " redwood/conifer sites, " + coverCount +
                      " real fern/bush/grass/plant placements, " + sectors.Count +
                      " bounded sectors. Source UVs/material appearance use existing prefabs. Geometry counts only; not a visual-quality or FPS pass.");
        }

        private static void ValidatePrefabs(GameObject[] trees, GameObject trunk, GameObject[] cover)
        {
            // Load and validate all contributors before adding any mesh data to a sector.
            if (trunk == null) throw new FileNotFoundException("Existing treelog prefab is missing.", TrunkPath);
            foreach (GameObject prefab in trees) if (prefab == null) throw new FileNotFoundException("An existing forest tree prefab is missing.");
            foreach (GameObject prefab in cover) if (prefab == null) throw new FileNotFoundException("An existing forest understory prefab is missing.");
        }

        private static int BuildTreeRing(Dictionary<Vector2Int, Sector> sectors, GameObject[] trees, GameObject trunk)
        {
            var sites = MakeTreeSites();
            var random = new System.Random(Seed + 1);
            foreach (TreeSite site in sites)
            {
                int cellX = Mathf.FloorToInt(site.ground.x / SectorSize);
                int cellZ = Mathf.FloorToInt(site.ground.z / SectorSize);
                Sector sector = GetSector(sectors, cellX, cellZ);
                int treeIndex = random.Next(trees.Length);
                GameObject crown = trees[treeIndex];
                float trunkHeight = 32f + (float)random.NextDouble() * 8f;
                float diameter = 5.4f + (float)random.NextDouble() * 1.8f;
                float crownHeight = 24f + (float)random.NextDouble() * 9f;
                float crownWidth = 0.94f + (float)random.NextDouble() * 0.36f;

                sector.batch.Add(trunk, UprightTrunkPlacement(trunk, site.ground, diameter, trunkHeight, site.yaw));
                sector.batch.Add(crown, ForestPrefabBatcher.Placement(crown,
                    site.ground + Vector3.up * CrownLift, crownHeight, site.yaw, crownWidth));
                sector.sourceInstances += 2;
            }
            return sites.Count;
        }

        private static List<TreeSite> MakeTreeSites()
        {
            var random = new System.Random(Seed);
            var result = new List<TreeSite>(220);
            // Two irregular rows on each wall. The inside row begins just beyond the 300m play slab.
            for (int side = -1; side <= 1; side += 2)
            for (int row = 0; row < 2; row++)
            for (float z = -43f + row * 5f; z <= 180f; z += 11f + (float)random.NextDouble() * 4f)
            {
                float x = side * (156f + row * 14f + (float)random.NextDouble() * 4f);
                Vector3 ground = new Vector3(x, -0.08f, z + (float)random.NextDouble() * 3f - 1.5f);
                result.Add(new TreeSite { ground = ground, yaw = (float)random.NextDouble() * 360f });
            }

            // The north and south walls overlap the side rows at their corners for a closed silhouette.
            for (int row = 0; row < 2; row++)
            for (float x = -190f + row * 5f; x <= 190f; x += 11f + (float)random.NextDouble() * 4f)
            {
                float nx = x + (float)random.NextDouble() * 3f - 1.5f;
                float northZ = 178f + row * 14f + (float)random.NextDouble() * 4f;
                float southZ = -65f - row * 14f - (float)random.NextDouble() * 4f;
                result.Add(new TreeSite { ground = new Vector3(nx, -0.08f, northZ), yaw = (float)random.NextDouble() * 360f });
                result.Add(new TreeSite { ground = new Vector3(nx, -0.08f, southZ), yaw = (float)random.NextDouble() * 360f });
            }
            return result;
        }

        private static int BuildUnderstory(Dictionary<Vector2Int, Sector> sectors, GameObject[] cover)
        {
            var random = new System.Random(Seed + 2);
            int placed = 0;
            // Repeated overlapping broad ferns, cycads, shrubs, and grass keep gaps closed at ground level.
            const int targetCount = 760;
            for (int i = 0; i < targetCount; i++)
            {
                Vector3 ground = RandomCoverPoint(random);
                int index = ChooseCover(random, cover.Length);
                GameObject prefab = cover[index];
                string name = prefab.name;
                float height = name.IndexOf("Fern", StringComparison.OrdinalIgnoreCase) >= 0 ? 2.7f + (float)random.NextDouble() * 1.3f :
                    name.IndexOf("Bush", StringComparison.OrdinalIgnoreCase) >= 0 ? 2.0f + (float)random.NextDouble() * 1.6f :
                    1.25f + (float)random.NextDouble() * 1.35f;
                float width = name.IndexOf("grass", StringComparison.OrdinalIgnoreCase) >= 0 ? 1.5f + (float)random.NextDouble() * 0.6f :
                    1.2f + (float)random.NextDouble() * 0.55f;
                float yaw = (float)random.NextDouble() * 360f;
                int cellX = Mathf.FloorToInt(ground.x / SectorSize);
                int cellZ = Mathf.FloorToInt(ground.z / SectorSize);
                Sector sector = GetSector(sectors, cellX, cellZ);
                sector.batch.Add(prefab, ForestPrefabBatcher.Placement(prefab, ground, height, yaw, width));
                sector.sourceInstances++;
                placed++;
            }
            return placed;
        }

        private static int ChooseCover(System.Random random, int count)
        {
            // Ferns and broad cycads dominate; grasses/plants break up the repeated leaf silhouette.
            int roll = random.Next(100);
            if (roll < 48) return 0;
            if (roll < 68) return 1;
            if (roll < 82) return 2;
            return 3 + random.Next(count - 3);
        }

        private static Vector3 RandomCoverPoint(System.Random random)
        {
            double region = random.NextDouble();
            float x, z;
            if (region < 0.34)
            {
                int side = random.Next(2) == 0 ? -1 : 1;
                x = side * (152f + (float)random.NextDouble() * 37f);
                z = -54f + (float)random.NextDouble() * 249f;
            }
            else if (region < 0.67)
            {
                x = -203f + (float)random.NextDouble() * 406f;
                z = 174f + (float)random.NextDouble() * 47f;
            }
            else
            {
                x = -203f + (float)random.NextDouble() * 406f;
                z = -104f + (float)random.NextDouble() * 47f;
            }
            return new Vector3(x, -0.08f, z);
        }

        private static Vector3 LongAxis(Bounds bounds)
        {
            Vector3 size = bounds.size;
            if (size.x >= size.y && size.x >= size.z) return Vector3.right;
            if (size.y >= size.z) return Vector3.up;
            return Vector3.forward;
        }

        private static Matrix4x4 UprightTrunkPlacement(GameObject prefab, Vector3 ground, float diameter, float height, float yaw)
        {
            Bounds bounds = ForestPrefabBatcher.LocalBounds(prefab);
            Vector3 size = bounds.size;
            Vector3 longAxis = LongAxis(bounds);
            Quaternion upright = Quaternion.FromToRotation(longAxis, Vector3.up);
            Quaternion rotation = Quaternion.Euler(0, yaw, 0) * upright;
            Vector3 scale = Vector3.one;
            Vector3[] axes = { Vector3.right, Vector3.up, Vector3.forward };
            float[] dimensions = { size.x, size.y, size.z };
            for (int i = 0; i < axes.Length; i++)
            {
                Vector3 worldAxis = rotation * axes[i];
                float target = Mathf.Abs(worldAxis.y) > 0.5f ? height : diameter;
                float current = Mathf.Max(0.001f, dimensions[i]);
                if (i == 0) scale.x = target / current;
                else if (i == 1) scale.y = target / current;
                else scale.z = target / current;
            }

            Vector3 anchor = bounds.center;
            if (longAxis == Vector3.right) anchor.x = bounds.min.x;
            else if (longAxis == Vector3.up) anchor.y = bounds.min.y;
            else anchor.z = bounds.min.z;
            return Matrix4x4.TRS(ground, rotation, scale) * Matrix4x4.Translate(-anchor);
        }

        private static Sector GetSector(Dictionary<Vector2Int, Sector> sectors, int x, int z)
        {
            var key = new Vector2Int(x, z);
            if (sectors.TryGetValue(key, out Sector found)) return found;
            float centerX = (x + 0.5f) * SectorSize;
            float centerZ = (z + 0.5f) * SectorSize;
            bool far = Mathf.Abs(centerX) > 165f || centerZ < -58f || centerZ > 170f;
            var sector = new Sector { castShadows = !far };
            sectors.Add(key, sector);
            return sector;
        }

        private static void AddSupportBands(Transform parent)
        {
            Material ground = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/ForestEnvironment/Materials/ForestGround.mat");
            if (ground == null) throw new FileNotFoundException("Existing forest ground material is unavailable; build the forest asset pass first.");
            const float top = -0.075f;
            int segment = 0;
            for (float z = -105; z < 225; z += 55)
            {
                float end = Mathf.Min(z + 55, 225);
                AddGroundQuad(parent, ground, "support_west_" + segment++, -205, -150, z, end, top);
                AddGroundQuad(parent, ground, "support_east_" + segment++, 150, 205, z, end, top);
            }
            segment = 0;
            for (float x = -150; x < 150; x += 55)
            {
                float end = Mathf.Min(x + 55, 150);
                AddGroundQuad(parent, ground, "support_south_" + segment++, x, end, -105, -32, top);
                AddGroundQuad(parent, ground, "support_north_" + segment++, x, end, 170, 225, top);
            }
        }

        private static void AddGroundQuad(Transform parent, Material material, string name, float minX, float maxX, float minZ, float maxZ, float y)
        {
            Vector3[] vertices =
            {
                new Vector3(minX,y,minZ), new Vector3(minX,y,maxZ),
                new Vector3(maxX,y,maxZ), new Vector3(maxX,y,minZ)
            };
            int[] triangles = { 0,1,2, 0,2,3 };
            Vector2[] uv = { new Vector2(minX/9,minZ/9), new Vector2(minX/9,maxZ/9),
                new Vector2(maxX/9,maxZ/9), new Vector2(maxX/9,minZ/9) };
            var mesh = new Mesh { name = name };
            mesh.vertices = vertices; mesh.triangles = triangles; mesh.uv = uv; mesh.RecalculateNormals(); mesh.RecalculateBounds();
            string path = OutputFolder + "/" + name + ".asset";
            Mesh saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (saved == null) { AssetDatabase.CreateAsset(mesh, path); saved = mesh; }
            else { EditorUtility.CopySerialized(mesh, saved); EditorUtility.SetDirty(saved); UnityEngine.Object.DestroyImmediate(mesh); }
            var go = new GameObject(name); go.transform.SetParent(parent, false); go.isStatic = true;
            go.AddComponent<MeshFilter>().sharedMesh = saved;
            var renderer = go.AddComponent<MeshRenderer>(); renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = true;
        }

        private static GameObject[] LoadAll(string[] paths)
        {
            var loaded = new GameObject[paths.Length];
            for (int i = 0; i < paths.Length; i++) loaded[i] = Load(paths[i]);
            return loaded;
        }

        private static GameObject Load(string path)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) throw new FileNotFoundException("Required existing forest prefab is missing.", path);
            return prefab;
        }

        private static GameObject FindRoot(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
                if (root.name == RootName) return root;
            return null;
        }
    }
}
