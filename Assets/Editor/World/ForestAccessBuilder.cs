using System;
using UnityEditor;
using UnityEngine;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Adds a readable truck-to-foot transition on the west logging spur. All obstacles are
    /// visible existing rock/log meshes with physical mesh colliders; the easy loop is untouched.
    /// </summary>
    public static class ForestAccessBuilder
    {
        private const string RootName = "West spur access tiers";
        private const string Prefabs = "Assets/lineAcross_ENV.forest/Prefabs/";
        private const string SharedStonePalettePath = "Assets/Art/ForestEnvironment/HeroSection/Batches/ForestMaterial_920f6cb0bed257cafb833524.mat";

        /// <summary>Idempotently authors the spur pinch, truck bay, and foot-only hunting pocket.</summary>
        public static void Apply(Transform forest)
        {
            if (forest == null) throw new ArgumentNullException(nameof(forest));
            var old = forest.Find(RootName);
            if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);

            var stone = ForestTimber.Matte("Slate", new Color(0.34f,0.37f,0.39f));
            if (stone == null || stone.shader == null || !stone.shader.name.StartsWith("Universal Render Pipeline/", StringComparison.Ordinal))
                throw new InvalidOperationException("Shared URP forest palette material is missing: " + SharedStonePalettePath);

            Transform root = new GameObject(RootName).transform;
            root.SetParent(forest, false);

            // The existing west spur runs from its junction near x=-8 to its end near x=-64.
            // These two offset, visible shoulders force a deliberate S turn while leaving a
            // 4.1 m minimum clear opening for the current logging truck envelope.
            Place(root, "Pinch 1 north shoulder", "RocksPreFabs/rock_3a.prefab", new Vector3(-19.2f, 0f, 41.9f), new Vector3(3.8f, 2.0f, 3.0f), 18f, stone);
            Place(root, "Pinch 1 south shoulder", "RocksPreFabs/rock_5a.prefab", new Vector3(-22.8f, 0f, 33.1f), new Vector3(3.5f, 2.2f, 3.0f), -12f, stone);
            Place(root, "Pinch 2 south shoulder", "RocksPreFabs/rock_1a.prefab", new Vector3(-29.5f, 0f, 34.4f), new Vector3(3.7f, 2.0f, 3.2f), 23f, stone);
            Place(root, "Pinch 2 north shoulder", "RocksPreFabs/rock_3a.prefab", new Vector3(-33.0f, 0f, 42.0f), new Vector3(3.9f, 2.1f, 3.3f), -16f, stone);

            // Gravel-free, visually framed pull-off. The central 13 x 15 m footprint stays clear
            // for a stopped truck and a three-point turn; rocks sit beyond the apron edges.
            Place(root, "Bay west marker", "RocksPreFabs/rock_5a.prefab", new Vector3(-48.7f, 0f, 30.4f), new Vector3(4.1f, 2.1f, 3.4f), 35f, stone);
            Place(root, "Bay north marker", "RocksPreFabs/rock_3a.prefab", new Vector3(-43.0f, 0f, 47.1f), new Vector3(3.7f, 1.9f, 3.1f), -22f, stone);
            Place(root, "Bay south marker", "RocksPreFabs/rock_1a.prefab", new Vector3(-40.2f, 0f, 28.5f), new Vector3(3.1f, 1.8f, 2.8f), 9f, stone);
            Place(root, "Bay fallen timber", "LogsPreFabs/log_1a.prefab", new Vector3(-46.8f, 0f, 48.6f), new Vector3(5.5f, 1.4f, 1.3f), 7f, stone);

            // Close the vehicle route at x=-55. Two actual logs form a straight, measured 2.3 m
            // gate centered at z=38. The U-shaped boulder/log ring encloses the existing small
            // hunt at (-65,31); walkers and the small carcass capsule can enter, trucks cannot.
            Place(root, "Foot gate lower cross-log", "LogsPreFabs/treelog_1a.prefab", new Vector3(-55f, 0f, 32.25f), new Vector3(1.7f, 1.7f, 9.2f), 0f, stone);
            Place(root, "Foot gate upper cross-log", "LogsPreFabs/treelog_2a.prefab", new Vector3(-55f, 0f, 43.75f), new Vector3(1.7f, 1.7f, 9.2f), 0f, stone);
            Place(root, "Gate south end rock", "RocksPreFabs/rock_5a.prefab", new Vector3(-55f, 0f, 25.0f), new Vector3(4.6f, 2.4f, 4.0f), 8f, stone);
            Place(root, "Gate north end rock", "RocksPreFabs/rock_3a.prefab", new Vector3(-55f, 0f, 50.0f), new Vector3(4.8f, 2.5f, 4.2f), -11f, stone);

            // Pocket perimeter: two short crosswise timber runs and a west-side boulder/log line.
            // Their visible ends meet the gate-end rocks so a truck has no open end to drive around.
            Place(root, "Pocket north log west", "LogsPreFabs/treelog_1a.prefab", new Vector3(-62.2f, 0f, 50.8f), new Vector3(14.4f, 1.8f, 1.8f), 90f, stone);
            Place(root, "Pocket south log west", "LogsPreFabs/treelog_2a.prefab", new Vector3(-62.2f, 0f, 25.0f), new Vector3(14.4f, 1.8f, 1.8f), 90f, stone);
            Place(root, "Pocket west lower log", "LogsPreFabs/treelog_3a.prefab", new Vector3(-69.7f, 0f, 31.75f), new Vector3(1.8f, 1.8f, 10.5f), 0f, stone);
            Place(root, "Pocket west upper log", "LogsPreFabs/treelog_1b.prefab", new Vector3(-69.7f, 0f, 44.25f), new Vector3(1.8f, 1.8f, 10.5f), 0f, stone);
            Place(root, "Pocket west mid boulder", "RocksPreFabs/rock_6a.prefab", new Vector3(-69.7f, 0f, 37.5f), new Vector3(3.0f, 2.0f, 3.1f), 17f, stone);

            Debug.Log("West spur access authored: two staggered truck pinches (4.1 m minimum nominal opening), clear 13 x 15 m parking bay, then a straight 2.3 m gate at x=-55,z=38 into the rock/log enclosed hunt pocket. Existing easy loop geometry was not changed. Verify truck swept envelope and carcass capsule in scene view/gameplay.");
        }

        internal static void Place(Transform parent, string label, string relativePath, Vector3 ground, Vector3 desiredSize, float yaw, Material material)
        {
            if (relativePath.StartsWith("Logs", StringComparison.Ordinal))
            {
                ground.y += TerrainY(parent, ground.x, ground.z) + desiredSize.y * 0.5f;
                ForestTimber.Place(parent, label, ground, desiredSize, true);
                return;
            }
            string path = Prefabs + relativePath;
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) throw new InvalidOperationException("Missing existing access prop prefab: " + path);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.name = label;
            instance.transform.SetParent(parent, true);
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = prefab.transform.localScale;
            Bounds bounds = BoundsOf(instance);
            Vector3 oldSize = bounds.size;
            instance.transform.localScale = Vector3.Scale(instance.transform.localScale,
                new Vector3(desiredSize.x / Mathf.Max(0.01f, oldSize.x), desiredSize.y / Mathf.Max(0.01f, oldSize.y), desiredSize.z / Mathf.Max(0.01f, oldSize.z)));
            instance.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * instance.transform.rotation;
            bounds = BoundsOf(instance);
            Vector3 desiredGround = new Vector3(ground.x, ground.y + TerrainY(parent, ground.x, ground.z), ground.z);
            instance.transform.position += desiredGround - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);

            foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++) materials[i] = material;
                renderer.sharedMaterials = materials;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            foreach (var filter in instance.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null || filter.GetComponent<Collider>() != null) continue;
                var collider = filter.gameObject.AddComponent<MeshCollider>();
                collider.sharedMesh = filter.sharedMesh;
            }
        }

        private static float TerrainY(Transform parent, float x, float z)
        {
            var origin = new Vector3(x, 100f, z);
            foreach (var hit in Physics.RaycastAll(origin, Vector3.down, 180f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider == null || hit.collider.gameObject.scene != parent.gameObject.scene) continue;
                if (hit.collider.name.IndexOf("shaped forest terrain", StringComparison.OrdinalIgnoreCase) >= 0) return hit.point.y;
            }
            return 0f;
        }

        private static Bounds BoundsOf(GameObject root)
        {
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) throw new InvalidOperationException("Access prefab has no renderers: " + root.name);
            Bounds result = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) result.Encapsulate(renderers[i].bounds);
            return result;
        }
    }
}
