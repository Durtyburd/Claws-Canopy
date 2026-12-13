using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Server-owned articulated corpse for the prototype's inspected package rigs. The original
    /// cargo Rigidbody remains the pelvis/haul anchor; authored child bodies articulate through joints.
    /// Configure with the editor rig builder. Living rigs are kinematic with disabled hull colliders.
    /// Small secured loads freeze their current pose; release restores physics. Remote peers receive
    /// local bone poses and never simulate a competing ragdoll. This is separate from player rescue.
    /// </summary>
    [RequireComponent(typeof(PrototypeCarcass), typeof(PrototypeHuntTarget))]
    public sealed class PrototypeCreatureRagdoll : NetworkBehaviour
    {
        [SerializeField] private Rigidbody[] articulatedBodies;
        [SerializeField] private Animator visualAnimator;
        private PrototypeCarcass _cargo;
        private PrototypeHuntTarget _target;
        private bool _active, _frozen;
        private float _nextPose;
        private Vector3[] _positions, _remotePositions;
        private Quaternion[] _rotations, _remoteRotations;
        private Vector3[] _teleportPositions;
        private Quaternion[] _teleportRotations;
        public bool IsActive => _active;
        public int ArticulatedBodyCount => articulatedBodies == null ? 0 : articulatedBodies.Length;
        private bool OwnsPhysics => NetworkServer.active || !NetworkClient.active;

        private void Awake()
        {
            _cargo = GetComponent<PrototypeCarcass>();
            _target = GetComponent<PrototypeHuntTarget>();
            AllocateBuffers();
            SetFrozen(true);
        }

        private void IgnoreSelfCollision()
        {
            // Adjacent and non-adjacent self contacts are excluded: joint constraints, not overlapping
            // anatomical capsules, hold this simplified skeleton together during winching.
            var colliders = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
                for (int j = i + 1; j < colliders.Length; j++)
                    Physics.IgnoreCollision(colliders[i], colliders[j], true);
        }

        /// <summary>Editor-only setup before network spawning. Arrays must have deterministic rig order.</summary>
        public void Configure(Rigidbody[] bodies, Animator animator)
        {
            articulatedBodies = bodies;
            visualAnimator = animator;
            AllocateBuffers();
        }

        private void AllocateBuffers()
        {
            _positions = new Vector3[ArticulatedBodyCount];
            _rotations = new Quaternion[ArticulatedBodyCount];
            _teleportPositions = new Vector3[ArticulatedBodyCount];
            _teleportRotations = new Quaternion[ArticulatedBodyCount];
            _remotePositions = null; _remoteRotations = null;
        }

        /// <summary>Call at the authoritative death transition after enabling the authored hull.</summary>
        public void Activate()
        {
            if (_active) return;
            _active = true;
            if (visualAnimator != null) visualAnimator.enabled = false;
            IgnoreSelfCollision();
            SetFrozen(!OwnsPhysics || (_cargo.IsSecured && !_cargo.IsLarge));
            if (OwnsPhysics && !_frozen)
                foreach (var body in articulatedBodies)
                    if (body != null) body.linearVelocity = _cargo.Body.linearVelocity;
        }

        /// <summary>Apply cargo transitions immediately, before another physics tick can stretch joints.</summary>
        public void RefreshTransportState()
        {
            if (_active) SetFrozen(!OwnsPhysics || (_cargo.IsSecured && !_cargo.IsLarge));
        }

        /// <summary>
        /// Authority-only coherent relocation for unloading and bounded validation setup. Moving only
        /// the root of a dynamic articulation leaves its limbs behind and creates explosive joint error.
        /// Preserves the current relative pose and clears momentum on every simulated body.
        /// </summary>
        public void Relocate(Vector3 position, Quaternion rotation)
        {
            if (!OwnsPhysics) return;
            Vector3 previousPosition = _cargo.Body.position;
            Quaternion delta = rotation * Quaternion.Inverse(_cargo.Body.rotation);
            for (int i = 0; i < articulatedBodies.Length; i++)
            {
                _teleportPositions[i] = position + delta * (articulatedBodies[i].position - previousPosition);
                _teleportRotations[i] = delta * articulatedBodies[i].rotation;
            }
            _cargo.Body.position = position; _cargo.Body.rotation = rotation;
            if (!_cargo.Body.isKinematic)
            { _cargo.Body.linearVelocity = Vector3.zero; _cargo.Body.angularVelocity = Vector3.zero; }
            for (int i = 0; i < articulatedBodies.Length; i++)
            {
                var body = articulatedBodies[i];
                body.position = _teleportPositions[i]; body.rotation = _teleportRotations[i];
                if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
            }
            Physics.SyncTransforms();
        }

        private void FixedUpdate()
        {
            if (!_active || !OwnsPhysics) return;
            SetFrozen(_cargo.IsSecured && !_cargo.IsLarge);
            if (!NetworkServer.active || Time.time < _nextPose) return;
            bool settled = _frozen || _cargo.Body.IsSleeping();
            if (settled && !_frozen)
                foreach (var body in articulatedBodies)
                    if (!body.IsSleeping()) { settled = false; break; }
            // Re-send occasional settled poses for late observers/packet loss, without streaming
            // the same frozen cargo skeleton ten times a second for the remainder of the night.
            _nextPose = Time.time + (settled ? 1f : 0.1f);
            for (int i = 0; i < articulatedBodies.Length; i++)
            {
                _positions[i] = articulatedBodies[i].transform.localPosition;
                _rotations[i] = articulatedBodies[i].transform.localRotation;
            }
            RpcBonePose(_positions, _rotations);
        }

        private void LateUpdate()
        {
            if (!_active && _target.IsDead) Activate();
            if (!_active || OwnsPhysics || _remotePositions == null) return;
            for (int i = 0; i < articulatedBodies.Length; i++)
            {
                articulatedBodies[i].transform.localPosition = _remotePositions[i];
                articulatedBodies[i].transform.localRotation = _remoteRotations[i];
            }
        }

        [ClientRpc(channel = Channels.Unreliable)]
        private void RpcBonePose(Vector3[] positions, Quaternion[] rotations)
        {
            if (isServer || positions == null || rotations == null ||
                positions.Length != ArticulatedBodyCount || rotations.Length != ArticulatedBodyCount) return;
            _remotePositions = positions;
            _remoteRotations = rotations;
        }

        private void SetFrozen(bool frozen)
        {
            if (_frozen == frozen && _active) return;
            _frozen = frozen;
            if (articulatedBodies == null) return;
            foreach (var body in articulatedBodies)
            {
                if (body == null) continue;
                if (frozen && !body.isKinematic)
                { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
                body.isKinematic = frozen;
            }
        }
    }
}
