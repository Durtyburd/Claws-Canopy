using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ClawCanopy.Prototype;
using UnityEditor;
using UnityEngine;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Captures source-model scale comparisons against the 1.8 m crew reference. Each capture
    /// builds a disposable art-only root, samples an idle pose before fitting, and strips behavior
    /// and physics components from clones only. Run after model import; output PNGs and a measured
    /// size report go to Docs/ArtPreviews. Captures document visual scale, not gameplay readiness.
    /// </summary>
    public static class CreatureScalePreview
    {
        private const string OutputFolder = "Docs/ArtPreviews";
        private const string HumanSourcePath = "Assets/Prefabs/Prototype/Player.prefab";
        private const string RaptorSourcePath = "Assets/Prefabs/Prototype/SmallTarget.prefab";

        private static readonly PreviewSource[] Sources =
        {
            new PreviewSource("Raptor", RaptorSourcePath, false, false),
            new PreviewSource("Iguanodon", "Assets/polyperfect/Low Poly Animated Dinosaurs/- Prefabs/Dinosaurs/Iguanodon.prefab", true, false),
            new PreviewSource("Parasaurolophus", "Assets/Art/ImportedModels/Parasaurolophus.glb", false, false),
            new PreviewSource("TRex", "Assets/Art/ImportedModels/trex.glb", false, false),
            new PreviewSource("Stegosaurus", "Assets/In-use Assets/DinoVariants/Stegosaurus_G.prefab", true, false),
            new PreviewSource("Pachycephalosaurus", "Assets/In-use Assets/DinoVariants/Pachycephalosaurus.prefab", true, false),
            new PreviewSource("Pteranodon", "Assets/In-use Assets/DinoVariants/Pteranodon.prefab", true, true),
            new PreviewSource("Compsognathus", null, true, false)
        };

        [MenuItem("Tools/Claw & Canopy/Creatures/Capture Scale Comparisons")]
        public static void CaptureAll()
        {
            Directory.CreateDirectory(OutputFolder);
            var report = new StringBuilder();
            report.AppendLine("# Creature Scale Preview Report");
            report.AppendLine();
            report.AppendLine("Visual measurements from sampled source poses, uniformly fitted to authored metric targets. These previews do not establish gameplay or rig quality.");
            report.AppendLine();

            CreatureScaleProfile humanProfile = CreatureScaleLibrary.Get("Human");
            GameObject humanSource = AssetDatabase.LoadAssetAtPath<GameObject>(HumanSourcePath);
            if (humanSource == null || humanProfile == null)
            {
                report.AppendLine("Human scale reference: PENDING — missing source prefab or profile at " + HumanSourcePath + ".");
                foreach (PreviewSource source in Sources)
                    AppendPending(report, source, "human scale reference is unavailable");
                WriteReport(report);
                return;
            }

            foreach (PreviewSource source in Sources)
                CaptureOne(source, humanSource, humanProfile, report);

            WriteReport(report);
            Debug.Log("Creature scale comparison pass finished. Report: " + OutputFolder + "/CreatureScaleReport.md");
        }

        /// <summary>Captures one named creature comparison using the currently authored profile.</summary>
        public static bool Capture(string key)
        {
            PreviewSource source = Array.Find(Sources, item => string.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase));
            if (source.Key == null)
                throw new ArgumentException("No preview source is registered for profile key " + key + ".", nameof(key));

            Directory.CreateDirectory(OutputFolder);
            var report = new StringBuilder();
            CreatureScaleProfile humanProfile = CreatureScaleLibrary.Get("Human");
            GameObject humanSource = AssetDatabase.LoadAssetAtPath<GameObject>(HumanSourcePath);
            CaptureOne(source, humanSource, humanProfile, report);
            WriteReport(report);
            return report.ToString().Contains("captured");
        }

        private static void CaptureOne(PreviewSource source, GameObject humanSource,
            CreatureScaleProfile humanProfile, StringBuilder report)
        {
            CreatureScaleProfile profile = CreatureScaleLibrary.Get(source.Key);
            if (profile == null)
            {
                AppendPending(report, source, "missing scale profile");
                return;
            }
            if (source.SourcePath == null)
            {
                AppendPending(report, source, "no matching source model is assigned; no substitute used");
                return;
            }

            GameObject creatureSource = AssetDatabase.LoadAssetAtPath<GameObject>(source.SourcePath);
            if (humanSource == null || creatureSource == null)
            {
                AppendPending(report, source, "source asset not imported or found (" + source.SourcePath + ")");
                return;
            }

            GameObject artRoot = new GameObject("Scale Preview " + source.Key);
            artRoot.hideFlags = HideFlags.HideAndDontSave;
            // Keep clones inactive while they are prepared so edit-mode ExecuteAlways components
            // cannot start their normal behavior before those clone-only components are stripped.
            artRoot.SetActive(false);
            GameObject human = null;
            GameObject creature = null;
            var bakedMeshes = new List<Mesh>();
            try
            {
                human = InstantiateArtClone(humanSource, artRoot.transform);
                creature = InstantiateArtClone(creatureSource, artRoot.transform);

                SampleIdlePose(human);
                if (source.WingSpanTarget) SampleWidestWingPose(creature);
                else SampleIdlePose(creature);
                StripNonArtComponents(human);
                StripNonArtComponents(creature);
                artRoot.SetActive(true);
                BakeSkinnedMeshes(human, bakedMeshes);
                BakeSkinnedMeshes(creature, bakedMeshes);

                FitHumanToHeight(human, humanProfile.MetricHeight);
                FitCreatureToTarget(creature, profile, source.WingSpanTarget);

                if (!TryGetBounds(creature, out Bounds creatureBounds) || !TryGetBounds(human, out Bounds humanBounds))
                {
                    AppendPending(report, source, "no measurable rendered geometry");
                    return;
                }

                // Both feet/base planes sit on y=0. Place the crew just beyond the creature's
                // visible longitudinal extent so the scale comparison remains easy to read.
                creature.transform.position += Vector3.down * creatureBounds.min.y;
                human.transform.position += new Vector3(creatureBounds.max.x + 1.2f - humanBounds.min.x,
                    -humanBounds.min.y, 0f);

                if (!TryGetBounds(creature, out creatureBounds) || !TryGetBounds(human, out humanBounds))
                {
                    AppendPending(report, source, "bounds became unavailable after ground placement");
                    return;
                }

                bool captured = ImportedModelPreview.Capture(artRoot, "creature_scale_" + source.Key,
                    new Vector3(0f, 0.25f, -1f));
                string state = captured ? "captured" : "capture failed";
                report.AppendLine("- **" + profile.DisplayName + "** — " + state + "; source: `" + source.SourcePath + "`; target " +
                    (source.WingSpanTarget ? "wingspan " : "body length ") + TargetValue(profile, source.WingSpanTarget) +
                    " m; measured rendered bounds " + FormatBounds(creatureBounds.size) + " m (H/W/D); crew reference " +
                    FormatBounds(humanBounds.size) + " m (H/W/D). Preview: `creature_scale_" + source.Key + ".png`. " +
                    (source.IsLegacy ? "Source is an existing package/legacy visual; gameplay scaling is not implied." : ""));
            }
            catch (Exception exception)
            {
                report.AppendLine("- **" + source.Key + "** — pending after preview error: " + exception.Message + "; source: `" + source.SourcePath + "`.");
                Debug.LogException(exception);
            }
            finally
            {
                if (artRoot != null)
                    UnityEngine.Object.DestroyImmediate(artRoot);
                for (int i = 0; i < bakedMeshes.Count; i++)
                    if (bakedMeshes[i] != null)
                        UnityEngine.Object.DestroyImmediate(bakedMeshes[i]);
            }
        }

        private static GameObject InstantiateArtClone(GameObject source, Transform parent)
        {
            GameObject clone = UnityEngine.Object.Instantiate(source, parent, false);
            clone.name = source.name + " (scale preview clone)";
            clone.hideFlags = HideFlags.HideAndDontSave;
            return clone;
        }

        private static void SampleIdlePose(GameObject clone)
        {
            Animator animator = clone.GetComponentInChildren<Animator>(true);
            if (animator == null || animator.runtimeAnimatorController == null)
                return;

            AnimationClip[] clips = animator.runtimeAnimatorController.animationClips;
            foreach (AnimationClip clip in clips)
            {
                if (clip == null || clip.name.IndexOf("idle", StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                clip.SampleAnimation(animator.gameObject, Mathf.Max(0f, clip.length * 0.2f));
                return;
            }
        }

        private static void StripNonArtComponents(GameObject clone)
        {
            foreach (Behaviour behaviour in clone.GetComponentsInChildren<Behaviour>(true))
                behaviour.enabled = false;

            // Removing components is restricted to disposable preview clones. The current sampled
            // bone transforms remain in place after Animator removal for skinned-mesh baking.
            var scripts = clone.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = scripts.Length - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(scripts[i]);
            foreach (Animator component in clone.GetComponentsInChildren<Animator>(true))
                UnityEngine.Object.DestroyImmediate(component);
            foreach (Animation component in clone.GetComponentsInChildren<Animation>(true))
                UnityEngine.Object.DestroyImmediate(component);
            foreach (Collider component in clone.GetComponentsInChildren<Collider>(true))
                UnityEngine.Object.DestroyImmediate(component);
            foreach (Joint component in clone.GetComponentsInChildren<Joint>(true))
                UnityEngine.Object.DestroyImmediate(component);
            foreach (Rigidbody component in clone.GetComponentsInChildren<Rigidbody>(true))
                UnityEngine.Object.DestroyImmediate(component);
        }

        private static void BakeSkinnedMeshes(GameObject clone, List<Mesh> generatedMeshes)
        {
            foreach (SkinnedMeshRenderer skin in clone.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (skin.sharedMesh == null)
                    continue;

                // ImportedModelPreview.Capture clones the comparison root again. Freeze the
                // already-sampled local bone pose here so that second clone no longer depends on
                // prefab bone references or an Animator that has been stripped from this clone.
                var baked = new Mesh { name = skin.name + " (scale preview bake)", hideFlags = HideFlags.HideAndDontSave };
                generatedMeshes.Add(baked);
                skin.BakeMesh(baked, true);
                baked.RecalculateBounds();

                MeshFilter filter = skin.GetComponent<MeshFilter>();
                if (filter == null)
                    filter = skin.gameObject.AddComponent<MeshFilter>();
                filter.sharedMesh = baked;

                MeshRenderer meshRenderer = skin.GetComponent<MeshRenderer>();
                if (meshRenderer == null)
                    meshRenderer = skin.gameObject.AddComponent<MeshRenderer>();
                meshRenderer.sharedMaterials = skin.sharedMaterials;
                meshRenderer.enabled = skin.enabled;
                meshRenderer.shadowCastingMode = skin.shadowCastingMode;
                meshRenderer.receiveShadows = skin.receiveShadows;
                meshRenderer.lightProbeUsage = skin.lightProbeUsage;
                meshRenderer.reflectionProbeUsage = skin.reflectionProbeUsage;
                meshRenderer.motionVectorGenerationMode = skin.motionVectorGenerationMode;

                UnityEngine.Object.DestroyImmediate(skin);
            }
        }

        private static void SampleWidestWingPose(GameObject clone)
        {
            var animator = clone.GetComponentInChildren<Animator>(true);
            if (animator == null || animator.runtimeAnimatorController == null) return;
            AnimationClip widest = null; float widestTime = 0, maxSpan = 0;
            foreach (var clip in animator.runtimeAnimatorController.animationClips)
                for (int step = 0; step < 8; step++)
                {
                    float time = clip.length * step / 8;
                    clip.SampleAnimation(animator.gameObject, time);
                    if (!TryGetBounds(clone, out var bounds)) continue;
                    float span = Mathf.Max(bounds.size.x, bounds.size.z);
                    if (span > maxSpan) { maxSpan = span; widest = clip; widestTime = time; }
                }
            if (widest != null) widest.SampleAnimation(animator.gameObject, widestTime);
        }

        private static void FitHumanToHeight(GameObject human, float targetHeight)
        {
            if (targetHeight <= 0f || !TryGetBounds(human, out Bounds bounds) || bounds.size.y <= 0.0001f)
                return;
            human.transform.localScale *= targetHeight / bounds.size.y;
        }

        private static void FitCreatureToTarget(GameObject creature, CreatureScaleProfile profile, bool wingSpan)
        {
            if (!TryGetBounds(creature, out Bounds bounds))
                return;

            float target = TargetValue(profile, wingSpan);
            if (target <= 0f)
                return;

            // Rotate the model's longest horizontal axis to X so all comparison previews share
            // one side-on camera convention. Use posed renderer bounds to choose the axis.
            if (bounds.size.z > bounds.size.x)
                creature.transform.rotation = Quaternion.Euler(0f, 90f, 0f) * creature.transform.rotation;

            if (!TryGetBounds(creature, out bounds))
                return;
            float horizontalExtent = Mathf.Max(bounds.size.x, bounds.size.z);
            if (horizontalExtent > 0.0001f)
                creature.transform.localScale *= target / horizontalExtent;
        }

        private static float TargetValue(CreatureScaleProfile profile, bool wingSpan)
        {
            return wingSpan ? profile.WingSpan : profile.BodyLength;
        }

        private static bool TryGetBounds(GameObject root, out Bounds bounds)
        {
            bool found = false;
            bounds = default;
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.enabled)
                    continue;

                if (renderer is SkinnedMeshRenderer skin && skin.sharedMesh != null)
                {
                    Mesh baked = new Mesh();
                    try
                    {
                        skin.BakeMesh(baked, true);
                        Vector3[] vertices = baked.vertices;
                        for (int i = 0; i < vertices.Length; i++)
                        {
                            Vector3 point = skin.transform.TransformPoint(vertices[i]);
                            if (!found) { bounds = new Bounds(point, Vector3.zero); found = true; }
                            else bounds.Encapsulate(point);
                        }
                    }
                    finally
                    {
                        UnityEngine.Object.DestroyImmediate(baked);
                    }
                }
                else if (renderer is MeshRenderer && renderer.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null)
                {
                    // Renderer.bounds is an axis-aligned world box and grows when the source
                    // is rotated. Measure the actual transformed vertices so fitting stays
                    // consistent before and after a skin is frozen into a static preview mesh.
                    Vector3[] vertices = filter.sharedMesh.vertices;
                    for (int i = 0; i < vertices.Length; i++)
                    {
                        Vector3 point = filter.transform.TransformPoint(vertices[i]);
                        if (!found) { bounds = new Bounds(point, Vector3.zero); found = true; }
                        else bounds.Encapsulate(point);
                    }
                }
                else if (!found)
                {
                    bounds = renderer.bounds;
                    found = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }
            return found;
        }

        private static string FormatBounds(Vector3 size)
        {
            return "(" + size.y.ToString("0.00") + "/" + size.x.ToString("0.00") + "/" + size.z.ToString("0.00") + ")";
        }

        private static void AppendPending(StringBuilder report, PreviewSource source, string reason)
        {
            report.AppendLine("- **" + source.Key + "** — preview pending: " + reason +
                (source.SourcePath == null ? "." : "; source: `" + source.SourcePath + "`."));
        }

        private static void WriteReport(StringBuilder report)
        {
            Directory.CreateDirectory(OutputFolder);
            File.WriteAllText(Path.Combine(OutputFolder, "CreatureScaleReport.md"), report.ToString());
        }

        private readonly struct PreviewSource
        {
            public readonly string Key;
            public readonly string SourcePath;
            public readonly bool IsLegacy;
            public readonly bool WingSpanTarget;

            public PreviewSource(string key, string sourcePath, bool isLegacy, bool wingSpanTarget)
            {
                Key = key;
                SourcePath = sourcePath;
                IsLegacy = isLegacy;
                WingSpanTarget = wingSpanTarget;
            }
        }
    }
}
