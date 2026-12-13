using System;
using System.IO;
using ClawCanopy.Prototype;
using UnityEditor;
using UnityEngine;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Creates a derivative of the supplied raptor mesh bound to the existing animated/physical rig.
    /// Its source rig has mislabeled arm/tail chains and no clips. Nearest-surface weight transfer
    /// avoids attaching creature clips to those incompatible bones; original GLB remains untouched.
    /// Requires the working package rig on SmallTarget. Inspect generated animation poses before acceptance.
    /// </summary>
    public static class SuppliedRaptorVisualBuilder
    {
        private const string Target = "Assets/Prefabs/Prototype/SmallTarget.prefab";
        private const string Source = "Assets/Art/ImportedModels/raptor.glb";
        private const string Folder = "Assets/Art/CreatureVisuals/SuppliedRaptor";
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode before creature setup.");
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Source);
            if (source == null) throw new InvalidOperationException("Supplied raptor is not imported.");
            Directory.CreateDirectory(Folder); AssetDatabase.Refresh();
            var root = PrefabUtility.LoadPrefabContents(Target);
            GameObject probe = null;
            Mesh sourceBake = null, referenceBake = null;
            try
            {
                var animator = root.GetComponentInChildren<Animator>(true);
                if (animator == null) throw new InvalidOperationException("Build the existing animated dinosaur rig first.");
                var reference = animator.GetComponentInChildren<SkinnedMeshRenderer>(true);
                if (reference == null) throw new InvalidOperationException("Missing reference raptor skin.");
                AnimationClip idle = null;
                foreach (var clip in animator.runtimeAnimatorController.animationClips)
                    if (clip.name.EndsWith("_Idle", StringComparison.Ordinal)) { idle = clip; break; }
                if (idle == null) throw new InvalidOperationException("No reference idle pose.");
                idle.SampleAnimation(animator.gameObject, 0);
                var visual = root.transform.Find("DinosaurVisual");
                var previous = visual.Find("SuppliedRaptorSkin");
                if (previous != null) UnityEngine.Object.DestroyImmediate(previous.gameObject);

                probe = UnityEngine.Object.Instantiate(source, visual);
                probe.name = "Temporary supplied raptor fit";
                probe.transform.localPosition = Vector3.zero;
                // Measured source head lies at positive X; the long negative-X branch is the tail.
                probe.transform.localRotation = Quaternion.FromToRotation(Vector3.right, Vector3.forward);
                probe.transform.localScale = Vector3.one;
                var sourceSkin = probe.GetComponentInChildren<SkinnedMeshRenderer>();
                sourceBake = new Mesh(); sourceSkin.BakeMesh(sourceBake, true);
                var sourceBounds = WorldBounds(sourceSkin.transform, sourceBake.vertices);
                if (sourceBounds.size.z < 0.1f) throw new InvalidOperationException("Invalid supplied raptor length.");
                var scaleProfile = CreatureScaleLibrary.Get("Raptor");
                probe.transform.localScale *= scaleProfile.BodyLength / sourceBounds.size.z;
                sourceSkin.BakeMesh(sourceBake, true);
                sourceBounds = WorldBounds(sourceSkin.transform, sourceBake.vertices);
                root.GetComponent<PrototypeCarcass>().ConfigureScale(scaleProfile, sourceBounds.size);
                probe.transform.position += new Vector3(-sourceBounds.center.x, -sourceBounds.min.y, -sourceBounds.center.z);
                var liveController = root.GetComponent<CharacterController>();
                liveController.height = Mathf.Max(0.8f, sourceBounds.size.y);
                liveController.radius = Mathf.Clamp(sourceBounds.size.x * 0.4f, 0.25f, 0.75f);
                liveController.center = Vector3.up * (liveController.height * 0.5f);

                referenceBake = new Mesh(); reference.BakeMesh(referenceBake, true);
                Vector3[] referencePositions = referenceBake.vertices;
                for (int i = 0; i < referencePositions.Length; i++) referencePositions[i] = reference.transform.TransformPoint(referencePositions[i]);
                var destination = sourceBake.vertices;
                var worldPositions = new Vector3[destination.Length];
                for (int i = 0; i < destination.Length; i++) worldPositions[i] = sourceSkin.transform.TransformPoint(destination[i]);
                BoneWeight[] weights = SkinWeightTransfer.Transfer(referencePositions, CoarseReferenceWeights(reference), worldPositions, reference.bones.Length);
                EnforceAnatomicalSides(weights, worldPositions, reference.bones, visual.position.x);

                // Bake geometry into the target's stable visual coordinates. The temporary GLB joint
                // hierarchy is then removed; only the proven skeleton evaluates animation and physics.
                var mesh = UnityEngine.Object.Instantiate(sourceBake); mesh.name = "Supplied raptor - working rig derivative";
                Matrix4x4 fit = visual.worldToLocalMatrix * sourceSkin.transform.localToWorldMatrix;
                var normalFit = fit.inverse.transpose;
                var normals = mesh.normals; var tangents = mesh.tangents;
                float parity = fit.determinant < 0 ? -1 : 1;
                for (int i = 0; i < destination.Length; i++)
                {
                    destination[i] = fit.MultiplyPoint3x4(destination[i]);
                    if (normals.Length == destination.Length) normals[i] = normalFit.MultiplyVector(normals[i]).normalized;
                    if (tangents.Length == destination.Length)
                    {
                        Vector3 t = fit.MultiplyVector(new Vector3(tangents[i].x, tangents[i].y, tangents[i].z)).normalized;
                        tangents[i] = new Vector4(t.x, t.y, t.z, tangents[i].w * parity);
                    }
                }
                mesh.vertices = destination; mesh.normals = normals; mesh.tangents = tangents;
                if (parity < 0)
                    for (int part = 0; part < mesh.subMeshCount; part++)
                    {
                        int[] triangles = mesh.GetTriangles(part);
                        for (int i = 0; i < triangles.Length; i += 3) { int swap = triangles[i+1]; triangles[i+1] = triangles[i+2]; triangles[i+2] = swap; }
                        mesh.SetTriangles(triangles, part);
                    }
                var bind = new Matrix4x4[reference.bones.Length];
                for (int i = 0; i < bind.Length; i++) bind[i] = reference.bones[i].worldToLocalMatrix * visual.localToWorldMatrix;
                mesh.bindposes = bind; mesh.boneWeights = weights; mesh.RecalculateBounds();
                string path = Folder + "/RaptorWorkingRig.asset";
                var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (saved == null) { AssetDatabase.CreateAsset(mesh, path); saved = mesh; }
                else { EditorUtility.CopySerialized(mesh, saved); UnityEngine.Object.DestroyImmediate(mesh); }
                var skinObject = new GameObject("SuppliedRaptorSkin"); skinObject.transform.SetParent(visual, false);
                var skin = skinObject.AddComponent<SkinnedMeshRenderer>();
                skin.sharedMesh = saved; skin.sharedMaterials = sourceSkin.sharedMaterials;
                skin.bones = reference.bones; skin.rootBone = reference.rootBone;
                // Conservative lifetime bounds retain head/tail during locomotion and physics.
                var bounds = saved.bounds; bounds.Expand(new Vector3(2, 2, 2)); skin.localBounds = bounds;
                skin.updateWhenOffscreen = false;
                var verification = new Mesh();
                try
                {
                    skin.BakeMesh(verification, true);
                    var verifiedVertices = verification.vertices;
                    if (verifiedVertices.Length != destination.Length) throw new InvalidOperationException("Rebound raptor vertex count changed.");
                    for (int i = 0; i < destination.Length; i++)
                        if ((verifiedVertices[i] - destination[i]).sqrMagnitude > 0.0001f)
                            throw new InvalidOperationException("Rebound raptor bind pose changed its source geometry at vertex " + i);
                }
                finally { UnityEngine.Object.DestroyImmediate(verification); }
                reference.enabled = false;
                UnityEngine.Object.DestroyImmediate(probe); probe = null;
                PrefabUtility.SaveAsPrefabAsset(root, Target);
                AssetDatabase.SaveAssets();
                File.WriteAllText("raptor-integration-result.txt", "Generated supplied raptor derivative: " + saved.vertexCount + " vertices; " + reference.bones.Length + " working rig bones. Visual/deformation/recovery checks required.");
            }
            finally
            {
                if (probe != null) UnityEngine.Object.DestroyImmediate(probe);
                if (sourceBake != null) UnityEngine.Object.DestroyImmediate(sourceBake);
                if (referenceBake != null) UnityEngine.Object.DestroyImmediate(referenceBake);
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static Bounds WorldBounds(Transform transform, Vector3[] vertices)
        {
            if (vertices.Length == 0) throw new InvalidOperationException("Empty skinned mesh.");
            var bounds = new Bounds(transform.TransformPoint(vertices[0]), Vector3.zero);
            foreach (var vertex in vertices) bounds.Encapsulate(transform.TransformPoint(vertex));
            return bounds;
        }

        private static BoneWeight[] CoarseReferenceWeights(SkinnedMeshRenderer reference)
        {
            // The supplied feathered skull and long claws do not share the package mesh's jaw,
            // tongue or individual digit anatomy. Keep those regions rigid to their anatomical
            // parent instead of stretching them around unrelated tiny joint pivots.
            var remap = new int[reference.bones.Length];
            for (int i = 0; i < remap.Length; i++)
            {
                string name = reference.bones[i].name, target = name;
                if (name.StartsWith("Jaw") || name.StartsWith("Tongue") || name.StartsWith("Eye") || name == "HeadEnd_M") target = "Head_M";
                else if (name.Contains("Finger") || name.StartsWith("Wrist2")) target = name.EndsWith("_L") ? "Wrist_L" : "Wrist_R";
                else if (name.StartsWith("Toe")) target = name.EndsWith("_L") ? "Ankle_L" : "Ankle_R";
                remap[i] = i;
                for (int j = 0; j < remap.Length; j++)
                    if (reference.bones[j].name == target) { remap[i] = j; break; }
            }
            var weights = reference.sharedMesh.boneWeights;
            for (int i = 0; i < weights.Length; i++)
            {
                var w = weights[i];
                w.boneIndex0 = remap[w.boneIndex0]; w.boneIndex1 = remap[w.boneIndex1];
                w.boneIndex2 = remap[w.boneIndex2]; w.boneIndex3 = remap[w.boneIndex3];
                weights[i] = w;
            }
            return weights;
        }

        private static void EnforceAnatomicalSides(BoneWeight[] weights, Vector3[] points, Transform[] bones, float centerX)
        {
            // Different bind stances can make an opposite leg's surface nearest in space. Never
            // let a left claw/leg blend across to a right leg that swings the other way while running.
            var left = new int[bones.Length]; var right = new int[bones.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                left[i] = right[i] = i;
                string leftName = bones[i].name.EndsWith("_R") ? bones[i].name.Substring(0, bones[i].name.Length - 2) + "_L" : bones[i].name;
                string rightName = bones[i].name.EndsWith("_L") ? bones[i].name.Substring(0, bones[i].name.Length - 2) + "_R" : bones[i].name;
                for (int j = 0; j < bones.Length; j++)
                {
                    if (bones[j].name == leftName) left[i] = j;
                    if (bones[j].name == rightName) right[i] = j;
                }
            }
            for (int i = 0; i < weights.Length; i++)
            {
                if (Mathf.Abs(points[i].x - centerX) < 0.03f) continue;
                var map = points[i].x < centerX ? left : right;
                var w = weights[i];
                w.boneIndex0 = map[w.boneIndex0]; w.boneIndex1 = map[w.boneIndex1];
                w.boneIndex2 = map[w.boneIndex2]; w.boneIndex3 = map[w.boneIndex3]; weights[i] = w;
            }
        }
    }
}
