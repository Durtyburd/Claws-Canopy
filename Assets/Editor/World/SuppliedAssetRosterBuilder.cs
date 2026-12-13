using System;
using System.Collections.Generic;
using ClawCanopy.Prototype;
using Mirror;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Connects supplied creature derivatives to actual forest hunts and Mirror registration.
    /// Use after importing all supplied sources. Static camp is authored separately; original scenes
    /// and source GLBs are preserved. Generic prototype AI is retained pending species behavior work.
    /// </summary>
    public static class SuppliedAssetRosterBuilder
    {
        private const string GroupName = "Supplied species hunt locations";
        private const string PrefabFolder = "Assets/Prefabs/Prototype/";

        public static void Build()
        {
            ExistingDinosaurVisualBuilder.Build();
            ApplyRoster();
        }

        public static void ApplyRoster()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
            var para = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + "ParasaurolophusTarget.prefab");
            var rex = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + "TRexTarget.prefab");
            if (para == null || rex == null) throw new InvalidOperationException("Build both supplied species prefabs before registering the roster.");
            var identities = new HashSet<uint>();
            foreach (string name in new[] { "SmallTarget", "LargeTarget", "ParasaurolophusTarget", "TRexTarget" })
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + name + ".prefab");
                uint id = prefab.GetComponent<NetworkIdentity>().assetId;
                if (id == 0 || !identities.Add(id)) throw new InvalidOperationException("Missing/duplicate Mirror asset identity for " + name);
            }
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = SceneManager.GetSceneByPath(LoggingForestBlockoutBuilder.ScenePath);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            if (!opened && scene.isDirty) throw new InvalidOperationException("Save forest edits before authoring species starts.");
            if (opened) scene = EditorSceneManager.OpenScene(LoggingForestBlockoutBuilder.ScenePath, OpenSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(scene);
                PrototypeSessionManager manager = null; GameObject old = null;
                foreach (var root in scene.GetRootGameObjects())
                {
                    if (root.name == GroupName) old = root;
                    if (manager == null) manager = root.GetComponentInChildren<PrototypeSessionManager>(true);
                }
                if (manager == null) throw new InvalidOperationException("Forest session manager missing.");
                Physics.SyncTransforms();
                Vector3 paraPoint = Fit(new Vector2(-64, 121), para);
                Vector3 rexPoint = Fit(new Vector2(-60, 43), rex);
                if (old != null) UnityEngine.Object.DestroyImmediate(old);
                var group = new GameObject(GroupName);
                Transform paraStart = Start(group.transform, "Parasaurolophus hunt", paraPoint);
                Transform rexStart = Start(group.transform, "T. rex hunt", rexPoint);
                manager.ConfigureAdditionalTargets(new[] { para, rex }, new[] { paraStart, rexStart });
                EditorUtility.SetDirty(manager); EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
        }

        /// <summary>Authors the distant tree/jungle ring, persisting its owned meshes and saved scene while preserving the source yard.</summary>
        public static void ApplyPerimeter(bool supplied = false)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = SceneManager.GetSceneByPath(LoggingForestBlockoutBuilder.ScenePath);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            if (!opened && scene.isDirty) throw new InvalidOperationException("Save forest edits before authoring the border.");
            if (opened) scene = EditorSceneManager.OpenScene(LoggingForestBlockoutBuilder.ScenePath, OpenSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(scene);
                if (supplied)
                {
                    SuppliedVegetationWorldBuilder.Apply();
                    var forest = GameObject.Find("Approved redwood and fern forest");
                    ImportedTruckVisuals.FitPlayable(scene);
                    ForestAccessBuilder.Apply(forest.transform);
                    ForestHeroEnvironmentBuilder.PlantVerge(scene, forest.transform);
                    forest.AddComponent<ClawCanopy.Prototype.ForestInstances>().Bake();
                }
                else ForestPerimeterBuilder.Apply();
                AssetDatabase.SaveAssets(); EditorSceneManager.SaveScene(scene);
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
        }

        /// <summary>Removes only the generated compound after the user rejected camp.glb. Original source is retained.</summary>
        public static void RemoveRejectedCamp()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = SceneManager.GetSceneByPath(LoggingForestBlockoutBuilder.ScenePath);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            if (!opened && scene.isDirty) throw new InvalidOperationException("Save forest edits before removing the generated camp.");
            if (opened) scene = EditorSceneManager.OpenScene(LoggingForestBlockoutBuilder.ScenePath, OpenSceneMode.Additive);
            try
            {
                foreach (var root in scene.GetRootGameObjects())
                    if (root.name == "Supplied camp compound") UnityEngine.Object.DestroyImmediate(root);
                EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static Transform Start(Transform parent, string name, Vector3 point)
        {
            var item = new GameObject(name).transform; item.SetParent(parent, false); item.position = point; return item;
        }

        private static Vector3 Fit(Vector2 desired, GameObject prefab)
        {
            Vector3 size = prefab.GetComponent<PrototypeCarcass>().FittedDimensionsMetres;
            for (int radius = 0; radius <= 8; radius += 2)
                for (int axis = 0; axis < (radius == 0 ? 1 : 8); axis++)
                {
                    float angle = axis * Mathf.PI * 0.25f;
                    var origin = new Vector3(desired.x + Mathf.Cos(angle) * radius, 100, desired.y + Mathf.Sin(angle) * radius);
                    foreach (var hit in Physics.RaycastAll(origin, Vector3.down, 150, ~0, QueryTriggerInteraction.Ignore))
                    {
                        if (hit.collider.name.IndexOf("shaped forest terrain", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        Vector3 point = hit.point + Vector3.up * 0.15f;
                        var half = new Vector3(size.x * 0.5f + 0.15f, Mathf.Max(0.1f, size.y * 0.5f - 0.15f), size.z * 0.5f + 0.15f);
                        if (!Physics.CheckBox(point + Vector3.up * (size.y * 0.5f + 0.15f), half, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)) return point;
                    }
                }
            throw new InvalidOperationException("No clear full-body species start near " + desired + " for " + prefab.name);
        }
    }
}
