using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Server-owned on-foot carcass dragging. Tap Use to toggle or hold Drag to claim the
    /// close, visible body under the aim ray; walking away pulls it toward the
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
        [SyncVar] private bool _gripLatched;
        internal bool GripLatched => _gripLatched;
        private const float HookHoldSeconds = .45f;
        private uint _pendingBody;
        private float _bodyDownTime;
        private bool _dropOnTap;
        internal float HookHoldProgress => _pendingBody == 0 ? 0 :
            Mathf.Clamp01((Time.unscaledTime - _bodyDownTime) / HookHoldSeconds);

        // Non-body interactions still run immediately. Pin the body on press so a
        // passing target cannot inherit an earlier hold. A tap drops even looking away.
        internal bool InteractionRay(Vector3 origin,Vector3 direction,out RaycastHit hit,float range,
            int mask,QueryTriggerInteraction triggers)
        {
            // The eye can be within centimetres of the edge of our own capsule.
            // Physics returns unordered hits. Keep the nearest non-self obstruction.
            int count=Physics.RaycastNonAlloc(origin,direction,_dragPathHits,range,mask,triggers);
            hit=default;
            if (count==_dragPathHits.Length) return false;
            float best=float.PositiveInfinity;
            for (int i=0;i<count;i++)
            {
                var candidate=_dragPathHits[i];
                if (!candidate.collider || candidate.collider.transform.IsChildOf(transform) ||
                    candidate.distance>=best) continue;
                hit=candidate;
                best=candidate.distance;
            }
            return hit.collider!=null;
        }

        private bool HandleBodyUse(bool pressed, bool held)
        {
            if (CarryingCrew || truckId!=0 || debugFlight || Seated) { _pendingBody=0; return false; }
            if (pressed)
            {
                _pendingBody=0;
                _dropOnTap=IsDragging;
                // A downed crewmate can be visible without an active collider.
                // Match the HUD and let the server recheck crew pickup first.
                if (!_dropOnTap && AimedCrewBody()) return false;
                if (_dropOnTap && DraggedCarcass) _pendingBody=DraggedCarcass.netId;
                else if (_camera && InteractionRay(_camera.transform.position,
                    Quaternion.Euler(_pitch,_yaw,0)*Vector3.forward, out var hit,
                    DragAcquireRange,~0,QueryTriggerInteraction.Ignore))
                {
                    var body=hit.collider.GetComponentInParent<PrototypeCarcass>();
                    if (body && body.Body && !body.Body.isKinematic) _pendingBody=body.netId;
                    else if (body && body.GetComponent<PrototypeHuntTarget>() is { IsDead:true })
                        _pendingBody=body.netId; // Observers have kinematic proxies.
                }
                if (_pendingBody==0) return false;
                _bodyDownTime=Time.unscaledTime;
            }
            if (_pendingBody==0) return false;
            bool hook=HookHoldProgress>=1f;
            if (!held || hook)
            {
                CmdBodyUse(_pendingBody,hook,_dropOnTap,_yaw,_pitch);
                _pendingBody=0;
            }
            return true;
        }

        [Command]
        private void CmdBodyUse(uint expected,bool hook,bool dropping,float yaw,float pitch)
        {
            if (CarryingCrew || !IsAlive || Seated || _truck || debugFlight || expected==0 ||
                !float.IsFinite(yaw) || !float.IsFinite(pitch)) return;
            if (dropping != IsDragging || (dropping && _draggedCarcassNetId!=expected)) return;
            if (dropping && !hook) { CancelDragging("Drag released"); return; }
            var direction=Quaternion.Euler(Mathf.Clamp(pitch,-80,80),yaw%360,0)*Vector3.forward;
            if (!InteractionRay(transform.position+Vector3.up*EyeHeight,direction,out var hit,
                hook ? 4f : DragAcquireRange,~0,QueryTriggerInteraction.Ignore)) return;
            var body=hit.collider.GetComponentInParent<PrototypeCarcass>();
            if (!body || body.netId!=expected) return;
            if (!hook)
            {
                if (TryBeginDragging(body,hit.collider)) _gripLatched=true;
                return;
            }
            var winch=NearestWinch(30);
            if (!winch || winch.Target) return;
            // The server supplies the current hand owner. Failure leaves both grip modes intact.
            if (dropping && body != _draggedCarcass) return;
            if (!winch.TryAttach(body, transform, dropping ? DragClaimId : 0u)) return;
            // Ownership has moved, so StopDragging only clears the player's local state.
            if (dropping) StopDragging();
            _winch=winch; winchId=winch.netId;
            _dragHeld=false; _dragSuppressedUntilRelease=true;
        }

        private bool _dragHeld;
        private bool _dragSuppressedUntilRelease;
        private float _nextDragAttempt;
        private PrototypeCarcass _draggedCarcass;
        private readonly RaycastHit[] _dragPathHits = new RaycastHit[24];
        /// <summary>True on the server while this player's exclusive cargo claim is actively dragged.</summary>
        public bool IsDragging => isServer ? _draggedCarcass != null : _draggedCarcassNetId != 0;
        public PrototypeCarcass DraggedCarcass => isServer ? _draggedCarcass :
            (_draggedCarcassNetId != 0 && NetworkClient.spawned.TryGetValue(_draggedCarcassNetId, out NetworkIdentity id)
                ? id.GetComponent<PrototypeCarcass>() : null);
        public string DragStatus => _dragStatus;
        private bool IsDraggingLarge => _draggedCarcass != null && _draggedCarcass.IsLarge;

#if UNITY_EDITOR || (UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD)
        /// <summary>Acquire a staged corpse through the normal proximity and visibility checks.</summary>
        public bool ServerTryBeginDrag(PrototypeCarcass body)
        {
            if (!_fixtureOwnsMovement || !MayUseDevelopmentTools || body == null) return false;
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
            _dragHeld = !CarryingCrew && held && !_dragSuppressedUntilRelease;
            if (!_gripLatched && !_dragHeld && _draggedCarcass != null)
                StopDragging("Drag released");
        }

        private void UpdateDragging(bool freshInput)
        {
            if (!isServer)
                return;
            if (_draggedCarcassNetId != 0 && _draggedCarcass == null)
                StopDragging("Cargo removed");
            if (!freshInput || (!_dragHeld && !_gripLatched) || !IsAlive || _truck != null)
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
                else if (DragSeparation(body) > DragMaximumLag)
                    CancelDragging("Cargo too far away");
                return;
            }

            if (Time.time < _nextDragAttempt)
                return;
            _nextDragAttempt = Time.time + DragAcquireInterval;
            Vector3 origin = transform.position + Vector3.up * EyeHeight;
            Vector3 direction = Quaternion.Euler(_serverPitch, _serverYaw, 0) * Vector3.forward;
            if (!InteractionRay(origin, direction, out RaycastHit hit, DragAcquireRange, ~0, QueryTriggerInteraction.Ignore))
            {
                _dragStatus = "Aim at a close, downed body";
                return;
            }

            PrototypeCarcass target = hit.collider.GetComponentInParent<PrototypeCarcass>();
            if (target == null || !TryBeginDragging(target, hit.collider))
                _dragStatus = target == null ? "Aim at a close, downed body" : "Body is secured, claimed, blocked, or out of reach";
        }

        private float DragSeparation(PrototypeCarcass body)
        {
            Vector3 delta=transform.position-body.Body.worldCenterOfMass;
            // Ignore the vertical arc of a jump, retaining the horizontal leash.
            if (Jumping) delta.y=0;
            return delta.magnitude;
        }

        private bool TryBeginDragging(PrototypeCarcass body, Collider aimedCollider)
        {
            if (CarryingCrew || !isServer || !IsAlive || _truck != null || _draggedCarcass != null || body == null ||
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

            if (Vector3.Distance(transform.position,body.Body.worldCenterOfMass)>DragMaximumLag || !body.TryClaim(DragClaimId))
                return false;
            _draggedCarcass = body;
            _draggedCarcassNetId = body.netId;
            _dragStatus = body.IsLarge ? "Large body claimed; walk away to pull" : "Body claimed; walk away to pull";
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
            // The player can face the load while backing up. Turning the
            // camera alone must never swing the carcass around the player.
            Vector3 center=body.Body.worldCenterOfMass;
            Vector3 hand=transform.position;
            hand.y=center.y;
            if(!HasClearDragPath(center,hand,body))
            {
                _dragStatus="Blocked; move around the obstruction";
                return;
            }
            body.PullTowards(hand,DragAnchorDistance,
                body.IsLarge ? LargeDragMaximumSpeed : SmallDragMaximumSpeed,
                body.IsLarge ? LargeDragAcceleration : SmallDragAcceleration,false);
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
            _gripLatched = false;
            _draggedCarcass = null;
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
