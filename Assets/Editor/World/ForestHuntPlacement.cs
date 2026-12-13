using System;
using ClawCanopy.Prototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Authors hunt starts in forest clearings rather than leaving stationary yard actors in the
    /// main truck lane. Terrain height and capsule clearance are checked before saving; source
    /// terrain/scenes are not rebuilt. These locations are initial content, not a spawn director.
    /// </summary>
    public static class ForestHuntPlacement
    {
        private const string RootName = "Forest hunt locations";
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
            var previous = SceneManager.GetActiveScene();
            var scene = SceneManager.GetSceneByPath(LoggingForestBlockoutBuilder.ScenePath);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(LoggingForestBlockoutBuilder.ScenePath, OpenSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(scene);
                PrototypeSessionManager manager = null;
                GameObject oldRoot = null;
                foreach (var root in scene.GetRootGameObjects())
                {
                    if (root.name == RootName) oldRoot = root;
                    if (manager == null) manager = root.GetComponentInChildren<PrototypeSessionManager>(true);
                }
                if (manager == null) throw new InvalidOperationException("Forest has no session manager.");
                Physics.SyncTransforms();
                Vector3[] small = { Fit(new Vector2(-65,31), false), Fit(new Vector2(-60,109), false), Fit(new Vector2(80,99), false) };
                Vector3 large = Fit(new Vector2(-48,123), true);
                // Validate all candidates before replacing the builder-owned group.
                if (oldRoot != null) UnityEngine.Object.DestroyImmediate(oldRoot);
                var group = new GameObject(RootName);
                SceneManager.MoveGameObjectToScene(group, scene);
                var points = new Transform[small.Length];
                for (int i = 0; i < points.Length; i++) points[i] = Point(group.transform, "Small hunt " + (i+1), small[i]);
                manager.ConfigureHuntLocations(points, new[] { Point(group.transform, "Large hunt", large) });
                EditorUtility.SetDirty(manager);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static Transform Point(Transform parent, string name, Vector3 position)
        {
            var point = new GameObject(name).transform;
            point.SetParent(parent, false); point.position = position;
            return point;
        }

        private static Vector3 Fit(Vector2 desired, bool large)
        {
            foreach (var offset in new[] { Vector2.zero, new Vector2(3,0), new Vector2(-3,0),
                new Vector2(0,3), new Vector2(0,-3), new Vector2(5,5), new Vector2(-5,-5) })
            {
                Vector3 origin = new Vector3(desired.x + offset.x, 100, desired.y + offset.y);
                bool found = false; Vector3 ground = Vector3.zero;
                foreach (var hit in Physics.RaycastAll(origin, Vector3.down, 150, ~0, QueryTriggerInteraction.Ignore))
                    if (hit.collider.name.IndexOf("shaped forest terrain", StringComparison.OrdinalIgnoreCase) >= 0)
                    { ground = hit.point; found = true; break; }
                if (!found) continue;
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(large ? "Assets/Prefabs/Prototype/LargeTarget.prefab" : "Assets/Prefabs/Prototype/SmallTarget.prefab");
                var controller = prefab != null ? prefab.GetComponent<CharacterController>() : null;
                float radius = controller != null ? controller.radius + 0.1f : (large ? 0.85f : 0.6f);
                float height = controller != null ? controller.height : (large ? 3.5f : 2);
                Vector3 position = ground + Vector3.up * 0.15f;
                if (Physics.CheckCapsule(position + Vector3.up * radius,
                    position + Vector3.up * (height - radius), radius, ~0, QueryTriggerInteraction.Ignore)) continue;
                return position;
            }
            throw new InvalidOperationException("No clear forest hunt placement near " + desired);
        }
    }
}
