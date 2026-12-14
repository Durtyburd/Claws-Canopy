using UnityEngine;

namespace ClawCanopy.Prototype
{
    public sealed partial class PrototypePlayer
    {
        // Both a mid-hunt pad rescue and an unrecovered return after extraction use this floor.
        private const float RecoveryHealth = 1f;

        // A waiting late joiner has no body. A carried crewmate still has one,
        // but must be put down before the cargo pad can recover them.
        internal bool RecoverableBody => !IsSpectator && health <= 0;

        // DeliveryBay validates the active launch and authoritative root position.
        // Restore control without the supply refill used by PrepareForNight.
        internal void ReviveAtPod()
        {
            if (!isServer || !RecoverableBody || IsCarriedByCrew) return;
            int slot = Players.IndexOf(this);
            if (slot < 0) return;

            ClearCrewCarry();
            LeaveTruck(true); // Also cancels a surviving hand drag.
            _chair = 0;
            _boarding = 0;
            _holdingScreen = false;
            _launchNotice = null;
            _winch = null;
            winchId = 0;
            _move = Vector2.zero;
            _sprint = _reel = _brake = low = false;
            _serverYaw = _serverPitch = viewPitch = 0;
            grassZones = 0;
            debugFlight = false;
            _debugLift = 0;
            _controller.detectCollisions = true;

            // Publish life before the next rescue searches the occupied hatch lanes.
            unchecked { _revivalGeneration++; }
            health = RecoveryHealth;
            MoveCrew(HatchPosition(-2.25f + slot * 1.5f));
            FaceHatch();
        }
    }
}
