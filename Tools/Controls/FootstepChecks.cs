// The real player getters read synthetic controller samples. Physics and
// wildlife reactions are outside this fixture.
using System;

namespace ClawCanopy.Prototype
{
    partial class FootstepChecks
    {
        bool low, debugFlight, _waitingForDeployment;
        int _chair, truckId;
        float health = 100;
        (bool enabled, bool isGrounded, DragHost.Vector3 velocity) _controller =
            (true, true, new DragHost.Vector3(0, 0, 6));

        void Expect(string state, float expected)
        {
            float actual = FootstepReach;
            if (actual != expected)
                throw new Exception($"{state}: expected {expected} m, got {actual} m");
        }

        internal static void Run()
        {
            var player = new FootstepChecks();
            void Sample(string state, float x, float y, float z, float reach)
            {
                player._controller.velocity = new DragHost.Vector3(x, y, z);
                player.Expect(state, reach);
            }
            Sample("stationary", 0, 0, 0, 0);
            Sample("vertical only", 0, -12, 0, 0);
            Sample("lower boundary", -1, 0, 0, 0);
            Sample("above lower boundary", 0, 0, 1.001f, 6);
            Sample("walking with vertical motion", -4, 8, 0, 6);
            // In single precision 4² + sqrt(6)² rounds to exactly 22.
            Sample("upper boundary", 4, 0, MathF.Sqrt(6), 6);
            Sample("above upper boundary", 4, 0, -2.45f, 12);
            Sample("sprinting", 0, 0, 6, 12);

            // Keep a nonzero speed so each gate must independently silence it.
            new FootstepChecks { low = true }.Expect("crouched", 0);
            new FootstepChecks { health = 0 }.Expect("dead", 0);
            new FootstepChecks { _waitingForDeployment = true }.Expect("spectator", 0);
            new FootstepChecks { _chair = 1 }.Expect("seated", 0);
            new FootstepChecks { truckId = 1 }.Expect("driving", 0);
            new FootstepChecks { debugFlight = true }.Expect("flight", 0);
            player._controller.enabled = false;
            player.Expect("disabled", 0);
            player._controller.enabled = true;
            player._controller.isGrounded = false;
            player.Expect("airborne", 0);
            player._controller.isGrounded = true;
            player.Expect("landed", 12);
        }
    }
}
