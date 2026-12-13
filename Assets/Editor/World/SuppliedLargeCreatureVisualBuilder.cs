using System;
using System.IO;
using ClawCanopy.Prototype;
using UnityEditor;
using UnityEngine;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Builds recoverable Parasaurolophus and T. rex targets from supplied static GLBs, transferring
    /// their surfaces onto the matching animated package skeletons. Source GLBs and package prefabs
    /// remain unchanged. Requires LargeTarget and the matching scale profiles; BuildTarget authors the
    /// copied species rig, controller bounds, and 14-child-body corpse articulation before skin transfer.
    /// Run from the Editor menu or the controlled prototype command after package import.
    /// </summary>
    public static class SuppliedLargeCreatureVisualBuilder
    {
        private const string BaseTarget = "Assets/Prefabs/Prototype/LargeTarget.prefab";
        private const string OutputFolder = "Assets/Prefabs/Prototype";
        private const string DerivativeFolder = "Assets/Art/CreatureVisuals/SuppliedLargeCreatures";
        private const string PackageRoot = "Assets/polyperfect/Low Poly Animated Dinosaurs/- Prefabs/Dinosaurs/";

        [MenuItem("Tools/Claw & Canopy/Build Supplied Large Creature Visuals")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Exit Play Mode before building supplied creature target prefabs.");
            if (AssetDatabase.LoadAssetAtPath<GameObject>(BaseTarget) == null)
                throw new InvalidOperationException("Build the prototype yard first: " + BaseTarget);
            Directory.CreateDirectory(DerivativeFolder);
            BuildSpecies("Parasaurolophus", "Parasaurolophus", "Parasaurolophus",
                "Assets/Art/ImportedModels/Parasaurolophus.glb", PackageRoot + "Parasaurolophus.prefab");
            BuildSpecies("TRex", "TRex", "T-Rex", "Assets/Art/ImportedModels/trex.glb", PackageRoot + "TRex.prefab");
            AssetDatabase.SaveAssets();
            Debug.Log("Supplied large dinosaur meshes are bound to package rigs. Inspect sampled poses and perform physics recovery checks before acceptance.");
        }

        private static void BuildSpecies(string key, string profileKey, string label, string sourcePath, string packageRigPath)
        {
            string targetPath = OutputFolder + "/" + key + "Target.prefab";
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath);
            if (source == null) throw new InvalidOperationException("Supplied static model is not imported: " + sourcePath);
            if (AssetDatabase.LoadAssetAtPath<GameObject>(packageRigPath) == null)
                throw new InvalidOperationException("Matching animated package rig is missing: " + packageRigPath);
            var profile = CreatureScaleLibrary.Get(profileKey);
            if (profile == null || profile.BodyLength < 0.1f)
                throw new InvalidOperationException("Scale profile has no body length for " + label + ".");
            if (AssetDatabase.LoadAssetAtPath<GameObject>(targetPath) == null && !AssetDatabase.CopyAsset(BaseTarget, targetPath))
                throw new InvalidOperationException("Could not create species target from the large cargo prefab: " + targetPath);

            // Reuse the project's species-aware animated rig, movement envelope, and articulated hull.
            ExistingDinosaurVisualBuilder.BuildTarget(targetPath, packageRigPath, profile);
            AddSuppliedSkin(targetPath, source, profile, label);
        }

        private static void AddSuppliedSkin(string targetPath, GameObject sourcePrefab, CreatureScaleProfile profile, string label)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(targetPath);
            GameObject probe = null;
            Mesh referenceBake = null;
            try
            {
                var configuredRagdoll = root.GetComponent<PrototypeCreatureRagdoll>();
                if (configuredRagdoll == null || configuredRagdoll.ArticulatedBodyCount != 14)
                    throw new InvalidOperationException("Expected the matching package rig to provide exactly 14 articulated child bodies: " + label);
                var visual = root.transform.Find("DinosaurVisual");
                if (visual == null) throw new InvalidOperationException("Species rig has no DinosaurVisual root: " + targetPath);
                var animator = visual.GetComponentInChildren<Animator>(true);
                if (animator == null || animator.runtimeAnimatorController == null)
                    throw new InvalidOperationException("Matching species rig has no animated controller: " + label);
                var reference = FindReferenceSkin(visual);
                AnimationClip idle = FindIdle(animator);
                if (idle == null) throw new InvalidOperationException("No idle clip to sample on the " + label + " rig.");
                idle.SampleAnimation(animator.gameObject, 0f);

                // Keep the proven package skeleton and its authored hull; replace only visible package skin.
                var prior = visual.Find("SuppliedSpeciesSkin");
                if (prior != null) UnityEngine.Object.DestroyImmediate(prior.gameObject);
                foreach (var skin in visual.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if (skin != reference) skin.enabled = false;
                reference.enabled = false;

                probe = UnityEngine.Object.Instantiate(sourcePrefab, visual, false);
                probe.name = "Temporary supplied " + label + " fit";
                probe.transform.localPosition = Vector3.zero;
                probe.transform.localRotation = Quaternion.FromToRotation(Vector3.right, Vector3.forward);
                probe.transform.localScale = Vector3.one;
                var filters = probe.GetComponentsInChildren<MeshFilter>(true);
                if (filters.Length == 0) throw new InvalidOperationException("Supplied " + label + " model has no static MeshFilter surfaces.");
                foreach (var filter in filters)
                    if (filter.sharedMesh == null || filter.GetComponent<MeshRenderer>() == null)
                        throw new InvalidOperationException("Expected a static mesh and renderer on " + label + "/" + filter.name);

                Bounds sourceBounds = Measure(filters);
                if (sourceBounds.size.z < 0.1f)
                    throw new InvalidOperationException("Supplied " + label + " source nose axis is not +X or its length is invalid.");
                probe.transform.localScale *= profile.BodyLength / sourceBounds.size.z;
                sourceBounds = Measure(filters);
                probe.transform.position += visual.position - new Vector3(sourceBounds.center.x, sourceBounds.min.y, sourceBounds.center.z);
                sourceBounds = Measure(filters);
                root.GetComponent<PrototypeCarcass>().ConfigureScale(profile, sourceBounds.size);
                var controller = root.GetComponent<CharacterController>();
                controller.height = Mathf.Max(0.8f, sourceBounds.size.y);
                controller.radius = Mathf.Clamp(sourceBounds.size.x * 0.3f, 0.35f, 1.2f);
                controller.center = Vector3.up * (controller.height * 0.5f);

                referenceBake = new Mesh { name = label + " sampled package skin" };
                reference.BakeMesh(referenceBake, true);
                Vector3[] referencePositions = ToWorld(reference.transform, referenceBake.vertices);
                BoneWeight[] referenceWeights = CoarseReferenceWeights(reference);
                Transform[] bones = reference.bones;
                if (referencePositions.Length != referenceWeights.Length || bones == null || bones.Length == 0)
                    throw new InvalidOperationException("Reference rig skin weights are incomplete: " + label);

                var skinRoot = new GameObject("SuppliedSpeciesSkin");
                skinRoot.transform.SetParent(visual, false);
                int meshIndex = 0;
                foreach (var filter in filters)
                {
                    var sourceMesh = filter.sharedMesh;
                    Vector3[] sourceVertices = sourceMesh.vertices;
                    Vector3[] sourceWorld = ToWorld(filter.transform, sourceVertices);
                    BoneWeight[] weights = SkinWeightTransfer.Transfer(referencePositions, referenceWeights, sourceWorld, bones.Length);
                    EnforceAnatomicalSides(weights, ToVisualLocal(visual, sourceWorld), bones, visual);
                    Mesh rebound = CreateBoundMesh(sourceMesh, filter.transform, visual, bones, weights);
                    Mesh saved = SaveMesh(rebound, sourceMesh, label, meshIndex++);
                    var skinObject = new GameObject(filter.name + " Skin");
                    skinObject.transform.SetParent(skinRoot.transform, false);
                    var skin = skinObject.AddComponent<SkinnedMeshRenderer>();
                    skin.sharedMesh = saved;
                    skin.bones = bones;
                    skin.rootBone = reference.rootBone;
                    skin.sharedMaterials = OwnMaterials(filter.GetComponent<MeshRenderer>().sharedMaterials, label);
                    Bounds bounds = saved.bounds;
                    bounds.Expand(new Vector3(2f, 2f, 2f));
                    skin.localBounds = bounds;
                    skin.updateWhenOffscreen = false;
                    VerifyBindPose(skin, saved, label);
                }

                UnityEngine.Object.DestroyImmediate(probe);
                probe = null;
                root.GetComponent<PrototypeDinosaurVisual>()?.Configure(animator);
                PrefabUtility.SaveAsPrefabAsset(root, targetPath);
                File.WriteAllText("supplied-large-creatures-result.txt",
                    "Built " + label + " supplied surface: " + profile.BodyLength.ToString("F1") + " m body length, " +
                    sourceBounds.size.ToString("F2") + " fitted dimensions; package rig hull retained. Visual, animation, death and recovery checks required.");
            }
            finally
            {
                if (probe != null) UnityEngine.Object.DestroyImmediate(probe);
                if (referenceBake != null) UnityEngine.Object.DestroyImmediate(referenceBake);
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static SkinnedMeshRenderer FindReferenceSkin(Transform visual)
        {
            SkinnedMeshRenderer best = null;
            foreach (var skin in visual.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (skin.sharedMesh != null && skin.bones != null && skin.bones.Length > 0 &&
                    (best == null || skin.sharedMesh.vertexCount > best.sharedMesh.vertexCount)) best = skin;
            if (best == null) throw new InvalidOperationException("Species package rig has no usable reference skinned mesh.");
            return best;
        }

        private static AnimationClip FindIdle(Animator animator)
        {
            foreach (var clip in animator.runtimeAnimatorController.animationClips)
                if (clip.name.IndexOf("Idle", StringComparison.OrdinalIgnoreCase) >= 0) return clip;
            return null;
        }

        private static Bounds Measure(MeshFilter[] filters)
        {
            bool found = false;
            Bounds bounds = new Bounds();
            foreach (var filter in filters)
                foreach (var vertex in filter.sharedMesh.vertices)
                {
                    Vector3 point = filter.transform.TransformPoint(vertex);
                    if (!found) { bounds = new Bounds(point, Vector3.zero); found = true; }
                    else bounds.Encapsulate(point);
                }
            if (!found) throw new InvalidOperationException("Supplied model contains no mesh vertices.");
            return bounds;
        }

        private static Vector3[] ToWorld(Transform transform, Vector3[] points)
        {
            var result = new Vector3[points.Length];
            for (int i = 0; i < points.Length; i++) result[i] = transform.TransformPoint(points[i]);
            return result;
        }

        private static Vector3[] ToVisualLocal(Transform visual, Vector3[] world)
        {
            var result = new Vector3[world.Length];
            for (int i = 0; i < world.Length; i++) result[i] = visual.InverseTransformPoint(world[i]);
            return result;
        }

        private static BoneWeight[] CoarseReferenceWeights(SkinnedMeshRenderer reference)
        {
            var source = reference.sharedMesh.boneWeights;
            if (source == null || source.Length != reference.sharedMesh.vertexCount)
                throw new InvalidOperationException("Reference mesh needs legacy four-influence skin weights: " + reference.name);
            var map = new int[reference.bones.Length];
            for (int i = 0; i < map.Length; i++)
            {
                string name = reference.bones[i].name, destination = name;
                if (name.StartsWith("Jaw", StringComparison.Ordinal) || name.StartsWith("Tongue", StringComparison.Ordinal) ||
                    name.StartsWith("Eye", StringComparison.Ordinal) || name == "HeadEnd_M") destination = "Head_M";
                else if (name.Contains("Finger") || name.StartsWith("Wrist2", StringComparison.Ordinal)) destination = name.EndsWith("_L", StringComparison.Ordinal) ? "Wrist_L" : "Wrist_R";
                else if (name.StartsWith("Toe", StringComparison.Ordinal)) destination = name.EndsWith("_L", StringComparison.Ordinal) ? "Ankle_L" : "Ankle_R";
                map[i] = FindBone(reference.bones, destination, i);
            }
            for (int i = 0; i < source.Length; i++)
            {
                BoneWeight w = source[i];
                w.boneIndex0 = map[w.boneIndex0]; w.boneIndex1 = map[w.boneIndex1];
                w.boneIndex2 = map[w.boneIndex2]; w.boneIndex3 = map[w.boneIndex3]; source[i] = w;
            }
            return source;
        }

        private static int FindBone(Transform[] bones, string name, int fallback)
        {
            for (int i = 0; i < bones.Length; i++) if (bones[i] != null && bones[i].name == name) return i;
            return fallback;
        }

        private static void EnforceAnatomicalSides(BoneWeight[] weights, Vector3[] points, Transform[] bones, Transform visual)
        {
            var left = new int[bones.Length]; var right = new int[bones.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                left[i] = right[i] = i;
                string leftName = bones[i].name.EndsWith("_R", StringComparison.Ordinal) ? bones[i].name.Substring(0, bones[i].name.Length - 2) + "_L" : bones[i].name;
                string rightName = bones[i].name.EndsWith("_L", StringComparison.Ordinal) ? bones[i].name.Substring(0, bones[i].name.Length - 2) + "_R" : bones[i].name;
                int first = FindBone(bones, leftName, i), second = FindBone(bones, rightName, i);
                // Resolve side from posed joints, since package rigs disagree on label/axis conventions.
                float firstX = visual.InverseTransformPoint(bones[first].position).x;
                float secondX = visual.InverseTransformPoint(bones[second].position).x;
                if (firstX * secondX < -0.0004f)
                {
                    left[i] = firstX < secondX ? first : second;
                    right[i] = firstX > secondX ? first : second;
                }
            }
            for (int i = 0; i < weights.Length; i++)
            {
                if (Mathf.Abs(points[i].x) < 0.03f) continue;
                int[] map = points[i].x < 0 ? left : right;
                BoneWeight w = weights[i];
                w.boneIndex0 = map[w.boneIndex0]; w.boneIndex1 = map[w.boneIndex1];
                w.boneIndex2 = map[w.boneIndex2]; w.boneIndex3 = map[w.boneIndex3]; weights[i] = w;
            }
        }

        private static Mesh CreateBoundMesh(Mesh source, Transform sourceTransform, Transform visual, Transform[] bones, BoneWeight[] weights)
        {
            Mesh mesh = UnityEngine.Object.Instantiate(source);
            mesh.name = source.name + " supplied rig derivative";
            Matrix4x4 fit = visual.worldToLocalMatrix * sourceTransform.localToWorldMatrix;
            Matrix4x4 normalFit = fit.inverse.transpose;
            Vector3[] vertices = mesh.vertices, normals = mesh.normals;
            Vector4[] tangents = mesh.tangents;
            float parity = fit.determinant < 0 ? -1f : 1f;
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] = fit.MultiplyPoint3x4(vertices[i]);
                if (normals.Length == vertices.Length) normals[i] = normalFit.MultiplyVector(normals[i]).normalized;
                if (tangents.Length == vertices.Length)
                {
                    Vector3 tangent = fit.MultiplyVector(new Vector3(tangents[i].x, tangents[i].y, tangents[i].z)).normalized;
                    tangents[i] = new Vector4(tangent.x, tangent.y, tangent.z, tangents[i].w * parity);
                }
            }
            mesh.vertices = vertices; mesh.normals = normals; mesh.tangents = tangents;
            if (parity < 0f)
                for (int submesh = 0; submesh < mesh.subMeshCount; submesh++)
                {
                    int[] triangles = mesh.GetTriangles(submesh);
                    for (int i = 0; i < triangles.Length; i += 3) { int swap = triangles[i + 1]; triangles[i + 1] = triangles[i + 2]; triangles[i + 2] = swap; }
                    mesh.SetTriangles(triangles, submesh);
                }
            var bindposes = new Matrix4x4[bones.Length];
            for (int i = 0; i < bones.Length; i++) bindposes[i] = bones[i].worldToLocalMatrix * visual.localToWorldMatrix;
            mesh.bindposes = bindposes;
            mesh.boneWeights = weights;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh SaveMesh(Mesh mesh, Mesh source, string label, int index)
        {
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source, out string guid, out long localId);
            string safeName = source.name.Replace('/', '_').Replace('\\', '_').Replace(' ', '_');
            string path = DerivativeFolder + "/" + label + "_" + safeName + "_" + guid + "_" + localId + "_" + index + ".asset";
            Mesh saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (saved == null) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
            EditorUtility.CopySerialized(mesh, saved);
            UnityEngine.Object.DestroyImmediate(mesh);
            return saved;
        }

        private static Material[] OwnMaterials(Material[] source, string label)
        {
            var result = new Material[source.Length];
            for (int i = 0; i < source.Length; i++)
            {
                if (source[i] == null) continue;
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source[i], out string guid, out long localId);
                string path = DerivativeFolder + "/" + label + "_" + guid + "_" + localId + ".mat";
                Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null)
                {
                    material = new Material(source[i]);
                    AssetDatabase.CreateAsset(material, path);
                }
                // The supported glTF shader has its own texture property names. Preserve its full
                // contract, including when refreshing a derivative created by an earlier run.
                else EditorUtility.CopySerialized(source[i], material);
                EditorUtility.SetDirty(material);
                result[i] = material;
            }
            return result;
        }

        private static void VerifyBindPose(SkinnedMeshRenderer skin, Mesh mesh, string label)
        {
            var baked = new Mesh();
            try
            {
                skin.BakeMesh(baked, true);
                Vector3[] expected = mesh.vertices, actual = baked.vertices;
                if (actual.Length != expected.Length) throw new InvalidOperationException("Supplied " + label + " skin vertex count changed after binding.");
                float worst = 0f;
                for (int i = 0; i < expected.Length; i++) worst = Mathf.Max(worst, (actual[i] - expected[i]).magnitude);
                if (worst > 0.03f) throw new InvalidOperationException("Supplied " + label + " skin bind-pose drift is " + worst.ToString("F3") + " m.");
            }
            finally { UnityEngine.Object.DestroyImmediate(baked); }
        }
    }
}
