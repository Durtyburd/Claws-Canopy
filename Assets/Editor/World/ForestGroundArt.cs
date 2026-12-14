using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Applies project-owned stylized grass/soil shading and fitted dirt-road surfaces. Inspired by
    /// Corn Shucker's approved landscape captures; no source project or vendor assets are modified.
    /// Existing route boxes remain as support. Added shoulders have matching static mesh collision.
    /// Call once after the forest terrain and hunt spurs have been assembled in the active scene.
    /// </summary>
    public static class ForestGroundArt
    {
        private const string Folder = "Assets/Art/ForestEnvironment";
        private static readonly HashSet<string> RoadNames = new HashSet<string> {
            "Camp road", "West bridge", "North haul road", "North loop crossroad", "East haul road",
            "North bridge approach", "East bridge", "Return road", "Loop elbow south",
            "Bridge east turnout", "Bridge west turnout", "Safe turnout west", "Safe turnout north",
            "Camp yard", "Logging hunt spur"
        };

        public static void Apply(Scene scene, Transform world)
        {
            var shader = Shader.Find("ClawCanopy/ForestGround");
            if (shader == null) throw new InvalidOperationException("Import ForestGround.shader before building terrain art.");
            Directory.CreateDirectory(Folder + "/RoadMeshes");
            var ground = MaterialAt(Folder + "/Materials/ForestGround.mat", shader);
            ConfigurePalette(ground); ground.SetFloat("_SurfaceKind", 0);
            int ordinal = 0;
            // Snapshot before creating children: iteration never traverses its own generated surfaces.
            var roads = new List<MeshRenderer>();
            foreach (var root in scene.GetRootGameObjects())
                foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                    if (RoadNames.Contains(renderer.name)) roads.Add(renderer);
            foreach (var road in roads)
            {
                Bounds bounds = road.bounds;
                road.enabled = false;
                bool alongX = bounds.size.x > bounds.size.z;
                float length = alongX ? bounds.size.x : bounds.size.z;
                float halfWidth = (alongX ? bounds.size.z : bounds.size.x) * 0.5f;
                string id = "Road_" + ordinal++;
                var material = MaterialAt(Folder + "/Materials/" + id + ".mat", shader);
                ConfigurePalette(material); material.SetFloat("_SurfaceKind", 1);
                material.SetVector("_RoadAxis", new Vector4(bounds.center.x, bounds.center.z, halfWidth + 1.5f, alongX ? 1 : 0));
                float top = bounds.max.y + 0.012f + ordinal * 0.0004f;
                var mesh = BuildRoadMesh(bounds.center, length, halfWidth, top, alongX);
                string path = Folder + "/RoadMeshes/" + id + ".asset";
                var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (existing == null) { AssetDatabase.CreateAsset(mesh, path); existing = mesh; }
                else { EditorUtility.CopySerialized(mesh, existing); UnityEngine.Object.DestroyImmediate(mesh); }
                var surface = new GameObject("Dirt route - " + road.name);
                surface.transform.SetParent(world, false); surface.isStatic = true;
                surface.AddComponent<MeshFilter>().sharedMesh = existing;
                surface.AddComponent<MeshRenderer>().sharedMaterial = material;
                surface.AddComponent<MeshCollider>().sharedMesh = existing;
                if (road.name == "West bridge" || road.name == "East bridge")
                    LoggingBridgeArt.Dress(surface.GetComponent<MeshRenderer>());
            }
            EditorUtility.SetDirty(ground);
        }

        private static Mesh BuildRoadMesh(Vector3 center, float length, float halfWidth, float top, bool alongX)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(length / 3));
            float[] lateral = { -halfWidth - 1.5f, -halfWidth, 0, halfWidth, halfWidth + 1.5f };
            var vertices = new Vector3[(steps + 1) * lateral.Length];
            var triangles = new int[steps * 4 * 6];
            for (int i = 0; i <= steps; i++)
            {
                float distance = Mathf.Lerp(-length * 0.5f, length * 0.5f, i / (float)steps);
                for (int j = 0; j < lateral.Length; j++)
                {
                    float height = j == 0 || j == 4 ? -0.035f : top;
                    float x = center.x + (alongX ? distance : lateral[j]);
                    float z = center.z + (alongX ? lateral[j] : distance);
                    vertices[i * 5 + j] = new Vector3(x, height, z);
                }
            }
            int t = 0;
            for (int i = 0; i < steps; i++) for (int j = 0; j < 4; j++)
            {
                int a = i * 5 + j, b = a + 5;
                // Swapping the road's long axis flips winding; keep both variants facing upward.
                if (alongX) { triangles[t++] = a; triangles[t++] = a + 1; triangles[t++] = b; triangles[t++] = b; triangles[t++] = a + 1; triangles[t++] = b + 1; }
                else { triangles[t++] = a; triangles[t++] = b; triangles[t++] = a + 1; triangles[t++] = b; triangles[t++] = b + 1; triangles[t++] = a + 1; }
            }
            var mesh = new Mesh { name = "Graded dirt route shoulders" };
            mesh.vertices = vertices; mesh.triangles = triangles; mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        private static Material MaterialAt(string path, Shader shader)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null) { material = new Material(shader); AssetDatabase.CreateAsset(material, path); }
            else material.shader = shader;
            return material;
        }

        private static void ConfigurePalette(Material material)
        {
            material.SetColor("_BaseColor", new Color(0.23f, 0.36f, 0.13f));
            material.SetColor("_PatchColor", new Color(0.30f, 0.43f, 0.17f));
            material.SetColor("_SoilColor", new Color(0.44f, 0.29f, 0.15f));
            material.SetTexture("_GrassTex", AssetDatabase.LoadAssetAtPath<Texture2D>(
                "Assets/Polytope Studio/Lowpoly_Environments/Sources/Textures/PT_Ground_Grass_Green_01.png"));
            material.SetTexture("_SoilTex", AssetDatabase.LoadAssetAtPath<Texture2D>(
                "Assets/polyperfect/Low Poly Animated Dinosaurs/- Textures/T_Ground_Cracked_COL_512_LPAD.png"));
            material.SetFloat("_TextureInfluence", 0.35f);
            material.enableInstancing = true; EditorUtility.SetDirty(material);
        }
    }
}
