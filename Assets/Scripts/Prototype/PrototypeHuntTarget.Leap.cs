using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    public sealed partial class PrototypeHuntTarget
    {
        // Only the start time crosses the network. The normal network transform
        // carries actual motion, and a landing clears the animation signal.
        [SyncVar] private double _leapStart;
        private Vector3 _leapVelocity;
        private float _nextLeap, _travelTime;
        internal bool Leaping => !dead && _leapStart > 0;
        internal float LeapDuration => _cargo.SpeciesKey=="Raptor" ? .58f : .43f;
        internal float LeapPhase => CanMutate ? 1f - _travelTime/LeapDuration :
            Mathf.Clamp01((float)(NetworkTime.time-_leapStart)/LeapDuration);

        private bool TryLeap(Vector3 delta)
        {
            if (!_seesTarget || !_target || _attackTimer>0 || Time.time<_nextLeap ||
                (_cargo.SpeciesKey!="Raptor" && _cargo.SpeciesKey!="Compsognathus")) return false;
            bool raptor=_cargo.SpeciesKey=="Raptor";
            float distance=delta.magnitude;
            if (distance<2.75f || distance>(raptor?5.4f:3.9f) || !_controller.isGrounded ||
                Vector3.Dot(transform.forward,delta.normalized)<.88f) return false;
            _nextLeap=Time.time+.25f;
            if (!HasSight(_target) || ForestHabitat.NearWater(transform.position)) return false;
            // Commit to a visible point short of the player. No midair homing,
            // free damage, leap through barriers, or jumping into deep water.
            Vector3 travel=delta.normalized*(distance-(raptor?1.55f:1.1f));
            if (!ForestHabitat.CanStep(transform.position,transform.position+travel,_controller)) return false;
            float duration=LeapDuration;
            _travelTime=duration;
            _leapVelocity=travel/duration+Vector3.up*(10f*duration);
            _nextLeap=Time.time+(raptor?4.5f:3.5f);
            _leapStart=System.Math.Max(.000001,NetworkTime.time);
            return true;
        }

        private bool AdvanceLeap(float dt)
        {
            if (!Leaping) return false;
            RecordMovementMode("Leap");
            float horizontalTime=Mathf.Min(_travelTime,dt);
            _travelTime-=horizontalTime;
            var travel=_leapVelocity*horizontalTime;
            travel.y=(_leapVelocity.y-10f*dt)*dt;
            _leapVelocity.y-=20f*dt;
            var hit=_controller.Move(travel);
            if ((hit&CollisionFlags.Sides)!=0 || _travelTime<=0)
                _leapVelocity.x=_leapVelocity.z=0;
            if ((hit&CollisionFlags.Above)!=0) _leapVelocity.y=Mathf.Min(0,_leapVelocity.y);
            if (((hit&CollisionFlags.Below)!=0 && _leapVelocity.y<=0) || NetworkTime.time-_leapStart>1.5)
            {
                _leapStart=0;
                _thinkTimer=0; // Refresh sight before the normal close-range attack check.
            }
            return true;
        }
    }
}
