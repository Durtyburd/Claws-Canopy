using System;
using System.Reflection;
using System.Text;
using ClawCanopy.Prototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Edit Mode comparison of the actual additive strike helper on sampled attack clips.
    /// No live scene objects, Animator transitions, damage events or network sessions.
    /// Each sample starts from the same clip pose for both variants and checks cleanup
    /// before sampling the next frame. Distances are world metres and rotations are degrees.
    /// </summary>
    internal static class StrikePoseAudit
    {
        private static readonly (string Target, string Species, string Clip)[] Cases = {
            ("TRexTarget", "TRex", "TRex_Attack"),
            ("LargeTarget", "Iguanodon", "Iguanodon_Attack"),
            ("SmallTarget", "Raptor", "Velociraptor_New_Attack"),
            ("Resources/CompsognathusTarget", "Compsognathus", "Velociraptor_New_Attack"),
            ("Resources/PachycephalosaurusTarget", "Pachycephalosaurus", "Pachycephalosaurus_New_Attack"),
            ("ParasaurolophusTarget", "Parasaurolophus", "Parasaurolophus_Attack")
        };

        private static readonly float[] Times = { .12f, .24f, .57f, .90f };
        private static readonly string[] Names = {
            "Spine2_M", "Neck1_M", "Head_M", "Jaw_M", "Shoulder_L", "Shoulder_R", "Elbow_L", "Elbow_R"
        };

        [MenuItem("Tools/Claw Canopy/Audit strike poses")]
        internal static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ||
                BuildPipeline.isBuildingPlayer || Mirror.NetworkClient.active || Mirror.NetworkServer.active)
            {
                Debug.LogError("StrikeAudit requires idle Edit Mode and no network session.");
                return;
            }
            int passed = 0;
            foreach (var item in Cases)
            {
                var scene = EditorSceneManager.NewPreviewScene();
                try
                {
                    Inspect(scene, item.Target, item.Species, item.Clip);
                    passed++;
                }
                catch (Exception error) { Debug.LogError($"StrikeAudit FAIL {item.Species} {error}"); }
                finally { EditorSceneManager.ClosePreviewScene(scene); }
            }
            Debug.Log($"StrikeAudit completed {passed}/{Cases.Length} species. Review bone coverage separately.");
        }

        private static void Check(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException(detail);
        }

        // Bind the internal class across the editor/runtime assembly boundary without
        // publishing test hooks. Separate clocks let the two variants share one rig.
        private sealed class Strike
        {
            internal readonly Action Restore;
            internal readonly Action<float> Sample;

            internal Strike(Animator animator, Transform root, string species, bool finishing)
            {
                var type = typeof(PrototypeDinosaurVisual).Assembly.GetType("ClawCanopy.Prototype.WildlifeStrikePose", true);
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var owner = Activator.CreateInstance(type, flags, null, new object[] { animator, root, species }, null);
                Restore = (Action)type.GetMethod("Restore", flags).CreateDelegate(typeof(Action), owner);
                Sample = (Action<float>)type.GetMethod("Sample", flags).CreateDelegate(typeof(Action<float>), owner);
                type.GetMethod("Begin", flags).Invoke(owner, new object[] { finishing });
            }
        }

        private static float Angle(Quaternion a, Quaternion b)
        {
            // Quaternion.Angle rounds small residual rotations to zero.
            var q = Quaternion.Inverse(a) * b;
            float angle = 2 * Mathf.Rad2Deg * Mathf.Atan2(new Vector3(q.x, q.y, q.z).magnitude, Mathf.Abs(q.w));
            Check(float.IsFinite(angle), "Invalid bone rotation");
            return angle;
        }

        private static int[] Coverage(GameObject actor, Transform[] bones)
        {
            int[] counts = new int[bones.Length];
            foreach (var skin in actor.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!skin.enabled || !skin.sharedMesh) continue;
                var slots = Array.ConvertAll(skin.bones, b => Array.IndexOf(bones, b));
                void Count(int slot, float weight)
                {
                    if (weight > 0 && slots[slot] >= 0) counts[slots[slot]]++;
                }
                foreach (var w in skin.sharedMesh.boneWeights)
                {
                    Count(w.boneIndex0, w.weight0);
                    Count(w.boneIndex1, w.weight1);
                    Count(w.boneIndex2, w.weight2);
                    Count(w.boneIndex3, w.weight3);
                }
            }
            return counts;
        }

        private static void Inspect(Scene scene, string target, string species, string clipName)
        {
            Check(EditorSceneManager.IsPreviewScene(scene), "Expected preview isolation");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Prototype/" + target + ".prefab");
            var actor = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            Check(actor.scene == scene && actor.GetComponent<PrototypeCarcass>().SpeciesKey == species,
                "Wrong scene or species");
            var animator = actor.GetComponentInChildren<Animator>();
            var clip = Array.Find(animator.runtimeAnimatorController.animationClips, c => c && c.name == clipName);
            Check(clip && clip.length >= Times[Times.Length - 1], "Missing or short " + clipName);
            var all = actor.GetComponentsInChildren<Transform>(true);
            var rig = animator.GetComponentsInChildren<Transform>(true);
            var bones = Array.ConvertAll(Names, name => {
                var found = Array.FindAll(rig, t => t.name == name);
                Check(found.Length == 1, $"Expected one {name}, found {found.Length}");
                return found[0];
            });
            var support = Coverage(actor, bones);
            var coverage = new StringBuilder();
            for (int i = 0; i < bones.Length; i++)
                coverage.Append($" {Names[i]}={support[i]}");
            Debug.Log($"StrikeAudit {species} {clipName} direct weighted slots:{coverage}");
            var normal = new Strike(animator, actor.transform, species, false);
            var finish = new Strike(animator, actor.transform, species, true);
            float previous = 0;
            foreach (float time in Times)
            {
                clip.SampleAnimation(animator.gameObject, time);
                var rest = Array.ConvertAll(all, t => t.localRotation);
                var positions = Array.ConvertAll(all, t => t.localPosition);
                var scales = Array.ConvertAll(all, t => t.localScale);
                var baseline = Array.ConvertAll(bones, t => t.localRotation);
                float residual = 0;
                Quaternion[] Measure(Strike strike)
                {
                    strike.Sample(time - previous);
                    var pose = Array.ConvertAll(bones, t => t.localRotation);
                    void CheckHierarchy(bool restored)
                    {
                        for (int i = 0; i < all.Length; i++)
                        {
                            var t = all[i];
                            Check(t.localPosition.Equals(positions[i]) && t.localScale.Equals(scales[i]),
                                $"Position or scale changed on {t.name} at {time}");
                            if (restored || Array.IndexOf(bones, t) < 0)
                            {
                                float error = Angle(rest[i], t.localRotation);
                                Check(error < .001f, $"Unexpected rotation on {t.name} at {time} ({error} deg)");
                                if (restored) residual = Mathf.Max(residual, error);
                            }
                        }
                    }
                    CheckHierarchy(false);
                    strike.Restore();
                    CheckHierarchy(true);
                    return pose;
                }

                var a = Measure(normal);
                var b = Measure(finish);
                previous = time;
                float normalMax = 0, finishMax = 0, difference = 0;
                var detail = new StringBuilder();
                for (int i = 0; i < bones.Length; i++)
                {
                    float n = Angle(baseline[i], a[i]), f = Angle(baseline[i], b[i]), d = Angle(a[i], b[i]);
                    detail.Append($" {Names[i]}={n:F3}/{f:F3}/{d:F3}");
                    // An unweighted bone may still have weighted children. Report it but
                    // require direct support somewhere in the measured strike for a pass.
                    if (support[i] == 0) continue;
                    normalMax = Mathf.Max(normalMax, n);
                    finishMax = Mathf.Max(finishMax, f);
                    difference = Mathf.Max(difference, d);
                }
                Debug.Log($"StrikeAudit {species} t={time:F2} normal/finish/difference deg:{detail} restoreMax={residual:F6}");
                if (time == .12f || time == .24f)
                    Check(normalMax > .001f && finishMax > .001f && difference < .001f,
                        $"Missing or divergent primary strike at {time}");
                if (time == .57f)
                    Check(difference > .001f, "No supported finishing difference at 0.57 s");
                if (time == .90f)
                    for (int i = 0; i < bones.Length; i++)
                        Check(Angle(baseline[i], a[i]) < .001f && Angle(baseline[i], b[i]) < .001f,
                            "Strike persisted at 0.90 s on " + Names[i]);
            }
        }
    }
}
