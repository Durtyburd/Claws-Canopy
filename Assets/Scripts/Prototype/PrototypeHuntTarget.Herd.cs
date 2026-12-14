using System.Collections.Generic;
using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    // Host perception recruits once per commitment. No client decisions, extra
    // network state or per-frame scene searches. Existing pursuit owns all hits.
    public sealed partial class PrototypeHuntTarget
    {
        private const float GroupRadius = 15f, GroupSeconds = 3f, GroupCooldown = 6f;
        private static readonly List<PrototypeHuntTarget> GroupActors = new();
        private enum Response { None, Horde, Stampede, Retreat }
        private Response _response;
        private float _groupUntil, _groupReady;
        private Vector3 _retreat;

        internal bool HerdFleeing => !dead && _response == Response.Retreat && Time.time < _groupUntil;
        internal bool Stampeding => !dead && _response == Response.Stampede && Time.time < _groupUntil;

        // OnEnable precedes OnStartServer on dynamically spawned animals.
        // Check the individual authority and live brain again at recruitment.
        private void OnEnable()
        {
            if (NetworkServer.active && _cargo != null && _cargo.SpeciesKey is "Compsognathus" or "Parasaurolophus")
                GroupActors.Add(this);
        }

        private void OnDisable() => GroupActors.Remove(this);

        private bool AvailableForGroup => isServer && isActiveAndEnabled && !dead && _controller.enabled &&
            !_cargo.IsDelivered && Animal != null && !Animal.NeedsAttention && !_provoked &&
            !Leaping && _response == Response.None && Time.time >= _groupReady;

        // Run before perception even when nobody is visible. Only a temporary
        // attacker owns provocation here. A crew hit transfers ownership below.
        internal void RefreshGroup()
        {
            if (_response == Response.None || Time.time < _groupUntil) return;
            if (_response != Response.Retreat)
            {
                _provoked = false;
                _target = null;
                _seesTarget = false;
                _memory.Clear();
            }
            _response = Response.None;
        }

        internal void MarkGroupProvoked() => _response = Response.None;

        private bool NearbyPeer(PrototypeHuntTarget peer)
        {
            if (!peer || peer == this || peer._cargo.SpeciesKey != _cargo.SpeciesKey ||
                !peer.AvailableForGroup) return false;
            Vector3 a = transform.position, b = peer.transform.position;
            return (a.z - 70f) * (b.z - 70f) >= 0 && (b - a).sqrMagnitude <= GroupRadius * GroupRadius;
        }

        // The caller has already passed the current perception sample. Each
        // attacking peer must independently see that same player from its pose.
        internal void AlertGroup(PrototypePlayer seen, float range)
        {
            bool compy = _cargo.SpeciesKey == "Compsognathus";
            if ((!compy && _cargo.SpeciesKey != "Parasaurolophus") || !AvailableForGroup ||
                !seen || !seen.IsAlive || range > (compy ? 10f : 12f)) return;
            Vector3 sighting = seen.transform.position;
            bool attack = false;
            if (compy || range <= 5f)
            {
                foreach (var peer in GroupActors)
                {
                    if (!NearbyPeer(peer) ||
                        (peer.transform.position - sighting).sqrMagnitude > GroupRadius * GroupRadius ||
                        !peer.HasSight(seen)) continue;
                    peer.JoinResponse(compy ? Response.Horde : Response.Stampede, seen, sighting);
                    attack = true;
                }
            }
            if (attack)
            {
                JoinResponse(compy ? Response.Horde : Response.Stampede, seen, sighting);
                return;
            }
            if (compy) return;
            // A warning can move the herd away from a single witnessed point.
            // It supplies neither a player reference nor a pursuit memory.
            JoinResponse(Response.Retreat, null, sighting);
            foreach (var peer in GroupActors)
                if (NearbyPeer(peer)) peer.JoinResponse(Response.Retreat, null, sighting);
        }

        private void JoinResponse(Response response, PrototypePlayer seen, Vector3 sighting)
        {
            _response = response;
            _groupUntil = Time.time + GroupSeconds;
            _groupReady = _groupUntil + GroupCooldown;
            _breakCoverUntil = Mathf.Max(_breakCoverUntil, _groupUntil);
            _watching = WaitingInCover = false;
            _watchUntil = 0;
            _stalkPoint = null;
            Animal.Interrupt();
            _meal = Wildlife.Activity.Rest;
            if (response == Response.Retreat)
            {
                _retreat = transform.position - sighting;
                _retreat.y = 0;
                _retreat.Normalize();
                return;
            }
            _provoked = _seesTarget = true;
            if (_target != seen) _memory.Clear();
            _target = seen;
            _memory.SetSight(sighting, Time.time);
        }

        // Same turn and flee limits as a large animal in Wildlife.Walk.
        // A blocked retreat may turn in place but never forces a relocation.
        internal void MoveHerdFlight(float dt)
        {
            if (!isServer || !HerdFleeing || !_controller.enabled) return;
            RecordMovementMode("HerdFlight");
            if (_retreat == Vector3.zero) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation,
                Quaternion.LookRotation(_retreat), 80f * dt);
            Vector3 forward = transform.forward;
            if (Vector3.Dot(forward, _retreat) < .98f) return;
            Vector3 step = forward * (4.5f * dt);
            if (ForestHabitat.CanStep(transform.position, transform.position + step, _controller))
                _controller.Move(step + Vector3.down * (7f * dt));
        }
    }
}
