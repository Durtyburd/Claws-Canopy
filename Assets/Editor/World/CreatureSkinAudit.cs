using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Edit-mode only. Bake real creature prefabs in disposable preview scenes with independent
    /// physics. Identify stretched edges by triangle ordinal and source vertex IDs. Never save
    /// a scene, mesh or material. Ratios are diagnostic, not automatic acceptance thresholds.
    /// </summary>
    internal static class CreatureSkinAudit
    {
        [MenuItem("Tools/Claw Canopy/Audit creature skins")]
        internal static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ||
                BuildPipeline.isBuildingPlayer) return;
            foreach (string target in new[] { "LargeTarget", "ParasaurolophusTarget", "SmallTarget",
                "TRexTarget", "Resources/CompsognathusTarget", "Resources/PachycephalosaurusTarget" })
            {
                var scene = EditorSceneManager.NewPreviewScene();
                var baked = new Mesh();
                try { Inspect(scene, target, baked); }
                catch (Exception error) { Debug.LogError($"SkinAudit {target} {error}"); }
                finally
                {
                    Object.DestroyImmediate(baked);
                    EditorSceneManager.ClosePreviewScene(scene);
                }
            }
        }

        private static GameObject Spawn(Scene scene, string name)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Prototype/" + name + ".prefab");
            return (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        }

        private static void Inspect(Scene scene, string name, Mesh baked)
        {
            var physics = scene.GetPhysicsScene();
            if (!physics.IsValid() || physics.Equals(Physics.defaultPhysicsScene))
                throw new InvalidOperationException("Missing isolated physics");

            var actor = Spawn(scene, name);
            var animator = actor.GetComponentInChildren<Animator>();
            var skin = Array.Find(actor.GetComponentsInChildren<SkinnedMeshRenderer>(true),
                r => r.enabled && r.gameObject.activeInHierarchy && r.sharedMesh &&
                     AssetDatabase.GetAssetPath(r.sharedMesh).StartsWith("Assets/Art/CreatureVisuals/", StringComparison.Ordinal));
            if (!skin) throw new InvalidOperationException("Missing active derivative skin");
            var mat = skin.sharedMaterial;
            var texture = mat.HasProperty("baseColorTexture") ? mat.GetTexture("baseColorTexture") :
                mat.HasProperty("_BaseMap") ? mat.GetTexture("_BaseMap") : mat.mainTexture;
            Debug.Log($"SkinAudit {name} {skin.sharedMesh.name} shader={mat.shader.name} supported={mat.shader.isSupported} " +
                $"albedo={(texture ? texture.name + " " + texture.width + "x" + texture.height : "MISSING")}");

            var clips = animator.runtimeAnimatorController.animationClips;
            var idle = Array.Find(clips, c => c.name.Contains("Idle"));
            var stats = new Stretch(skin, baked);
            foreach (var clip in clips)
            {
                if (!(clip.name.Contains("Run") || clip.name.Contains("Walk") || clip == idle)) continue;
                for (int i = 0; i < 8; i++)
                {
                    clip.SampleAnimation(animator.gameObject, clip.length * i / 8f);
                    stats.Sample(clip.name + "/" + i);
                }
            }
            stats.Report(name, "locomotion");
            idle.SampleAnimation(animator.gameObject, 0);
            animator.enabled = false;
            actor.GetComponent<CharacterController>().enabled = false;
            actor.GetComponent<ClawCanopy.Prototype.PrototypeCorpseHull>().Activate();
            var hulls = actor.GetComponentsInChildren<Collider>();
            for (int i = 0; i < hulls.Length; i++)
                for (int j = 0; j < i; j++) Physics.IgnoreCollision(hulls[i], hulls[j]);

            // A prefab shell creates the floor directly in the preview instead of temporarily
            // adding a new root to the developer's open scene.
            var floor = Spawn(scene, "Player");
            foreach (var c in floor.GetComponentsInChildren<Collider>()) c.enabled = false;
            floor.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var box = floor.AddComponent<BoxCollider>();
            box.size = new Vector3(100, 1, 100);
            box.center = Vector3.down * .5f;
            Physics.SyncTransforms();
            foreach (var body in actor.GetComponentsInChildren<Rigidbody>()) body.isKinematic = false;
            actor.GetComponent<Rigidbody>().AddTorque(actor.transform.forward * .7f, ForceMode.VelocityChange);
            stats = new Stretch(skin, baked);
            for (int step = 1; step <= 100; step++)
            {
                physics.Simulate(.02f);
                if (step % 4 == 0 || step == 1) stats.Sample("step" + step);
            }
            stats.Report(name, "fall");
        }

        private sealed class Stretch
        {
            private readonly SkinnedMeshRenderer _skin;
            private readonly Mesh _bake;
            private readonly Vector3[] _rest;
            private readonly int[] _triangles;
            private readonly float[] _worst;
            private readonly string[] _pose;
            private readonly int[] _edge;

            internal Stretch(SkinnedMeshRenderer skin, Mesh bake)
            {
                _skin = skin;
                _bake = bake;
                _rest = skin.sharedMesh.vertices;
                _triangles = skin.sharedMesh.triangles;
                _worst = new float[_triangles.Length / 3];
                _pose = new string[_worst.Length];
                _edge = new int[_worst.Length];
            }

            internal void Sample(string label)
            {
                _skin.BakeMesh(_bake, false);
                var v = _bake.vertices;
                for (int t = 0; t < _worst.Length; t++)
                for (int e = 0; e < 3; e++)
                {
                    int a = _triangles[t * 3 + e], b = _triangles[t * 3 + (e + 1) % 3];
                    float rest = Vector3.Distance(_rest[a], _rest[b]);
                    if (rest < .001f) continue;
                    float ratio = Vector3.Distance(v[a], v[b]) / rest;
                    if (!float.IsFinite(ratio)) throw new InvalidOperationException("Nonfinite posed vertex");
                    if (ratio <= _worst[t]) continue;
                    _worst[t] = ratio;
                    _pose[t] = label;
                    _edge[t] = e;
                }
            }

            internal void Report(string name, string phase)
            {
                int count = 0;
                var ids = new List<int>();
                for (int i = 0; i < _worst.Length; i++)
                {
                    ids.Add(i);
                    if (_worst[i] > 3) count++;
                }
                ids.Sort((a,b) => _worst[b].CompareTo(_worst[a]));
                var weights = _skin.sharedMesh.boneWeights;
                var bones = _skin.bones;
                string Chain(int v)
                {
                    var bone = bones[weights[v].boneIndex0];
                    var body = bone.GetComponentInParent<Rigidbody>();
                    return bone.name + "/" + (body ? body.name : "none");
                }
                var used = new HashSet<string>();
                string text = $"SkinAudit {name} {phase} >3x={count}/{_worst.Length}";
                foreach (int t in ids)
                {
                    int a = _triangles[3*t + _edge[t]], b = _triangles[3*t + (_edge[t]+1)%3];
                    if (!used.Add(Math.Min(a,b) + "-" + Math.Max(a,b))) continue;
                    text += $" | t{t} {_pose[t]} {_worst[t]:F1}x {a}:{Chain(a)} to {b}:{Chain(b)}";
                    if (used.Count >= 3) break;
                }
                Debug.Log(text);
            }
        }
    }
}
