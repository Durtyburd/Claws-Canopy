#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClawCanopy.Prototype
{
    /// <summary>Run from Tools in Edit Mode. All proxies and contacts live in disposable
    /// preview physics scenes. Measures the actual crew rig without spawning a network session.</summary>
    internal static class RigMotionAudit
    {
        [MenuItem("Tools/Claw Canopy/Audit rig motion")]
        internal static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var physics = scene.GetPhysicsScene();
                if (!physics.IsValid() || physics.Equals(Physics.defaultPhysicsScene))
                    throw new System.InvalidOperationException("Isolated physics required");
                var ground = Spawn(scene, "Player");
                ground.GetComponent<CharacterController>().enabled = false;
                ground.GetComponentInChildren<Animator>().enabled = false;
                ground.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var floor = ground.AddComponent<BoxCollider>();
                floor.size = new Vector3(60, 1, 60);
                floor.center = Vector3.down * .5f;
                CheckCrew(scene, physics);
                foreach (var target in new[] { "SmallTarget", "LargeTarget", "ParasaurolophusTarget", "TRexTarget",
                    "Resources/CompsognathusTarget", "Resources/PachycephalosaurusTarget" })
                    CheckTurn(scene, target);
                foreach (string name in new[] { "SmallTarget", "LargeTarget" })
                    foreach (var meal in new[] { Wildlife.Activity.Rest, Wildlife.Activity.Drink, Wildlife.Activity.Graze, Wildlife.Activity.Feed })
                        CheckDrop(scene, physics, name, meal);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        internal static GameObject CreateEmpty(string name, Transform parent)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Prototype/Player.prefab");
            foreach (var leaf in asset.GetComponentsInChildren<Transform>(true))
            {
                if (leaf.childCount != 0 || leaf.GetComponents<Component>().Length != 1) continue;
                var node = Object.Instantiate(leaf.gameObject, parent, false);
                node.name = name;
                node.layer = 0;
                node.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                node.transform.localScale = Vector3.one;
                node.SetActive(true);
                return node;
            }
            throw new System.InvalidOperationException("No empty transform for the preview rig.");
        }

        private static GameObject Spawn(Scene scene, string name)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Prototype/" + name + ".prefab");
            return (GameObject)PrefabUtility.InstantiatePrefab(asset, scene);
        }

        // Dispatch the prefab hull and hand physics the current skeleton directly.
        // Edit mode has no network session, cargo controller or gameplay callbacks.
        private static void CheckDrop(Scene scene, PhysicsScene physics, string name, Wildlife.Activity meal)
        {
            var actor = Spawn(scene, name);
            var animator = actor.GetComponentInChildren<Animator>();
            var pose = new WildlifeMealPose(animator, actor.transform);
            pose.Sample(meal, .95f);
            actor.GetComponent<CharacterController>().enabled = false;
            actor.GetComponent<PrototypeCorpseHull>().Activate();
            var hulls = actor.GetComponentsInChildren<Collider>();
            for (int i = 0; i < hulls.Length; i++)
                for (int j = 0; j < i; j++) Physics.IgnoreCollision(hulls[i], hulls[j]);
            var joints = actor.GetComponentsInChildren<ConfigurableJoint>();
            var jaw = System.Array.Find(actor.GetComponentsInChildren<Transform>(), t => t.name == "JawEnd_M");
            var start = jaw.position;
            animator.enabled = false;
            Physics.SyncTransforms();
            foreach (var body in actor.GetComponentsInChildren<Rigidbody>()) body.isKinematic = false;
            actor.GetComponent<Rigidbody>().AddTorque(actor.transform.forward * .7f, ForceMode.VelocityChange);
            float gap = 0, travel = 0;
            for (int step = 0; step < 75; step++)
            {
                physics.Simulate(.02f);
                if (step == 0) travel = Vector3.Distance(jaw.position, start);
                foreach (var j in joints)
                    gap = Mathf.Max(gap, Vector3.Distance(j.transform.TransformPoint(j.anchor),
                        j.connectedBody.transform.TransformPoint(j.connectedAnchor)));
            }
            Debug.Log($"RigAudit {name} {meal} first jaw displacement {travel:F4} max gap {gap:F4}");
            Object.DestroyImmediate(actor);
        }

        private static void CheckTurn(Scene scene, string name)
        {
            var actor = Spawn(scene, name);
            var animator = actor.GetComponentInChildren<Animator>();
            Transform Find(string key) => System.Array.Find(animator.GetComponentsInChildren<Transform>(), t => t.name == key);
            var head = Find("Head_M");
            var tail = Find("Tail1_M");
            var headBase = head.localRotation;
            var tailBase = tail.localRotation;
            var start = actor.transform.position;
            var rotation = actor.transform.rotation;
            var turn = new WildlifeTurnPose(animator, 350);
            float headMax = 0, tailMax = 0;
            for (int step = 1; step <= 120; step++)
            {
                float yaw = (350 + Mathf.Min(step, 60) * 2) % 360;
                turn.Sample(yaw, 1f / 60, 8, false);
                headMax = Mathf.Max(headMax, Quaternion.Angle(headBase, head.localRotation));
                tailMax = Mathf.Max(tailMax, Quaternion.Angle(tailBase, tail.localRotation));
            }
            turn.Sample(112, .016f, 8, true);
            bool clean = headBase == head.localRotation && tailBase == tail.localRotation &&
                actor.transform.position == start && actor.transform.rotation == rotation;
            Debug.Log($"RigAudit {name} head {headMax:F2} tail {tailMax:F2} release {clean}");
            Object.DestroyImmediate(actor);
        }

        private static void CheckCrew(Scene scene, PhysicsScene physics)
        {
            var actor = Spawn(scene, "Player");
            var fall = new CrewRagdoll(actor.GetComponent<PrototypePlayer>());
            int[] limbs = { 4, 6, 8, 10 };
            foreach (var direction in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
            {
                fall.ImpactVelocity = direction * 3;
                fall.Tick(false);
                var parts = actor.transform.Find("Crew death physics");
                var axes = new Vector3[11];
                foreach (int i in limbs)
                {
                    var upper = parts.GetChild(i - 1);
                    var axis = Vector3.Cross(upper.up, parts.GetChild(i).up).normalized;
                    var expected = actor.transform.right * (i < 7 ? -1 : 1);
                    if (Vector3.Dot(axis, expected) < 0) axis = -axis;
                    axes[i] = upper.InverseTransformDirection(axis);
                }
                float knee = 0, elbow = 0, error = 0, settledReverse = 0;
                for (int step = 0; step < 100; step++)
                {
                    physics.Simulate(.02f);
                    fall.Tick(false);
                    error = Mathf.Max(error, fall.MaxJointError);
                    foreach (int i in limbs)
                    {
                        var upper = parts.GetChild(i - 1);
                        var lower = parts.GetChild(i);
                        var axis = upper.TransformDirection(axes[i]);
                        float bend = Vector3.SignedAngle(upper.up, Vector3.ProjectOnPlane(lower.up, axis), axis);
                        if (step >= 90) settledReverse = Mathf.Max(settledReverse, -bend);
                        if (i < 7) elbow = Mathf.Max(elbow, -bend);
                        else knee = Mathf.Max(knee, -bend);
                    }
                }
                fall.Tick(true);
                bool reset = !fall.Active && fall.BodyCount == 11 && !parts.gameObject.activeSelf;
                Debug.Log($"RigAudit {direction} reverse knee {knee:F2} elbow {elbow:F2} last 200ms {settledReverse:F2} gap {error:F4} reset {reset}");
            }
            Object.DestroyImmediate(actor);
        }
    }
}
#endif
