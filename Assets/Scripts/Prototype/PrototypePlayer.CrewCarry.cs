using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Server-owned crew recovery on the existing player prefab. Each body keeps its
    /// own NetworkIdentity and NetworkTransform. Its root is the recovery location,
    /// while CrewRagdoll owns the displayed pose. No extra scene setup is required.
    /// </summary>
    public sealed partial class PrototypePlayer
    {
        private const float CrewUseRange = 4f;
        private const float CrewAimHeight = .5f;
        private const float CrewAimRadius = .65f;

        [SyncVar] private uint _carriedCrewId;
        [SyncVar] private uint _crewCarrierId;

        // Mirror removes an identity from spawned before OnStopServer. Keep a direct
        // server link so either endpoint can release the other during disconnect.
        private PrototypePlayer _crewPartner;

        internal bool CarryingCrew => _carriedCrewId != 0;
        internal bool IsCarriedByCrew => _crewCarrierId != 0;

        /// <summary>Resolve the live carrier for presentation without transferring authority.</summary>
        internal PrototypePlayer CrewCarrier
        {
            get
            {
                if (!IsCarriedByCrew) return null;
                if (isServer) return _crewPartner;
                return NetworkClient.spawned.TryGetValue(_crewCarrierId, out var identity) && identity
                    ? identity.GetComponent<PrototypePlayer>() : null;
            }
        }

        private bool CanCarryCrew => IsAlive && !Seated && truckId == 0 && !_truck && !debugFlight &&
                                     !IsDragging && !IsCarriedByCrew;

        /// <summary>Consume a server Use tap only for a crew pickup or an existing carry.</summary>
        internal bool TryCrewUse()
        {
            if (!isServer || !IsAlive || netId == 0) return false;
            if (CarryingCrew)
            {
                TickCrewCarry();
                ClearCrewCarry();
                return true;
            }
            if (!CanCarryCrew) return false;
            Vector3 eye = transform.position + Vector3.up * EyeHeight;
            Vector3 aim = Quaternion.Euler(_serverPitch, _serverYaw, 0) * Vector3.forward;
            var body = FindCrewBody(eye, aim, Players);
            if (!body) return false;

            _crewPartner = body;
            _carriedCrewId = body.netId;
            body._crewPartner = this;
            body._crewCarrierId = netId;
            TickCrewCarry();
            return true;
        }

        /// <summary>Local HUD preview only. The server independently checks its own pose and roster.</summary>
        internal PrototypePlayer AimedCrewBody()
        {
            if (!_camera || !isLocalPlayer || CarryingCrew || !CanCarryCrew) return null;
            // Camera rotation is updated in LateUpdate, after Use has already been routed.
            return FindCrewBody(_camera.transform.position, Quaternion.Euler(_pitch, _yaw, 0) * Vector3.forward, ViewRoster);
        }

        private PrototypePlayer FindCrewBody(Vector3 eye, Vector3 aim, System.Collections.Generic.List<PrototypePlayer> roster)
        {
            float limit = CrewUseRange;
            if (CrewRay(eye, aim, limit, out var hit, out bool full))
            {
                var direct = hit.collider.GetComponentInParent<PrototypePlayer>();
                if (CanPickUpCrew(direct) && roster.Contains(direct)) return direct;
                limit = hit.distance;
            }
            if (full) return null;

            // A dead root can have its controller disabled. Require both proximity
            // to the aim line and a clear ray to the recovery point in metres.
            PrototypePlayer closest = null;
            foreach (var body in roster)
            {
                if (!CanPickUpCrew(body)) continue;
                Vector3 delta = body.transform.position + Vector3.up * CrewAimHeight - eye;
                float along = Vector3.Dot(delta, aim);
                if (along <= 0 || along > limit || delta.sqrMagnitude > CrewUseRange * CrewUseRange ||
                    (delta - aim * along).sqrMagnitude > CrewAimRadius * CrewAimRadius) continue;
                float distance = delta.magnitude;
                if (CrewRay(eye, delta / distance, distance, out var obstruction, out full) &&
                    !obstruction.collider.transform.IsChildOf(body.transform)) continue;
                if (full) continue;
                closest = body;
                limit = along;
            }
            return closest;
        }

        // InteractionRay returns false both for a clear path and a full hit buffer.
        // Clear its last slot before each query to distinguish overflow from stale hits.
        private bool CrewRay(Vector3 eye, Vector3 direction, float range, out RaycastHit hit, out bool full)
        {
            int last = _dragPathHits.Length - 1;
            _dragPathHits[last] = default;
            bool found = InteractionRay(eye, direction, out hit, range, ~0, QueryTriggerInteraction.Ignore);
            full = _dragPathHits[last].collider != null;
            return found;
        }

        private bool CanPickUpCrew(PrototypePlayer body)
        {
            return body && body != this && body.netId != 0 &&
                   !body.IsAlive && !body.IsCarriedByCrew && !body.CarryingCrew &&
                   body.RecoverableBody;
        }

        // Both IDs and the reciprocal object link must still describe this pair.
        // A replacement player after reconnection cannot inherit the old grip.
        private bool HasCrewLink(PrototypePlayer body)
        {
            return body && body.isServer && body._crewPartner == this &&
                   body.netId == _carriedCrewId && body._crewCarrierId == netId;
        }

        /// <summary>Run on the server before dead-player early returns, including on the carried player.</summary>
        internal void TickCrewCarry()
        {
            if (!isServer || (!CarryingCrew && !IsCarriedByCrew)) return;
            var carrier = CarryingCrew ? this : _crewPartner;
            var body = CarryingCrew ? _crewPartner : this;
            if (!carrier || !carrier.HasCrewLink(body) || !carrier.CanCarryCrew ||
                body.IsAlive || !body.RecoverableBody)
            {
                ClearCrewCarry();
                return;
            }
            // Keep recovery and drop at the carrier's feet. The visible pose has its own offset.
            if (carrier == this) body.transform.position = transform.position;
        }

        /// <summary>Release both ends before a server reset, relocation or disconnect.</summary>
        internal void ClearCrewCarry()
        {
            if (!isServer) return;
            var partner = _crewPartner;
            ClearCrewLink();
            if (partner && partner._crewPartner == this) partner.ClearCrewLink();
        }

        private void ClearCrewLink()
        {
            _crewPartner = null;
            _carriedCrewId = 0;
            _crewCarrierId = 0;
        }
    }
}
