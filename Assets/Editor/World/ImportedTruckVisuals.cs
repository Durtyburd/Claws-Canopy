using System;
using System.IO;
using ClawCanopy.Prototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Fits the supplied GLB onto the saved forest's existing network truck and adds two static wrecks.
    /// Gameplay truck colliders/anchors stay authoritative; source mesh, importer and prefab are intact.
    /// Wrecks use simple authored collision with a 1.2 m chassis gap for crouching cover. This is an
    /// initial visual fit: individual wheels, animated winch hardware and seat animation remain pending.
    /// </summary>
    public static class ImportedTruckVisuals
    {
        private const string ModelPath = "Assets/Art/ImportedModels/truck.glb";
        private const string VisualName = "Supplied tow truck visual";
        private const string WreckRootName = "Authored truck wreck hiding places";

        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (source == null) throw new FileNotFoundException("Import the supplied GLB before fitting its visual", ModelPath);
            var previous = SceneManager.GetActiveScene();
            var scene = SceneManager.GetSceneByPath(LoggingForestBlockoutBuilder.ScenePath);
            bool loaded = scene.IsValid() && scene.isLoaded;
            if (loaded && scene.isDirty) throw new InvalidOperationException("Save forest edits before fitting truck visuals.");
            if (!loaded) scene = EditorSceneManager.OpenScene(LoggingForestBlockoutBuilder.ScenePath, OpenSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(scene);
                PrototypeTruck truck = null;
                foreach (var root in scene.GetRootGameObjects())
                {
                    if (root.name == WreckRootName) UnityEngine.Object.DestroyImmediate(root);
                    else if (root.GetComponent<PrototypeTruck>() != null) truck = root.GetComponent<PrototypeTruck>();
                }
                if (truck == null) throw new InvalidOperationException("Missing forest recovery truck.");
                var oldVisual = truck.transform.Find(VisualName);
                if (oldVisual != null) UnityEngine.Object.DestroyImmediate(oldVisual.gameObject);
                FitVisual(source, truck.transform, VisualName);
                foreach (var renderer in truck.GetComponentsInChildren<MeshRenderer>())
                    if (renderer.name == "Chassis" || renderer.name == "Cab front" || renderer.name == "Wheel collider proxy")
                        renderer.enabled = false;

                var wrecks = new GameObject(WreckRootName).transform;
                AddWreck(source, wrecks, new Vector3(-19, 0.1f, 48), 25);
                AddWreck(source, wrecks, new Vector3(87, 0.1f, 97), -30);
                AssetDatabase.SaveAssets();
                EditorSceneManager.SaveScene(scene);
                Debug.Log("Supplied truck visual fitted; two static truck wrecks placed. Original driving/recovery components retained; crouch-clearance collision is authored separately from the visual mesh.");
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                if (!loaded && scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static void FitVisual(GameObject source, Transform parent, string name)
        {
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(source, parent);
            visual.name = name;
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            var bounds = LocalBounds(visual, parent);
            // One world unit is one metre. Preserve the supplied tire, cab and boom ratios.
            visual.transform.localScale *= 6.2f / bounds.size.z;
            bounds = LocalBounds(visual, parent);
            visual.transform.localPosition -= new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            foreach (var collider in visual.GetComponentsInChildren<Collider>()) collider.enabled = false;
            foreach (var renderer in visual.GetComponentsInChildren<Renderer>())
            {
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                    if (materials[i] != null) materials[i] = TruckPaint(materials[i]);
                renderer.sharedMaterials = materials;
            }
        }

        /// <summary>Regrade the existing playable truck without rebuilding its network identity.</summary>
        internal static void FitPlayable(Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                if (!root.TryGetComponent<PrototypeTruck>(out var truck)) continue;
                var artwork = truck.transform.Find(VisualName);
                if (!artwork) throw new InvalidOperationException("Truck artwork missing.");
                // Imported model normalized to one metre along Z. Remove the old per-axis stretch.
                artwork.localScale = Vector3.one;
                artwork.localScale *= 6.2f / LocalBounds(artwork.gameObject, truck.transform).size.z;
                var bounds = LocalBounds(artwork.gameObject, truck.transform);
                artwork.localPosition -= new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
                if (Mathf.Abs(bounds.size.x - 2.61f) > 0.08f || Mathf.Abs(bounds.size.y - 3.34f) > 0.08f)
                    throw new InvalidOperationException("Review replacement truck proportions " + bounds.size);
                foreach (Transform part in truck.transform)
                {
                    var at = part.localPosition;
                    if (part.name == "Wheel collider proxy")
                        part.localPosition = new Vector3(Mathf.Sign(at.x) * 1.01f, 0.5f, at.z > 0 ? 1.98f : -1.74f);
                    if (part.name == "Driver feet") part.localPosition = new Vector3(-0.48f, 0.71f, 0.83f);
                    if (part.name == "Rear winch") part.localPosition = new Vector3(0, 1.3f, -3.12f);
                }
                return;
            }
            throw new InvalidOperationException("Playable truck missing.");
        }

        private static Material TruckPaint(Material source)
        {
            // The generated source supplies metallic/normal maps that read nearly black at night.
            // Keep its base-color art and use a restrained matte finish for this low-poly scene.
            // This derivative material leaves the GLB's original material/maps untouched.
            const string path = "Assets/Art/ForestEnvironment/Materials/TruckPaint.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            foreach (string property in source.GetTexturePropertyNames())
                if (property.IndexOf("basecolor", StringComparison.OrdinalIgnoreCase) >= 0 || property == "_MainTex")
                {
                    var texture = source.GetTexture(property);
                    if (texture != null) { material.SetTexture("_BaseMap", texture); break; }
                }
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Metallic", 0.05f); material.SetFloat("_Smoothness", 0.18f);
            material.SetFloat("_Cull", 0); material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Bounds LocalBounds(GameObject visual, Transform parent)
        {
            bool initialized = false; var bounds = new Bounds();
            foreach (var renderer in visual.GetComponentsInChildren<Renderer>(true))
            {
                var world = renderer.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = world.center + Vector3.Scale(world.extents,
                        new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var point = parent.InverseTransformPoint(corner);
                    if (!initialized) { bounds = new Bounds(point, Vector3.zero); initialized = true; }
                    else bounds.Encapsulate(point);
                }
            }
            if (!initialized || bounds.size.x < 0.001f || bounds.size.y < 0.001f || bounds.size.z < 0.001f)
                throw new InvalidOperationException("Supplied truck has no usable renderer bounds.");
            return bounds;
        }

        private static void AddWreck(GameObject source, Transform parent, Vector3 position, float yaw)
        {
            var wreck = new GameObject("Abandoned tow truck - crouch shelter");
            wreck.transform.SetParent(parent, false); wreck.transform.position = position;
            // Fit while unrotated: world-axis renderer bounds must not inflate the local envelope.
            FitVisual(source, wreck.transform, "Wreck visual");
            var body = wreck.AddComponent<BoxCollider>();
            body.center = new Vector3(0, 1.5f, 0); body.size = new Vector3(2.6f, 0.6f, 4.7f);
            var cab = new GameObject("Wreck cab collision"); cab.transform.SetParent(wreck.transform, false);
            var cabCollider = cab.AddComponent<BoxCollider>();
            cabCollider.center = new Vector3(0, 2.05f, 1.4f); cabCollider.size = new Vector3(2.6f, 0.8f, 1.6f);
            foreach (float x in new[] { -1.2f, 1.2f }) foreach (float z in new[] { -1.7f, 1.7f })
            {
                var wheel = new GameObject("Wreck wheel collision"); wheel.transform.SetParent(wreck.transform, false);
                wheel.transform.localPosition = new Vector3(x, 0.5f, z);
                wheel.AddComponent<SphereCollider>().radius = 0.5f;
            }
            wreck.transform.rotation = Quaternion.Euler(0, yaw, 0);
            foreach (var child in wreck.GetComponentsInChildren<Transform>()) child.gameObject.isStatic = true;
        }
    }
}
