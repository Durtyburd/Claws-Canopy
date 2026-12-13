using System;
using System.IO;
using ClawCanopy.Prototype;
using UnityEditor;
using UnityEngine;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Builds a supplied Iguanodon mesh derivative on the already-authored LargeTarget rig.
    /// The imported GLB is used only for posed source geometry, material references and nearby
    /// surface weights; its animation clips are intentionally not used. Run the editor Build
    /// command only after the working LargeTarget rig exists. It preserves the cargo root, its
    /// fourteen-body corpse rig and source assets, and replaces only this builder's owned skin.
    /// Weight interpolation and first-pass orientation require visual animation review before
    /// treating the derivative as accepted creature art.
    /// </summary>
    public static class SuppliedIguanodonVisualBuilder
    {
        private const string TargetPath = "Assets/Prefabs/Prototype/LargeTarget.prefab";
        private const string SourcePath = "Assets/Art/ImportedModels/iguanodon model.glb";
        private const string OutputFolder = "Assets/Art/CreatureVisuals/SuppliedIguanodon";
        private const string MeshPath = OutputFolder + "/IguanodonWorkingRig.asset";
        private const string VisualChildName = "DinosaurVisual";
        private const string SkinObjectName = "SuppliedIguanodonSkin";

        [MenuItem("Tools/Claw & Canopy/Creatures/Build Supplied Iguanodon Visual")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Exit Play Mode before updating the saved large target prefab.");

            GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(SourcePath);
            if (source == null)
                throw new InvalidOperationException("Supplied Iguanodon GLB is not imported at " + SourcePath);

            Directory.CreateDirectory(OutputFolder);
            AssetDatabase.Refresh();
            GameObject root = PrefabUtility.LoadPrefabContents(TargetPath);
            GameObject probe = null;
            Mesh sourceBake = null;
            Mesh referenceBake = null;
            Mesh derivative = null;
            try
            {
                Transform visual = root.transform.Find(VisualChildName);
                if (visual == null)
                    throw new InvalidOperationException("Build the existing large target visual rig before binding supplied Iguanodon art.");

                Animator animator = visual.GetComponentInChildren<Animator>(true);
                if (animator == null || animator.runtimeAnimatorController == null)
                    throw new InvalidOperationException("LargeTarget is missing its working animated Iguanodon rig/controller.");
                SkinnedMeshRenderer reference = animator.GetComponentInChildren<SkinnedMeshRenderer>(true);
                if (reference == null || reference.sharedMesh == null || reference.bones == null || reference.bones.Length == 0)
                    throw new InvalidOperationException("LargeTarget is missing the reference Iguanodon skin and bone mapping.");

                Transform targetRootBone = FindNamedBone(reference.bones, "Root_M");
                Transform targetHeadBone = FindNamedBone(reference.bones, "Head_M");
                if (targetRootBone == null || targetHeadBone == null)
                    throw new InvalidOperationException("Working target rig must expose Root_M and Head_M for measured facing alignment.");
                AnimationClip idle = FindIdle(animator.runtimeAnimatorController.animationClips);
                if (idle == null)
                    throw new InvalidOperationException("LargeTarget working rig has no idle clip for a stable reference pose.");
                idle.SampleAnimation(animator.gameObject, 0f);
                Vector3 targetForward = Vector3.ProjectOnPlane(targetHeadBone.position - targetRootBone.position, Vector3.up);
                if (targetForward.sqrMagnitude < 0.001f)
                    throw new InvalidOperationException("Could not measure a horizontal forward direction from LargeTarget Root_M to Head_M.");
                targetForward.Normalize();

                Transform previous = visual.Find(SkinObjectName);
                if (previous != null)
                    UnityEngine.Object.DestroyImmediate(previous.gameObject);

                probe = UnityEngine.Object.Instantiate(source, visual);
                probe.name = "Temporary supplied Iguanodon source";
                probe.transform.localPosition = Vector3.zero;
                probe.transform.localRotation = Quaternion.identity;
                probe.transform.localScale = Vector3.one;
                DisableCloneBehaviours(probe);

                SkinnedMeshRenderer sourceSkin = probe.GetComponentInChildren<SkinnedMeshRenderer>(true);
                if (sourceSkin == null || sourceSkin.sharedMesh == null)
                    throw new InvalidOperationException("Supplied Iguanodon GLB has no imported skinned mesh.");

                // The original model preview shows the imported head pointing along +Z. If the
                // source rig names a head bone, prefer its measured head-to-root direction; no
                // source clip is sampled because this 46-bone source clip library is not used.
                Vector3 sourceForward = MeasureSourceForward(probe, sourceSkin);
                Vector3 sourceForwardLocal = probe.transform.InverseTransformDirection(sourceForward);
                Vector3 targetForwardLocal = visual.InverseTransformDirection(targetForward);
                probe.transform.localRotation = Quaternion.FromToRotation(sourceForwardLocal, targetForwardLocal);

                sourceBake = new Mesh();
                sourceSkin.BakeMesh(sourceBake, true);
                Bounds sourceBounds = WorldBounds(sourceSkin.transform, sourceBake.vertices);
                float measuredLength = ExtentAlong(sourceSkin.transform, sourceBake.vertices, targetForward);
                CreatureScaleProfile profile = CreatureScaleLibrary.Get("Iguanodon");
                if (profile == null || profile.BodyLength <= 0f)
                    throw new InvalidOperationException("Missing positive Iguanodon body-length scale profile.");
                if (measuredLength < 0.1f || float.IsNaN(measuredLength) || float.IsInfinity(measuredLength))
                    throw new InvalidOperationException("Invalid measured supplied Iguanodon length: " + measuredLength);

                probe.transform.localScale *= profile.BodyLength / measuredLength;
                sourceSkin.BakeMesh(sourceBake, true);
                sourceBounds = WorldBounds(sourceSkin.transform, sourceBake.vertices);
                measuredLength = ExtentAlong(sourceSkin.transform, sourceBake.vertices, targetForward);
                if (Mathf.Abs(measuredLength - profile.BodyLength) > 0.01f)
                    throw new InvalidOperationException("Uniform source fit missed the 10 m Iguanodon target: " + measuredLength + " m.");

                // Center the fitted length/width around the cargo origin and put its lowest posed
                // vertices on the floor. LargeTarget root and hull transforms are left untouched.
                probe.transform.position += new Vector3(-sourceBounds.center.x, -sourceBounds.min.y, -sourceBounds.center.z);
                sourceSkin.BakeMesh(sourceBake, true);
                sourceBounds = WorldBounds(sourceSkin.transform, sourceBake.vertices);

                referenceBake = new Mesh();
                reference.BakeMesh(referenceBake, true);
                Vector3[] referencePositions = ToWorldPositions(reference.transform, referenceBake.vertices);
                Vector3[] sourcePositions = ToWorldPositions(sourceSkin.transform, sourceBake.vertices);
                BoneWeight[] referenceWeights = CoarseReferenceWeights(reference);
                ValidateBoneWeights(referenceWeights, referencePositions.Length, reference.bones.Length, "working rig");

                BoneWeight[] weights = SkinWeightTransfer.Transfer(
                    referencePositions, referenceWeights, sourcePositions, reference.bones.Length);
                EnforceAnatomicalSides(weights, sourcePositions, reference);
                ValidateBoneWeights(weights, sourcePositions.Length, reference.bones.Length, "transferred skin");

                derivative = BuildBoundMesh(sourceSkin, sourceBake, visual, reference, weights);
                var skinObject = new GameObject(SkinObjectName);
                skinObject.transform.SetParent(visual, false);
                var suppliedSkin = skinObject.AddComponent<SkinnedMeshRenderer>();
                suppliedSkin.sharedMesh = derivative;
                suppliedSkin.sharedMaterials = sourceSkin.sharedMaterials;
                suppliedSkin.bones = reference.bones;
                suppliedSkin.rootBone = reference.rootBone;
                Bounds localBounds = derivative.bounds;
                localBounds.Expand(new Vector3(3f, 3f, 3f));
                suppliedSkin.localBounds = localBounds;
                suppliedSkin.updateWhenOffscreen = false;

                VerifyRestPose(suppliedSkin, derivative.vertexCount);

                Mesh savedMesh = SaveMeshAsset(derivative);
                derivative = null;
                suppliedSkin.sharedMesh = savedMesh;
                reference.enabled = false;

                PrototypeCarcass carcass = root.GetComponent<PrototypeCarcass>();
                if (carcass == null)
                    throw new InvalidOperationException("LargeTarget cargo root is missing PrototypeCarcass.");
                carcass.ConfigureScale(profile, sourceBounds.size);

                CharacterController controller = root.GetComponent<CharacterController>();
                if (controller == null)
                    throw new InvalidOperationException("LargeTarget cargo root is missing its CharacterController.");
                controller.height = Mathf.Max(0.8f, sourceBounds.size.y);
                controller.radius = Mathf.Clamp(sourceBounds.size.x * 0.3f, 0.25f, 0.75f);
                controller.center = Vector3.up * (controller.height * 0.5f);

                UnityEngine.Object.DestroyImmediate(probe);
                probe = null;
                PrefabUtility.SaveAsPrefabAsset(root, TargetPath);
                AssetDatabase.SaveAssets();
                Debug.LogWarning("Supplied Iguanodon visual generated on the existing LargeTarget working rig: " +
                    savedMesh.vertexCount + " vertices, " + reference.bones.Length + " target bones, measured " +
                    sourceBounds.size.y.ToString("0.00") + " m tall × " + measuredLength.ToString("0.00") +
                    " m long. Review head orientation, silhouette, foot contact, and idle/walk/run deformation before acceptance.");
            }
            finally
            {
                if (probe != null) UnityEngine.Object.DestroyImmediate(probe);
                if (sourceBake != null) UnityEngine.Object.DestroyImmediate(sourceBake);
                if (referenceBake != null) UnityEngine.Object.DestroyImmediate(referenceBake);
                if (derivative != null) UnityEngine.Object.DestroyImmediate(derivative);
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void DisableCloneBehaviours(GameObject clone)
        {
            foreach (Behaviour behaviour in clone.GetComponentsInChildren<Behaviour>(true))
                behaviour.enabled = false;
        }

        private static AnimationClip FindIdle(AnimationClip[] clips)
        {
            foreach (AnimationClip clip in clips)
                if (clip != null && clip.name.EndsWith("_Idle", StringComparison.OrdinalIgnoreCase))
                    return clip;
            return null;
        }

        private static Transform FindNamedBone(Transform[] bones, string name)
        {
            foreach (Transform bone in bones)
                if (bone != null && bone.name == name)
                    return bone;
            return null;
        }

        private static Vector3 MeasureSourceForward(GameObject probe, SkinnedMeshRenderer sourceSkin)
        {
            Transform sourceHead = null;
            Transform sourceRoot = sourceSkin.rootBone;
            foreach (Transform bone in sourceSkin.bones)
            {
                if (bone == null) continue;
                if (sourceHead == null && bone.name.IndexOf("head", StringComparison.OrdinalIgnoreCase) >= 0)
                    sourceHead = bone;
                if (sourceRoot == null && (bone.name.IndexOf("root", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    bone.name.IndexOf("pelvis", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    bone.name.IndexOf("hips", StringComparison.OrdinalIgnoreCase) >= 0))
                    sourceRoot = bone;
            }

            if (sourceHead != null && sourceRoot != null)
            {
                Vector3 measured = Vector3.ProjectOnPlane(sourceHead.position - sourceRoot.position, Vector3.up);
                if (measured.sqrMagnitude > 0.001f)
                    return measured.normalized;
            }

            // The imported source preview is side-on and shows its head toward positive Z.
            return probe.transform.forward;
        }

        private static float ExtentAlong(Transform transform, Vector3[] vertices, Vector3 axis)
        {
            if (vertices.Length == 0)
                throw new InvalidOperationException("Empty Iguanodon source skin.");
            axis.Normalize();
            float min = Vector3.Dot(transform.TransformPoint(vertices[0]), axis);
            float max = min;
            for (int i = 1; i < vertices.Length; i++)
            {
                float projection = Vector3.Dot(transform.TransformPoint(vertices[i]), axis);
                min = Mathf.Min(min, projection);
                max = Mathf.Max(max, projection);
            }
            return max - min;
        }

        private static Bounds WorldBounds(Transform transform, Vector3[] vertices)
        {
            if (vertices.Length == 0)
                throw new InvalidOperationException("Empty Iguanodon skin vertices.");
            Bounds bounds = new Bounds(transform.TransformPoint(vertices[0]), Vector3.zero);
            for (int i = 1; i < vertices.Length; i++)
                bounds.Encapsulate(transform.TransformPoint(vertices[i]));
            return bounds;
        }

        private static Vector3[] ToWorldPositions(Transform transform, Vector3[] vertices)
        {
            var positions = new Vector3[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
                positions[i] = transform.TransformPoint(vertices[i]);
            return positions;
        }

        private static Mesh BuildBoundMesh(SkinnedMeshRenderer sourceSkin, Mesh sourceBake,
            Transform visual, SkinnedMeshRenderer reference, BoneWeight[] weights)
        {
            Mesh mesh = UnityEngine.Object.Instantiate(sourceBake);
            mesh.name = "Supplied Iguanodon - working rig derivative";
            Matrix4x4 fit = visual.worldToLocalMatrix * sourceSkin.transform.localToWorldMatrix;
            Matrix4x4 normalFit = fit.inverse.transpose;
            Vector3[] vertices = mesh.vertices;
            Vector3[] normals = mesh.normals;
            Vector4[] tangents = mesh.tangents;
            float parity = fit.determinant < 0f ? -1f : 1f;

            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] = fit.MultiplyPoint3x4(vertices[i]);
                if (normals.Length == vertices.Length)
                    normals[i] = normalFit.MultiplyVector(normals[i]).normalized;
                if (tangents.Length == vertices.Length)
                {
                    Vector3 tangent = fit.MultiplyVector(new Vector3(tangents[i].x, tangents[i].y, tangents[i].z)).normalized;
                    tangents[i] = new Vector4(tangent.x, tangent.y, tangent.z, tangents[i].w * parity);
                }
            }
            mesh.vertices = vertices;
            if (normals.Length == vertices.Length) mesh.normals = normals;
            if (tangents.Length == vertices.Length) mesh.tangents = tangents;
            if (parity < 0f)
            {
                for (int part = 0; part < mesh.subMeshCount; part++)
                {
                    int[] triangles = mesh.GetTriangles(part);
                    for (int i = 0; i < triangles.Length; i += 3)
                    {
                        int swap = triangles[i + 1];
                        triangles[i + 1] = triangles[i + 2];
                        triangles[i + 2] = swap;
                    }
                    mesh.SetTriangles(triangles, part);
                }
            }

            var bindPoses = new Matrix4x4[reference.bones.Length];
            for (int i = 0; i < bindPoses.Length; i++)
            {
                if (reference.bones[i] == null)
                    throw new InvalidOperationException("Working Iguanodon rig has a missing bone at index " + i + ".");
                bindPoses[i] = reference.bones[i].worldToLocalMatrix * visual.localToWorldMatrix;
            }
            mesh.bindposes = bindPoses;
            mesh.boneWeights = weights;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void ValidateBoneWeights(BoneWeight[] weights, int vertexCount, int boneCount, string label)
        {
            if (weights == null || weights.Length != vertexCount)
                throw new InvalidOperationException(label + " weights do not match vertex count.");
            for (int i = 0; i < weights.Length; i++)
            {
                BoneWeight weight = weights[i];
                float sum = weight.weight0 + weight.weight1 + weight.weight2 + weight.weight3;
                if (weight.boneIndex0 < 0 || weight.boneIndex0 >= boneCount ||
                    weight.boneIndex1 < 0 || weight.boneIndex1 >= boneCount ||
                    weight.boneIndex2 < 0 || weight.boneIndex2 >= boneCount ||
                    weight.boneIndex3 < 0 || weight.boneIndex3 >= boneCount ||
                    !Finite(weight.weight0) || !Finite(weight.weight1) || !Finite(weight.weight2) || !Finite(weight.weight3) ||
                    weight.weight0 < 0f || weight.weight1 < 0f || weight.weight2 < 0f || weight.weight3 < 0f ||
                    !Finite(sum) || Mathf.Abs(sum - 1f) > 0.002f)
                    throw new InvalidOperationException(label + " has invalid bone weights at vertex " + i + ".");
            }
        }

        private static BoneWeight[] CoarseReferenceWeights(SkinnedMeshRenderer reference)
        {
            Transform[] bones = reference.bones;
            var remap = new int[bones.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] == null)
                    throw new InvalidOperationException("Working Iguanodon rig has a missing bone at index " + i + ".");

                string boneName = bones[i].name;
                string targetName = boneName;
                if (boneName.StartsWith("Jaw", StringComparison.Ordinal) ||
                    boneName.StartsWith("Tongue", StringComparison.Ordinal) ||
                    boneName.StartsWith("Eye", StringComparison.Ordinal) || boneName == "HeadEnd_M")
                    targetName = "Head_M";
                else if (boneName.Contains("Finger") || boneName.StartsWith("Wrist2", StringComparison.Ordinal))
                    targetName = boneName.EndsWith("_L", StringComparison.Ordinal) ? "Wrist_L" : "Wrist_R";
                else if (boneName.StartsWith("Toe", StringComparison.Ordinal))
                    targetName = boneName.EndsWith("_L", StringComparison.Ordinal) ? "Ankle_L" : "Ankle_R";

                remap[i] = i;
                if (targetName == boneName)
                    continue;

                Transform target = FindNamedBone(bones, targetName);
                if (target == null)
                    throw new InvalidOperationException("Cannot coarsen reference influence " + boneName + "; required target bone " + targetName + " is missing.");
                remap[i] = Array.IndexOf(bones, target);
            }

            BoneWeight[] weights = reference.sharedMesh.boneWeights;
            if (weights.Length != reference.sharedMesh.vertexCount)
                throw new InvalidOperationException("Working rig mesh has no four-influence weights for every vertex.");
            for (int i = 0; i < weights.Length; i++)
            {
                BoneWeight weight = weights[i];
                if (weight.boneIndex0 < 0 || weight.boneIndex1 < 0 || weight.boneIndex2 < 0 || weight.boneIndex3 < 0 ||
                    weight.boneIndex0 >= remap.Length || weight.boneIndex1 >= remap.Length ||
                    weight.boneIndex2 >= remap.Length || weight.boneIndex3 >= remap.Length)
                    throw new InvalidOperationException("Working rig has an out-of-range influence before coarse remapping at vertex " + i + ".");
                weight.boneIndex0 = remap[weight.boneIndex0];
                weight.boneIndex1 = remap[weight.boneIndex1];
                weight.boneIndex2 = remap[weight.boneIndex2];
                weight.boneIndex3 = remap[weight.boneIndex3];
                weights[i] = weight;
            }
            return weights;
        }

        private static void EnforceAnatomicalSides(BoneWeight[] weights, Vector3[] points, SkinnedMeshRenderer reference)
        {
            Transform[] bones = reference.bones;
            var left = new int[bones.Length];
            var right = new int[bones.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                left[i] = right[i] = i;
                string boneName = bones[i].name;
                string leftName = boneName.EndsWith("_R", StringComparison.Ordinal)
                    ? boneName.Substring(0, boneName.Length - 2) + "_L" : boneName;
                string rightName = boneName.EndsWith("_L", StringComparison.Ordinal)
                    ? boneName.Substring(0, boneName.Length - 2) + "_R" : boneName;
                for (int j = 0; j < bones.Length; j++)
                {
                    if (bones[j].name == leftName) left[i] = j;
                    if (bones[j].name == rightName) right[i] = j;
                }
            }

            // Derive the lateral sign from the actual fitted reference hips. This avoids assuming
            // that the package's `_L` joints lie at negative world X after its facing rotation.
            Transform leftHip = FindNamedBone(bones, "Hip_L");
            Transform rightHip = FindNamedBone(bones, "Hip_R");
            if (leftHip == null || rightHip == null)
                throw new InvalidOperationException("Working Iguanodon rig needs Hip_L and Hip_R to constrain side-specific weights.");
            Vector3 rightAxis = Vector3.ProjectOnPlane(rightHip.position - leftHip.position, Vector3.up);
            if (rightAxis.sqrMagnitude < 0.001f)
                throw new InvalidOperationException("Could not measure lateral direction between working Iguanodon hips.");
            rightAxis.Normalize();
            float centerProjection = Vector3.Dot((leftHip.position + rightHip.position) * 0.5f, rightAxis);

            for (int i = 0; i < weights.Length; i++)
            {
                float side = Vector3.Dot(points[i], rightAxis) - centerProjection;
                if (Mathf.Abs(side) < 0.03f)
                    continue;
                int[] sideMap = side < 0f ? left : right;
                BoneWeight weight = weights[i];
                weight.boneIndex0 = sideMap[weight.boneIndex0];
                weight.boneIndex1 = sideMap[weight.boneIndex1];
                weight.boneIndex2 = sideMap[weight.boneIndex2];
                weight.boneIndex3 = sideMap[weight.boneIndex3];
                weights[i] = weight;
            }
        }

        private static void VerifyRestPose(SkinnedMeshRenderer skin, int expectedVertexCount)
        {
            Mesh verification = new Mesh();
            try
            {
                skin.BakeMesh(verification, true);
                Vector3[] actual = verification.vertices;
                Vector3[] expected = skin.sharedMesh.vertices;
                if (actual.Length != expectedVertexCount || expected.Length != expectedVertexCount)
                    throw new InvalidOperationException("Rebound Iguanodon skin changed vertex count.");
                for (int i = 0; i < actual.Length; i++)
                    if (!Finite(actual[i]) || (actual[i] - expected[i]).sqrMagnitude > 0.0001f)
                        throw new InvalidOperationException("Rebound Iguanodon bind pose changed source geometry at vertex " + i + ".");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(verification);
            }
        }

        private static bool Finite(Vector3 value)
        {
            return Finite(value.x) && Finite(value.y) && Finite(value.z);
        }

        private static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static Mesh SaveMeshAsset(Mesh mesh)
        {
            Mesh saved = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
            if (saved == null)
            {
                AssetDatabase.CreateAsset(mesh, MeshPath);
                return mesh;
            }

            EditorUtility.CopySerialized(mesh, saved);
            UnityEngine.Object.DestroyImmediate(mesh);
            return saved;
        }
    }
}
