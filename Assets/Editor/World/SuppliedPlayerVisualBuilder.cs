using System;
using System.IO;
using ClawCanopy.Prototype;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Builds an owned, skinned soldier visual and in-place locomotion controller into the isolated
    /// prototype Player prefab. The imported GLB stays untouched; gameplay/network components and
    /// the root transform remain authoritative. Run from Tools/Claw & Canopy/Build Supplied Player Visual.
    /// </summary>
    public static class SuppliedPlayerVisualBuilder
    {
        private const string PlayerPath = "Assets/Prefabs/Prototype/Player.prefab";
        private const string ModelPath = "Assets/Art/ImportedModels/soldier character 3d model.glb";
        private const string VisualName = "SuppliedCrewVisual";
        private const string OutputRoot = "Assets/Art/PlayerVisuals";
        private const string ControllerPath = OutputRoot + "/SoldierLocomotion.controller";
        private const string ClipsPath = OutputRoot + "/Animations";
        private const float DesiredHeight = 1.8f;

        [MenuItem("Tools/Claw & Canopy/Build Supplied Player Visual")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Exit Play Mode before rebuilding the saved player visual.");
            if (!AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPath)) throw new InvalidOperationException("Player prefab not found: " + PlayerPath);
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (source == null) throw new InvalidOperationException("Unity has not imported the supplied soldier GLB as a GameObject: " + ModelPath);
            Directory.CreateDirectory(OutputRoot); Directory.CreateDirectory(ClipsPath); AssetDatabase.Refresh();
            var clips = AssetDatabase.LoadAllAssetsAtPath(ModelPath);
            AnimationClip walk = FindClip(clips, "walk");
            AnimationClip run = FindClip(clips, "run");
            if (walk == null || run == null) throw new InvalidOperationException("Imported soldier asset must expose walk and run clips.");
            var idle = MakePoseClip(walk, "SoldierIdle_InPlace", 0.35f);
            var walkCopy = MakeInPlaceClip(walk, "SoldierWalk_InPlace");
            var runCopy = MakeInPlaceClip(run, "SoldierRun_InPlace");
            SaveClip(idle); SaveClip(walkCopy); SaveClip(runCopy);
            idle = AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipsPath + "/SoldierIdle_InPlace.anim");
            walkCopy = AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipsPath + "/SoldierWalk_InPlace.anim");
            runCopy = AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipsPath + "/SoldierRun_InPlace.anim");
            var controller = BuildController(idle, walkCopy, runCopy);
            GameObject root = PrefabUtility.LoadPrefabContents(PlayerPath);
            try
            {
                for (int i = root.transform.childCount - 1; i >= 0; --i)
                {
                    var child = root.transform.GetChild(i);
                    if (child.name == VisualName) UnityEngine.Object.DestroyImmediate(child.gameObject);
                }
                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
                var holder = new GameObject(VisualName); holder.transform.SetParent(root.transform, false);
                var model = PrefabUtility.InstantiatePrefab(source, holder.transform) as GameObject;
                if (model == null) throw new InvalidOperationException("Could not instantiate imported soldier model.");
                model.name = "SoldierModel"; model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity; model.transform.localScale = Vector3.one;
                Animator animator = model.GetComponentInChildren<Animator>(true);
                if (animator == null) animator = model.AddComponent<Animator>();
                var legacyAnimation = model.GetComponentInChildren<Animation>(true);
                if (legacyAnimation != null) legacyAnimation.enabled = false;
                Transform hips = Find(model.transform, "Hips"), head = Find(model.transform, "Head");
                Transform leftShoulder = Find(model.transform, "Left_Shoulder"), rightShoulder = Find(model.transform, "Right_Shoulder");
                if (hips == null || head == null || leftShoulder == null || rightShoulder == null)
                    throw new InvalidOperationException("Expected inspected Hips, Head and bilateral shoulder bones were not found.");
                animator.runtimeAnimatorController = controller; animator.applyRootMotion = false;
                idle.SampleAnimation(model, 0);
                Vector3 shoulderAxis = model.transform.InverseTransformPoint(rightShoulder.position) - model.transform.InverseTransformPoint(leftShoulder.position);
                shoulderAxis = Vector3.ProjectOnPlane(shoulderAxis, Vector3.up);
                Vector3 forward = Vector3.Cross(shoulderAxis.normalized, Vector3.up);
                if (forward.sqrMagnitude < 0.001f) throw new InvalidOperationException("Could not infer soldier forward from shoulder axis.");
                model.transform.localRotation = Quaternion.FromToRotation(forward.normalized, Vector3.forward) * model.transform.localRotation;
                Bounds poseBounds = BakedBounds(model);
                if (poseBounds.size.y < 0.1f) throw new InvalidOperationException("Sampled soldier pose produced invalid skinned bounds.");
                // Align the anatomically inferred shoulder perpendicular with player-local +Z before fitting.
                float scale = DesiredHeight / poseBounds.size.y;
                model.transform.localScale = Vector3.one * scale;
                poseBounds = BakedBounds(model);
                model.transform.localPosition = new Vector3(-poseBounds.center.x, -poseBounds.min.y, -poseBounds.center.z);
                // Root motion stays on the replicated player object; the child Animator only poses bones.
                animator.applyRootMotion = false;
                var driver = holder.AddComponent<PrototypeCrewVisual>(); driver.Configure(animator);
                PrefabUtility.SaveAsPrefabAsset(root, PlayerPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            Debug.Log("Supplied soldier visual and in-place locomotion built on prototype Player prefab.");
        }

        private static AnimationClip FindClip(UnityEngine.Object[] assets, string name)
        {
            foreach (var asset in assets) if (asset is AnimationClip clip && string.Equals(clip.name, name, StringComparison.OrdinalIgnoreCase)) return clip;
            return null;
        }

        private static AnimationClip MakeInPlaceClip(AnimationClip source, string name)
        {
            var copy = UnityEngine.Object.Instantiate(source); copy.name = name; copy.legacy = false;
            foreach (var binding in AnimationUtility.GetCurveBindings(copy))
                if (IsGameplayRootMotionBinding(binding)) AnimationUtility.SetEditorCurve(copy, binding, null);
            var settings = AnimationUtility.GetAnimationClipSettings(copy); settings.loopTime = true; AnimationUtility.SetAnimationClipSettings(copy, settings);
            return copy;
        }

        private static bool IsGameplayRootMotionBinding(EditorCurveBinding binding)
        {
            if (binding.type != typeof(Transform)) return false;
            // Empty-path curves address the imported model root; keep its builder-fitted pose fixed.
            if (string.IsNullOrEmpty(binding.path)) return true;
            // Preserve vertical hip bob but remove authored planar travel from in-place locomotion.
            return binding.path.EndsWith("Hips", StringComparison.Ordinal) &&
                (binding.propertyName == "m_LocalPosition.x" || binding.propertyName == "m_LocalPosition.z");
        }

        private static AnimationClip MakePoseClip(AnimationClip source, string name, float time)
        {
            var clip = new AnimationClip { name = name, frameRate = 30 };
            foreach (var binding in AnimationUtility.GetCurveBindings(source))
            {
                if (IsGameplayRootMotionBinding(binding)) continue;
                var sourceCurve = AnimationUtility.GetEditorCurve(source, binding); if (sourceCurve == null) continue;
                float value = sourceCurve.Evaluate(Mathf.Clamp(time, 0, source.length));
                AnimationUtility.SetEditorCurve(clip, binding, new AnimationCurve(new Keyframe(0, value), new Keyframe(1, value)));
            }
            var settings = AnimationUtility.GetAnimationClipSettings(clip); settings.loopTime = true; AnimationUtility.SetAnimationClipSettings(clip, settings);
            return clip;
        }

        private static void SaveClip(AnimationClip clip)
        {
            string path = ClipsPath + "/" + clip.name + ".anim";
            var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (existing != null) { EditorUtility.CopySerialized(clip, existing); UnityEngine.Object.DestroyImmediate(clip); }
            else AssetDatabase.CreateAsset(clip, path);
        }

        private static AnimatorController BuildController(AnimationClip idle, AnimationClip walk, AnimationClip run)
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller == null) controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            var sm = controller.layers[0].stateMachine;
            foreach (var child in sm.states) sm.RemoveState(child.state);
            foreach (var subAsset in AssetDatabase.LoadAllAssetsAtPath(ControllerPath))
                if (subAsset is BlendTree) UnityEngine.Object.DestroyImmediate(subAsset, true);
            for (int i = controller.parameters.Length - 1; i >= 0; --i) controller.RemoveParameter(i);
            controller.AddParameter("MoveSpeed", AnimatorControllerParameterType.Float);
            var blend = new BlendTree { name = "Crew locomotion", blendType = BlendTreeType.Simple1D, blendParameter = "MoveSpeed", useAutomaticThresholds = false };
            blend.AddChild(idle, 0); blend.AddChild(walk, 4.0f); blend.AddChild(run, 6.0f);
            AssetDatabase.AddObjectToAsset(blend, controller);
            var state = sm.AddState("Locomotion"); state.motion = blend; sm.defaultState = state;
            EditorUtility.SetDirty(controller); return controller;
        }

        private static Transform Find(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        private static Bounds BakedBounds(GameObject model)
        {
            bool found = false; var bounds = new Bounds();
            foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var baked = new Mesh();
                try { skin.BakeMesh(baked, true); foreach (var vertex in baked.vertices) { var point = skin.transform.TransformPoint(vertex); if (!found) { bounds = new Bounds(point, Vector3.zero); found = true; } else bounds.Encapsulate(point); } }
                finally { UnityEngine.Object.DestroyImmediate(baked); }
            }
            if (!found) throw new InvalidOperationException("Imported soldier has no skinned mesh vertices.");
            return bounds;
        }
    }
}
