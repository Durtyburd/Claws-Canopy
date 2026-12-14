using System;

namespace DinosaurStepStudy
{
    internal enum Gait { Idle, Walk, Run }
    internal enum Permission { Unknown, Denied, OrdinaryTravel }
    internal enum Contact { None, First, Second }

    [Flags]
    internal enum Block
    {
        None = 0, Concealing = 1, CoverApproach = 2, Stalking = 4, Freeze = 8,
        Ambush = 16, SilentEncounter = 32, Hidden = 64, Paused = 128, Teleport = 256,
        Transition = 512, Airborne = 1024, Attack = 2048, Feeding = 4096, Dead = 8192
    }

    /// <summary>
    /// Offline only. One instance per animal. The caller must supply current positive
    /// authoritative permission for this exact movement sample, never infer it from
    /// animation, distance, camera visibility or the absence of a concealment flag.
    /// </summary>
    internal sealed class GaitEvents
    {
        private Gait _gait;
        private double _time, _phase, _x, _z;

        // Clear on despawn, ownership change or any discontinuity between observations.
        internal void Reset() => _gait = Gait.Idle;

        /// <summary>Time in seconds, unwrapped animator cycles and root XZ in metres.
        /// Emit at most one illustrative half-cycle crossing, never replay missed beats.</summary>
        internal Contact Observe(double seconds, double phase, double x, double z,
            Gait gait, bool grounded, Permission permission, Block blocks)
        {
            if (permission != Permission.OrdinaryTravel || blocks != Block.None || !grounded ||
                (gait != Gait.Walk && gait != Gait.Run) || phase < 0 ||
                !Finite(seconds) || !Finite(phase) || !Finite(x) || !Finite(z))
            {
                Reset();
                return Contact.None;
            }

            bool same = _gait == gait;
            double dt = seconds - _time, advance = phase - _phase;
            double dx = x - _x, dz = z - _z;
            double priorBeat = Math.Floor(2 * _phase);
            _gait = gait;
            _time = seconds;
            _phase = phase;
            _x = x;
            _z = z;

            // Stalled frames, phase jumps and corrections become silent anchors.
            if (same && (dt <= 0 || advance < 0))
            {
                Reset();
                return Contact.None;
            }
            if (!same || dt > .2 || advance <= 0 || advance >= .5 ||
                advance > 4 * dt + .01) return Contact.None;
            double travel = Math.Sqrt(dx * dx + dz * dz);
            if (travel < .12 * dt || travel > 8 * dt + .05) return Contact.None;
            double beat = Math.Floor(2 * phase);
            if (beat != priorBeat + 1) return Contact.None;
            return beat % 2 == 0 ? Contact.First : Contact.Second;
        }

        private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    }
}
