using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Species cover postures for PrototypeDinosaurVisual. Restore layers in reverse
    /// order before Animator evaluation. Sample after locomotion with dt in seconds.
    /// The caller owns cover selection, peek timing and cancellation. Avoid stacking
    /// other gaze or meal layers on this neck while hiding. Gate the large species
    /// on suitable wide cover in the caller. For combat, consume the entire exit
    /// with Sample(.32f, false, 0) before leap and strike. Death inherits the pose.
    /// </summary>
    internal sealed class WildlifeHidePose
    {
        private static readonly string[] Names = {
            "Spine1_M", "Spine2_M", "Neck1_M", "Neck2_M", "Head_M", "Shoulder_L", "Shoulder_R"
        };
        private readonly Transform _root;
        private readonly string _species;
        private readonly float _enterSeconds;
        private readonly PrototypeHuntTarget _animal;
        private readonly Transform[] _bones;
        private readonly Quaternion[] _base;
        private readonly bool _ready;
        private bool _applied;
        private float _rise, _peek;

        internal WildlifeHidePose(Animator animator, Transform root, string species)
        {
            if (!animator || !root) return;
            _species = species;
            _enterSeconds = species switch
            {
                "Iguanodon" => .72f,
                "Compsognathus" => .24f,
                "Raptor" => .38f,
                "Pachycephalosaurus" => .46f,
                "TRex" or "Parasaurolophus" => .60f,
                _ => 0
            };
            if (_enterSeconds == 0) return;
            _root = root;
            _animal = root.GetComponent<PrototypeHuntTarget>();
            _bones = new Transform[Names.Length];
            _base = new Quaternion[Names.Length];
            foreach (var t in animator.GetComponentsInChildren<Transform>(true))
            {
                int i = System.Array.IndexOf(Names, t.name);
                if (i < 0) continue;
                if (_bones[i] || t == root) return;
                _bones[i] = t;
            }
            foreach (var bone in _bones)
                if (!bone) return;
            _ready = true;
        }

        internal void Restore()
        {
            if (!_ready) return;
            if (!_animal || _animal.IsDead)
            {
                _applied = false;
                _rise = _peek = 0;
                return;
            }
            if (!_applied) return;
            for (int i = 0; i < _bones.Length; i++)
                if (_bones[i]) _bones[i].localRotation = _base[i];
            _applied = false;
        }

        // Use the animal's axes, independent of imported local bone rolls. With
        // +Z forward, negative X rotation lifts the chest. Positive Y and negative
        // Z carry the elevated neck towards the animal's right (+X).
        private void Bend(int i, float pitch, float yaw = 0, float roll = 0)
        {
            var t = _bones[i];
            t.Rotate(_root.right, pitch, Space.World);
            if (yaw != 0) t.Rotate(_root.up, yaw, Space.World);
            if (roll != 0) t.Rotate(_root.forward, roll, Space.World);
        }

        internal void Sample(float dt, bool hiding, float peek)
        {
            if (!_ready) return;
            Restore();
            if (!_animal || _animal.IsDead || !float.IsFinite(dt)) return;
            dt = Mathf.Max(0, dt);
            _rise = Mathf.MoveTowards(_rise, hiding ? 1 : 0, dt / (hiding ? _enterSeconds : .32f));
            if (_rise <= 0) { _peek = 0; return; }
            float target = hiding && float.IsFinite(peek) ? Mathf.Clamp(peek, -1, 1) : 0;
            _peek = Mathf.MoveTowards(_peek, target, dt / .30f);
            float up = Mathf.SmoothStep(0, 1, _rise);
            // Odd cubic eases at full extension without pausing when crossing centre.
            float side = up * _peek * (1.5f - .5f * _peek * _peek);
            for (int i = 0; i < _bones.Length; i++)
            {
                if (!_bones[i]) return;
                _base[i] = _bones[i].localRotation;
            }

            // Both hips branch below the selected spine chain. Leave gait and
            // foot placement intact. Neck2 has no direct weights on the small rigs.
            switch (_species)
            {
                case "Iguanodon":
                    Bend(0, -3 * up);
                    Bend(1, -6 * up);
                    Bend(2, -12 * up, 12 * side, -14 * side);
                    Bend(3, 6 * up, 9 * side, -10 * side);
                    Bend(4, 15 * up, -12 * side, 18 * side);
                    HangArms(9 * up);
                    break;
                case "Compsognathus":
                    // Keep the crouch in the neck. Larger trunk dips stretch the feet.
                    Bend(0, 2 * up);
                    Bend(1, 3 * up, side);
                    Bend(2, 18 * up, 12 * side, -10 * side);
                    Bend(4, -14 * up, -7 * side, 8 * side);
                    HangArms(5 * up);
                    break;
                case "Raptor":
                    Bend(0, 5 * up, 2 * side);
                    Bend(1, 7 * up, 5 * side);
                    Bend(2, 10 * up, 11 * side, -8 * side);
                    Bend(4, -19 * up, -7 * side, 7 * side);
                    HangArms(9 * up);
                    break;
                case "Pachycephalosaurus":
                    Bend(0, up);
                    Bend(1, 3 * up, 2 * side);
                    Bend(2, 7 * up, 7 * side, -5 * side);
                    Bend(3, 3 * up, 4 * side, -3 * side);
                    Bend(4, up, -4 * side, 5 * side);
                    HangArms(4 * up);
                    break;
                case "Parasaurolophus":
                    Bend(2, up, 4 * side, -4 * side);
                    Bend(3, 0, 4 * side, -4 * side);
                    Bend(4, -up, -4 * side, 7 * side);
                    break;
                case "TRex":
                    Bend(1, 0, side, -side);
                    Bend(2, up, 5 * side, -2 * side);
                    Bend(3, up, 4 * side, -2 * side);
                    Bend(4, -2 * up, -5 * side, 4 * side);
                    break;
            }
            _applied = true;
        }

        private void HangArms(float pitch)
        {
            Bend(5, pitch);
            Bend(6, pitch);
        }
    }
}
