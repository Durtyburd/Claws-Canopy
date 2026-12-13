using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Assembles a few static forest landmarks from the project's existing environment prefabs.
    /// Place this editor utility under Assets/Editor/World and call Build with the world root that
    /// owns the generated groups. It adds no gameplay scripts or shared material changes.
    /// </summary>
    public static class ForestLandmarkBuilder
    {
        private const string ForestPrefabRoot = "Assets/lineAcross_ENV.forest/Prefabs/";
        private const string House = ForestPrefabRoot + "MadePrefPreFabs/House_1a.prefab";
        private const string Stairs = ForestPrefabRoot + "MadePrefPreFabs/woodstairs_1a.prefab";
        private const string Log = ForestPrefabRoot + "LogsPreFabs/log_1a.prefab";
        private const string LongLog = ForestPrefabRoot + "LogsPreFabs/treelog_1a.prefab";
        private const string Stump = ForestPrefabRoot + "LogsPreFabs/stump_1a.prefab";
        private const string Box = ForestPrefabRoot + "DecorationPreFabs/box_1a.prefab";
        private const string Lamp = ForestPrefabRoot + "DecorationPreFabs/streetlamp_1a.prefab";
        private const string Rock = "Assets/Low Poly Mushrooms Pack/Prefabs/Other/Rock3.prefab";

        /// <summary>
        /// Creates four grouped landmark clusters at their map coordinates under <paramref name="parent"/>.
        /// This is an editor-time scene assembly helper; all placed meshes are static and solid meshes
        /// receive non-convex MeshColliders when their prefab does not already provide a collider.
        /// </summary>
        public static void Build(Transform parent)
        {
            if (parent == null)
                throw new System.ArgumentNullException(nameof(parent));

            BuildLoggingWorksite(parent);
            BuildTimberClearing(parent);
            BuildRoadsideCache(parent);
            BuildCampHut(parent);
        }

        private static void BuildLoggingWorksite(Transform parent)
        {
            Transform group = CreateGroup(parent, "Landmark - Abandoned Logging Worksite", new Vector3(-65f, 0f, 38f));
            Place(House, group, "Derelict Saw Shed", new Vector3(-4f, 0f, 1f), new Vector3(8f, 5f, 7f), 0f);
            Place(Stairs, group, "Shed Steps", new Vector3(-4f, 0f, -3f), new Vector3(2.5f, 1.2f, 2.5f), 0f);
            Place(LongLog, group, "Cut Timber A", new Vector3(3.5f, 0f, -2f), new Vector3(7f, 1.2f, 1.3f), 8f);
            Place(LongLog, group, "Cut Timber B", new Vector3(3.5f, 0f, -0.7f), new Vector3(7f, 1.2f, 1.3f), -5f);
            Place(Log, group, "Short Log Stack", new Vector3(4f, 0f, 2f), new Vector3(3.5f, 0.8f, 1.1f), 88f);
            Place(Stump, group, "Old Stump", new Vector3(-7f, 0f, -2f), new Vector3(1.5f, 1.2f, 1.5f), 0f);
            Place(Box, group, "Yard Crate", new Vector3(-7f, 0f, 2f), new Vector3(1.4f, 1.2f, 1.2f), 12f);
        }

        private static void BuildTimberClearing(Transform parent)
        {
            Transform group = CreateGroup(parent, "Landmark - Northern Timber Clearing", new Vector3(-55f, 0f, 115f));
            Place(LongLog, group, "Main Log Row", new Vector3(0f, 0f, 0f), new Vector3(9f, 1.4f, 1.5f), 12f);
            Place(LongLog, group, "Cross Log Row", new Vector3(0.4f, 0f, 1.8f), new Vector3(7f, 1.25f, 1.4f), 99f);
            Place(Log, group, "Loose Log", new Vector3(-4f, 0f, -2.8f), new Vector3(4f, 0.8f, 1f), -8f);
            Place(Stump, group, "Cut Stump One", new Vector3(5f, 0f, -2.5f), new Vector3(1.7f, 1.3f, 1.7f), 0f);
            Place(Stump, group, "Cut Stump Two", new Vector3(-5.5f, 0f, 2.8f), new Vector3(1.4f, 1.1f, 1.4f), 0f);
            Place(Rock, group, "Clearing Edge Rock", new Vector3(5.5f, 0f, 2.5f), new Vector3(2.2f, 1.4f, 1.8f), 32f);
        }

        private static void BuildRoadsideCache(Transform parent)
        {
            Transform group = CreateGroup(parent, "Landmark - Roadside Timber Cache", new Vector3(85f, 0f, 91f));
            Place(Box, group, "Supply Crate A", new Vector3(-1.5f, 0f, 0f), new Vector3(1.4f, 1.2f, 1.2f), 4f);
            Place(Box, group, "Supply Crate B", new Vector3(0f, 0f, 0.2f), new Vector3(1.2f, 1f, 1.1f), -7f);
            Place(Log, group, "Cache Logs", new Vector3(2.6f, 0f, 1.3f), new Vector3(3.5f, 0.8f, 1f), 76f);
            Place(Stump, group, "Cut Stump", new Vector3(-3.2f, 0f, 2.3f), new Vector3(1.4f, 1.1f, 1.4f), 0f);
            Place(Rock, group, "Cache Marker Rock", new Vector3(3.8f, 0f, -1.7f), new Vector3(1.8f, 1.1f, 1.6f), 18f);
        }

        private static void BuildCampHut(Transform parent)
        {
            Transform group = CreateGroup(parent, "Landmark - Forest Camp Hut", new Vector3(-16f, 0f, -5f));
            Place(House, group, "Camp Hut", Vector3.zero, new Vector3(7f, 5f, 6f), 0f);
            Place(Stairs, group, "Hut Steps", new Vector3(0f, 0f, -3.5f), new Vector3(2.4f, 1.2f, 2.3f), 0f);
            Place(Box, group, "Camp Supply Crate", new Vector3(4.1f, 0f, -1.8f), new Vector3(1.3f, 1.1f, 1.2f), 18f);
            Place(Log, group, "Firewood Stack", new Vector3(-4f, 0f, -1.4f), new Vector3(2.8f, 0.8f, 1f), 86f);
            Place(Lamp, group, "Camp Lamp", new Vector3(4.3f, 0f, 2.5f), new Vector3(0.7f, 4.5f, 0.7f), 0f);
        }

        private static Transform CreateGroup(Transform parent, string name, Vector3 worldPosition)
        {
            var group = new GameObject(name);
            group.transform.SetParent(parent, false);
            group.transform.position = worldPosition;
            group.transform.rotation = Quaternion.identity;
            group.isStatic = true;
            return group.transform;
        }

        private static void Place(string prefabPath, Transform group, string objectName,
            Vector3 localPosition, Vector3 targetSize, float yaw)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
            {
                Debug.LogError($"Forest landmark prefab was not found: {prefabPath}", group);
                return;
            }

            GameObject instance = PrefabUtility.InstantiatePrefab(prefab, group) as GameObject;
            if (instance == null)
            {
                Debug.LogError($"Could not instantiate forest landmark prefab: {prefabPath}", group);
                return;
            }

            instance.name = objectName;
            Transform item = instance.transform;
            item.localPosition = localPosition;
            item.localRotation = Quaternion.Euler(0f, yaw, 0f);
            item.localScale = Vector3.one;

            Bounds bounds;
            if (!TryGetRendererBounds(instance, out bounds))
            {
                Debug.LogError($"Forest landmark prefab has no renderers to size: {prefabPath}", instance);
                return;
            }

            Vector3 measured = bounds.size;
            Vector3 fit = new Vector3(
                targetSize.x / Mathf.Max(measured.x, 0.001f),
                targetSize.y / Mathf.Max(measured.y, 0.001f),
                targetSize.z / Mathf.Max(measured.z, 0.001f));
            item.localScale = fit;

            if (TryGetRendererBounds(instance, out bounds))
            {
                Vector3 worldOffset = new Vector3(0f, group.position.y - bounds.min.y, 0f);
                item.position += worldOffset;
            }

            EnsureStaticMeshColliders(instance);
            foreach (Transform child in instance.GetComponentsInChildren<Transform>(true))
                child.gameObject.isStatic = true;
        }

        private static bool TryGetRendererBounds(GameObject root, out Bounds bounds)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
            {
                bounds = default;
                return false;
            }

            bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                bounds.Encapsulate(renderers[i].bounds);
            return true;
        }

        private static void EnsureStaticMeshColliders(GameObject root)
        {
            MeshFilter[] meshes = root.GetComponentsInChildren<MeshFilter>(true);
            foreach (MeshFilter mesh in meshes)
            {
                if (mesh.sharedMesh == null || mesh.GetComponent<Collider>() != null)
                    continue;

                mesh.gameObject.AddComponent<MeshCollider>().sharedMesh = mesh.sharedMesh;
            }
        }
    }
}
