using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Adds the supplied camp compound behind the existing recovery yard. The original GLB stays
    /// intact; a generator-owned root contains its visual, static walkable mesh collision and apron.
    /// Delivery/truck/crew starts stay clear. This is a camp environment, not the extraction/shop system.
    /// Run outside Play Mode after the forest exists; only this builder's root is replaced on rerun.
    /// </summary>
    public static class SuppliedCampVisualBuilder
    {
        // User rejected this model. Retained authoring code is disabled and has no request/menu entry.
        private static bool CampModelApproved => false;
        public const string RootName = "Supplied camp compound";
        private const string SourcePath = "Assets/Art/ImportedModels/camp.glb";

        public static void Apply()
        {
            if (!CampModelApproved) throw new InvalidOperationException("camp.glb was rejected by the user and must not be placed or packaged.");
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(SourcePath);
            if (source == null) throw new FileNotFoundException("Import the supplied camp first", SourcePath);
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = SceneManager.GetSceneByPath(LoggingForestBlockoutBuilder.ScenePath);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            if (!opened && scene.isDirty) throw new InvalidOperationException("Save forest edits before fitting the camp.");
            if (opened) scene = EditorSceneManager.OpenScene(LoggingForestBlockoutBuilder.ScenePath, OpenSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(scene);
                foreach (var item in scene.GetRootGameObjects())
                    if (item.name == RootName) UnityEngine.Object.DestroyImmediate(item);
                var root = new GameObject(RootName);
                var model = (GameObject)PrefabUtility.InstantiatePrefab(source, root.transform);
                model.name = "Supplied camp GLB - static compound";
                model.transform.localRotation = Quaternion.Euler(0, 180, 0);
                Bounds bounds = GeometryBounds(model);
                model.transform.localScale *= 30f / Mathf.Max(bounds.size.x, bounds.size.z);
                bounds = GeometryBounds(model);
                // Entire apron ends at z=-18.5, outside the existing base action rectangle.
                // The foundation also supports the part beyond the generated terrain's south edge.
                Vector3 centre = new Vector3(-10, 0.1f, -35);
                model.transform.position += new Vector3(centre.x - bounds.center.x, centre.y - bounds.min.y, centre.z - bounds.center.z);
                // Non-convex collision is static: individual walls and openings retain their shape.
                // A single enclosing box would incorrectly fill the courtyard and block its entrance.
                foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (filter.sharedMesh == null) continue;
                    var collider = filter.gameObject.GetComponent<MeshCollider>();
                    // Unity's missing-component handle can compare equal to null without being
                    // CLR null, so a null-coalescing expression would skip AddComponent here.
                    if (collider == null) collider = filter.gameObject.AddComponent<MeshCollider>();
                    collider.sharedMesh = filter.sharedMesh; collider.convex = false;
                }
                var apron = GameObject.CreatePrimitive(PrimitiveType.Cube);
                apron.name = "Camp foundation apron"; apron.transform.SetParent(root.transform, false);
                apron.transform.position = new Vector3(centre.x, 0, centre.z);
                apron.transform.localScale = new Vector3(33, 0.16f, 33);
                string materialPath = "Assets/Art/ForestEnvironment/Materials/SuppliedCampApron.mat";
                var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
                if (material == null)
                {
                    material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                    material.color = new Color(0.17f, 0.18f, 0.15f); material.SetFloat("_Smoothness", 0.05f);
                    AssetDatabase.CreateAsset(material, materialPath);
                }
                apron.GetComponent<Renderer>().sharedMaterial = material;
                var lamp = new GameObject("Camp compound worklight").AddComponent<Light>();
                lamp.transform.SetParent(root.transform, false); lamp.transform.position = new Vector3(-10, 9, -19);
                lamp.transform.rotation = Quaternion.LookRotation(new Vector3(-10, 0, -35) - lamp.transform.position);
                lamp.type = LightType.Spot; lamp.range = 45; lamp.spotAngle = 95;
                lamp.intensity = 12; lamp.color = new Color(1, 0.77f, 0.52f); lamp.shadows = LightShadows.None;
                ClearGeneratedVegetation(scene, new Bounds(new Vector3(-10, 8, -35), new Vector3(33, 24, 33)));
                AssetDatabase.SaveAssets(); EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
                Debug.Log("Supplied camp placed with static collision behind the recovery yard; extraction/shop gameplay remains separate.");
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static Bounds GeometryBounds(GameObject model)
        {
            bool found = false; Bounds bounds = default;
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
                foreach (var vertex in filter.sharedMesh.vertices)
                {
                    Vector3 point = filter.transform.TransformPoint(vertex);
                    if (!found) { bounds = new Bounds(point, Vector3.zero); found = true; } else bounds.Encapsulate(point);
                }
            if (!found) throw new InvalidOperationException("Supplied camp contains no mesh geometry.");
            return bounds;
        }

        private static void ClearGeneratedVegetation(Scene scene, Bounds footprint)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name != "Forest environment - existing project assets") continue;
                foreach (Transform child in root.transform)
                {
                    // Only individual generator-owned vegetation. Never hide combined terrain,
                    // landmarks or gameplay objects whose pivot happens to lie inside this footprint.
                    string name = child.name;
                    bool vegetation = name.StartsWith("Ancient forest tree") || name.Contains("Fern") || name.Contains("Bush");
                    if (vegetation && footprint.Contains(child.position)) child.gameObject.SetActive(false);
                }
            }
        }
    }
}
