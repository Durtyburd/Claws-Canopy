using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Server-owned on-foot carcass dragging for PrototypePlayer. V input attempts to claim the
    /// close, visible body under the aim ray; after turning away, slow walking pulls it behind the
    /// player with bounded acceleration. The existing carcass claim is shared with PrototypeWinch,
    /// so a body cannot be dragged and winched at once. Corpse joints/collisions remain physics-owned.
    /// </summary>
    public sealed partial class PrototypePlayer
    {
        private const float DragAcquireRange = 4.5f;
        private const float DragMaximumLag = 5.5f;
        private const float DragAcquireInterval = 0.15f;
        private const float DragAnchorDistance = 1.15f;
        private const float SmallDragMaximumSpeed = 1.8f;
        private const float LargeDragMaximumSpeed = 0.95f;
        private const float SmallDragAcceleration = 17f;
        private const float LargeDragAcceleration = 12f;

        [SyncVar] private uint _draggedCarcassNetId;
        [SyncVar] private string _dragStatus = "Not dragging";
        private bool _dragHeld;
        private bool _dragSuppressedUntilRelease;
        private float _nextDragAttempt;
        private PrototypeCarcass _draggedCarcass;
        private readonly System.Collections.Generic.List<Rigidbody> _dragBodies = new System.Collections.Generic.List<Rigidbody>(16);
        private readonly RaycastHit[] _dragPathHits = new RaycastHit[24];
        /// <summary>True on the server while this player's exclusive cargo claim is actively dragged.</summary>
        public bool IsDragging => isServer ? _draggedCarcass != null : _draggedCarcassNetId != 0;
        public PrototypeCarcass DraggedCarcass => isServer ? _draggedCarcass :
            (_draggedCarcassNetId != 0 && NetworkClient.spawned.TryGetValue(_draggedCarcassNetId, out NetworkIdentity id)
                ? id.GetComponent<PrototypeCarcass>() : null);
        public string DragStatus => _dragStatus;
        private bool IsDraggingLarge => _draggedCarcass != null && _draggedCarcass.IsLarge;

#if UNITY_EDITOR
        /// <summary>Acquire a staged corpse through the normal proximity and visibility checks.</summary>
        public bool ServerTryBeginDrag(PrototypeCarcass body)
        {
            if (!isServer || body == null) return false;
            _sendTimer = 0.4f;
            _lastInput = Time.time;
            _dragSuppressedUntilRelease = false;
            _dragHeld = TryBeginDragging(body, FindClosestBodyCollider(body));
            return _dragHeld;
        }
#endif

        private void ReceiveDragInput(bool held)
        {
            if (!held)
                _dragSuppressedUntilRelease = false;
            _dragHeld = held && !_dragSuppressedUntilRelease;
            if (!_dragHeld && _draggedCarcass != null)
                StopDragging("Drag released");
        }

        private void UpdateDragging(bool freshInput)
        {
            if (!isServer)
                return;
            if (_draggedCarcassNetId != 0 && _draggedCarcass == null)
                StopDragging("Cargo removed");
            if (!freshInput || !_dragHeld || !IsAlive || _truck != null)
            {
                if (_draggedCarcass != null)
                    CancelDragging(!freshInput ? "Drag input timed out" : "Drag interrupted");
                return;
            }

            if (_draggedCarcass != null)
            {
                PrototypeCarcass body = _draggedCarcass;
                if (body.IsDelivered || body.IsSecured || !body.IsAttached || !body.IsClaimedBy(DragClaimId) ||
                    body.Body == null || body.Body.isKinematic)
                    StopDragging("Cargo claim ended");
                else if (Vector3.Distance(transform.position, body.Body.worldCenterOfMass) > DragMaximumLag)
                    StopDragging("Cargo too far away");
                return;
            }

            if (Time.time < _nextDragAttempt)
                return;
            _nextDragAttempt = Time.time + DragAcquireInterval;
            Vector3 origin = transform.position + Vector3.up * EyeHeight;
            Vector3 direction = Quaternion.Euler(_serverPitch, _serverYaw, 0) * Vector3.forward;
            if (!Physics.Raycast(origin, direction, out RaycastHit hit, DragAcquireRange, ~0, QueryTriggerInteraction.Ignore))
            {
                _dragStatus = "Aim at a close, downed body";
                return;
            }

            PrototypeCarcass target = hit.collider.GetComponentInParent<PrototypeCarcass>();
            if (target == null || !TryBeginDragging(target, hit.collider))
                _dragStatus = target == null ? "Aim at a close, downed body" : "Body is secured, claimed, blocked, or out of reach";
        }

        private bool TryBeginDragging(PrototypeCarcass body, Collider aimedCollider)
        {
            if (!isServer || !IsAlive || _truck != null || _draggedCarcass != null || body == null ||
                body.IsDelivered || body.IsSecured || body.IsAttached || body.Body == null || body.Body.isKinematic)
                return false;

            Vector3 origin = transform.position + Vector3.up * EyeHeight;
            Collider targetCollider = aimedCollider != null ? aimedCollider : FindClosestBodyCollider(body);
            if (targetCollider == null || !targetCollider.transform.IsChildOf(body.transform))
                return false;
            Vector3 closest = targetCollider.ClosestPoint(origin);
            if (Vector3.Distance(origin, closest) > DragAcquireRange ||
                !HasClearDragPath(origin, body.Body.worldCenterOfMass, body))
                return false;

            if (!body.TryClaim(DragClaimId))
                return false;
            _draggedCarcass = body;
            body.GetComponentsInChildren(false, _dragBodies);
            _draggedCarcassNetId = body.netId;
            _dragStatus = body.IsLarge ? "Large body claimed; turn away and walk slowly" : "Body claimed; turn away and walk slowly";
            return true;
        }

        private void ApplyDragForce(bool freshInput)
        {
            if (!freshInput || _draggedCarcass == null || !IsAlive || _truck != null)
                return;

            PrototypeCarcass body = _draggedCarcass;
            if (body == null || body.IsDelivered || body.IsSecured || !body.IsClaimedBy(DragClaimId))
            {
                StopDragging("Cargo claim ended");
                return;
            }

            Vector3 toCargo = body.Body.worldCenterOfMass - transform.position;
            toCargo = Vector3.ProjectOnPlane(toCargo, Vector3.up);
            if (toCargo.sqrMagnitude < 0.01f)
                return;
            // The line of pull stays behind the player; requiring a turn prevents force from
            // pulling the body through the player's controller immediately after aiming to claim it.
            if (Vector3.Dot(transform.forward, toCargo.normalized) > -0.15f)
            {
                _dragStatus = "Turn away from the body to pull";
                return;
            }

            Vector3 anchor = transform.position - transform.forward * DragAnchorDistance;
            anchor.y = body.Body.worldCenterOfMass.y;
            Vector3 center = body.Body.worldCenterOfMass;
            if (Vector3.Distance(transform.position, center) > DragMaximumLag)
            {
                StopDragging("Cargo too far away");
                return;
            }
            if (!HasClearDragPath(center, anchor, body))
            {
                _dragStatus = "Blocked; move around the obstruction";
                return;
            }

            Vector3 delta = Vector3.ProjectOnPlane(anchor - center, Vector3.up);
            if (delta.sqrMagnitude < 0.04f)
            {
                _dragStatus = "Dragging";
                return;
            }
            float maxSpeed = body.IsLarge ? LargeDragMaximumSpeed : SmallDragMaximumSpeed;
            float maxAcceleration = body.IsLarge ? LargeDragAcceleration : SmallDragAcceleration;
            // Apply traction across the entire rig. Pulling the pelvis alone leaves
            // most of the mass resisting motion and stresses the limb joints.
            Vector3 wantedVelocity = delta.normalized * Mathf.Min(maxSpeed, delta.magnitude * 2f);
            // Apply a bounded yaw correction through the joints. The longest limb
            // axis leads or trails, whichever requires the smaller turn. This lets
            // a broadside carcass line up with a narrow gap without changing pose by teleport.
            Vector3 longest = Vector3.zero;
            foreach (var part in _dragBodies)
            {
                if (part == null) continue;
                Vector3 offset = Vector3.ProjectOnPlane(part.worldCenterOfMass - center, Vector3.up);
                if (offset.sqrMagnitude > longest.sqrMagnitude) longest = offset;
            }
            float turn = 0;
            if (longest.sqrMagnitude > 0.25f)
            {
                Vector3 heading = Vector3.Dot(longest, delta) < 0 ? -delta : delta;
                float angle = Vector3.SignedAngle(longest, heading, Vector3.up);
                turn = Mathf.Clamp(angle * Mathf.Deg2Rad * 2.8f, -1.45f, 1.45f);
            }
            foreach (var part in _dragBodies)
            {
                if (part == null || part.isKinematic) continue;
                var horizontal = Vector3.ProjectOnPlane(part.linearVelocity, Vector3.up);
                var spin = Vector3.Cross(Vector3.up * turn, part.worldCenterOfMass - center);
                var acceleration = Vector3.ClampMagnitude((wantedVelocity + Vector3.ClampMagnitude(spin, 2f) - horizontal) * 16f, maxAcceleration);
                part.AddForce(acceleration, ForceMode.Acceleration);
            }
            _dragStatus = body.IsLarge ? "Dragging large body slowly" : "Dragging";
        }

        private bool HasClearDragPath(Vector3 from, Vector3 to, PrototypeCarcass body)
        {
            Vector3 delta = to - from;
            float distance = delta.magnitude;
            if (distance <= 0.05f)
                return true;
            int count = Physics.RaycastNonAlloc(from, delta / distance, _dragPathHits, distance,
                ~0, QueryTriggerInteraction.Ignore);
            if (count == _dragPathHits.Length)
                return false;
            for (int i = 0; i < count; i++)
            {
                Collider hit = _dragPathHits[i].collider;
                if (hit == null || hit.transform.IsChildOf(transform) || hit.transform.IsChildOf(body.transform) ||
                    hit.attachedRigidbody == body.Body)
                    continue;
                return false;
            }
            return true;
        }

        private Collider FindClosestBodyCollider(PrototypeCarcass body)
        {
            if (body == null)
                return null;
            Collider[] colliders = body.GetComponentsInChildren<Collider>(true);
            Collider closestCollider = null;
            float closestDistance = float.PositiveInfinity;
            Vector3 point = transform.position + Vector3.up * EyeHeight;
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider candidate = colliders[i];
                if (candidate == null || !candidate.enabled || candidate.isTrigger)
                    continue;
                float distance = (candidate.ClosestPoint(point) - point).sqrMagnitude;
                if (distance < closestDistance)
                {
                    closestDistance = distance;
                    closestCollider = candidate;
                }
            }
            return closestCollider;
        }

        private uint DragClaimId => netId != 0 ? netId : unchecked((uint)GetInstanceID()) | 0x40000000u;

        /// <summary>Releases only this player's claim; a winch or another crew member is never cleared.</summary>
        private void StopDragging(string status = "Drag released")
        {
            if (!isServer)
                return;
            PrototypeCarcass body = _draggedCarcass;
            _draggedCarcass = null;
            _dragBodies.Clear();
            _draggedCarcassNetId = 0;
            _dragStatus = status;
            if (body != null && body.IsClaimedBy(DragClaimId) && !body.IsSecured && !body.IsDelivered)
                body.ReleaseClaim();
        }

        private void CancelDragging(string status)
        {
            if (!isServer)
                return;
            _dragHeld = false;
            _dragSuppressedUntilRelease = true;
            StopDragging(status);
        }
    }
}
