using System.Collections.Generic;
using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Host-owned recovery winch. Hook one nearby carcass, reel while stationary, then secure
    /// up to three small loads OR one large tow. Configure on the truck; callers validate player ownership.
    /// Uses bounded pulling forces and constrained small cargo instead of a full rope simulation.
    /// </summary>
    [RequireComponent(typeof(PrototypeTruck))]
    public sealed class PrototypeWinch : NetworkBehaviour
    {
        [Header("Recovery")]
        [SerializeField] private float hookReach = 4f;
        [SerializeField] private float cableRange = 30f;
        [SerializeField] private float secureRange = 3.5f;
        [SerializeField] private float pullAcceleration = 12f;
        [SerializeField] private float maxPullSpeed = 4f;
        [SerializeField] private int smallCapacity = 3;
        [SyncVar] private uint _targetNetId;
        [SyncVar] private string _status = "Hook ready";
        [SyncVar] private int _securedCount;
        [SyncVar] private bool _largeTow;
        [SyncVar] private bool _motionBlocked;
        // Identify the observed hook/bed state even if the same body is hooked
        // again or two changes collapse into one Mirror update.
        [SyncVar] private ulong _operationRevision;
        internal ulong OperationRevision => _operationRevision;
        internal bool HasHookTargetId => _targetNetId != 0;
        internal enum Intent : byte { HandOnly, Secure, Unhook, Unload }

        private PrototypeTruck _truck;
        private PrototypeCarcass _target;
        private bool _reeling;
        private float _lastReelRequest;
        private LineRenderer _cable;
        private Material _cableMaterial;
        private readonly List<PrototypeCarcass> _cargo = new List<PrototypeCarcass>();
        private readonly Dictionary<PrototypeCarcass, Quaternion> _cargoRotations = new Dictionary<PrototypeCarcass, Quaternion>();
        private readonly RaycastHit[] _hits = new RaycastHit[24];

        public PrototypeCarcass Target
        {
            get
            {
                if (CanSimulate) return _target;
                return _targetNetId != 0 && NetworkClient.spawned.TryGetValue(_targetNetId, out NetworkIdentity id)
                    ? id.GetComponent<PrototypeCarcass>() : null;
            }
        }
        public string Status => _status;
        public int SecuredCount => _securedCount;
        public bool MotionBlocked => _motionBlocked;
        private bool CanSimulate => NetworkServer.active || !NetworkClient.active;
        private uint ClaimId => netId != 0 ? netId : unchecked((uint)GetInstanceID()) | 0x80000000u;

        private void Awake()
        {
            _truck = GetComponent<PrototypeTruck>();
            // One lightweight line per winch. Source art stays independent of hook mechanics.
            var cableObject = new GameObject("Winch cable");
            cableObject.transform.SetParent(transform, false);
            _cable = cableObject.AddComponent<LineRenderer>();
            _cable.positionCount = 2;
            _cable.startWidth = _cable.endWidth = 0.035f;
            _cable.useWorldSpace = true;
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            if (shader != null)
            {
                _cableMaterial = new Material(shader);
                _cableMaterial.color = new Color(0.95f, 0.7f, 0.18f);
                _cable.sharedMaterial = _cableMaterial;
            }
            _cable.enabled = false;
        }

        /// <summary>Claim a body within player reach, cable range and physical hook visibility.</summary>
        public bool TryAttach(PrototypeCarcass body, Transform actor, uint handClaim = 0)
        {
            if (!CanSimulate || body == null || actor == null || _target != null) return false;
            PruneCargo();
            if (body.IsDelivered || body.IsSecured || body.Body == null) return false;
            if (handClaim == 0 ? body.IsAttached : !body.IsClaimedBy(handClaim)) return false;
            if (_truck.Body.linearVelocity.sqrMagnitude > 1f) { _status = "Stop the truck to hook"; return false; }
            if (Vector3.Distance(actor.position, body.Body.worldCenterOfMass) > hookReach) { _status = "Move closer to the body"; return false; }
            if (Vector3.Distance(_truck.WinchPoint.position, body.Body.worldCenterOfMass) > cableRange) { _status = "Body beyond cable range"; return false; }
            if (!HasCargoRoom(body)) { _status = "Cargo full: small loads OR one large"; return false; }
            if (!HasClearHookPath(body, actor)) { _status = "Hook path obstructed"; return false; }
            if (handClaim == 0 ? !body.TryClaim(ClaimId) : !body.TryTransferClaim(handClaim, ClaimId)) return false;
            _target = body;
            _targetNetId = body.netId;
            AdvanceRevision();
            _reeling = false;
            _status = "Hooked: reel body toward truck";
            return true;
        }

        /// <summary>Refresh each input tick while held. Reeling times out if the requesting player disappears.</summary>
        public void Reel(bool active)
        {
            if (!CanSimulate) return;
            _reeling = active;
            _lastReelRequest = Time.time;
        }

        // Capture the release mode on the observing peer. A hook that has not
        // spawned locally must never be mistaken for permission to unload.
        internal Intent ObservedIntent(bool secure)
        {
            if (secure) return Intent.Secure;
            if (_targetNetId != 0) return Target ? Intent.Unhook : Intent.HandOnly;
            return _securedCount > 0 ? Intent.Unload : Intent.HandOnly;
        }

        /// <summary>After the player validates the truck and distance, accept only
        /// the operation it observed. Pruning can itself invalidate that request.</summary>
        internal bool TryOperate(byte intent, ulong expectedRevision)
        {
            if (!CanSimulate || netId == 0 || expectedRevision == 0) return false;
            PruneCargo();
            if (_targetNetId != 0 && (!_target || _target.IsDelivered)) ClearTarget();
            if (expectedRevision != _operationRevision) return false;

            if (intent == (byte)Intent.Unload)
            {
                if (_target || _targetNetId != 0 || _cargo.Count == 0) return false;
                var top = _cargo[_cargo.Count - 1];
                if (!top.IsSecured || !top.IsClaimedBy(ClaimId)) return false;
                Release();
                return true;
            }
            if (!_target || _target.netId != _targetNetId || _target.IsSecured ||
                !_target.IsClaimedBy(ClaimId)) return false;
            if (intent == (byte)Intent.Secure) return TrySecure();
            if (intent != (byte)Intent.Unhook) return false;
            Release();
            return true;
        }

        public bool TrySecure()
        {
            if (!CanSimulate || _target == null || _target.IsDelivered) return false;
            PruneCargo();
            if (!HasCargoRoom(_target)) return false;
            if (_truck.Body.linearVelocity.sqrMagnitude > 1f) { _status = "Stop the truck to secure"; return false; }
            if (Vector3.Distance(_truck.WinchPoint.position, _target.Body.worldCenterOfMass) > secureRange)
            { _status = "Reel the body closer first"; return false; }
            PrototypeCarcass body = _target;
            body.SetSecured(true);
            // Large cargo remains dynamic and is pulled from behind; small cargo is constrained on the bed.
            body.Body.isKinematic = !body.IsLarge;
            if (!body.Body.isKinematic)
            {
                body.Body.linearVelocity = Vector3.zero;
                body.Body.angularVelocity = Vector3.zero;
            }
            SetTruckCollisions(body, false);
            _cargo.Add(body);
            _cargoRotations[body] = Quaternion.Inverse(_truck.transform.rotation) * body.Body.rotation;
            PublishCargo();
            ClearTarget();
            _status = body.IsLarge ? "Large tow secured" : $"Small cargo secured ({_cargo.Count}/{smallCapacity})";
            return true;
        }

        /// <summary>Release an active hook; otherwise unload the most recently secured body beside the truck.</summary>
        public void Release()
        {
            if (!CanSimulate) return;
            if (_target != null)
            {
                if (!_target.IsDelivered) _target.ReleaseClaim();
                ClearTarget();
                _status = "Hook released";
                return;
            }
            PruneCargo();
            if (_cargo.Count == 0) { _status = "Hook ready"; return; }
            PrototypeCarcass body = _cargo[_cargo.Count - 1];
            _cargo.RemoveAt(_cargo.Count - 1);
            _cargoRotations.Remove(body);
            body.SetSecured(false);
            body.ReleaseClaim();
            body.Body.isKinematic = false;
            // Small loads must leave the bed before collision is restored, avoiding an overlap impulse.
            if (!body.IsLarge)
            {
                Vector3 unloadPosition = _truck.transform.TransformPoint(new Vector3(3.5f, 0.5f, -1f));
                var rig = body.GetComponent<PrototypeCreatureRagdoll>();
                if (rig != null) rig.Relocate(unloadPosition, body.Body.rotation);
                else body.Body.position = unloadPosition;
            }
            SetTruckCollisions(body, true);
            PublishCargo();
            _status = "Cargo released";
        }

        /// <summary>Delivery may notify immediately; FixedUpdate also removes delivered/destroyed cargo.</summary>
        public void ForgetDelivered(PrototypeCarcass body)
        {
            if (!CanSimulate) return;
            if (_target == body) ClearTarget();
            _cargo.Remove(body);
            _cargoRotations.Remove(body);
            PruneCargo();
        }

        private void FixedUpdate()
        {
            if (!CanSimulate) return;
            // Guests have kinematic truck proxies. Publish the server gate even before hooking.
            _motionBlocked = _truck.Body.linearVelocity.sqrMagnitude > 1f;
            PruneCargo();
            // A destroyed hook cannot resolve on observers. Retire its ID so
            // a later release can explicitly request the remaining bed load.
            if (_target == null && _targetNetId != 0) ClearTarget();
            if (_target != null)
            {
                float distance = Vector3.Distance(_truck.WinchPoint.position, _target.Body.worldCenterOfMass);
                if (_target.IsDelivered) ClearTarget();
                else if (distance > cableRange * 1.15f) Release();
                else if (_motionBlocked) _status = "Stop truck to operate winch";
                else if (_reeling && Time.time - _lastReelRequest < 0.5f)
                {
                    if (PathBlocked(_target.Body.worldCenterOfMass, _truck.WinchPoint.position, _target, null)) _status = "Cable obstructed: reposition";
                    else { Pull(_target, _truck.WinchPoint.position); _status = distance <= secureRange ? "Ready to secure" : "Reeling"; }
                }
                else _status = distance <= secureRange ? "Ready to secure" : "Hooked";
            }
            for (int i = 0; i < _cargo.Count; i++)
            {
                PrototypeCarcass body = _cargo[i];
                if (body.IsLarge)
                {
                    float towDistance = Mathf.Max(5f, 3.5f + body.BodyLengthMetres * 0.5f);
                    Vector3 towPosition = _truck.transform.TransformPoint(new Vector3(0f, 0f, -towDistance));
                    Pull(body, towPosition);
                }
                else
                {
                    Vector3 slot = new Vector3((i - 1) * 0.65f, 1.1f, -1.25f);
                    Quaternion rotation = _truck.transform.rotation * _cargoRotations[body];
                    // Preserve the fallen orientation and put torso COM on the bed slot; the
                    // original feet-origin can now be well outside the visible collapsed body.
                    body.Body.MovePosition(_truck.transform.TransformPoint(slot) - rotation * body.Body.centerOfMass);
                    body.Body.MoveRotation(rotation);
                }
            }
        }

        private void Pull(PrototypeCarcass body, Vector3 destination)
        {
            // Keep the whole chain under tension. A secured giant trails on
            // the ground and the cable goes slack when the truck reverses.
            bool towing=body.IsLarge && body.IsSecured;
            Vector3 point=towing ? _truck.transform.position : destination;
            float slack=towing ? Vector3.Distance(point,destination) : .7f;
            body.PullTowards(point,slack,maxPullSpeed,pullAcceleration,!towing);
        }

        private bool HasCargoRoom(PrototypeCarcass candidate)
        {
            return CanFit(candidate.IsLarge);
        }

        // Count alone cannot distinguish a single bed load from a full large tow.
        internal bool CanFit(bool large)
        {
            return large ? _securedCount == 0 : !_largeTow && _securedCount < smallCapacity;
        }

        private void PublishCargo()
        {
            // Every append, pop and prune publishes before the next operation.
            // A secure may advance twice. Only equality is meaningful to clients.
            if (_securedCount != _cargo.Count) AdvanceRevision();
            _securedCount = _cargo.Count;
            _largeTow = _securedCount != 0 && _cargo[0].IsLarge;
        }

        internal bool HasClearHookPath(PrototypeCarcass body, Transform actor)
        {
            return !PathBlocked(actor.position + Vector3.up, body.Body.worldCenterOfMass, body, actor);
        }

        private bool PathBlocked(Vector3 from, Vector3 to, PrototypeCarcass body, Transform actor)
        {
            Vector3 delta = to - from;
            int count = Physics.RaycastNonAlloc(from, delta.normalized, _hits, delta.magnitude, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Transform hit = _hits[i].collider.transform;
                if (hit.IsChildOf(transform) || hit.IsChildOf(body.transform)) continue;
                if (actor != null && hit.IsChildOf(actor)) continue;
                return true;
            }
            return count == _hits.Length; // A saturated query is treated as blocked, never free passage.
        }

        private void SetTruckCollisions(PrototypeCarcass body, bool enabled)
        {
            foreach (Collider loadCollider in body.GetComponentsInChildren<Collider>())
                foreach (Collider truckCollider in _truck.GetComponentsInChildren<Collider>())
                    Physics.IgnoreCollision(loadCollider, truckCollider, !enabled);
        }

        private void PruneCargo()
        {
            for (int i = _cargo.Count - 1; i >= 0; i--)
                if (_cargo[i] == null || _cargo[i].IsDelivered)
                {
                    _cargoRotations.Remove(_cargo[i]);
                    _cargo.RemoveAt(i);
                }
            PublishCargo();
        }

        private void AdvanceRevision() => _operationRevision = checked(_operationRevision + 1UL);

        private void ClearTarget()
        {
            if (_targetNetId != 0 || _target != null) AdvanceRevision();
            _target = null;
            _targetNetId = 0;
            _reeling = false;
        }

        private void LateUpdate()
        {
            PrototypeCarcass body = Target;
            _cable.enabled = body != null && !body.IsDelivered;
            if (!_cable.enabled) return;
            _cable.SetPosition(0, _truck.WinchPoint.position);
            _cable.SetPosition(1, body.Body.worldCenterOfMass);
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            AdvanceRevision();
            _motionBlocked = _truck.Body.linearVelocity.sqrMagnitude > 1f;
            // A scene truck can survive a host stop and restart.
            PruneCargo();
            if (_target == null) ClearTarget();
            if (_target == null && _securedCount == 0) _status = "Hook ready";
        }

        private void OnDestroy()
        {
            if (CanSimulate)
            {
                if (_target != null && !_target.IsDelivered) _target.ReleaseClaim();
                foreach (PrototypeCarcass body in _cargo)
                {
                    if (body == null || body.IsDelivered) continue;
                    body.SetSecured(false);
                    body.ReleaseClaim();
                    SetTruckCollisions(body, true);
                }
            }
            if (_cableMaterial != null) Destroy(_cableMaterial);
        }
    }
}
