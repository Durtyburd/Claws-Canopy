// Claw & Canopy: Shared physical sight query for the isolated hunting prototype.
// Setup: Supply the observer hierarchy root, a world-space eye anchor and a PrototypePlayer.
// Notes: Uses shared non-allocating physics buffers on Unity's main thread; not a lighting simulation.

using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>Tests posture-aware exposure without shifting the eye ray through nearby cover.</summary>
    public static class PrototypeSight
    {
        // Saturation means the query cannot establish an unobstructed segment. Fail closed rather
        // than discard an unknown wall behind a full buffer of observer/self collision shapes.
        private static readonly RaycastHit[] RayHits = new RaycastHit[64];
        private static readonly Collider[] EyeOverlaps = new Collider[32];
        private const float EyeProbeRadius = 0.01f;

        /// <summary>
        /// Returns true when either head or chest is inside the 3D view cone, within the
        /// visibility-scaled range and unobstructed. Range is metres before the target's existing
        /// crouch/grass/red-white visibility scalar. halfFov is degrees in [0,180]. Pass the
        /// observer's collider-hierarchy root, not only its eye child. Ignores triggers and both
        /// actor hierarchies; other solid colliders block sight. Main-thread calls only.
        /// </summary>
        public static bool CanSee(Transform observer, Vector3 eyePosition, PrototypePlayer target,
            float range, float halfFov, int obstructionMask = Physics.DefaultRaycastLayers)
        {
            if (observer == null || target == null || !target.IsAlive || observer == target.transform ||
                !Finite(eyePosition) || !Finite(target.transform.position) || !float.IsFinite(range) ||
                !float.IsFinite(halfFov) || range <= 0f || halfFov < 0f || halfFov > 180f)
                return false;

            float visibility = target.Visibility;
            float eyeHeight = target.EyeHeight;
            if (!float.IsFinite(visibility) || visibility <= 0f || !float.IsFinite(eyeHeight) || eyeHeight <= 0f)
                return false;

            float effectiveRange = range * visibility;
            if (!float.IsFinite(effectiveRange)) return false;
            Vector3 forward = observer.forward;
            if (!Finite(forward) || forward.sqrMagnitude < 0.0001f) return false;
            forward.Normalize();
            float coneCosine = Mathf.Cos(halfFov * Mathf.Deg2Rad);
            Vector3 head = target.transform.position + Vector3.up * eyeHeight;
            Vector3 chest = target.transform.position + Vector3.up * (eyeHeight * 0.55f);

            bool headEligible = InConeAndRange(eyePosition, head, forward, effectiveRange, coneCosine);
            bool chestEligible = InConeAndRange(eyePosition, chest, forward, effectiveRange, coneCosine);
            if ((!headEligible && !chestEligible) || EyeIsInsideCover(observer, target.transform, eyePosition, obstructionMask))
                return false;

            return (headEligible && SegmentClear(observer, target.transform, eyePosition, head, obstructionMask)) ||
                   (chestEligible && SegmentClear(observer, target.transform, eyePosition, chest, obstructionMask));
        }

        private static bool InConeAndRange(Vector3 from, Vector3 to, Vector3 forward, float range, float coneCosine)
        {
            Vector3 offset = to - from;
            float distance = offset.magnitude;
            if (distance > range || ForestFog.Transmission(from,to)<=.35f) return false;
            return distance <= 0.0001f || Vector3.Dot(forward, offset / distance) >= coneCosine - 0.00001f;
        }

        private static bool EyeIsInsideCover(Transform observer, Transform target, Vector3 eyePosition, int mask)
        {
            // Raycasts alone miss a collider containing their origin. This bounded overlap also
            // conservatively blocks an eye touching cover, instead of granting wall-penetrating sight.
            int count = Physics.OverlapSphereNonAlloc(eyePosition, EyeProbeRadius, EyeOverlaps, mask,
                QueryTriggerInteraction.Ignore);
            if (count >= EyeOverlaps.Length) return true;
            for (int i = 0; i < count; i++)
                if (IsWorldCover(EyeOverlaps[i], observer, target)) return true;
            return false;
        }

        private static bool SegmentClear(Transform observer, Transform target, Vector3 from, Vector3 to, int mask)
        {
            Vector3 offset = to - from;
            float distance = offset.magnitude;
            if (distance <= 0.0001f) return true;
            int count = Physics.RaycastNonAlloc(from, offset / distance, RayHits, distance, mask,
                QueryTriggerInteraction.Ignore);
            if (count >= RayHits.Length) return false;
            // RaycastNonAlloc results need not be sorted. Any world hit on this finite segment
            // blocks it; target collision geometry does not have to be enabled for sight to work.
            for (int i = 0; i < count; i++)
                if (IsWorldCover(RayHits[i].collider, observer, target)) return false;
            return true;
        }

        private static bool IsWorldCover(Collider collider, Transform observer, Transform target)
        {
            if (collider == null || collider.isTrigger) return false;
            Transform hit = collider.transform;
            return !hit.IsChildOf(observer) && !hit.IsChildOf(target);
        }

        private static bool Finite(Vector3 value) =>
            float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
    }
}
