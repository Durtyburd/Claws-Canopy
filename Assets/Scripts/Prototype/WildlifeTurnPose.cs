using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Cosmetic yaw follow-through on the shared dinosaur skeleton. The caller restores
    /// offsets before Animator evaluation. Death discards history without moving live joints.
    /// </summary>
    internal sealed class WildlifeTurnPose
    {
        private readonly Transform _head, _tail;
        private Quaternion _headBase, _tailBase;
        private float _headLag, _tailLag, _yaw;
        private bool _applied;

        internal WildlifeTurnPose(Animator animator, float yaw)
        {
            _yaw = yaw;
            foreach (var bone in animator.GetComponentsInChildren<Transform>(true))
            {
                if (bone.name == "Head_M") _head = bone;
                if (bone.name == "Tail1_M") _tail = bone;
            }
        }

        internal void Restore()
        {
            if (!_applied) return;
            _head.localRotation = _headBase;
            _tail.localRotation = _tailBase;
            _applied = false;
        }

        internal void Reset(float yaw)
        {
            _yaw = yaw;
            _headLag = _tailLag = 0;
            _applied = false;
        }

        internal void Sample(float yaw, float dt, float limit, bool blocked)
        {
            Restore();
            float delta = Mathf.DeltaAngle(_yaw, yaw);
            if (blocked || !_head || !_tail || dt <= 0 || dt > .2f || Mathf.Abs(delta) > 45 || limit <= 0)
            {
                Reset(yaw);
                return;
            }
            _yaw = yaw;
            // The head catches up before the heavier tail. Exponential decay avoids
            // accumulating offsets on sustained turns or overshooting when stopping.
            _headLag = Mathf.Clamp((_headLag - delta * .55f) * Mathf.Exp(-12 * dt), -limit * .55f, limit * .55f);
            _tailLag = Mathf.Clamp((_tailLag - delta * .6f) * Mathf.Exp(-6 * dt), -limit, limit);
            if (Mathf.Abs(_headLag) + Mathf.Abs(_tailLag) < .01f) return;
            _headBase = _head.localRotation;
            _tailBase = _tail.localRotation;
            _head.Rotate(Vector3.up, _headLag, Space.World);
            _tail.Rotate(Vector3.up, _tailLag, Space.World);
            _applied = true;
        }
    }
}
