using System;
using System.IO;
using ClawCanopy.Prototype;
using UnityEditor;
using UnityEngine;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Fits existing animated dinosaur rigs and simplified articulated corpse physics onto saved targets.
    /// Preserves each cargo/network root, replaces its owned DinosaurVisual child, disables old proxy
    /// collision and authors live movement bounds. Source package assets remain unchanged.
    /// </summary>
    public static class ExistingDinosaurVisualBuilder
    {
        private const string SmallTargetPath = "Assets/Prefabs/Prototype/SmallTarget.prefab";
        private const string LargeTargetPath = "Assets/Prefabs/Prototype/LargeTarget.prefab";
        private const string SmallModelPath = "Assets/polyperfect/Low Poly Animated Dinosaurs/- Prefabs/Dinosaurs/Velociraptor_New.prefab";
        private const string LargeModelPath = "Assets/polyperfect/Low Poly Animated Dinosaurs/- Prefabs/Dinosaurs/Iguanodon.prefab";
        private const string VisualChildName = "DinosaurVisual";

        [MenuItem("Tools/Claw & Canopy/Build Dinosaur Visuals")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Exit Play Mode before updating saved target prefabs.");
            Directory.CreateDirectory("Assets/Art/CreatureVisuals/Materials");
            AssetDatabase.Refresh();
            BuildTarget(SmallTargetPath, SmallModelPath, CreatureScaleLibrary.Get("Raptor"));
            BuildTarget(LargeTargetPath, LargeModelPath, CreatureScaleLibrary.Get("Iguanodon"));
            AssetDatabase.SaveAssets();
            // The supplied surfaces are part of canonical authoring. Never silently revert the
            // playable creatures to package visuals when another tool regenerates their rigs.
            SuppliedRaptorVisualBuilder.Build();
            SuppliedIguanodonVisualBuilder.Build();
            SuppliedLargeCreatureVisualBuilder.Build();
            Debug.Log("Animated dinosaur visuals added to the saved prototype target prefabs.");
        }

        /// <summary>Fits one saved network/cargo target to an existing species rig. Called by supplied-art converters before skin replacement.</summary>
        public static void BuildTarget(string targetPath, string modelPath, CreatureScaleProfile scaleProfile)
        {
            float desiredLength = scaleProfile.BodyLength;
            if (!AssetDatabase.LoadAssetAtPath<GameObject>(targetPath))
                throw new InvalidOperationException("Prototype target prefab not found: " + targetPath);
            var modelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (modelPrefab == null) throw new InvalidOperationException("Dinosaur visual prefab not found: " + modelPath);

            GameObject root = PrefabUtility.LoadPrefabContents(targetPath);
            try
            {
                for (int i = root.transform.childCount - 1; i >= 0; i--)
                {
                    Transform child = root.transform.GetChild(i);
                    if (child.name == VisualChildName) UnityEngine.Object.DestroyImmediate(child.gameObject);
                }

                // Preserve old proxy objects and colliders; only hide their renderers.
                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                    renderer.enabled = false;

                var visualRoot = new GameObject(VisualChildName);
                visualRoot.transform.SetParent(root.transform, false);
                visualRoot.transform.localPosition = Vector3.zero;
                visualRoot.transform.localRotation = Quaternion.identity;
                visualRoot.transform.localScale = Vector3.one;

                var model = PrefabUtility.InstantiatePrefab(modelPrefab, visualRoot.transform) as GameObject;
                if (model == null) throw new InvalidOperationException("Could not instantiate visual prefab: " + modelPath);
                model.name = modelPrefab.name;
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                model.transform.localScale = Vector3.one;

                Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length == 0) throw new InvalidOperationException("Dinosaur prefab has no visible renderers: " + modelPath);
                Animator animator = model.GetComponentInChildren<Animator>(true);
                if (animator == null) throw new InvalidOperationException("Dinosaur prefab has no Animator: " + modelPath);
                foreach (var clip in animator.runtimeAnimatorController.animationClips)
                    if (clip.name.EndsWith("_Idle", StringComparison.OrdinalIgnoreCase)) { clip.SampleAnimation(model, 0); break; }
                // Bounds establish length, but not which end is the head. Use the inspected named
                // head joint to point the existing rig forward rather than guessing an axis sign.
                Transform head = null, pelvis = null;
                foreach (var bone in model.GetComponentsInChildren<Transform>(true))
                {
                    if (bone.name == "Head_M") head = bone;
                    if (bone.name == "Root_M") pelvis = bone;
                }
                if (head == null || pelvis == null) throw new InvalidOperationException("Missing inspected head/pelvis joints: " + modelPath);
                Vector3 forward = Vector3.ProjectOnPlane(head.position - pelvis.position, Vector3.up);
                if (forward.sqrMagnitude < 0.001f) throw new InvalidOperationException("Cannot establish dinosaur facing: " + modelPath);
                model.transform.localRotation = Quaternion.FromToRotation(forward.normalized, Vector3.forward);
                // Fit longitudinal extent AFTER facing +Z. The package model's original X extent
                // is its width, so using it as length produced an oversized, mismatched reference rig.
                Bounds bounds = PoseBounds(model);
                if (bounds.size.z <= 0.001f) throw new InvalidOperationException("Dinosaur has no measurable longitudinal extent.");
                model.transform.localScale *= desiredLength / bounds.size.z;
                bounds = PoseBounds(model);
                root.GetComponent<PrototypeCarcass>().ConfigureScale(scaleProfile, bounds.size);
                Vector3 offset = new Vector3(-bounds.center.x, -bounds.min.y, -bounds.center.z);
                model.transform.localPosition = offset;

                animator.applyRootMotion = false;
                // The old scaled capsule is inappropriate for this rig and can hold a flat corpse
                // above ground. Keep it as disabled source geometry; fit live movement and dead hulls.
                foreach (var collider in root.GetComponentsInChildren<Collider>(true))
                    if (!(collider is CharacterController)) collider.enabled = false;
                var controller = root.GetComponent<CharacterController>();
                controller.height = Mathf.Max(0.8f, bounds.size.y);
                controller.radius = Mathf.Clamp(bounds.size.x * 0.3f, 0.25f, 0.75f);
                controller.center = Vector3.up * (controller.height * 0.5f);
                BuildCorpseHull(root, model, bounds.size.y, animator);
                foreach (var renderer in renderers)
                {
                    var materials = renderer.sharedMaterials;
                    for (int i = 0; i < materials.Length; i++)
                        if (materials[i] != null) materials[i] = OwnedMaterial(materials[i]);
                    renderer.sharedMaterials = materials;
                }
                var driver = root.GetComponent<PrototypeDinosaurVisual>();
                if (driver == null) driver = root.AddComponent<PrototypeDinosaurVisual>();
                driver.Configure(animator);

                PrefabUtility.SaveAsPrefabAsset(root, targetPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static Bounds PoseBounds(GameObject model)
        {
            // Imported renderer bounds can include every animation's extent. Bake the sampled idle
            // pose so sizing and ground placement use actual vertices rather than a lifetime AABB.
            bool found = false; var bounds = new Bounds();
            foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var baked = new Mesh();
                try
                {
                    // Compensate renderer scale; TransformPoint below applies it exactly once.
                    skin.BakeMesh(baked, true);
                    foreach (var vertex in baked.vertices)
                    {
                        Vector3 point = skin.transform.TransformPoint(vertex);
                        if (!found) { bounds = new Bounds(point, Vector3.zero); found = true; }
                        else bounds.Encapsulate(point);
                    }
                }
                finally { UnityEngine.Object.DestroyImmediate(baked); }
            }
            if (!found) throw new InvalidOperationException("No posed skin vertices in " + model.name);
            return bounds;
        }

        private static void BuildCorpseHull(GameObject root, GameObject model, float height, Animator animator)
        {
            var colliders = new System.Collections.Generic.List<Collider>();
            string[] names = { "Root_M", "Spine1_M", "Spine2_M", "Neck1_M", "Neck2_M", "Head_M",
                "Hip_L", "Knee_L", "Ankle_L", "Hip_R", "Knee_R", "Ankle_R", "Tail1_M", "Tail3_M", "Tail5_M" };
            foreach (var bone in model.GetComponentsInChildren<Transform>(true))
            {
                if (Array.IndexOf(names, bone.name) < 0) continue;
                // This simplified fit requires isotropic bone scale. Fail clearly on a different
                // imported rig instead of silently generating distorted capsule/sphere contacts.
                Vector3 boneScale = bone.lossyScale;
                float scale = Mathf.Abs(boneScale.x);
                if (scale < 0.001f || Mathf.Abs(Mathf.Abs(boneScale.y) - scale) > scale * 0.01f ||
                    Mathf.Abs(Mathf.Abs(boneScale.z) - scale) > scale * 0.01f)
                    throw new InvalidOperationException("Corpse hull requires uniform bone scale: " + model.name + "/" + bone.name);
                float radius = Mathf.Clamp(height * 0.085f, 0.055f, 0.27f);
                if (bone.name == "Root_M" || bone.name.StartsWith("Spine")) radius *= 1.7f;
                if (bone.name.StartsWith("Tail")) radius *= 0.6f;
                if (bone.childCount > 0 && bone.name != "Head_M")
                {
                    Vector3 end = bone.InverseTransformPoint(bone.GetChild(0).position);
                    var capsule = bone.gameObject.AddComponent<CapsuleCollider>();
                    capsule.center = end * 0.5f; capsule.radius = radius / scale;
                    capsule.height = Mathf.Max(end.magnitude + 2 * capsule.radius, 2 * capsule.radius);
                    Vector3 axis = new Vector3(Mathf.Abs(end.x), Mathf.Abs(end.y), Mathf.Abs(end.z));
                    capsule.direction = axis.x > axis.y && axis.x > axis.z ? 0 : axis.z > axis.y ? 2 : 1;
                    capsule.enabled = false; colliders.Add(capsule);
                }
                else
                {
                    var sphere = bone.gameObject.AddComponent<SphereCollider>();
                    sphere.radius = radius / scale; sphere.enabled = false; colliders.Add(sphere);
                }
            }
            if (colliders.Count < 8) throw new InvalidOperationException("Too few inspected bones for a corpse hull: " + model.name);
            var hull = root.GetComponent<PrototypeCorpseHull>();
            if (hull == null) hull = root.AddComponent<PrototypeCorpseHull>();
            hull.Configure(colliders.ToArray());
            BuildArticulation(root, colliders, animator);
        }

        private static void BuildArticulation(GameObject root, System.Collections.Generic.List<Collider> colliders, Animator animator)
        {
            var anchorBody = root.GetComponent<Rigidbody>();
            var bodies = new System.Collections.Generic.List<Rigidbody>();
            // Configure is idempotent: the source total mass is a species constant, never an already
            // redistributed root mass from a previous build. Root_M remains part of the cargo anchor.
            float totalMass = root.GetComponent<PrototypeCarcass>().IsLarge ? 300 : 55;
            anchorBody.mass = totalMass * 0.4f;
            anchorBody.solverIterations = 12;
            anchorBody.solverVelocityIterations = 6;
            foreach (var collider in colliders)
            {
                if (collider.name == "Root_M") continue;
                var body = collider.gameObject.AddComponent<Rigidbody>();
                body.mass = totalMass * 0.6f / (colliders.Count - 1);
                body.isKinematic = true;
                body.linearDamping = 0.15f; body.angularDamping = 0.8f;
                body.maxAngularVelocity = 12;
                body.solverIterations = 12; body.solverVelocityIterations = 6;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                bodies.Add(body);
            }
            foreach (var body in bodies)
            {
                Rigidbody parentBody = null;
                for (var parent = body.transform.parent; parent != null && parentBody == null; parent = parent.parent)
                    parentBody = parent.GetComponent<Rigidbody>();
                if (parentBody == null) throw new InvalidOperationException("No physics parent for " + body.name);
                var joint = body.gameObject.AddComponent<ConfigurableJoint>();
                joint.connectedBody = parentBody;
                joint.autoConfigureConnectedAnchor = false;
                joint.anchor = Vector3.zero;
                joint.connectedAnchor = parentBody.transform.InverseTransformPoint(body.position);
                joint.xMotion = joint.yMotion = joint.zMotion = ConfigurableJointMotion.Locked;
                joint.angularXMotion = joint.angularYMotion = joint.angularZMotion = ConfigurableJointMotion.Limited;
                joint.lowAngularXLimit = new SoftJointLimit { limit = -30 };
                joint.highAngularXLimit = new SoftJointLimit { limit = 30 };
                joint.angularYLimit = new SoftJointLimit { limit = 35 };
                joint.angularZLimit = new SoftJointLimit { limit = 35 };
                joint.projectionMode = JointProjectionMode.PositionAndRotation;
                joint.projectionDistance = 0.08f; joint.projectionAngle = 12;
                joint.enableCollision = false;
            }
            var rig = root.GetComponent<PrototypeCreatureRagdoll>();
            if (rig == null) rig = root.AddComponent<PrototypeCreatureRagdoll>();
            rig.Configure(bodies.ToArray(), animator);
        }

        private static Material OwnedMaterial(Material source)
        {
            // Isolate the prototype's look from pre-existing edits in imported package materials.
            // Keep the source textures and values; convert only legacy pipeline shaders when needed.
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source, out string guid, out long id);
            string path = "Assets/Art/CreatureVisuals/Materials/" + guid + "_" + id + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(source);
            if (source.shader == null || !source.shader.name.StartsWith("Universal Render Pipeline/", StringComparison.Ordinal))
            {
                material.shader = Shader.Find("Universal Render Pipeline/Lit");
                if (source.HasProperty("_MainTex")) material.SetTexture("_BaseMap", source.GetTexture("_MainTex"));
                if (source.HasProperty("_Color")) material.SetColor("_BaseColor", source.GetColor("_Color"));
                material.SetFloat("_Metallic", 0); material.SetFloat("_Smoothness", 0.15f);
            }
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}


