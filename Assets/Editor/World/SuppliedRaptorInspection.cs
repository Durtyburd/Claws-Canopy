using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ClawCanopy.EditorTools
{
    /// <summary>Read-only Unity-space bone and skin-weight centroid report for the supplied raptor.
    /// Actual positions, not generic joint names, determine the anatomical mapping for integration.</summary>
    public static class SuppliedRaptorInspection
    {
        public static void Inspect()
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/ImportedModels/raptor.glb");
            if (source == null) throw new InvalidOperationException("Import supplied raptor first.");
            var model = UnityEngine.Object.Instantiate(source);
            try
            {
                var skin = model.GetComponentInChildren<SkinnedMeshRenderer>();
                if (skin == null) throw new InvalidOperationException("Raptor has no skin.");
                var text = new StringBuilder("index,name,parent,world_x,world_y,world_z,weighted_x,weighted_y,weighted_z,weight_sum\n");
                var vertices = skin.sharedMesh.vertices;
                var weights = skin.sharedMesh.boneWeights;
                var sums = new float[skin.bones.Length];
                var centers = new Vector3[sums.Length];
                for (int i = 0; i < vertices.Length; i++)
                {
                    Vector3 point = skin.transform.TransformPoint(vertices[i]);
                    var w = weights[i];
                    Add(w.boneIndex0, w.weight0, point, sums, centers);
                    Add(w.boneIndex1, w.weight1, point, sums, centers);
                    Add(w.boneIndex2, w.weight2, point, sums, centers);
                    Add(w.boneIndex3, w.weight3, point, sums, centers);
                }
                for (int i = 0; i < skin.bones.Length; i++)
                {
                    var bone = skin.bones[i]; Vector3 p = bone.position;
                    Vector3 center = sums[i] > 0 ? centers[i] / sums[i] : p;
                    text.AppendLine(FormattableString.Invariant($"{i},{bone.name},{bone.parent.name},{p.x:F4},{p.y:F4},{p.z:F4},{center.x:F4},{center.y:F4},{center.z:F4},{sums[i]:F2}"));
                }
                Directory.CreateDirectory("Docs/ArtPreviews");
                File.WriteAllText("Docs/ArtPreviews/raptor-bone-positions.csv", text.ToString());
            }
            finally { UnityEngine.Object.DestroyImmediate(model); }
        }
        private static void Add(int index, float weight, Vector3 point, float[] sums, Vector3[] centers)
        { if (weight <= 0) return; sums[index] += weight; centers[index] += point * weight; }
    }
}
