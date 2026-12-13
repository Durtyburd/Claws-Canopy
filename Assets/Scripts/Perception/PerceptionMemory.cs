// Claw & Canopy: Small value-type memory of an observed position, not a live target transform.
// Setup: Each observer owns its own instance; use one consistent game-time clock for all calls.
// Notes: Noise generation, hearing attenuation and search movement belong to caller systems.

using UnityEngine;

namespace ClawCanopy.Prototype
{
    public enum PerceptionEvidence { None, Sight, Noise }

    /// <summary>Stores the latest valid evidence without silently following a hidden player.</summary>
    public struct PerceptionMemory
    {
        public Vector3 LastKnownPosition { get; private set; }
        public float LastEvidenceTime { get; private set; }
        public float Confidence { get; private set; }
        public PerceptionEvidence Kind { get; private set; }

        /// <summary>Records confirmed sight at a snapshot position with confidence 1.</summary>
        public void SetSight(Vector3 position, float now) => Set(position, now, 1f, PerceptionEvidence.Sight);

        /// <summary>
        /// Records a heard source estimate and confidence clamped to [0,1]. Zero/invalid confidence
        /// is ignored. This does not mean the target is visible or reachable. Caller supplies the
        /// attenuated/approximate position; no microphone, network or acoustics code runs here.
        /// </summary>
        public void SetNoise(Vector3 position, float now, float confidence = 0.5f) =>
            Set(position, now, confidence, PerceptionEvidence.Noise);

        /// <summary>
        /// Tests inclusive evidence age in seconds. Uninitialized memory, invalid clocks/durations,
        /// and a clock earlier than the observation are not recent. Expiry never updates position.
        /// </summary>
        public bool HasRecentEvidence(float now, float duration)
        {
            if (Kind == PerceptionEvidence.None || Confidence <= 0f || !float.IsFinite(now) ||
                !float.IsFinite(duration) || duration < 0f || now < LastEvidenceTime) return false;
            return now - LastEvidenceTime <= duration;
        }

        /// <summary>Discards knowledge, for target changes, respawn or a new expedition.</summary>
        public void Clear() => this = default;

        private void Set(Vector3 position, float now, float confidence, PerceptionEvidence kind)
        {
            if (!float.IsFinite(position.x) || !float.IsFinite(position.y) || !float.IsFinite(position.z) ||
                !float.IsFinite(now) || !float.IsFinite(confidence) || confidence <= 0f) return;
            confidence = Mathf.Clamp01(confidence);
            if (Kind != PerceptionEvidence.None)
            {
                if (now < LastEvidenceTime) return;
                // Same-tick hearing must not replace direct sight with a weaker location estimate.
                if (now == LastEvidenceTime && (confidence < Confidence ||
                    (Kind == PerceptionEvidence.Sight && kind == PerceptionEvidence.Noise))) return;
            }
            LastKnownPosition = position;
            LastEvidenceTime = now;
            Confidence = confidence;
            Kind = kind;
        }
    }
}
