using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ClawCanopy.EditorTools
{
    /// <summary>Samples integrated visual prefabs without running gameplay. Detects root transform
    /// drift, invalid/exploded skins and missing material/bone references, then captures review poses.
    /// Structural acceptance never replaces the required visual and recovery Play Mode checks.</summary>
    public static class SuppliedVisualValidation
    {
        public static void InspectAndCapture()
        {
            var report = new StringBuilder();
            Validate("Assets/Prefabs/Prototype/Player.prefab", "crew", false, report);
            Validate("Assets/Prefabs/Prototype/SmallTarget.prefab", "supplied_raptor", true, report);
            File.WriteAllText("supplied-visual-result.txt", "PASS: sampled finite skins and stable visual roots\n" + report);
        }

        private static void Validate(string path, string name, bool raptor, StringBuilder report)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) throw new InvalidOperationException("Missing visual prefab " + path);
            var instance = UnityEngine.Object.Instantiate(prefab);
            try
            {
                var animator = instance.GetComponentInChildren<Animator>(true);
                if (animator == null || animator.runtimeAnimatorController == null || animator.applyRootMotion)
                    throw new InvalidOperationException(name + " has no in-place animation controller.");
                var skin = raptor ? instance.transform.Find("DinosaurVisual/SuppliedRaptorSkin")?.GetComponent<SkinnedMeshRenderer>() : animator.GetComponentInChildren<SkinnedMeshRenderer>();
                if (skin == null || !skin.enabled || skin.sharedMesh == null || skin.bones.Length < 10)
                    throw new InvalidOperationException(name + " supplied skin not integrated.");
                foreach (var bone in skin.bones) if (bone == null) throw new InvalidOperationException(name + " has a missing bone.");
                foreach (var weight in skin.sharedMesh.boneWeights)
                {
                    float sum = weight.weight0 + weight.weight1 + weight.weight2 + weight.weight3;
                    if (!float.IsFinite(sum) || Mathf.Abs(sum - 1) > 0.002f ||
                        weight.boneIndex0 >= skin.bones.Length || weight.boneIndex1 >= skin.bones.Length ||
                        weight.boneIndex2 >= skin.bones.Length || weight.boneIndex3 >= skin.bones.Length)
                        throw new InvalidOperationException(name + " has invalid skin weights.");
                }
                foreach (var material in skin.sharedMaterials)
                    if (material == null || material.shader == null || !material.shader.isSupported)
                        throw new InvalidOperationException(name + " has an unsupported material.");
                Vector3 position = animator.transform.localPosition, scale = animator.transform.localScale;
                Quaternion rotation = animator.transform.localRotation;
                var clips = animator.runtimeAnimatorController.animationClips;
                if (clips.Length > 0)
                    ImportedModelPreview.Capture(prefab, name + "_initial_fit", new Vector3(1.5f, 0.7f, 2.5f), clips[0], 0);
                foreach (var clip in animator.runtimeAnimatorController.animationClips)
                {
                    if (!clip.name.Contains("Idle") && !clip.name.Contains("Walk") && !clip.name.Contains("Run") && !clip.name.Contains("Attack")) continue;
                    for (int frame = 0; frame < 5; frame++)
                    {
                        clip.SampleAnimation(animator.gameObject, clip.length * frame / 5f);
                        if ((animator.transform.localPosition - position).sqrMagnitude > 0.0001f ||
                            (animator.transform.localScale - scale).sqrMagnitude > 0.0001f || Quaternion.Angle(animator.transform.localRotation, rotation) > 0.1f)
                            throw new InvalidOperationException(name + " animation overwrote fitted visual root: " + clip.name);
                        Bounds bounds = SkinBounds(skin);
                        if (!Finite(bounds.size) || bounds.size.magnitude < 0.5f || bounds.size.magnitude > (raptor ? 9 : 4))
                            throw new InvalidOperationException(name + " has invalid animated bounds in " + clip.name + ": " + bounds);
                        if (!raptor && bounds.size.y < 1.4f) throw new InvalidOperationException("Crew animation shrank the fitted model: " + clip.name);
                    }
                    report.AppendLine(name + " " + clip.name + ": five finite poses, visual root stable.");
                    if (!ImportedModelPreview.Capture(prefab, name + "_" + clip.name.Replace(" ", "_"), new Vector3(1.5f, 0.7f, 2.5f), clip, clip.length * 0.25f))
                        throw new InvalidOperationException("Pose capture failed: " + name + "/" + clip.name);
                    if (raptor && !ImportedModelPreview.Capture(prefab, name + "_" + clip.name.Replace(" ", "_") + "_side", new Vector3(1, 0.25f, 0), clip, clip.length * 0.25f))
                        throw new InvalidOperationException("Side pose capture failed: " + clip.name);
                }
                report.AppendLine(name + " vertices=" + skin.sharedMesh.vertexCount + "; bones=" + skin.bones.Length);
            }
            finally { UnityEngine.Object.DestroyImmediate(instance); }
        }

        private static Bounds SkinBounds(SkinnedMeshRenderer skin)
        {
            var mesh = new Mesh();
            try
            {
                skin.BakeMesh(mesh, true); var vertices = mesh.vertices;
                if (vertices.Length == 0) throw new InvalidOperationException("Empty skin.");
                var bounds = new Bounds(skin.transform.TransformPoint(vertices[0]), Vector3.zero);
                foreach (var vertex in vertices)
                {
                    Vector3 point = skin.transform.TransformPoint(vertex);
                    if (!Finite(point)) throw new InvalidOperationException("Nonfinite skinned vertex in " + skin.name);
                    bounds.Encapsulate(point);
                }
                return bounds;
            }
            finally { UnityEngine.Object.DestroyImmediate(mesh); }
        }
        private static bool Finite(Vector3 value) => float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
    }
}
