using System.Collections.Generic;
using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Server-owned articulated corpse for the prototype's inspected package rigs. The original
    /// cargo Rigidbody remains the pelvis/haul anchor; authored child bodies articulate through joints.
    /// Configure with the editor rig builder. Living rigs are kinematic with disabled hull colliders.
    /// Small secured loads freeze their current pose until release. Remote peers replay
    /// a reliable parent pose and interpolated joint samples without simulating physics.
    /// </summary>
    [RequireComponent(typeof(PrototypeCarcass), typeof(PrototypeHuntTarget))]
    public sealed class PrototypeCreatureRagdoll : NetworkBehaviour
    {
        [SerializeField] private Rigidbody[] articulatedBodies;
        [SerializeField] private Animator visualAnimator;
        private PrototypeCarcass _cargo;
        private PrototypeHuntTarget _target;
        private bool _active, _frozen;
        private CarcassSkin _skin;
        private float _nextPose;
        private const float MovingInterval = .1f;
        private const int History = 5;
        private Vector3[] _positions;
        private uint[] _rotations;
        private Transform[] _links;
        private Pose[] _linkPose;
        private uint _generation;
        private bool _wasAttached, _wasSecured, _wasSettled;
        private PoseFrame[] _frames;
        private int _frameCount;
        private double _playbackTime;

        private sealed class PoseFrame
        {
            internal double time;
            internal readonly Pose[] bones;
            internal PoseFrame(int count) => bones = new Pose[count];
        }
        private Vector3[] _teleportPositions;
        private Quaternion[] _teleportRotations;
        public bool IsActive => _active;
        public int ArticulatedBodyCount => articulatedBodies == null ? 0 : articulatedBodies.Length;
        private bool OwnsPhysics => NetworkServer.active || !NetworkClient.active;

        private void OnDestroy() => _skin?.Dispose();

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
            _rotations = new uint[ArticulatedBodyCount];
            _teleportPositions = new Vector3[ArticulatedBodyCount];
            _teleportRotations = new Quaternion[ArticulatedBodyCount];
            _links = null;
            _frames = null;
            _frameCount = 0;
        }

        /// <summary>Call at the authoritative death transition after enabling the authored hull.</summary>
        public void Activate()
        {
            if (_active) return;
            _active = true;
            FindLinks();
            _skin = new CarcassSkin(transform,OwnsPhysics ? null : _links,articulatedBodies,_cargo.BodyLengthMetres);
            if (visualAnimator != null) visualAnimator.enabled = false;
            IgnoreSelfCollision();
            SetFrozen(!OwnsPhysics || (_cargo.IsSecured && !_cargo.IsLarge));
            if (OwnsPhysics && !_frozen)
                foreach (var body in articulatedBodies)
                    if (body != null) body.linearVelocity = _cargo.Body.linearVelocity;
            RefreshPose();
        }

        /// <summary>Apply cargo transitions immediately, before another physics tick can stretch joints.</summary>
        public void RefreshTransportState()
        {
            if (!_active) return;
            SetFrozen(!OwnsPhysics || (_cargo.IsSecured && !_cargo.IsLarge));
            RefreshPose();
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
            RefreshPose();
        }

        // A body's immediate parent is often an animated link (Root_M, Chest_M,
        // intermediate tail bones). Its death pose differs between peers. Walk
        // the serialized body order, never scene order, and omit the network root.
        private void FindLinks()
        {
            if (_links != null) return;
            var links = new List<Transform>();
            foreach (var body in articulatedBodies)
            {
                for (var parent = body.transform.parent; parent && parent != transform; parent = parent.parent)
                {
                    if (links.Contains(parent)) continue;
                    bool driven = false;
                    foreach (var part in articulatedBodies)
                        if (part.transform == parent) { driven = true; break; }
                    if (!driven) links.Add(parent);
                }
            }
            _links = links.ToArray();
        }

        // Mirror sends the current baseline on spawn (including late observers)
        // and reliably coalesces dirty transitions. Older motion cannot cross one.
        private void RefreshPose()
        {
            if (!_active || !isServer || !NetworkServer.active) return;
            _wasAttached = _cargo.IsAttached;
            _wasSecured = _cargo.IsSecured;
            _generation++;
            _nextPose = 0;
            SetDirty();
        }

        public override void OnSerialize(NetworkWriter writer, bool initialState)
        {
            base.OnSerialize(writer, initialState);
            writer.WriteBool(_active);
            if (!_active) return;
            FindLinks();
            writer.WriteUInt(_generation);
            writer.WriteDouble(NetworkTime.localTime);
            writer.WriteInt(_links.Length);
            writer.WriteInt(ArticulatedBodyCount);
            // Keep infrequent parent rotations exact. Small angular errors here
            // accumulate over the full length of the neck and tail.
            foreach (var link in _links)
            {
                writer.WriteVector3(link.localPosition);
                writer.WriteQuaternion(link.localRotation);
            }
            foreach (var body in articulatedBodies)
            {
                writer.WriteVector3(body.transform.localPosition);
                writer.WriteUInt(Compression.CompressQuaternion(body.transform.localRotation));
            }
        }

        public override void OnDeserialize(NetworkReader reader, bool initialState)
        {
            base.OnDeserialize(reader, initialState);
            if (!reader.ReadBool())
            {
                _frameCount = 0;
                return;
            }
            FindLinks();
            uint generation = reader.ReadUInt();
            double time = reader.ReadDouble();
            int links = reader.ReadInt();
            int bones = reader.ReadInt();
            if (links != _links.Length || bones != ArticulatedBodyCount)
                throw new System.InvalidOperationException("Carcass rig mismatch between server and client");

            if (_frames == null)
            {
                _linkPose = new Pose[links];
                _frames = new PoseFrame[History];
                for (int i = 0; i < History; i++) _frames[i] = new PoseFrame(bones);
            }
            _generation = generation;
            _frameCount = 1;
            _playbackTime = time;
            _frames[0].time = time;
            for (int i = 0; i < links; i++)
                _linkPose[i] = new Pose(reader.ReadVector3(), reader.ReadQuaternion());
            for (int i = 0; i < bones; i++)
                _frames[0].bones[i] = new Pose(reader.ReadVector3(), Compression.DecompressQuaternion(reader.ReadUInt()));
        }

        private void FixedUpdate()
        {
            if (!_active || !OwnsPhysics) return;
            SetFrozen(_cargo.IsSecured && !_cargo.IsLarge);
            if (!isServer || !NetworkServer.active) return;
            if (_cargo.IsAttached != _wasAttached || _cargo.IsSecured != _wasSecured)
                RefreshPose();

            bool settled = _frozen || _cargo.Body.IsSleeping();
            if (settled && !_frozen)
                foreach (var body in articulatedBodies)
                    if (!body.IsSleeping()) { settled = false; break; }
            // Do not inherit the one-second resend delay on wake or miss the last
            // sample before sleep. No changing skeleton data is sent per render tick.
            if (settled == _wasSettled && Time.time < _nextPose) return;
            _wasSettled = settled;
            _nextPose = Time.time + (settled ? 1f : MovingInterval);
            for (int i = 0; i < articulatedBodies.Length; i++)
            {
                _positions[i] = articulatedBodies[i].transform.localPosition;
                _rotations[i] = Compression.CompressQuaternion(articulatedBodies[i].transform.localRotation);
            }
            RpcBonePose(_generation, NetworkTime.localTime, _positions, _rotations);
        }

        [ClientRpc(channel = Channels.Unreliable)]
        private void RpcBonePose(uint generation, double time, Vector3[] positions, uint[] rotations)
        {
            // Packets can arrive before their reliable baseline or out of order.
            if (isServer || _frameCount == 0 || generation != _generation ||
                time <= _frames[_frameCount - 1].time || positions == null || rotations == null ||
                positions.Length != ArticulatedBodyCount || rotations.Length != ArticulatedBodyCount) return;
            if (_frameCount == History)
            {
                var oldest = _frames[0];
                for (int i = 1; i < History; i++) _frames[i - 1] = _frames[i];
                _frames[--_frameCount] = oldest;
            }
            var frame = _frames[_frameCount++];
            frame.time = time;
            for (int i = 0; i < positions.Length; i++)
                frame.bones[i] = new Pose(positions[i], Compression.DecompressQuaternion(rotations[i]));
        }

        private void LateUpdate()
        {
            if (!_active && _target.IsDead) Activate();
            if (!_active) return;
            if (!OwnsPhysics && _frameCount>0) SampleRemote();
            _skin?.Follow();
        }

        private void SampleRemote()
        {

            // Follow Mirror's interpolated server clock. Only add the shortfall
            // when its root buffer is smaller than one articulated sample.
            double delayed = NetworkTime.time - System.Math.Max(0, MovingInterval - NetworkClient.bufferTime);
            // Changes to the network jitter buffer must not rewind a joint.
            double at = _playbackTime = System.Math.Max(_playbackTime, delayed);
            int right = 0;
            while (right < _frameCount - 1 && _frames[right].time < at) right++;
            var a = _frames[Mathf.Max(0, right - 1)];
            var b = _frames[right];
            // Hold the newest known pose outside the buffer. Never extrapolate
            // through the bed or smear a wake over a long sleeping interval.
            double duration = b.time - a.time;
            float blend = duration <= 0 ? 1f :
                Mathf.Clamp01(1f - (float)((b.time - at) / System.Math.Min(duration, MovingInterval * 2)));
            for (int i = 0; i < _links.Length; i++)
                _links[i].SetLocalPositionAndRotation(_linkPose[i].position, _linkPose[i].rotation);
            for (int i = 0; i < articulatedBodies.Length; i++)
            {
                var from = a.bones[i];
                var to = b.bones[i];
                articulatedBodies[i].transform.SetLocalPositionAndRotation(
                    Vector3.Lerp(from.position, to.position, blend),
                    Quaternion.Slerp(from.rotation, to.rotation, blend));
            }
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
