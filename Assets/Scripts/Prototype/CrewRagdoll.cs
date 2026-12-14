using System.Collections.Generic;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Per-player death presentation for the generic SoldierModel rig. PrototypePlayer calls Tick
    /// after animation on every peer. Replicated life state starts local simulation. Bone poses
    /// are visual only and must never determine a rescue location or move the network root.
    /// </summary>
    internal sealed class CrewRagdoll
    {
        // The imported rig uses scaled parents. Simulate sibling proxies in metres instead of
        // adding nested rigidbodies to animated bones. Order matters when posing the hierarchy.
        private static readonly (string bone, string end, int parent, float radius, float mass, float swing)[] Layout =
        {
            ("Hips", "Chest", -1, .145f, 15, 0),
            ("Chest", "Neck", 0, .155f, 18, 30),
            ("Head", null, 1, .125f, 5, 35),
            ("Left_UpperArm", "Left_LowerArm", 1, .065f, 3, 80),
            ("Left_LowerArm", "Left_Hand", 3, .055f, 2, 55),
            ("Right_UpperArm", "Right_LowerArm", 1, .065f, 3, 80),
            ("Right_LowerArm", "Right_Hand", 5, .055f, 2, 55),
            ("Left_UpperLeg", "Left_LowerLeg", 0, .095f, 8, 60),
            ("Left_LowerLeg", "Left_Foot", 7, .075f, 5, 48),
            ("Right_UpperLeg", "Right_LowerLeg", 0, .095f, 8, 60),
            ("Right_LowerLeg", "Right_Foot", 9, .075f, 5, 48)
        };

        private static readonly int[] FlexionIndices = { 4, 6, 8, 10 };

        private sealed class Segment
        {
            internal Transform Bone, End;
            internal Rigidbody Body;
            internal CapsuleCollider Hull;
            internal CharacterJoint Joint;
            internal Quaternion BoneOffset, OriginalRotation;
            internal Vector3 OriginalPosition;
        }

        private readonly PrototypePlayer _owner;
        private readonly Animator _animator;
        private readonly SkinnedMeshRenderer[] _skins;
        private readonly bool[] _visible, _updateOffscreen;
        private readonly Segment[] _parts;
        private GameObject _root;
        private bool _wasAnimated;
        private bool _controllerWasEnabled;
        private readonly CharacterController _controller;

        internal int BodyCount => _root ? _parts.Length : 0;
        internal bool Active { get; private set; }
        internal Vector3 ImpactVelocity { private get; set; }
        internal Vector3 PelvisPosition => Active ? _parts[0].Body.position : _owner.transform.position;

        /// <summary>Largest joint separation in metres, for the host physics probe.</summary>
        internal float MaxJointError
        {
            get
            {
                float error = 0;
                if (Active)
                    for (int i = 1; i < _parts.Length; ++i)
                    {
                        CharacterJoint joint = _parts[i].Joint;
                        error = Mathf.Max(error, Vector3.Distance(joint.transform.position,
                            joint.connectedBody.transform.TransformPoint(joint.connectedAnchor)));
                    }
                return error;
            }
        }

        internal CrewRagdoll(PrototypePlayer owner)
        {
            _owner = owner;
            _controller = owner.GetComponent<CharacterController>();
            var visual = owner.GetComponentInChildren<PrototypeCrewVisual>(true);
            if (!visual) return; // Legacy yard fixtures may only have a capsule.
            _animator = visual.GetComponentInChildren<Animator>(true);
            if (!_animator) return;
            var bones = new Dictionary<string, Transform>();
            foreach (var node in _animator.GetComponentsInChildren<Transform>(true))
                bones[node.name] = node;
            var parts = new Segment[Layout.Length];
            for (int i = 0; i < Layout.Length; ++i)
            {
                var link = Layout[i];
                var part = parts[i] = new Segment();
                if (!bones.TryGetValue(link.bone, out part.Bone) ||
                    (link.end != null && !bones.TryGetValue(link.end, out part.End)))
                {
                    Debug.LogWarning("Incomplete crew ragdoll chain at " + link.bone, owner);
                    return;
                }
            }
            _parts = parts;
            _skins = visual.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            _visible = new bool[_skins.Length];
            _updateOffscreen = new bool[_skins.Length];
        }

        private static GameObject CreateProxy(string name, Transform parent)
        {
#if UNITY_EDITOR
            // Construct preview objects directly under the preview owner. Creating a loose
            // object first can mark the developer's open scene as modified.
            if (!Application.isPlaying) return RigMotionAudit.CreateEmpty(name, parent);
#endif
            var proxy = new GameObject(name);
            proxy.transform.SetParent(parent, false);
            return proxy;
        }

        private void BuildProxies()
        {
            _root = CreateProxy("Crew death physics", _owner.transform);
            for (int i = 0; i < Layout.Length; ++i)
            {
                var part = _parts[i];
                var link = Layout[i];
                var proxy = CreateProxy(link.bone + " proxy", _root.transform);
                part.Hull = proxy.AddComponent<CapsuleCollider>();
                part.Hull.enabled = false;
                part.Body = proxy.AddComponent<Rigidbody>();
                part.Body.isKinematic = true;
                part.Body.mass = link.mass;
                part.Body.solverIterations = 12;
                part.Body.solverVelocityIterations = 4;
                part.Body.maxDepenetrationVelocity = 2;
                part.Body.angularDamping = 1.5f;
                if (link.parent < 0) continue;
                var joint = part.Joint = proxy.AddComponent<CharacterJoint>();
                joint.autoConfigureConnectedAnchor = false;
                joint.anchor = Vector3.zero;
                joint.connectedBody = _parts[link.parent].Body;
                joint.enableProjection = true;
                joint.projectionDistance = .035f;
                joint.projectionAngle = 12;
                joint.enablePreprocessing = false;
                joint.axis = Vector3.up;
                joint.swingAxis = Vector3.right;
                joint.lowTwistLimit = new SoftJointLimit { limit = -20 };
                joint.highTwistLimit = new SoftJointLimit { limit = 20 };
                joint.swing1Limit = new SoftJointLimit { limit = link.swing };
                joint.swing2Limit = new SoftJointLimit { limit = i == 4 || i == 6 || i == 8 || i == 10 ? 12 : link.swing };
            }
        }

        // CharacterJoint's first axis supports asymmetric limits. Align that axis to
        // the limb's current bend plane and subtract existing flexion from its range.
        // Both arms flex toward the front and both shins fold toward the back.
        private void SetFlexion(int index)
        {
            var part = _parts[index];
            var joint = part.Joint;
            var upper = joint.connectedBody.transform.up;
            var lower = part.Body.transform.up;
            bool elbow = index == 4 || index == 6;
            Vector3 expected = _owner.transform.right * (elbow ? -1 : 1);
            Vector3 axis = Vector3.Cross(upper, lower);
            if (axis.sqrMagnitude < .0025f)
                axis = Vector3.ProjectOnPlane(expected, lower);
            if (axis.sqrMagnitude < .0001f) axis = part.Body.transform.right;
            axis.Normalize();
            if (Vector3.Dot(axis, expected) < 0) axis = -axis;
            float bend = Mathf.Clamp(Vector3.SignedAngle(upper, lower, axis), 0, elbow ? 115 : 105);
            // CharacterJoint measures parent relative to child. Reverse the anatomical axis
            // so positive twist permits flexion instead of allowing hyperextension.
            joint.axis = part.Body.transform.InverseTransformDirection(-axis);
            joint.swingAxis = Vector3.up;
            // Keep fast ground contacts from folding the light distal segment through
            // its stop. Extra solver work is restricted to four links during a fall.
            part.Body.solverIterations = 24;
            part.Body.solverVelocityIterations = 8;
            joint.projectionAngle = 4;
            joint.projectionDistance = .015f;
            joint.lowTwistLimit = new SoftJointLimit { limit = -bend };
            joint.highTwistLimit = new SoftJointLimit { limit = (elbow ? 125 : 115) - bend };
            joint.swing1Limit = new SoftJointLimit { limit = 6 };
            joint.swing2Limit = new SoftJointLimit { limit = 5 };
        }

        /// <summary>Use the last animated frame as the initial pose, including bent limbs.</summary>
        private void Begin()
        {
            if (!_root) BuildProxies();
            _wasAnimated = _animator.enabled;
            _animator.enabled = false;
            _controllerWasEnabled = _controller && _controller.enabled;
            if (_controllerWasEnabled) _controller.enabled = false;
            for (int i = 0; i < _skins.Length; ++i)
            {
                _visible[i] = _skins[i].enabled;
                _updateOffscreen[i] = _skins[i].updateWhenOffscreen;
                _skins[i].updateWhenOffscreen = true;
            }

            _root.SetActive(true);
            for (int i = 0; i < Layout.Length; ++i)
            {
                var part = _parts[i];
                var bone = part.Bone;
                part.OriginalPosition = bone.localPosition;
                part.OriginalRotation = bone.localRotation;
                var span = part.End ? part.End.position - bone.position : Vector3.up * .12f;
                var rotation = Quaternion.FromToRotation(Vector3.up, span.normalized);
                part.BoneOffset = Quaternion.Inverse(rotation) * bone.rotation;
                part.Body.transform.SetPositionAndRotation(bone.position, rotation);
                part.Hull.radius = Layout[i].radius;
                part.Hull.height = Mathf.Max(2 * part.Hull.radius, span.magnitude + part.Hull.radius);
                part.Hull.center = Vector3.up * (.5f * span.magnitude);
                part.Hull.enabled = true;
                for (int k = 0; k < i; ++k)
                    Physics.IgnoreCollision(part.Hull, _parts[k].Hull);
            }
            Physics.SyncTransforms();
            // Reconnect after pose placement so the angular rest frames reflect this death.
            foreach (int index in FlexionIndices) SetFlexion(index);
            var velocity = Vector3.ClampMagnitude(ImpactVelocity, 10f);
            foreach (var part in _parts)
            {
                if (part.Joint)
                {
                    var parent = part.Joint.connectedBody;
                    part.Joint.connectedBody = null;
                    part.Joint.connectedBody = parent;
                    part.Joint.connectedAnchor = parent.transform.InverseTransformPoint(part.Body.position);
                }
                part.Body.isKinematic = false;
                part.Body.linearVelocity = velocity;
                part.Body.angularVelocity = Vector3.zero;
            }
            // A small offset to balance also collapses a perfectly upright idle pose.
            _parts[1].Body.AddForce(-_owner.transform.forward * .6f, ForceMode.VelocityChange);
            Active = true;
        }

        private bool _carried;

        private void Restore()
        {
            _carried=false;
            foreach (var part in _parts)
            {
                part.Body.isKinematic = true;
                part.Hull.enabled = false;
                part.Bone.SetLocalPositionAndRotation(part.OriginalPosition, part.OriginalRotation);
            }
            _root.SetActive(false);
            for (int i = 0; i < _skins.Length; ++i)
            {
                _skins[i].enabled = _visible[i];
                _skins[i].updateWhenOffscreen = _updateOffscreen[i];
            }
            _animator.enabled = _wasAnimated;
            if (_controllerWasEnabled && !_owner.Seated) _controller.enabled = true;
            ImpactVelocity = Vector3.zero;
            Active = false;
        }

        /// <summary>Call every LateUpdate after replicated health changes, including revivals.</summary>
        internal void Tick(bool alive)
        {
            if (_parts == null) return;
            if (alive)
            {
                if (Active) Restore();
                return;
            }
            if (!Active) Begin();
            // Translate the complete fallen pose together, including the release frame.
            var carrier = _owner.CrewCarrier;
            if (carrier || _carried)
            {
                Vector3 anchor = carrier
                    ? carrier.transform.position - carrier.transform.forward*.55f + Vector3.up*1.15f
                    : _owner.transform.position + Vector3.up*.65f;
                Vector3 delta = anchor - PelvisPosition;
                foreach (var part in _parts)
                {
                    part.Body.isKinematic = true;
                    part.Hull.enabled = false;
                    part.Body.position += delta;
                }
                if (!carrier)
                    foreach (var part in _parts)
                    {
                        part.Hull.enabled = true;
                        part.Body.isKinematic = false;
                    }
                _carried = carrier != null;
            }
            Vector3 eye = _owner.transform.position + Vector3.up * _owner.EyeHeight;
            // Preview physics has no spawned Mirror identity or local camera.
            bool localView = Application.isPlaying && _owner.isLocalPlayer;
            bool nearEye = false;
            foreach (var part in _parts)
            {
                part.Bone.SetPositionAndRotation(part.Body.position, part.Body.rotation * part.BoneOffset);
                if (localView && (part.Hull.bounds.ClosestPoint(eye) - eye).sqrMagnitude < .09f)
                    nearEye = true;
            }
            if (localView)
                foreach (var skin in _skins) skin.enabled = !nearEye;
        }
    }
}
