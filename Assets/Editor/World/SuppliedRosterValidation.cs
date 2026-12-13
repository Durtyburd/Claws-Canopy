using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ClawCanopy.Prototype;
using Mirror;
using UnityEditor;
using UnityEngine;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Editor-only structural and sampled-pose validation for the four authored prototype hunt species.
    /// Run after supplied visuals are built. It reads prefab assets, instantiates temporary copies,
    /// and writes pose PNGs plus a Markdown report only when invoked; it never saves prefab edits.
    /// ImportedModelPreview owns full-rig preview rendering; runtime recovery remains a separate check.
    /// </summary>
    public static class SuppliedRosterValidation
    {
        private const string PrefabFolder = "Assets/Prefabs/Prototype/";
        private const string PreviewFolder = "Docs/ArtPreviews";
        private const float RootPositionTolerance = 0.04f;
        private const float RootRotationTolerance = 1f;
        private const float RootScaleTolerance = 0.01f;
        private static readonly Species[] Roster =
        {
            new Species("Raptor", "SmallTarget", 3f, false, "SuppliedRaptor"),
            new Species("Iguanodon", "LargeTarget", 10f, true, "SuppliedIguanodon"),
            new Species("Parasaurolophus", "ParasaurolophusTarget", 9f, true, "SuppliedLargeCreatures"),
            new Species("TRex", "TRexTarget", 12f, true, "SuppliedLargeCreatures")
        };
        private static readonly PoseCategory[] Categories =
        {
            new PoseCategory("idle", "Idle"), new PoseCategory("walk", "Walk"),
            new PoseCategory("run", "Run"), new PoseCategory("attack", "Attack")
        };

        /// <summary>Validates all roster prefabs, captures available locomotion/attack poses, and writes a report.</summary>
        public static void InspectAndCapture()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Exit Play Mode before validating supplied roster prefabs.");
            Directory.CreateDirectory(PreviewFolder);
            var report = new StringBuilder();
            report.AppendLine("# Supplied animated creature roster validation");
            report.AppendLine();
            report.AppendLine("Generated UTC: " + DateTime.UtcNow.ToString("O"));
            report.AppendLine("Structural checks and sampled animation captures only; this does not replace live recovery or remote-client physics checks.");
            report.AppendLine();
            var identities = new HashSet<uint>();
            var failures = new List<string>();
            foreach (Species species in Roster)
            {
                try
                {
                    ValidateSpecies(species, identities, report);
                }
                catch (Exception exception)
                {
                    failures.Add(species.Key + ": " + exception.Message);
                    report.AppendLine("## " + species.Key + " — FAIL");
                    report.AppendLine();
                    report.AppendLine("- " + Escape(exception.Message));
                    report.AppendLine();
                    Debug.LogError("Supplied roster validation failed for " + species.Key + ": " + exception);
                }
            }
            report.AppendLine("## Result");
            report.AppendLine();
            report.AppendLine(failures.Count == 0 ? "PASS: all four supplied targets passed structural and sampled-pose checks." : "FAIL: " + failures.Count + " critical roster validation failure(s).");
            string reportPath = Path.Combine(PreviewFolder, "SuppliedRosterReport.md");
            File.WriteAllText(reportPath, report.ToString());
            if (failures.Count > 0)
                throw new InvalidOperationException("Supplied roster validation failed. See " + reportPath + Environment.NewLine + string.Join(Environment.NewLine, failures));
            Debug.Log("Supplied roster validation passed. Report: " + reportPath);
        }

        private static void ValidateSpecies(Species species, HashSet<uint> identities, StringBuilder report)
        {
            string path = PrefabFolder + species.Prefab + ".prefab";
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) throw new InvalidOperationException("Missing prefab " + path);
            var carcass = prefab.GetComponent<PrototypeCarcass>();
            var identity = prefab.GetComponent<NetworkIdentity>();
            var ragdoll = prefab.GetComponent<PrototypeCreatureRagdoll>();
            if (carcass == null || identity == null || ragdoll == null)
                throw new InvalidOperationException("Prefab is missing carcass, Mirror identity, or articulated ragdoll component.");
            if (!string.Equals(carcass.SpeciesKey, species.Key, StringComparison.Ordinal))
                throw new InvalidOperationException("Species profile key is " + carcass.SpeciesKey + ", expected " + species.Key + ".");
            if (carcass.IsLarge != species.IsLarge)
                throw new InvalidOperationException("Cargo class does not match the roster entry for " + species.Key + ".");
            if (Mathf.Abs(carcass.BodyLengthMetres - species.Length) > 0.05f)
                throw new InvalidOperationException("Profile body length is " + carcass.BodyLengthMetres.ToString("F2") + " m; expected " + species.Length.ToString("F1") + " m.");
            if (ragdoll.ArticulatedBodyCount != 14)
                throw new InvalidOperationException("Expected exactly 14 articulated child bodies, found " + ragdoll.ArticulatedBodyCount + ".");
            if (identity.assetId == 0 || !identities.Add(identity.assetId))
                throw new InvalidOperationException("Mirror NetworkIdentity assetId is zero or duplicates another roster prefab: " + identity.assetId);
            ValidateDimensions(carcass, species);

            GameObject instance = UnityEngine.Object.Instantiate(prefab);
            try
            {
                instance.name = prefab.name + " (roster validation only)";
                Transform visual = instance.transform.Find("DinosaurVisual");
                if (visual == null) throw new InvalidOperationException("Missing DinosaurVisual root.");
                var animator = visual.GetComponentInChildren<Animator>(true);
                if (animator == null || animator.runtimeAnimatorController == null)
                    throw new InvalidOperationException("Species rig has no Animator/controller.");
                if (animator.applyRootMotion)
                    throw new InvalidOperationException("Animator root motion must be disabled.");
                var driver = instance.GetComponent<PrototypeDinosaurVisual>();
                if (driver == null) throw new InvalidOperationException("PrototypeDinosaurVisual presentation driver is missing.");

                var skins = ValidateVisibleSkins(visual, species);
                foreach (var skin in skins) ValidateWeights(skin, species);
                var clips = animator.runtimeAnimatorController.animationClips;
                if (clips == null || clips.Length == 0) throw new InvalidOperationException("Animator controller has no clips.");
                ValidateSampledPoses(instance.transform, visual, animator, skins, clips, species, report);
                int captures = CaptureCategories(prefab, clips, species, report);
                report.AppendLine("## " + species.Key + " — PASS");
                report.AppendLine();
                report.AppendLine("- Prefab: " + path);
                report.AppendLine("- Mirror assetId: " + identity.assetId);
                report.AppendLine("- Profile/body dimensions: " + species.Length.ToString("F1") + " m length; fitted " + carcass.FittedDimensionsMetres.ToString("F2") + " m.");
                report.AppendLine("- Articulated child bodies: " + ragdoll.ArticulatedBodyCount + "; visible supplied skins: " + skins.Length + "; sampled captures: " + captures + ".");
                foreach (var skin in skins)
                    report.AppendLine("- Skin: " + skin.sharedMesh.vertexCount + " vertices on " + AssetDatabase.GetAssetPath(skin.sharedMesh));
                report.AppendLine();
            }
            finally { UnityEngine.Object.DestroyImmediate(instance); }
        }

        private static void ValidateDimensions(PrototypeCarcass carcass, Species species)
        {
            Vector3 dimensions = carcass.FittedDimensionsMetres;
            if (!Finite(dimensions) || dimensions.x <= 0 || dimensions.y <= 0 || dimensions.z <= 0)
                throw new InvalidOperationException("Measured supplied dimensions are missing or non-finite: " + dimensions);
            float tolerance = Mathf.Max(0.3f, species.Length * 0.08f);
            if (Mathf.Abs(dimensions.z - species.Length) > tolerance)
                throw new InvalidOperationException("Fitted forward dimension is " + dimensions.z.ToString("F2") + " m, inconsistent with the " + species.Length.ToString("F1") + " m profile.");
            if (dimensions.x > species.Length * 0.9f || dimensions.y > species.Length * 0.9f)
                throw new InvalidOperationException("Fitted width/height is out of scale: " + dimensions);
        }

        private static SkinnedMeshRenderer[] ValidateVisibleSkins(Transform visual, Species species)
        {
            string requiredFolder = "Assets/Art/CreatureVisuals/" + species.DerivativeFolder + "/";
            var visibleSupplied = new List<SkinnedMeshRenderer>();
            foreach (var renderer in visual.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                var skin = renderer as SkinnedMeshRenderer;
                string meshPath;
                if (skin != null) meshPath = skin.sharedMesh != null ? AssetDatabase.GetAssetPath(skin.sharedMesh) : string.Empty;
                else
                {
                    var filter = renderer.GetComponent<MeshFilter>();
                    meshPath = filter != null && filter.sharedMesh != null ? AssetDatabase.GetAssetPath(filter.sharedMesh) : string.Empty;
                }
                if (skin == null || string.IsNullOrEmpty(meshPath) || !meshPath.StartsWith(requiredFolder, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Visible renderer is package fallback or lacks a supplied skinned derivative: " + renderer.name + " (" + meshPath + ").");
                visibleSupplied.Add(skin);
            }
            if (visibleSupplied.Count == 0)
                throw new InvalidOperationException("No enabled supplied skin renderer is visible; package fallback is not accepted.");
            return visibleSupplied.ToArray();
        }

        private static void ValidateWeights(SkinnedMeshRenderer skin, Species species)
        {
            Mesh mesh = skin.sharedMesh;
            Transform[] bones = skin.bones;
            if (mesh == null || bones == null || bones.Length == 0 || mesh.bindposes.Length != bones.Length)
                throw new InvalidOperationException(species.Key + " renderer has incomplete mesh/bone/bindpose arrays: " + skin.name);
            foreach (var bone in bones) if (bone == null) throw new InvalidOperationException("Null skin bone on " + species.Key + "/" + skin.name);
            BoneWeight[] weights = mesh.boneWeights;
            if (weights == null || weights.Length != mesh.vertexCount)
                throw new InvalidOperationException("Skin weight count does not match vertices on " + skin.name);
            for (int i = 0; i < weights.Length; i++)
            {
                BoneWeight weight = weights[i];
                float sum = weight.weight0 + weight.weight1 + weight.weight2 + weight.weight3;
                if (!Finite(sum) || Mathf.Abs(sum - 1f) > 0.003f ||
                    !ValidInfluence(weight.boneIndex0, weight.weight0, bones.Length) ||
                    !ValidInfluence(weight.boneIndex1, weight.weight1, bones.Length) ||
                    !ValidInfluence(weight.boneIndex2, weight.weight2, bones.Length) ||
                    !ValidInfluence(weight.boneIndex3, weight.weight3, bones.Length))
                    throw new InvalidOperationException("Non-finite, unnormalized, or out-of-range bone weight at vertex " + i + " on " + skin.name);
            }
            foreach (Material material in skin.sharedMaterials)
                if (material == null || material.shader == null || !material.shader.isSupported)
                    throw new InvalidOperationException("Visible skin has an absent/unsupported material: " + skin.name);
        }

        private static bool ValidInfluence(int index, float weight, int boneCount)
        {
            return index >= 0 && index < boneCount && Finite(weight) && weight >= 0f;
        }

        private static void ValidateSampledPoses(Transform prefabRoot, Transform visual, Animator animator,
            SkinnedMeshRenderer[] skins, AnimationClip[] clips, Species species, StringBuilder report)
        {
            Vector3 rootPosition = prefabRoot.localPosition, rootScale = prefabRoot.localScale;
            Quaternion rootRotation = prefabRoot.localRotation;
            Vector3 visualPosition = visual.localPosition, visualScale = visual.localScale;
            Quaternion visualRotation = visual.localRotation;
            Vector3 animatorPosition = animator.transform.localPosition, animatorScale = animator.transform.localScale;
            Quaternion animatorRotation = animator.transform.localRotation;
            int sampled = 0;
            foreach (PoseCategory category in Categories)
            {
                AnimationClip clip = FindClip(clips, category.Match);
                if (clip == null)
                {
                    if (category.Name == "idle") throw new InvalidOperationException("Animator has no idle clip for required roster preview.");
                    report.AppendLine("- " + species.Key + " " + category.Name + ": no matching clip in controller.");
                    continue;
                }
                if (!Finite(clip.length) || clip.length <= 0f)
                    throw new InvalidOperationException("Invalid animation clip length: " + clip.name);
                for (int frame = 0; frame < 5; frame++)
                {
                    float time = clip.length * frame / 4f;
                    clip.SampleAnimation(animator.gameObject, time);
                    if ((prefabRoot.localPosition - rootPosition).sqrMagnitude > RootPositionTolerance * RootPositionTolerance ||
                        Quaternion.Angle(prefabRoot.localRotation, rootRotation) > RootRotationTolerance ||
                        (prefabRoot.localScale - rootScale).sqrMagnitude > RootScaleTolerance * RootScaleTolerance ||
                        (visual.localPosition - visualPosition).sqrMagnitude > RootPositionTolerance * RootPositionTolerance ||
                        Quaternion.Angle(visual.localRotation, visualRotation) > RootRotationTolerance ||
                        (visual.localScale - visualScale).sqrMagnitude > RootScaleTolerance * RootScaleTolerance ||
                        (animator.transform.localPosition - animatorPosition).sqrMagnitude > RootPositionTolerance * RootPositionTolerance ||
                        Quaternion.Angle(animator.transform.localRotation, animatorRotation) > RootRotationTolerance ||
                        (animator.transform.localScale - animatorScale).sqrMagnitude > RootScaleTolerance * RootScaleTolerance)
                        throw new InvalidOperationException("Sampled clip changed target/visual/Animator root transform: " + clip.name + " at " + time.ToString("F2") + " s.");
                    Bounds bounds = CombinedSkinBounds(skins, species);
                    float expected = species.Length;
                    if (!Finite(bounds.min) || !Finite(bounds.max) || !Finite(bounds.size) ||
                        bounds.size.z < expected * 0.45f || bounds.size.z > expected * 1.8f ||
                        bounds.size.x > expected * 1.5f || bounds.size.y > expected * 1.5f)
                        throw new InvalidOperationException("Animated supplied vertices are outside fitted bounds for " + clip.name + " at " + time.ToString("F2") + " s: " + bounds.size);
                    sampled++;
                }
                report.AppendLine("- " + species.Key + " " + category.Name + ": sampled " + clip.name + " at five times; finite vertices and stable roots.");
            }
            if (sampled == 0) throw new InvalidOperationException("No idle/walk/run/attack clips could be sampled.");
        }

        private static Bounds CombinedSkinBounds(SkinnedMeshRenderer[] skins, Species species)
        {
            bool found = false;
            Bounds combined = new Bounds();
            foreach (var skin in skins)
            {
                var baked = new Mesh();
                try
                {
                    skin.BakeMesh(baked, true);
                    Vector3[] vertices = baked.vertices;
                    if (vertices.Length == 0) throw new InvalidOperationException("Empty animated skin mesh: " + skin.name);
                    foreach (Vector3 vertex in vertices)
                    {
                        Vector3 world = skin.transform.TransformPoint(vertex);
                        if (!Finite(vertex) || !Finite(world)) throw new InvalidOperationException("Non-finite skinned vertex in " + species.Key + "/" + skin.name);
                        if (!found) { combined = new Bounds(world, Vector3.zero); found = true; }
                        else combined.Encapsulate(world);
                    }
                }
                finally { UnityEngine.Object.DestroyImmediate(baked); }
            }
            if (!found) throw new InvalidOperationException("No vertices from supplied renderer(s): " + species.Key);
            return combined;
        }

        private static int CaptureCategories(GameObject prefab, AnimationClip[] clips, Species species, StringBuilder report)
        {
            int captured = 0;
            foreach (PoseCategory category in Categories)
            {
                AnimationClip clip = FindClip(clips, category.Match);
                if (clip == null) continue;
                float time = clip.length * 0.5f;
                string name = "supplied_roster_" + species.Key.ToLowerInvariant() + "_" + category.Name;
                if (!ImportedModelPreview.Capture(prefab, name + "_front", new Vector3(0.45f, 0.36f, -1f), clip, time))
                    throw new InvalidOperationException("Front pose preview failed for " + species.Key + "/" + clip.name);
                if (!ImportedModelPreview.Capture(prefab, name + "_side", new Vector3(1f, 0.32f, 0f), clip, time))
                    throw new InvalidOperationException("Side pose preview failed for " + species.Key + "/" + clip.name);
                captured += 2;
                report.AppendLine("- Captures: " + name + "_front.png and " + name + "_side.png.");
            }
            return captured;
        }

        private static AnimationClip FindClip(AnimationClip[] clips, string match)
        {
            foreach (AnimationClip clip in clips)
                if (clip != null && clip.name.IndexOf(match, StringComparison.OrdinalIgnoreCase) >= 0) return clip;
            return null;
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool Finite(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);
        private static string Escape(string value) => value.Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ");

        private readonly struct Species
        {
            public readonly string Key, Prefab, DerivativeFolder;
            public readonly float Length;
            public readonly bool IsLarge;
            public Species(string key, string prefab, float length, bool isLarge, string derivativeFolder)
            { Key = key; Prefab = prefab; Length = length; IsLarge = isLarge; DerivativeFolder = derivativeFolder; }
        }
        private readonly struct PoseCategory
        {
            public readonly string Name, Match;
            public PoseCategory(string name, string match) { Name = name; Match = match; }
        }
    }
}
