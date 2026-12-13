using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Captures neutral-background inspection images for the seven supplied GLB source assets.
    /// Place this editor-only script under Assets/Editor/World. Run CaptureAll after Unity finishes
    /// importing the GLBs; it writes PNGs to Docs/ArtPreviews without changing scenes or source assets.
    /// Truck gets two diagonal inspection angles. Images show the imported renderers and materials,
    /// but do not establish rig quality, animation, scale suitability or gameplay readiness.
    /// </summary>
    public static class ImportedModelPreview
    {
        private const int ImageSize = 768;
        private const string SourceFolder = "Assets/Art/ImportedModels/";
        private const string OutputFolder = "Docs/ArtPreviews";
        private static readonly Color Background = new Color(0.32f, 0.34f, 0.36f, 1f);

        /// <summary>
        /// Renders imported source GLBs into review PNGs. Safe to run from an editor menu or another
        /// editor utility after import; source objects are instantiated only in a PreviewRenderUtility
        /// scene and destroyed before returning. Missing or failed imports are logged and skipped.
        /// </summary>
        public static void CaptureAll()
        {
            Directory.CreateDirectory(OutputFolder);
            int captured = 0;
            foreach (var model in Models)
            {
                string assetPath = SourceFolder + model.FileName + ".glb";
                var source = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
                if (source == null)
                {
                    Debug.LogWarning("Imported model preview skipped; no imported GameObject at " + assetPath);
                    continue;
                }

                if (model.Truck)
                {
                    captured += Capture(source, model.OutputName + "_front", new Vector3(-1f, 0.65f, -1f)) ? 1 : 0;
                    captured += Capture(source, model.OutputName + "_rear", new Vector3(1f, 0.65f, 1f)) ? 1 : 0;
                }
                else
                {
                    captured += Capture(source, model.OutputName, new Vector3(-1f, 0.65f, -1f)) ? 1 : 0;
                }
            }

            Debug.Log("Imported model previews captured: " + captured + ". Output: " + OutputFolder);
        }

        private static readonly Model[] Models =
        {
            new Model("camp", "camp"),
            new Model("truck", "truck", true),
            new Model("soldier character 3d model", "soldier_character_3d_model"),
            new Model("raptor", "raptor"),
            new Model("iguanodon model", "iguanodon_model"),
            new Model("Parasaurolophus", "Parasaurolophus"),
            new Model("trex", "trex")
        };

        /// <summary>Render an isolated source/prefab, optionally sampling one animation pose for review.</summary>
        public static bool Capture(GameObject source, string outputName, Vector3 cameraDirection, AnimationClip poseClip = null, float poseTime = 0)
        {
            PreviewRenderUtility preview = null;
            GameObject instance = null;
            RenderTexture readback = null;
            RenderTexture previousActive = RenderTexture.active;
            try
            {
                preview = new PreviewRenderUtility();
                preview.camera.clearFlags = CameraClearFlags.SolidColor;
                preview.camera.backgroundColor = Background;
                preview.camera.fieldOfView = 30f;
                preview.camera.aspect = 1f;
                preview.camera.nearClipPlane = 0.01f;
                preview.camera.farClipPlane = 10000f;

                // PreviewRenderUtility supplies isolated preview lights; aim one as a soft key and
                // keep a dim fill so dark imported materials remain legible against the gray field.
                if (preview.lights != null && preview.lights.Length > 0)
                {
                    preview.lights[0].intensity = 1.35f;
                    preview.lights[0].transform.rotation = Quaternion.Euler(35f, -35f, 0f);
                    preview.lights[0].shadows = LightShadows.None;
                }
                if (preview.lights != null && preview.lights.Length > 1)
                {
                    preview.lights[1].intensity = 0.55f;
                    preview.lights[1].transform.rotation = Quaternion.Euler(20f, 145f, 0f);
                    preview.lights[1].shadows = LightShadows.None;
                }

                instance = UnityEngine.Object.Instantiate(source);
                instance.name = source.name + " (preview only)";
                instance.hideFlags = HideFlags.HideAndDontSave;
                preview.AddSingleGO(instance);
                if (poseClip != null)
                {
                    var animator = instance.GetComponentInChildren<Animator>(true);
                    poseClip.SampleAnimation(animator != null ? animator.gameObject : instance, poseTime);
                }

                if (!TryGetBounds(instance, out Bounds bounds))
                {
                    Debug.LogWarning("Imported model preview skipped; no renderers found in " + source.name);
                    return false;
                }

                Vector3 direction = cameraDirection.normalized;
                float radius = Mathf.Max(bounds.extents.magnitude, 0.05f);
                float halfFovRadians = preview.camera.fieldOfView * 0.5f * Mathf.Deg2Rad;
                float distance = radius / Mathf.Sin(halfFovRadians) * 1.12f;
                preview.camera.transform.position = bounds.center + direction * distance;
                preview.camera.transform.rotation = Quaternion.LookRotation(bounds.center - preview.camera.transform.position, Vector3.up);
                preview.camera.farClipPlane = Mathf.Max(100f, distance + radius * 4f);

                var rect = new Rect(0f, 0f, ImageSize, ImageSize);
                preview.BeginPreview(rect, GUIStyle.none);
                preview.Render(true);
                Texture rendered = preview.EndPreview();
                if (rendered == null)
                    throw new InvalidOperationException("PreviewRenderUtility returned no rendered image.");

                readback = RenderTexture.GetTemporary(ImageSize, ImageSize, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                Graphics.Blit(rendered, readback);
                RenderTexture.active = readback;
                var image = new Texture2D(ImageSize, ImageSize, TextureFormat.RGB24, false, false);
                try
                {
                    image.ReadPixels(new Rect(0f, 0f, ImageSize, ImageSize), 0, 0);
                    image.Apply(false, false);
                    File.WriteAllBytes(Path.Combine(OutputFolder, outputName + ".png"), image.EncodeToPNG());
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(image);
                }
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogError("Imported model preview failed for " + source.name + ": " + exception);
                return false;
            }
            finally
            {
                RenderTexture.active = previousActive;
                if (readback != null)
                    RenderTexture.ReleaseTemporary(readback);
                if (preview != null)
                    preview.Cleanup();
                if (instance != null)
                    UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        private static bool TryGetBounds(GameObject root, out Bounds bounds)
        {
            bool found = false; bounds = default;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                if (renderer is SkinnedMeshRenderer skin)
                {
                    var mesh = new Mesh();
                    try
                    {
                        skin.BakeMesh(mesh, true);
                        foreach (var vertex in mesh.vertices)
                        {
                            Vector3 point = skin.transform.TransformPoint(vertex);
                            if (!found) { bounds = new Bounds(point, Vector3.zero); found = true; }
                            else bounds.Encapsulate(point);
                        }
                    }
                    finally { UnityEngine.Object.DestroyImmediate(mesh); }
                }
                else if (!found) { bounds = renderer.bounds; found = true; }
                else bounds.Encapsulate(renderer.bounds);
            }
            return found;
        }

        private readonly struct Model
        {
            public readonly string FileName;
            public readonly string OutputName;
            public readonly bool Truck;

            public Model(string fileName, string outputName, bool truck = false)
            {
                FileName = fileName;
                OutputName = outputName;
                Truck = truck;
            }
        }
    }
}
