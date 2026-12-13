using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Cosmetic additive motion for the shared dinosaur skeleton. PrototypeDinosaurVisual
    /// restores the previous sample before Animator evaluation and layers a new one after it.
    /// Never move the navigation root or write to a fallen animal.
    /// </summary>
    internal sealed class WildlifeMealPose
    {
        private readonly Transform[] _bones = new Transform[5];
        private readonly Quaternion[] _base = new Quaternion[5];
        private readonly Transform _root;
        private Wildlife.Activity _action;
        private bool _applied;
        private float _elapsed, _weight;

        internal WildlifeMealPose(Animator animator, Transform root)
        {
            _root = root;
            foreach (var bone in animator.GetComponentsInChildren<Transform>(true))
            {
                switch (bone.name)
                {
                    case "Spine1_M": _bones[0] = bone; break;
                    // Neck0 is between joint anchors. Bending it displaces the Neck1
                    // body from Spine2 on death. Rotate about the constrained pivot instead.
                    case "Neck1_M": _bones[1] = bone; break;
                    case "Neck2_M": _bones[2] = bone; break;
                    case "Head_M": _bones[3] = bone; break;
                    case "Jaw_M": _bones[4] = bone; break;
                }
            }
        }

        internal bool IsBlending => _weight > 0;

        internal void Restore()
        {
            if (!_applied) return;
            for (int i = 0; i < _bones.Length; i++)
                _bones[i].localRotation = _base[i];
            _applied = false;
        }

        internal void Sample(Wildlife.Activity action, float dt)
        {
            // A repeated sample in one frame must never accumulate rotations.
            Restore();
            bool active = action == Wildlife.Activity.Drink || action == Wildlife.Activity.Graze ||
                action == Wildlife.Activity.Feed;
            if (active && (_action != action || _weight == 0))
            {
                _action = action;
                _elapsed = 0;
            }
            _weight = Mathf.MoveTowards(_weight, active ? 1 : 0, dt / (active ? .55f : .3f));
            if (_weight <= 0) return;
            for (int i = 0; i < _bones.Length; i++)
            {
                if (!_bones[i]) return;
                _base[i] = _bones[i].localRotation;
            }

            // Hold the interrupted phase while returning to locomotion.
            if (active) _elapsed += dt;
            float blend = Mathf.SmoothStep(0, 1, _weight);
            bool drinking = _action == Wildlife.Activity.Drink;
            bool tearing = _action == Wildlife.Activity.Feed;
            float phase = Mathf.Max(0, _elapsed - .42f) * (drinking ? 6 : tearing ? 8 : 13);
            float bite = .5f - .5f * Mathf.Cos(phase);
            // Lift after closing the jaw. A tug has a sharper recoil than a swallow.
            float lift = Mathf.Pow(1 - bite, 3) * (tearing ? 17 : drinking ? 10 : 4);
            float dip = (drinking ? 1 : tearing ? .78f : .91f) * blend;
            Vector3 right = _root.right;
            // Use the animal's axes because the imported bones have different local rolls.
            _bones[0].Rotate(right, 19 * dip, Space.World);
            _bones[1].Rotate(right, 34 * dip - lift * blend, Space.World);
            _bones[2].Rotate(right, 24 * dip, Space.World);
            _bones[3].Rotate(right, -19 * dip + 4 * bite * blend, Space.World);
            if (!drinking)
                _bones[3].Rotate(Vector3.up, 6 * Mathf.Sin(phase * .5f) * blend, Space.World);
            _bones[4].Rotate(right, (drinking ? 4 : tearing ? 19 : 11) * bite * blend, Space.World);
            _applied = true;
        }
    }
}
