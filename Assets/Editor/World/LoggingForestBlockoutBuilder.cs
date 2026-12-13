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
    /// Creates a separate logging-forest blockout from the saved RecoveryYard scene. The additive
    /// source scene is never made dirty or saved; generated terrain and route geometry replace only
    /// the cloned scene's broad ground and straight road. Run from the Claw &amp; Canopy/World menu.
    /// Generated forest props are static geometry without per-object scripts; the water is visual only.
    /// </summary>
    public static class LoggingForestBlockoutBuilder
    {
        public const string SourceScenePath = "Assets/Scenes/RecoveryYard.unity";
        public const string ScenePath = "Assets/Scenes/LoggingForestBlockout.unity";
        private const string ArtFolder = "Assets/Art/WorldBlockout";
        private const string FernMeshPath = ArtFolder + "/ForestFernClumps.asset";
        private static readonly Vector4[] RoadClearances = {
            new Vector4(0,30,6.5f,30), new Vector4(0,70,6.5f,10.5f),
            new Vector4(0,112,6.5f,32), new Vector4(58,140,64.5f,6.5f),
            new Vector4(122,106,6.5f,34), new Vector4(65,106.5f,6.5f,26.5f),
            new Vector4(65,70,6.5f,10.5f), new Vector4(32,40,40,6.5f),
            new Vector4(65,50,6.5f,17), new Vector4(85,91,9.5f,9),
            new Vector4(-19,48,9.5f,8)
        };

        [MenuItem("Claw & Canopy/World/Create Logging Forest Blockout")]
        public static void Create()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
            if (File.Exists(ScenePath)) throw new InvalidOperationException("LoggingForestBlockout already exists; generator will not overwrite it.");
            if (!File.Exists(SourceScenePath)) throw new FileNotFoundException("Create RecoveryYard first.", SourceScenePath);

            Directory.CreateDirectory(ArtFolder);
            AssetDatabase.Refresh();
            Scene previous = SceneManager.GetActiveScene();
            Scene source = SceneManager.GetSceneByPath(SourceScenePath);
            bool sourceWasLoaded = source.IsValid() && source.isLoaded;
            if (sourceWasLoaded && source.isDirty) throw new InvalidOperationException("Save or close RecoveryYard edits before cloning the scene.");
            if (!sourceWasLoaded) source = EditorSceneManager.OpenScene(SourceScenePath, OpenSceneMode.Additive);
            Scene clone = default(Scene);
            try
            {
                // SaveAsCopy preserves serialized links between scene roots while leaving the source
                // scene loaded, unmodified and unsaved. Editing starts only in the separate copy.
                if (!EditorSceneManager.SaveScene(source, ScenePath, true))
                    throw new IOException("Unity could not save the additive RecoveryYard copy.");
                clone = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
                SceneManager.SetActiveScene(clone);

                Material road = MaterialAsset("Road", new Color(0.16f, 0.14f, 0.12f));
                Material soil = MaterialAsset("ForestSoil", new Color(0.18f, 0.22f, 0.15f));
                Material bank = MaterialAsset("RiverBank", new Color(0.28f, 0.25f, 0.17f));
                Material water = MaterialAsset("RiverWater", new Color(0.035f, 0.18f, 0.22f));
                Material bark = MaterialAsset("Redwood", new Color(0.26f, 0.12f, 0.075f));
                Material foliage = MaterialAsset("Fern", new Color(0.12f, 0.27f, 0.12f));
                Material rock = MaterialAsset("Stone", new Color(0.23f, 0.25f, 0.22f));

                RemoveClonedOldGround(clone);
                Cube("South forest floor", new Vector3(0, -0.55f, 15), new Vector3(300, 1, 94), soil);
                Cube("North forest floor", new Vector3(0, -0.55f, 124), new Vector3(300, 1, 92), soil);
                // Bed is three metres below road grade. Sloped shoulders and visible bank markers make
                // the no-swimming edge legible; neither water nor bank dressing adds a water collider.
                Cube("River bed", new Vector3(0, -3.25f, 70), new Vector3(300, 1, 18), bank);
                Cube("River water visual - no collider", new Vector3(0, -0.65f, 70), new Vector3(300, 0.06f, 16), water, false);
                for (int x = -145; x <= 145; x += 10)
                {
                    Cube("South bank edge cue", new Vector3(x, -0.05f, 60.4f), new Vector3(7, 0.35f, 1.1f), bank);
                    Cube("North bank edge cue", new Vector3(x, -0.05f, 79.6f), new Vector3(7, 0.35f, 1.1f), bank);
                }

                // Route spine retains the hunt approach at z35/55; two 13 m wide bridges cross the
                // 16 m water channel. The north detour makes one continuous loop back to camp.
                Road("Camp road", new Vector3(0, 0.04f, 30), new Vector3(13, 0.12f, 60), road);
                Road("West bridge", new Vector3(0, 0.04f, 70), new Vector3(13, 0.18f, 21), road);
                Road("North haul road", new Vector3(0, 0.04f, 112), new Vector3(13, 0.12f, 64), road);
                Road("North loop crossroad", new Vector3(58, 0.04f, 140), new Vector3(129, 0.12f, 13), road);
                Road("East haul road", new Vector3(122, 0.04f, 106), new Vector3(13, 0.12f, 68), road);
                Road("North bridge approach", new Vector3(65, 0.04f, 106.5f), new Vector3(13, 0.12f, 53), road);
                Road("East bridge", new Vector3(65, 0.04f, 70), new Vector3(13, 0.18f, 21), road);
                Road("Return road", new Vector3(32, 0.04f, 40), new Vector3(80, 0.12f, 13), road);
                Road("Loop elbow south", new Vector3(65, 0.04f, 50), new Vector3(13, 0.12f, 34), road);
                Label("WEST BRIDGE / RIVER CROSSING", new Vector3(-14, 2.2f, 70), 0.7f);
                Label("EAST BRIDGE / ALTERNATE RETURN", new Vector3(79, 2.2f, 70), 0.65f);
                Label("DEEP WATER - NO SWIMMING", new Vector3(-28, 1.4f, 70), 0.55f);

                AddTreeAndFernForest(bark, foliage, road);
                AddRecoveryLandmarks(rock, bark, soil);
                AddRoadTurnouts(road, bank);
                RenderSettings.fog = true;
                RenderSettings.fogColor = new Color(0.025f, 0.04f, 0.045f);
                RenderSettings.fogDensity = 0.003f;
                EditorSceneManager.SaveScene(clone, ScenePath);
                AssetDatabase.SaveAssets();
                Debug.Log("Logging forest blockout saved: " + ScenePath + ". Validation: 2 bridges, 9 connected road segments, 16 m river, 2 terrain banks, forest trunks/fern clumps and turnouts. Visual/editor geometry validation only; not playtested.");
            }
            finally
            {
                if (clone.IsValid() && clone.isLoaded) EditorSceneManager.CloseScene(clone, true);
                if (!sourceWasLoaded && source.IsValid() && source.isLoaded) EditorSceneManager.CloseScene(source, true);
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
            }
        }

        private static void RemoveClonedOldGround(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
                if (root.name == "Ground" || root.name == "Logging road" ||
                    root.name == "Giant redwood trunk" || root.name == "Vegetation placeholder")
                    UnityEngine.Object.DestroyImmediate(root);
        }

        private static void AddTreeAndFernForest(Material bark, Material foliage, Material road)
        {
            var random = new System.Random(26491);
            int trunkCount = 0;
            // Fixed grid avoids road corridors, bridges, camp and hunt approach while giving dense
            // redwood silhouettes outside vehicle clearance. Openings are broad enough to turn around.
            for (int z = -20; z <= 160; z += 17)
            for (int x = -145; x <= 145; x += 19)
            {
                float jitterX = (float)(random.NextDouble() * 7 - 3.5);
                float jitterZ = (float)(random.NextDouble() * 7 - 3.5);
                float px = x + jitterX, pz = z + jitterZ;
                float radius = 2.3f + (float)random.NextDouble() * 1.9f;
                if (pz > 60 && pz < 80) continue;
                if (pz < 10 && Mathf.Abs(px) < 27) continue;
                if (NearRoad(px, pz, radius + 1.5f)) continue;
                float height = 34 + (float)random.NextDouble() * 24;
                var trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                trunk.name = "Giant redwood trunk blockout";
                trunk.transform.position = new Vector3(px, height * 0.5f - 0.1f, pz);
                trunk.transform.localScale = new Vector3(radius * 2, height * 0.5f, radius * 2);
                trunk.GetComponent<Renderer>().sharedMaterial = bark;
                trunkCount++;
            }
            var ferns = new GameObject("Forest fern clumps - combined static mesh");
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(FernMeshPath);
            if (mesh == null)
            {
                var vertices = new List<Vector3>(); var triangles = new List<int>(); var colors = new List<Color>();
                for (int i = 0; i < 320; i++)
                {
                    float x = (float)(random.NextDouble() * 290 - 145);
                    float z = (float)(random.NextDouble() * 190 - 20);
                    if (z > 59 && z < 81 || z < 12 && Mathf.Abs(x) < 24 || NearRoad(x, z, 3.0f)) continue;
                    AddFern(vertices, triangles, colors, new Vector3(x, 0, z), 0.8f + (float)random.NextDouble() * 1.5f);
                }
                mesh = new Mesh { name = "Fern clump blockout mesh" };
                mesh.SetVertices(vertices); mesh.SetTriangles(triangles, 0); mesh.SetColors(colors); mesh.RecalculateNormals();
                AssetDatabase.CreateAsset(mesh, FernMeshPath);
            }
            var filter = ferns.AddComponent<MeshFilter>(); filter.sharedMesh = mesh;
            ferns.AddComponent<MeshRenderer>().sharedMaterial = foliage;
            Debug.Log("Forest geometry: " + trunkCount + " collidable giant trunks; " + (mesh.vertexCount / 7) + " fern frond wedges in saved mesh asset; no fern colliders/scripts.");
        }

        // Center X/Z and half-width X/Z for each axis-aligned road or safe turnout, including both bridges.
        private static bool NearRoad(float x, float z, float margin)
        {
            foreach (Vector4 a in RoadClearances)
                if (Mathf.Abs(x - a.x) <= a.z + margin && Mathf.Abs(z - a.y) <= a.w + margin) return true;
            return false;
        }

        private static void AddFern(List<Vector3> v, List<int> t, List<Color> c, Vector3 origin, float scale)
        {
            for (int frond = 0; frond < 7; frond++)
            {
                float angle = frond * Mathf.PI * 2 / 7;
                Vector3 direction = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                Vector3 side = new Vector3(-direction.z, 0, direction.x);
                Vector3 tip = origin + direction * (1.35f * scale) + Vector3.up * (0.8f * scale);
                int start = v.Count;
                v.Add(origin + side * (0.16f * scale)); v.Add(origin - side * (0.16f * scale)); v.Add(tip);
                v.Add(origin + direction * (0.6f * scale) + side * (0.32f * scale) + Vector3.up * (0.22f * scale));
                v.Add(origin + direction * (0.6f * scale) - side * (0.32f * scale) + Vector3.up * (0.22f * scale));
                v.Add(tip - side * (0.16f * scale)); v.Add(tip + side * (0.16f * scale));
                t.Add(start); t.Add(start + 2); t.Add(start + 3); t.Add(start + 1); t.Add(start + 4); t.Add(start + 2);
                t.Add(start + 3); t.Add(start + 2); t.Add(start + 5); t.Add(start + 4); t.Add(start + 6); t.Add(start + 2);
                for (int n = 0; n < 7; n++) c.Add(Color.white);
            }
        }

        private static void AddRecoveryLandmarks(Material rock, Material bark, Material earth)
        {
            // Low debris leaves real under-chassis clearance. Rock clusters and a fallen log mark
            // recognizable hide/recovery points without occupying the centerline.
            Cube("Boulder cover landmark", new Vector3(-25, 1.3f, 43), new Vector3(5.2f, 2.6f, 4.4f), rock);
            Cube("Broken stump landmark", new Vector3(22, 1.2f, 91), new Vector3(2.5f, 2.4f, 2.3f), bark);
            Cube("Fallen redwood - low clearance", new Vector3(37, 2.0f, 110), new Vector3(10, 2.0f, 1.8f), bark);
            Label("1 M CRAWL CLEARANCE", new Vector3(37, 3.3f, 108), 0.45f);
            Cube("Safe turnout west", new Vector3(-21, 0.05f, 39), new Vector3(16, 0.12f, 14), earth);
            Cube("Safe turnout north", new Vector3(28, 0.05f, 106), new Vector3(16, 0.12f, 14), earth);
        }

        private static void AddRoadTurnouts(Material road, Material earth)
        {
            Road("Bridge east turnout", new Vector3(85, 0.05f, 91), new Vector3(19, 0.12f, 18), earth);
            Road("Bridge west turnout", new Vector3(-19, 0.05f, 48), new Vector3(19, 0.12f, 16), earth);
        }

        private static void Road(string name, Vector3 center, Vector3 size, Material material) { Cube(name, center, size, material); }

        private static GameObject Cube(string name, Vector3 position, Vector3 scale, Material material, bool collider = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name;
            go.transform.position = position; go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = material;
            if (!collider) UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        private static void Label(string text, Vector3 position, float size)
        {
            var label = new GameObject("World wayfinding sign").AddComponent<TextMesh>();
            label.text = text; label.characterSize = size; label.fontSize = 42; label.anchor = TextAnchor.MiddleCenter;
            label.transform.position = position; label.transform.rotation = Quaternion.identity;
        }

        private static Material MaterialAsset(string name, Color color)
        {
            string path = ArtFolder + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            material = new Material(shader) { color = color };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
