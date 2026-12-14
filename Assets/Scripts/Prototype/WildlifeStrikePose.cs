using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Visual accents layered over the authored strike. PrototypeDinosaurVisual calls
    /// Begin with PlayAttack, Restore first before Animator evaluation and Sample last
    /// after live poses. Physics inherits the last pose on death. Timing is in seconds
    /// from the attack event and has no effect on damage, targeting or root movement.
    /// </summary>
    internal sealed class WildlifeStrikePose
    {
        private enum Joint { Chest, Neck, Head, Jaw, Left, Right, LeftElbow, RightElbow }
        private static readonly string[] Names = {
            "Spine2_M", "Neck1_M", "Head_M", "Jaw_M",
            "Shoulder_L", "Shoulder_R", "Elbow_L", "Elbow_R"
        };
        private readonly Transform[] _bones = new Transform[Names.Length];
        private readonly Quaternion[] _base = new Quaternion[Names.Length];
        private readonly Transform _root;
        private readonly PrototypeHuntTarget _animal;
        private readonly string _species;
        private float _time;
        private bool _active, _finishing, _applied;

        internal WildlifeStrikePose(Animator animator, Transform root, string species)
        {
            _root = root;
            _species = species;
            _animal = root.GetComponent<PrototypeHuntTarget>();
            foreach (var bone in animator.GetComponentsInChildren<Transform>(true))
            {
                int i = System.Array.IndexOf(Names, bone.name);
                if (i >= 0 && bone != root) _bones[i] = bone;
            }
        }

        internal void Begin(bool finishing)
        {
            if (!_animal || _animal.IsDead) return;
            _finishing = finishing;
            _time = 0;
            _active = true;
        }

        internal void Restore()
        {
            if (!_animal || _animal.IsDead)
            {
                _active = _applied = false;
                return;
            }
            if (!_applied) return;
            for (int i = 0; i < _bones.Length; i++)
                if (_bones[i]) _bones[i].localRotation = _base[i];
            _applied = false;
        }

        // Smooth arrival and release keep the underlying clip continuous at both ends.
        private float Pulse(float start, float peak, float end)
        {
            float t = _time < peak ? (_time - start) / (peak - start) : (end - _time) / (end - peak);
            return Mathf.SmoothStep(0, 1, Mathf.Clamp01(t));
        }

        // Imported local rolls differ. Use the animal's axes and rotate parents first.
        private void Turn(Joint joint, float pitch, float yaw = 0, float roll = 0)
        {
            var bone = _bones[(int)joint];
            if (!bone) return;
            if (pitch != 0) bone.Rotate(_root.right, pitch, Space.World);
            if (yaw != 0) bone.Rotate(_root.up, yaw, Space.World);
            if (roll != 0) bone.Rotate(_root.forward, roll, Space.World);
        }

        private void Rake(bool left, float sweep)
        {
            float side = left ? 1 : -1;
            Turn(left ? Joint.Left : Joint.Right, 15 * sweep, 0, side * 9 * sweep);
            Turn(left ? Joint.LeftElbow : Joint.RightElbow, 8 * sweep);
        }

        internal void Sample(float dt)
        {
            Restore();
            if (!_active) return;
            _time += Mathf.Max(0, dt);
            if (_time >= (_finishing ? .90f : .60f))
            {
                _active = false;
                return;
            }
            for (int i = 0; i < _bones.Length; i++)
                if (_bones[i]) _base[i] = _bones[i].localRotation;
            _applied = true;

            float load = Pulse(0, .12f, .24f);
            float hit = Pulse(.12f, .24f, .60f);
            float follow = _finishing ? Pulse(.32f, .57f, .90f) : 0;
            switch (_species)
            {
                case "TRex":
                    // Snap shut, then lift and wrench sideways with the jaw held closed.
                    Turn(Joint.Chest, 4 * hit - 3 * follow);
                    Turn(Joint.Neck, 7 * hit - 5 * load - 9 * follow, 8 * follow);
                    Turn(Joint.Head, 5 * hit - 4 * load, 6 * follow, -5 * follow);
                    Turn(Joint.Jaw, 14 * load);
                    break;
                case "Iguanodon":
                    // Reach from a low ambush, close both arms and draw the catch in.
                    float grip = hit + follow;
                    Turn(Joint.Chest, 6 * hit - 5 * follow);
                    Turn(Joint.Neck, 5 * load - 5 * follow);
                    Turn(Joint.Left, -12 * hit + 7 * follow, 0, 10 * grip - 6 * load);
                    Turn(Joint.Right, -12 * hit + 7 * follow, 0, 6 * load - 10 * grip);
                    Turn(Joint.LeftElbow, -11 * follow);
                    Turn(Joint.RightElbow, -11 * follow);
                    break;
                case "Raptor":
                    // The existing leap supplies displacement. Reverse the leading claw on a kill.
                    Turn(Joint.Chest, 6 * hit, 8 * (hit - follow));
                    Turn(Joint.Neck, -4 * hit, -4 * (hit - follow));
                    Rake(false, hit - load);
                    Rake(true, follow - .6f * hit);
                    break;
                case "Compsognathus":
                    float first = Pulse(.04f, .13f, .23f);
                    float second = Pulse(.16f, .24f, .35f);
                    float third = Pulse(.29f, .39f, .53f);
                    float last = _finishing ? Pulse(.49f, .62f, .82f) : 0;
                    Turn(Joint.Chest, 4 * hit + 5 * last, 5 * (first - second + third));
                    Turn(Joint.Head, 6 * last);
                    Rake(true, first - second + third + last);
                    Rake(false, second - first - third + last);
                    break;
                case "Pachycephalosaurus":
                    // Tuck the dome, drive through, then recoil upward.
                    Turn(Joint.Chest, 7 * hit - 5 * load - 6 * follow);
                    Turn(Joint.Neck, 8 * load - 5 * hit - 8 * follow);
                    Turn(Joint.Head, 10 * hit + 4 * load, 0, 6 * follow);
                    break;
                case "Parasaurolophus":
                    // Stagger the forelegs and transfer chest weight to the second stamp.
                    Turn(Joint.Chest, 7 * hit - 5 * load + 6 * follow, 0, 4 * (hit - follow));
                    Turn(Joint.Neck, -5 * (hit + follow));
                    Turn(Joint.Left, 10 * hit - 13 * load);
                    Turn(Joint.LeftElbow, -9 * load + 6 * hit);
                    Turn(Joint.Right, -10 * hit + 13 * follow);
                    Turn(Joint.RightElbow, -7 * hit + 8 * follow);
                    break;
            }
        }
    }
}
