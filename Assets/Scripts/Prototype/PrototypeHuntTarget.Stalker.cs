using UnityEngine;

namespace ClawCanopy.Prototype
{
    // Host-only Raptor response. Observe after the normal sight and cover
    // decision, including missed samples. Tick before watch/cover movement.
    public sealed partial class PrototypeHuntTarget
    {
        private enum RaptorAction { None, Stalk, Freeze, Pursue, Retreat }
        private const float RaptorRange = 12f, NoticeSeconds = 1.2f, StrikeRange = 5f;
        private const float RaptorCommitment = 3f, RaptorCooldown = 6f;
        private static readonly float NoticeCosine = Mathf.Cos(25f * Mathf.Deg2Rad);
        private static readonly RaycastHit[] NoticeHits = new RaycastHit[32];
        private static readonly Collider[] NoticeOverlaps = new Collider[16];
        private RaptorAction _raptorAction;
        private PrototypePlayer _raptorObserver;
        private Vector3 _raptorPoint;
        private float _raptorUntil, _stalkDeadline, _raptorReady;

        // A genuine hit takes ownership of pursuit and its evidence. Never
        // clear the shooter's fresh noise when the temporary response expires.
        private void MarkRaptorProvoked()
        {
            _raptorAction = RaptorAction.None;
            _raptorObserver = null;
        }

        private void EndRaptorResponse()
        {
            if (_raptorAction == RaptorAction.None) return;
            if (_raptorAction == RaptorAction.Pursue)
            {
                _provoked = _seesTarget = false;
                _target = null;
                _memory.Clear();
            }
            MarkRaptorProvoked();
            _raptorReady = Time.time + RaptorCooldown;
        }

        // A visible chest alone does not prove the player's eye can see back.
        // Check the actual view origin, including seated views, only on a sight tick.
        private bool RaptorNoticed(PrototypePlayer player, Vector3 look)
        {
            Vector3 eye = player.ViewPosition;
            Vector3 ray = transform.position + Vector3.up * SightHeight - eye;
            float length = ray.magnitude;
            if (!(length > .0001f) || !float.IsFinite(length)) return false;
            if (ForestFog.Transmission(eye, eye + ray) <= .35f) return false;
            Vector3 direction = ray / length;
            if (Vector3.Dot(look.normalized, direction) < NoticeCosine) return false;

            bool Blocks(Collider c) => c && !c.isTrigger && !c.transform.IsChildOf(transform) &&
                !c.transform.IsChildOf(player.transform);
            int inside = Physics.OverlapSphereNonAlloc(eye, .01f, NoticeOverlaps,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (inside == NoticeOverlaps.Length) return false;
            for (int i = 0; i < inside; i++) if (Blocks(NoticeOverlaps[i])) return false;
            int count = Physics.RaycastNonAlloc(eye, direction, NoticeHits, length,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == NoticeHits.Length) return false;
            for (int i = 0; i < count; i++) if (Blocks(NoticeHits[i].collider)) return false;
            return true;
        }

        private void ObserveRaptor(PrototypePlayer seen, float range)
        {
            if (_cargo.SpeciesKey != "Raptor" || !isServer || Time.time < _raptorReady ||
                _raptorAction is RaptorAction.Pursue or RaptorAction.Retreat) return;
            if (_provoked || !seen || !seen.IsAlive || range > RaptorRange || Animal == null ||
                Animal.NeedsAttention || (_raptorObserver && _raptorObserver != seen))
            {
                EndRaptorResponse();
                return;
            }
            Vector3 look = seen.LookDirection;
            if (!float.IsFinite(look.sqrMagnitude) || look.sqrMagnitude < .0001f)
            {
                EndRaptorResponse();
                return;
            }
            bool noticed = RaptorNoticed(seen, look);
            // A new look can interrupt an approach, but an off-axis sight
            // sample should not restart stalking every perception tick.
            if (!noticed && TreeGoal.HasValue && _raptorAction == RaptorAction.None) return;
            if (_raptorAction == RaptorAction.None)
            {
                Animal.Interrupt();
                _meal = Wildlife.Activity.Rest;
                _raptorObserver = seen;
                _stalkDeadline = Time.time + RaptorCommitment;
            }
            _raptorPoint = seen.transform.position;
            if (!noticed)
            {
                // Repeated glances cannot extend the original stalking window.
                _raptorAction = RaptorAction.Stalk;
                _raptorUntil = _stalkDeadline;
                return;
            }
            if (_raptorAction != RaptorAction.Freeze)
            {
                _raptorAction = RaptorAction.Freeze;
                _raptorUntil = Time.time + NoticeSeconds;
                return;
            }
            if (Time.time < _raptorUntil) return;
            // Commit only on a fresh, continuous notice by the same observer.
            _raptorUntil = Time.time + RaptorCommitment;
            _breakCoverUntil = Mathf.Max(_breakCoverUntil, _raptorUntil);
            WaitingInCover = false;
            _stalkPoint = null;
            if (range > StrikeRange)
            {
                _raptorAction = RaptorAction.Retreat;
                return;
            }
            _raptorAction = RaptorAction.Pursue;
            _provoked = _seesTarget = true;
            if (_target != seen) _memory.Clear();
            _target = seen;
            _memory.SetSight(_raptorPoint, Time.time);
        }

        private bool TickRaptor(float dt)
        {
            if (_raptorAction == RaptorAction.None || !isServer || dead) return false;
            bool pursuing = _raptorAction == RaptorAction.Pursue;
            if ((_provoked && !pursuing) || Animal.NeedsAttention ||
                (_raptorAction != RaptorAction.Freeze && Time.time >= _raptorUntil))
            {
                EndRaptorResponse();
                return false;
            }
            // Hand attacks to the normal sight, leap and impact checks.
            if (pursuing) return false;
            if (_raptorAction == RaptorAction.Freeze)
            {
                RecordMovementMode("RaptorFreeze");
                return true;
            }
            bool retreat = _raptorAction == RaptorAction.Retreat;
            RecordMovementMode(retreat ? "RaptorRetreat" : "RaptorStalk");
            if (!retreat && WaitingInCover && _shelter != null)
            {
                StalkInCover(_raptorPoint);
                return true;
            }
            Vector3 delta = retreat ? transform.position - _raptorPoint : _raptorPoint - transform.position;
            delta.y = 0;
            if (delta.sqrMagnitude <= .01f) return true;
            transform.rotation = Quaternion.RotateTowards(transform.rotation,
                Quaternion.LookRotation(delta), (retreat ? 145f : StalkTurnRate) * dt);
            Vector3 forward = transform.forward;
            if (Vector3.Dot(forward, delta.normalized) < .98f) return true;
            float distance = (retreat ? 5.6f : StalkSpeed) * dt;
            if (!retreat) distance = Mathf.Min(distance, delta.magnitude);
            Vector3 step = forward * distance;
            if (ForestHabitat.CanStep(transform.position, transform.position + step, _controller))
                _controller.Move(step + Vector3.down * (7f * dt));
            return true;
        }
    }
}
