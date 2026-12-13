using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Adds a distant, static forest silhouette ring to the generated LoggingForestBlockout scene.
    /// Apply edits only the generator-owned perimeter root in an already loaded destination scene;
    /// it never saves, opens, closes, or modifies the RecoveryYard source. Call it before saving the
    /// additive destination scene. Canopy meshes are combined into bounded sectors with MeshRenderers,
    /// no individual colliders or lights; only farthest rings disable shadow casting.
    /// </summary>
    public static class ForestPerimeterBuilder
    {
        private const string ScenePath = "Assets/Scenes/LoggingForestBlockout.unity";
        private const string OwnedRootName = "Generated Forest Perimeter";
        private const string MeshFolder = "Assets/Art/ForestEnvironment/Perimeter";
        private const int Seed = 73912;

        private struct TreeInstance
        {
            public Vector3 position;
            public float trunkRadius;
            public float height;
            public float canopyRadius;
            public float rotation;
            public int kind;
        }

        /// <summary>
        /// Rebuilds only the generator-owned perimeter root in LoggingForestBlockout. Requires that
        /// destination scene already be loaded, and deliberately leaves saving to the caller.
        /// </summary>
        public static void Apply()
        {
            Scene scene = SceneManager.GetSceneByPath(ScenePath);
            if (!scene.IsValid() || !scene.isLoaded)
                throw new InvalidOperationException("Load LoggingForestBlockout additively before applying its perimeter.");
            if (scene.isDirty)
                throw new InvalidOperationException("Save or discard existing LoggingForestBlockout edits before rebuilding its generated perimeter.");

            GameObject prior = FindOwnedRoot(scene);
            if (prior != null) UnityEngine.Object.DestroyImmediate(prior);
            var root = new GameObject(OwnedRootName);
            SceneManager.MoveGameObjectToScene(root, scene);
            Directory.CreateDirectory(MeshFolder);
            AssetDatabase.Refresh();

            Material bark = FindMaterial("Redwood", new Color(0.22f, 0.09f, 0.055f));
            Material foliage = FindMaterial("Fern", new Color(0.08f, 0.19f, 0.09f));
            Material soil = FindMaterial("ForestSoil", new Color(0.12f, 0.16f, 0.11f));
            var instances = BuildInstances();
            BuildEarthSkirt(root, soil);
            BuildSectors(root.transform, instances, bark, foliage);
            AssetDatabase.SaveAssets();

            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("Forest perimeter rebuilt in the loaded blockout scene: " + instances.Count +
                      " deterministic silhouettes, 4 rows/layers, 0 per-tree colliders/lights. This is geometry accounting, not an FPS claim.");
        }

        private static GameObject FindOwnedRoot(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
                if (root.name == OwnedRootName) return root;
            return null;
        }

        private static List<TreeInstance> BuildInstances()
        {
            var random = new System.Random(Seed);
            var trees = new List<TreeInstance>(650);
            // Side walls: irregular staggered rows begin outside the original forest slab.
            for (int side = -1; side <= 1; side += 2)
            {
                for (int row = 0; row < 3; row++)
                for (float z = -42f + row * 4.3f; z <= 180f; z += 8.5f + (float)random.NextDouble() * 3.7f)
                {
                    float x = side * (156f + row * 9.5f + (float)random.NextDouble() * 10f);
                    AddTree(trees, random, new Vector3(x, 0, z), row);
                }
            }
            // North wall leaves the far road end visually enclosed without placing trunks on the road.
            for (int row = 0; row < 3; row++)
            for (float x = -190f + row * 4f; x <= 190f; x += 9f + (float)random.NextDouble() * 4f)
                AddTree(trees, random, new Vector3(x, 0, 178f + row * 10f + (float)random.NextDouble() * 7f), row);

            // South wall begins below the existing base terrain and closes the whole perimeter.
            for (int row = 0; row < 3; row++)
            for (float x = -190f + row * 4f; x <= 190f; x += 9f + (float)random.NextDouble() * 4f)
            {
                float z = -65f - row * 10f - (float)random.NextDouble() * 7f;
                AddTree(trees, random, new Vector3(x, 0, z), row);
            }
            return trees;
        }

        private static void AddTree(List<TreeInstance> trees, System.Random random, Vector3 position, int row)
        {
            int kind = random.Next(0, 3);
            float radius = kind == 0 ? 2.3f + (float)random.NextDouble() * 2.3f : 1.2f + (float)random.NextDouble() * 1.4f;
            float height = kind == 0 ? 41f + (float)random.NextDouble() * 21f : 25f + (float)random.NextDouble() * 17f;
            float canopy = (kind == 0 ? 7.5f : 4.8f) + (float)random.NextDouble() * 4.6f;
            position.x += (float)random.NextDouble() * 4f - 2f;
            position.z += (float)random.NextDouble() * 4f - 2f;
            trees.Add(new TreeInstance {
                position = position, trunkRadius = radius, height = height, canopyRadius = canopy,
                rotation = (float)random.NextDouble() * 360f, kind = kind
            });
        }

        private static void BuildEarthSkirt(GameObject parent, Material soil)
        {
            // Horizontal non-colliding bands fill the visual gap outside the playable slabs, then
            // short vertical sections close the outer skyline. Splitting bounds keeps culling local.
            const float top = -0.08f;
            const float bottom = -1.4f;
            int index = 0;
            for (float z = -105f; z < 225f; z += 55f)
            {
                float zEnd = Mathf.Min(z + 55f, 225f);
                AddSkirtQuad(parent, soil, "ground_west_" + index++, new Vector3(-205,top,z), new Vector3(-205,top,zEnd), new Vector3(-150,top,zEnd), new Vector3(-150,top,z));
                AddSkirtQuad(parent, soil, "ground_east_" + index++, new Vector3(150,top,z), new Vector3(150,top,zEnd), new Vector3(205,top,zEnd), new Vector3(205,top,z));
            }
            index = 0;
            for (float x = -150f; x < 150f; x += 55f)
            {
                float xEnd = Mathf.Min(x + 55f, 150f);
                AddSkirtQuad(parent, soil, "ground_south_" + index++, new Vector3(x,top,-105), new Vector3(x,top,-32), new Vector3(xEnd,top,-32), new Vector3(xEnd,top,-105));
                AddSkirtQuad(parent, soil, "ground_north_" + index++, new Vector3(x,top,170), new Vector3(x,top,225), new Vector3(xEnd,top,225), new Vector3(xEnd,top,170));
            }

            index = 0;
            for (float z = -105; z < 225; z += 80)
            {
                float end = Mathf.Min(z + 80, 225);
                AddSkirtQuad(parent, soil, "wall_west_" + index, new Vector3(-205,bottom,z), new Vector3(-205,bottom,end), new Vector3(-205,0.1f,end), new Vector3(-205,0.1f,z));
                AddSkirtQuad(parent, soil, "wall_east_" + index++, new Vector3(205,bottom,end), new Vector3(205,bottom,z), new Vector3(205,0.1f,z), new Vector3(205,0.1f,end));
            }
            index = 0;
            for (float x = -205; x < 205; x += 80)
            {
                float end = Mathf.Min(x + 80, 205);
                AddSkirtQuad(parent, soil, "wall_north_" + index, new Vector3(x,bottom,225), new Vector3(end,bottom,225), new Vector3(end,0.1f,225), new Vector3(x,0.1f,225));
                AddSkirtQuad(parent, soil, "wall_south_" + index++, new Vector3(end,bottom,-105), new Vector3(x,bottom,-105), new Vector3(x,0.1f,-105), new Vector3(end,0.1f,-105));
            }
        }

        private static void AddSkirtQuad(GameObject parent, Material material, string name, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            var vertices = new List<Vector3>(); var triangles = new List<int>();
            AddQuad(vertices, triangles, a, b, c, d);
            var go = new GameObject("Perimeter " + name); go.transform.SetParent(parent.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = PersistMesh("perimeter_" + name, vertices, triangles);
            var renderer = go.AddComponent<MeshRenderer>(); renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private static void AddQuad(List<Vector3> vertices, List<int> triangles, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int start = vertices.Count; vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
            triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 3);
        }

        private static void BuildSectors(Transform parent, List<TreeInstance> trees, Material bark, Material foliage)
        {
            const float sectorWidth = 55f;
            const float sectorDepth = 55f;
            var groups = new Dictionary<Vector2Int, List<TreeInstance>>();
            foreach (TreeInstance tree in trees)
            {
                var key = new Vector2Int(Mathf.FloorToInt(tree.position.x / sectorWidth), Mathf.FloorToInt(tree.position.z / sectorDepth));
                if (!groups.TryGetValue(key, out List<TreeInstance> list)) groups[key] = list = new List<TreeInstance>();
                list.Add(tree);
            }
            foreach (var pair in groups)
            {
                // One sector mesh set only. The distant ring uses lower-poly silhouettes and does not
                // cast shadows, avoiding duplicate geometry and excessive nighttime shadow work.
                BuildSector(parent, pair.Key, pair.Value, bark, foliage, !SectorIsFar(pair.Key));
            }
        }

        private static bool SectorIsFar(Vector2Int key)
        {
            float x = (key.x + 0.5f) * 55f;
            float z = (key.y + 0.5f) * 55f;
            return Mathf.Abs(x) > 165f || z > 165f || z < -55f;
        }

        private static void BuildSector(Transform parent, Vector2Int key, List<TreeInstance> trees, Material bark, Material foliage, bool detailed)
        {
            var trunkVertices = new List<Vector3>(trees.Count * 24);
            var trunkTriangles = new List<int>(trees.Count * 36);
            var canopyVertices = new List<Vector3>(trees.Count * 12);
            var canopyTriangles = new List<int>(trees.Count * 18);
            foreach (TreeInstance tree in trees)
            {
                AddTrunk(trunkVertices, trunkTriangles, tree, detailed ? 7 : 5);
                AddCanopy(canopyVertices, canopyTriangles, tree, detailed);
            }
            GameObject sector = new GameObject("Silhouette sector " + key.x + " " + key.y + (detailed ? " near" : " far"));
            sector.transform.SetParent(parent, false);
            SetMesh(sector, "Trunks", trunkVertices, trunkTriangles, bark, detailed, key, "trunks");
            SetMesh(sector, "Canopy and lower jungle", canopyVertices, canopyTriangles, foliage, detailed, key, "foliage");
        }

        private static void SetMesh(GameObject parent, string name, List<Vector3> vertices, List<int> triangles, Material material, bool castShadows, Vector2Int key, string part)
        {
            if (vertices.Count == 0) return;
            string assetName = "sector_" + key.x + "_" + key.y + "_" + part;
            var mesh = PersistMesh(assetName, vertices, triangles);
            var go = new GameObject(name); go.transform.SetParent(parent.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>(); renderer.sharedMaterial = material;
            renderer.shadowCastingMode = castShadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = castShadows;
        }

        private static Mesh PersistMesh(string assetName, List<Vector3> vertices, List<int> triangles)
        {
            string path = MeshFolder + "/" + assetName + ".asset";
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh == null)
            {
                mesh = new Mesh { name = assetName };
                if (vertices.Count > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                AssetDatabase.CreateAsset(mesh, path);
            }
            else mesh.Clear();
            if (vertices.Count > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(vertices); mesh.SetTriangles(triangles, 0); mesh.RecalculateNormals();
            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        private static void AddTrunk(List<Vector3> vertices, List<int> triangles, TreeInstance tree, int sides)
        {
            int start = vertices.Count;
            float twist = tree.rotation * Mathf.Deg2Rad;
            for (int ring = 0; ring < 2; ring++)
            for (int i = 0; i < sides; i++)
            {
                float angle = twist + i * Mathf.PI * 2 / sides;
                float taper = ring == 0 ? 1.08f : 0.76f;
                vertices.Add(tree.position + new Vector3(Mathf.Cos(angle) * tree.trunkRadius * taper, ring == 0 ? 0 : tree.height, Mathf.Sin(angle) * tree.trunkRadius * taper));
            }
            for (int i = 0; i < sides; i++)
            {
                int a = start + i, b = start + (i + 1) % sides, c = start + sides + i, d = start + sides + (i + 1) % sides;
                triangles.Add(a); triangles.Add(c); triangles.Add(b); triangles.Add(b); triangles.Add(c); triangles.Add(d);
            }
        }

        private static void AddCanopy(List<Vector3> vertices, List<int> triangles, TreeInstance tree, bool detailed)
        {
            // Three flattened irregular octahedra create layered conifer/redwood crowns. Lower broad
            // lobes and low bushes give a jungle-edge silhouette and close visible gaps without lights.
            int lobes = detailed ? 3 : 2;
            AddLowerJungle(vertices, triangles, tree, detailed);
            for (int lobe = 0; lobe < lobes; lobe++)
            {
                float heightFraction = tree.kind == 0 ? (lobe == 0 ? 0.78f : lobe == 1 ? 0.94f : 1.06f) :
                    (lobe == 0 ? 0.48f : lobe == 1 ? 0.74f : 0.96f);
                float radiusScale = lobe == 0 ? 0.72f : lobe == 1 ? 0.95f : 0.62f;
                float centerY = tree.height * heightFraction;
                float radius = tree.canopyRadius * radiusScale * (tree.kind == 0 ? 1f : 0.83f);
                Vector3 center = tree.position + Vector3.up * centerY;
                int s = vertices.Count;
                vertices.Add(center + Vector3.up * radius * 0.9f);
                vertices.Add(center - Vector3.up * radius * 0.65f);
                for (int i = 0; i < 4; i++)
                {
                    float a = tree.rotation * Mathf.Deg2Rad + i * Mathf.PI / 2;
                    vertices.Add(center + new Vector3(Mathf.Cos(a) * radius, 0, Mathf.Sin(a) * radius));
                }
                for (int i = 0; i < 4; i++)
                {
                    int a = s + 2 + i, b = s + 2 + (i + 1) % 4;
                    triangles.Add(s); triangles.Add(b); triangles.Add(a);
                    triangles.Add(s + 1); triangles.Add(a); triangles.Add(b);
                }
            }
        }

        private static void AddLowerJungle(List<Vector3> vertices, List<int> triangles, TreeInstance tree, bool detailed)
        {
            int clumps = detailed ? 3 : 2;
            for (int i = 0; i < clumps; i++)
            {
                float angle = tree.rotation * Mathf.Deg2Rad + i * Mathf.PI * 2f / clumps;
                Vector3 offset = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * (tree.canopyRadius * 0.34f);
                Vector3 center = tree.position + offset + Vector3.up * (1.0f + (i % 2) * 0.55f);
                float radius = tree.canopyRadius * (0.38f + (i % 2) * 0.07f);
                AddOctahedron(vertices, triangles, center, radius, radius * 0.52f, tree.rotation + i * 31f);
            }
        }

        private static void AddOctahedron(List<Vector3> vertices, List<int> triangles, Vector3 center, float radius, float halfHeight, float rotation)
        {
            int s = vertices.Count;
            vertices.Add(center + Vector3.up * halfHeight);
            vertices.Add(center - Vector3.up * halfHeight);
            float twist = rotation * Mathf.Deg2Rad;
            for (int i = 0; i < 4; i++)
            {
                float a = twist + i * Mathf.PI / 2f;
                vertices.Add(center + new Vector3(Mathf.Cos(a) * radius, 0, Mathf.Sin(a) * radius));
            }
            for (int i = 0; i < 4; i++)
            {
                int a = s + 2 + i, b = s + 2 + (i + 1) % 4;
                triangles.Add(s); triangles.Add(b); triangles.Add(a);
                triangles.Add(s + 1); triangles.Add(a); triangles.Add(b);
            }
        }

        private static Material FindMaterial(string name, Color fallback)
        {
            // Distant silhouettes need matte owned materials. A broad name search previously
            // picked glossy prototype materials whose moon highlights washed the border gray.
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            string fallbackPath = MeshFolder + "/Perimeter_" + name + ".mat";
            Material persistent = AssetDatabase.LoadAssetAtPath<Material>(fallbackPath);
            var replacement = new Material(shader) { name = "Perimeter " + name, color = fallback };
            replacement.SetFloat("_Metallic", 0); replacement.SetFloat("_Smoothness", 0);
            replacement.SetFloat("_SpecularHighlights", 0); replacement.SetFloat("_EnvironmentReflections", 0);
            replacement.EnableKeyword("_SPECULARHIGHLIGHTS_OFF"); replacement.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            replacement.enableInstancing = true;
            if (persistent == null)
            {
                AssetDatabase.CreateAsset(replacement, fallbackPath);
                return replacement;
            }
            EditorUtility.CopySerialized(replacement, persistent);
            UnityEngine.Object.DestroyImmediate(replacement);
            EditorUtility.SetDirty(persistent);
            return persistent;
        }
    }
}
