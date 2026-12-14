using System;
using System.Reflection;
using ClawCanopy.Prototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Compare WildlifeHidePose with identical idle frames in disposable preview scenes.
    /// Reports animal-relative distances in metres, independent of scene orientation.
    /// Does not run wildlife AI, reposition an animal in a live scene or save assets.
    /// </summary>
    internal static class HidePoseAudit
    {
        private static readonly (string Target, string Species, string Idle)[] Cases = {
            ("LargeTarget", "Iguanodon", "Iguanodon_Idle"),
            ("SmallTarget", "Raptor", "Velociraptor_New_Idle"),
            ("Resources/CompsognathusTarget", "Compsognathus", "Velociraptor_New_Idle"),
            ("Resources/PachycephalosaurusTarget", "Pachycephalosaurus", "Pachycephalosaurus_New_Idle"),
            ("ParasaurolophusTarget", "Parasaurolophus", "Parasaurolophus_Idle"),
            ("TRexTarget", "TRex", "TRex_Idle")
        };

        [MenuItem("Tools/Claw Canopy/Audit hiding poses")]
        internal static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ||
                BuildPipeline.isBuildingPlayer || Mirror.NetworkClient.active || Mirror.NetworkServer.active)
            {
                Debug.LogError("HideAudit requires idle Edit Mode without a network session.");
                return;
            }
            int passed = 0;
            foreach (var item in Cases)
            {
                var scene = EditorSceneManager.NewPreviewScene();
                var mesh = new Mesh();
                try
                {
                    Inspect(scene, item.Target, item.Species, item.Idle, mesh);
                    passed++;
                }
                catch (Exception ex) { Debug.LogError($"HideAudit FAIL {item.Species} {ex}"); }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(mesh);
                    EditorSceneManager.ClosePreviewScene(scene);
                }
            }
            Debug.Log($"HideAudit completed {passed}/{Cases.Length} species. Review foot and edge diagnostics.");
        }

        private static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        // Editor and runtime are separate assemblies. Exercise the real helper without
        // exposing internal animation code as gameplay API.
        private sealed class Hide
        {
            internal readonly Action Restore;
            internal readonly Action<float, bool, float> Sample;

            internal Hide(Animator animator, Transform root, string species)
            {
                var type = typeof(PrototypeDinosaurVisual).Assembly.GetType("ClawCanopy.Prototype.WildlifeHidePose", true);
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var helper = Activator.CreateInstance(type, flags, null, new object[] { animator, root, species }, null);
                Restore = (Action)type.GetMethod("Restore", flags).CreateDelegate(typeof(Action), helper);
                Sample = (Action<float, bool, float>)type.GetMethod("Sample", flags)
                    .CreateDelegate(typeof(Action<float, bool, float>), helper);
            }
        }

        private static void Inspect(Scene scene, string target, string species, string idle, Mesh mesh)
        {
            Check(EditorSceneManager.IsPreviewScene(scene), "Preview scene required");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Prototype/" + target + ".prefab");
            var actor = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            Check(actor.scene == scene && actor.GetComponent<PrototypeCarcass>().SpeciesKey == species, "Wrong target");
            var root = actor.transform;
            var animator = actor.GetComponentInChildren<Animator>();
            var clip = Array.Find(animator.runtimeAnimatorController.animationClips, c => c && c.name == idle);
            Check(clip && clip.length > 0, "Missing " + idle);
            var skins = Array.FindAll(actor.GetComponentsInChildren<SkinnedMeshRenderer>(),
                s => s.enabled && s.sharedMesh && AssetDatabase.GetAssetPath(s.sharedMesh)
                    .StartsWith("Assets/Art/CreatureVisuals/", StringComparison.Ordinal));
            Check(skins.Length == 1, "Expected one visible derivative");
            var skin = skins[0];
            var bones = skin.bones;
            var head = Array.Find(bones, b => b && b.name == "Head_M");
            var stance = Array.ConvertAll(new[] { "Hip_L", "Hip_R", "Knee_L", "Knee_R", "Ankle_L", "Ankle_R" },
                name => Array.Find(bones, b => b && b.name == name));
            Check(head && Array.TrueForAll(stance, b => b != null), "Incomplete stance or head");
            var all = actor.GetComponentsInChildren<Transform>(true);
            var hide = new Hide(animator, root, species);
            var weights = skin.sharedMesh.boneWeights;
            var triangles = skin.sharedMesh.triangles;
            var face = new float[weights.Length];
            var foot = new float[weights.Length];
            float total = 0;
            for (int i = 0; i < weights.Length; i++)
            {
                void Add(int slot, float w)
                {
                    if (w <= 0) return;
                    var bone = bones[slot];
                    if (bone == head) face[i] += w;
                    if (bone.name.StartsWith("Ankle_") || bone.name.StartsWith("Toe")) foot[i] += w;
                }
                var w = weights[i];
                Add(w.boneIndex0, w.weight0);
                Add(w.boneIndex1, w.weight1);
                Add(w.boneIndex2, w.weight2);
                Add(w.boneIndex3, w.weight3);
                total += face[i];
            }
            int feet = Array.FindAll(foot, w => w > .95f).Length;
            Check(total > 0 && feet > 0, "No direct head or ankle/toe support");
            Debug.Log($"HideAudit {species} clip={idle} headVertices={Array.FindAll(face, w => w > 0).Length} footVertices={feet}");

            Vector3[] Bake()
            {
                skin.BakeMesh(mesh, false);
                var vertices = mesh.vertices;
                Check(vertices.Length == weights.Length, "Changed topology");
                for (int i = 0; i < vertices.Length; i++)
                    vertices[i] = skin.transform.TransformPoint(vertices[i]);
                return vertices;
            }

            bool directionsValid = true;
            for (int frame = 0; frame < 4; frame++)
            {
                float time = clip.length * frame / 4;
                clip.SampleAnimation(animator.gameObject, time);
                var baseline = Bake();
                var pos = Array.ConvertAll(all, t => t.localPosition);
                var scale = Array.ConvertAll(all, t => t.localScale);
                var rot = Array.ConvertAll(all, t => t.localRotation);
                var pivots = Array.ConvertAll(stance, t => t.position);
                var start = head.position;
                float ankle = 0, footDrift = 0, peak = 0, residual = 0;
                Vector3 centre = default, centreSkin = default;
                bool valid = true;

                void Verify(bool restored)
                {
                    for (int i = 0; i < all.Length; i++)
                    {
                        var t = all[i];
                        Check(t.localPosition.Equals(pos[i]) && t.localScale.Equals(scale[i]), "Translation or scale changed on " + t.name);
                        if (!restored && t != root && Array.IndexOf(stance, t) < 0) continue;
                        var q = Quaternion.Inverse(rot[i]) * t.localRotation;
                        float angle = 2 * Mathf.Rad2Deg * Mathf.Atan2(new Vector3(q.x, q.y, q.z).magnitude, Mathf.Abs(q.w));
                        Check(angle < .001f, $"Unexpected rotation on {t.name} at {time} s");
                        if (restored) residual = Mathf.Max(residual, angle);
                    }
                    for (int i = 0; i < stance.Length; i++)
                        ankle = Mathf.Max(ankle, Vector3.Distance(pivots[i], stance[i].position));
                    Check(ankle < .00001f, "Stance moved relative to the idle clip");
                }

                // Advance the same helper clock through centre, left and right.
                // Restore the actual clip sample between layers, without resampling
                // the animation (which could otherwise conceal a restoration bug).
                foreach (int side in new[] { 0, -1, 1 })
                {
                    hide.Sample(side == 0 ? 1f : .65f, true, side);
                    Verify(false);
                    var posed = Bake();
                    var delta = root.InverseTransformDirection(head.position - start);
                    Vector3 weighted = Vector3.zero;
                    for (int i = 0; i < posed.Length; i++)
                    {
                        var movement = posed[i] - baseline[i];
                        Check(float.IsFinite(movement.sqrMagnitude), "Invalid skin sample");
                        weighted += face[i] * movement;
                        if (foot[i] > .95f) footDrift = Mathf.Max(footDrift, movement.magnitude);
                    }
                    weighted = root.InverseTransformDirection(weighted / total);
                    for (int k = 0; k < triangles.Length; k++)
                    {
                        int a = triangles[k], b = triangles[k % 3 == 2 ? k - 2 : k + 1];
                        float length = Vector3.Distance(baseline[a], baseline[b]);
                        if (length >= .001f) peak = Mathf.Max(peak, Vector3.Distance(posed[a], posed[b]) / length);
                    }
                    if (side == 0)
                    {
                        centre = delta;
                        centreSkin = weighted;
                        if (species == "Iguanodon") valid &= delta.y > 0 && weighted.y > 0;
                        else if (species != "TRex" && species != "Parasaurolophus")
                            valid &= delta.y < 0 && weighted.y < 0;
                    }
                    else
                    {
                        delta -= centre;
                        weighted -= centreSkin;
                        valid &= side * delta.x > 0 && side * weighted.x > 0;
                    }
                    Debug.Log($"HideAudit {species} t={time:F3} side={side} pivot={delta:F5} headSkin={weighted:F5}");
                    hide.Restore();
                    Verify(true);
                }

                // Exact interruption call used by PrototypeDinosaurVisual. Check
                // before Restore so an unexpected remaining offset cannot pass.
                hide.Sample(.32f, false, 0);
                Verify(true);
                hide.Restore();
                Verify(true);
                Debug.Log($"HideAudit {species} t={time:F3} stanceM={ankle:F7} footDriftM={footDrift:F6} " +
                    $"peakEdgeRatio={peak:F4} restoreDeg={residual:F6} directionOK={valid}");
                directionsValid &= valid;
            }
            Check(directionsValid, "Wrong or missing weighted displacement. See directionOK by idle phase.");
        }
    }
}
