using System;

namespace ClawCanopy.Prototype
{
    internal enum StepGait { Walk, Sprint, Crouch }
    internal enum StepSurface { Unknown, Leaves, Timber, Dirt }

    /// <summary>
    /// One local walker's contact phase, independent of Unity and AI. Feed actual root
    /// displacement samples in metres, never camera bob, desired velocity or key presses.
    /// </summary>
    internal sealed class FootstepCadence
    {
        private readonly Random _random;
        private bool _anchored;
        private double _x, _z, _phase;
        private int _lastTake;

        internal FootstepCadence(int seed) { _random = new Random(seed); }

        /// <summary>Drop partial steps and require a fresh ground anchor after discontinuities.</summary>
        internal void Reset()
        {
            _anchored = false;
            _phase = 0;
        }

        // Surface IDs come from ForestGroundArt and LoggingBridgeArt. The driving
        // mesh includes sloping shoulders beyond the visible 6.55 m half-width.
        internal static StepSurface Surface(string colliderName, double lateralMetres)
        {
            switch (colliderName)
            {
                case "Dirt route - East bridge":
                case "Dirt route - West bridge":
                    return Math.Abs(lateralMetres) <= 6.55 ? StepSurface.Timber : StepSurface.Unknown;
                case "North shaped forest terrain":
                case "South shaped forest terrain":
                    return StepSurface.Leaves;
                case "Dirt route - Bridge east turnout":
                case "Dirt route - Bridge west turnout":
                case "Dirt route - Camp road":
                case "Dirt route - Camp yard":
                case "Dirt route - East haul road":
                case "Dirt route - Logging hunt spur":
                case "Dirt route - Loop elbow south":
                case "Dirt route - North bridge approach":
                case "Dirt route - North haul road":
                case "Dirt route - North loop crossroad":
                case "Dirt route - Return road":
                case "Dirt route - Safe turnout north":
                case "Dirt route - Safe turnout west":
                    return StepSurface.Dirt;
                default:
                    return StepSurface.Unknown;
            }
        }

        /// <summary>Returns one of the original mono stem names at contact, otherwise null.
        /// Grounded means supported and eligible for footsteps. Reset explicitly on warps.</summary>
        internal string Sample(double x, double z, double dt, bool grounded, StepGait gait, StepSurface surface)
        {
            if (!grounded || surface == StepSurface.Unknown || !(dt > 0 && dt <= .2) ||
                double.IsNaN(x) || double.IsNaN(z) || double.IsInfinity(x) || double.IsInfinity(z))
            {
                Reset();
                return null;
            }

            double dx = x - _x, dz = z - _z;
            _x = x;
            _z = z;
            if (!_anchored)
            {
                _anchored = true;
                return null;
            }

            double travel = Math.Sqrt(dx*dx + dz*dz);
            // Ignore tiny root jitter and reject a correction larger than normal
            // locomotion, allowing some snapshot quantization at high frame rates.
            if (travel > 8 * dt + .08 || travel >= 1.4)
            {
                _phase = 0;
                return null;
            }
            if (travel < .12 * dt) return null;

            // Convert study contact intervals to metres at nominal movement speeds.
            // A gait change keeps the fraction of the step already completed.
            double spacing = gait == StepGait.Crouch ? 1.42 : 1.92;
            _phase += travel / spacing;
            if (_phase < 1 - 1e-8) return null;
            _phase = Math.Max(0, _phase - 1);
            int take = _random.Next(1, _lastTake == 0 ? 5 : 4);
            if (_lastTake != 0 && take >= _lastTake) take++;
            _lastTake = take;
            string material = surface == StepSurface.Timber ? "timber" :
                surface == StepSurface.Dirt ? "dirt" : "leaves";
            string action = gait == StepGait.Crouch ? "crouch" : gait == StepGait.Sprint ? "sprint" : "walk";
            return $"{material}_{action}_0{take}";
        }
    }
}
