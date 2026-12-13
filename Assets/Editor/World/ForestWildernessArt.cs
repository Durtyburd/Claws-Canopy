using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Adds distant rock silhouettes, a few grounded woodland props, and lightweight night lighting
    /// to the generated forest world. Call after landmark/prefab placement and before material
    /// compatibility conversion. It uses existing forest prefabs, adds no gameplay scripts, and is
    /// intended for the editor-built nighttime forest scene only.
    /// </summary>
    public static class ForestWildernessArt
    {
        private const string PrefabRoot = "Assets/lineAcross_ENV.forest/Prefabs/";
        private const string ArtRootName = "Wilderness art accents";
        private const int MaxPerimeterRocks = 24;

        /// <summary>
        /// Places 20 collision-free perimeter rocks and three grounded log accents under world.
        /// Sets existing scene moon/ambient/fog values and adds three shadowless local lights.
        /// </summary>
        public static void Apply(Transform world)
        {
            if (world == null)
                throw new ArgumentNullException(nameof(world));

            Transform oldRoot = world.Find(ArtRootName);
            if (oldRoot != null)
                UnityEngine.Object.DestroyImmediate(oldRoot.gameObject);

            var artRoot = new GameObject(ArtRootName).transform;
            artRoot.SetParent(world, false);
            artRoot.position = Vector3.zero;

            // These points stay beyond the 300-by-200 playable floor, leaving the road loop clear.
            var rockPoints = new List<Vector3>(MaxPerimeterRocks);
            float[] sideZ = { -16f, 20f, 56f, 92f, 128f, 164f };
            foreach (float z in sideZ)
            {
                rockPoints.Add(new Vector3(-169f, 0f, z));
                rockPoints.Add(new Vector3(169f, 0f, z));
            }
            float[] northX = { -140f, -100f, -60f, -20f, 20f, 60f, 100f, 140f };
            foreach (float x in northX)
                rockPoints.Add(new Vector3(x, 0f, 192f));

            string[] rockNames = { "rock_3a", "rock_5a", "rock_7a", "Rock_8a", "rock_2a" };
            for (int i = 0; i < rockPoints.Count && i < MaxPerimeterRocks; i++)
            {
                string prefabPath = PrefabRoot + "RocksPreFabs/" + rockNames[i % rockNames.Length] + ".prefab";
                PlaceVisual(prefabPath, artRoot, "Distant perimeter rock " + (i + 1), rockPoints[i],
                    new Vector3(10f + (i % 3) * 1.5f, 12f + (i % 4) * 2f, 8f + (i % 2) * 2f),
                    i * 37f, false);
            }

            // Sample only the generated terrain colliders, so an existing prop cannot raise the log.
            Physics.SyncTransforms();
            Collider[] terrain = FindTerrainColliders(world);
            PlaceGroundLog(artRoot, terrain, "log_1a", "Woodland log - west", new Vector3(-95f, 0f, 20f), 24f, 3.2f);
            PlaceGroundLog(artRoot, terrain, "treelog_2a", "Woodland log - north", new Vector3(-110f, 0f, 115f), -18f, 4.2f);
            PlaceGroundLog(artRoot, terrain, "log_3a", "Woodland log - east", new Vector3(100f, 0f, 160f), 62f, 3f);

            ApplyNightAtmosphere(world.gameObject.scene);
            AddWarmFill(artRoot, "Camp hut warm fill", new Vector3(-16f, 3.1f, -5f), 12f, 5.5f);
            AddWarmFill(artRoot, "Timber cache warm fill", new Vector3(85f, 2.8f, 91f), 9f, 4.5f);
            AddWarmFill(artRoot, "Logging shed warm fill", new Vector3(-65f, 3f, 38f), 12f, 5f);

            Debug.Log("Wilderness art applied: 20 non-colliding perimeter rocks at x=±169 (z=-16..164) and z=192 (x=-140..140); three grounded logs at (-95,20), (-110,115), (100,160); cool moon/fog and three shadowless warm fills.", world);
        }

        private static void ApplyNightAtmosphere(Scene scene)
        {
            Light moon = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Light candidate in root.GetComponentsInChildren<Light>(true))
                {
                    if (string.Equals(candidate.name, "Moon", StringComparison.OrdinalIgnoreCase) ||
                        candidate.name.IndexOf("moon", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        moon = candidate;
                        break;
                    }
                }
                if (moon != null) break;
            }

            if (moon != null)
            {
                moon.type = LightType.Directional;
                moon.color = new Color(0.58f, 0.70f, 0.92f);
                moon.intensity = 0.42f;
                moon.shadows = LightShadows.Soft;
                moon.shadowStrength = 0.55f;
            }

            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.075f, 0.09f, 0.13f);
            RenderSettings.ambientIntensity = 0.85f;
            RenderSettings.fog = true;
            RenderSettings.fogColor = new Color(0.018f, 0.027f, 0.045f);
            RenderSettings.fogDensity = 0.008f;
        }

        private static Collider[] FindTerrainColliders(Transform world)
        {
            var matches = new List<Collider>();
            foreach (MeshCollider collider in world.GetComponentsInChildren<MeshCollider>(true))
            {
                if (collider.sharedMesh != null && collider.gameObject.name.IndexOf("shaped forest terrain", StringComparison.OrdinalIgnoreCase) >= 0)
                    matches.Add(collider);
            }
            return matches.ToArray();
        }

        private static void PlaceGroundLog(Transform parent, Collider[] terrain, string prefabName,
            string displayName, Vector3 point, float yaw, float width)
        {
            float groundY = TerrainHeight(terrain, point.x, point.z, point.y);
            PlaceVisual(PrefabRoot + "LogsPreFabs/" + prefabName + ".prefab", parent, displayName,
                new Vector3(point.x, groundY, point.z), new Vector3(width, 0.85f, 0.95f), yaw, true);
        }

        private static float TerrainHeight(Collider[] terrain, float x, float z, float fallback)
        {
            var ray = new Ray(new Vector3(x, 1000f, z), Vector3.down);
            float height = fallback;
            bool found = false;
            foreach (Collider collider in terrain)
            {
                if (collider.Raycast(ray, out RaycastHit hit, 2000f) && (!found || hit.point.y > height))
                {
                    height = hit.point.y;
                    found = true;
                }
            }
            return height;
        }

        private static void PlaceVisual(string prefabPath, Transform parent, string displayName,
            Vector3 position, Vector3 targetSize, float yaw, bool staticProp)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
                throw new InvalidOperationException("Existing forest prefab was not found: " + prefabPath);

            var instance = PrefabUtility.InstantiatePrefab(prefab, parent) as GameObject;
            if (instance == null)
                throw new InvalidOperationException("Could not instantiate existing forest prefab: " + prefabPath);

            instance.name = displayName;
            Transform item = instance.transform;
            item.position = position;
            item.rotation = Quaternion.Euler(0f, yaw, 0f);
            item.localScale = Vector3.one;
            Bounds bounds = RendererBounds(instance);
            Vector3 size = bounds.size;
            item.localScale = new Vector3(targetSize.x / Mathf.Max(size.x, 0.001f),
                targetSize.y / Mathf.Max(size.y, 0.001f), targetSize.z / Mathf.Max(size.z, 0.001f));
            bounds = RendererBounds(instance);
            item.position += new Vector3(0f, position.y - bounds.min.y, 0f);

            foreach (Collider collider in instance.GetComponentsInChildren<Collider>(true))
                collider.enabled = false;
            foreach (Transform child in instance.GetComponentsInChildren<Transform>(true))
                child.gameObject.isStatic = true;
        }

        private static Bounds RendererBounds(GameObject root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
                throw new InvalidOperationException("Existing forest prefab has no renderers: " + root.name);
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            return bounds;
        }

        private static void AddWarmFill(Transform parent, string name, Vector3 position, float range, float intensity)
        {
            var lightObject = new GameObject(name);
            lightObject.transform.SetParent(parent, false);
            lightObject.transform.position = position;
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.64f, 0.34f);
            light.intensity = intensity;
            light.range = range;
            light.shadows = LightShadows.None;
            light.renderMode = LightRenderMode.Auto;
        }
    }
}
