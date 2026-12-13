using UnityEditor;
using UnityEngine;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Makes a repeatable subset of already placed forest trees read as tall redwoods by extending
    /// their lower trunks with the existing timber mesh and lifting their existing crown prefabs.
    /// Call after ForestAssetWorldBuilder has populated its world root. No source prefab, material,
    /// scene or runtime gameplay component is edited by this helper.
    /// </summary>
    public static class ForestCanopyBuilder
    {
        private const string TrunkPrefabPath = "Assets/lineAcross_ENV.forest/Prefabs/LogsPreFabs/treelog_1a.prefab";
        private const string TreePrefix = "Ancient forest tree - tree_";
        private const float CrownLift = 26f;

        /// <summary>
        /// Upgrades 13 of every 20 placed tree roots, spreading upgrades across the existing order.
        /// Each added upright trunk is 32–39m tall and 5.2–6.8m wide. Existing road placement margins
        /// provide at least 7m from road centerlines; the added trunk radius stays below 3.5m.
        /// </summary>
        public static void Enhance(Transform world)
        {
            if (world == null)
                throw new System.ArgumentNullException(nameof(world));

            GameObject trunkPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TrunkPrefabPath);
            if (trunkPrefab == null)
            {
                Debug.LogError("Cannot enhance forest canopy; existing treelog prefab is missing: " + TrunkPrefabPath, world);
                return;
            }

            int treeOrdinal = 0;
            int upgraded = 0;
            for (int i = 0; i < world.childCount; i++)
            {
                Transform tree = world.GetChild(i);
                if (!tree.name.StartsWith(TreePrefix, System.StringComparison.Ordinal))
                    continue;

                // The multiplicative stride keeps the 65% selection interleaved spatially.
                bool makeRedwood = (treeOrdinal * 7) % 20 < 13;
                treeOrdinal++;
                if (!makeRedwood || world.Find("Ancient redwood trunk - " + tree.name) != null)
                    continue;

                float variation = Mathf.Repeat(tree.position.x * 0.173f + tree.position.z * 0.097f, 1f);
                float diameter = Mathf.Lerp(5.2f, 6.8f, variation);
                float height = Mathf.Lerp(32f, 39f, Mathf.Repeat(variation * 1.71f + 0.23f, 1f));
                if (!AddUprightTrunk(trunkPrefab, world, tree, diameter, height))
                    continue;

                // The original tree is a single mesh; shifting it keeps its full prefab material and
                // silhouette intact while the wider lower trunk hides its narrow lower trunk section.
                tree.position += Vector3.up * CrownLift;
                upgraded++;
            }

            if (upgraded > 0)
                Debug.Log("Raised existing forest tree crowns over " + upgraded + " collidable redwood trunks.", world);
        }

        private static bool AddUprightTrunk(GameObject prefab, Transform world, Transform tree, float diameter, float height)
        {
            var trunk = PrefabUtility.InstantiatePrefab(prefab, world) as GameObject;
            if (trunk == null)
                return false;

            trunk.name = "Ancient redwood trunk - " + tree.name;
            trunk.isStatic = true;
            Transform root = trunk.transform;
            root.localScale = Vector3.one;

            MeshFilter sourceMesh = trunk.GetComponentInChildren<MeshFilter>();
            if (sourceMesh == null || sourceMesh.sharedMesh == null)
            {
                Debug.LogError("The existing treelog prefab has no mesh to fit.", trunk);
                Object.DestroyImmediate(trunk);
                return false;
            }

            Vector3 meshSize = sourceMesh.sharedMesh.bounds.size;
            Vector3 longAxis = meshSize.x >= meshSize.y && meshSize.x >= meshSize.z ? Vector3.right :
                meshSize.y >= meshSize.z ? Vector3.up : Vector3.forward;
            Quaternion upright = Quaternion.FromToRotation(longAxis, Vector3.up);
            root.rotation = upright;
            Bounds bounds = RendererBounds(trunk);

            // Map each local scale axis onto the world axis it points toward after rotation. This
            // turns the source's long horizontal direction upright before sizing the trunk.
            Vector3 target = new Vector3(diameter, height, diameter);
            Vector3 scale = Vector3.one;
            scale.x = AxisFit(root.right, bounds.size, target);
            scale.y = AxisFit(root.up, bounds.size, target);
            scale.z = AxisFit(root.forward, bounds.size, target);
            root.localScale = scale;

            bounds = RendererBounds(trunk);
            root.position = new Vector3(tree.position.x - bounds.center.x,
                tree.position.y - bounds.min.y, tree.position.z - bounds.center.z);

            MeshCollider collider = trunk.GetComponentInChildren<MeshCollider>();
            if (collider == null)
                collider = sourceMesh.gameObject.AddComponent<MeshCollider>();
            collider.sharedMesh = sourceMesh.sharedMesh;
            collider.convex = false;
            foreach (Transform child in trunk.GetComponentsInChildren<Transform>(true))
                child.gameObject.isStatic = true;
            return true;
        }

        private static float AxisFit(Vector3 localAxisWorld, Vector3 currentWorldSize, Vector3 targetWorldSize)
        {
            Vector3 axis = new Vector3(Mathf.Abs(localAxisWorld.x), Mathf.Abs(localAxisWorld.y), Mathf.Abs(localAxisWorld.z));
            int worldAxis = axis.x >= axis.y && axis.x >= axis.z ? 0 : axis.y >= axis.z ? 1 : 2;
            float current = worldAxis == 0 ? currentWorldSize.x : worldAxis == 1 ? currentWorldSize.y : currentWorldSize.z;
            float target = worldAxis == 0 ? targetWorldSize.x : worldAxis == 1 ? targetWorldSize.y : targetWorldSize.z;
            return target / Mathf.Max(current, 0.001f);
        }

        private static Bounds RendererBounds(GameObject root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                bounds.Encapsulate(renderers[i].bounds);
            return bounds;
        }
    }
}
