using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Presents replicated prototype player motion through an in-place full-body Animator. Add to the
    /// owned SuppliedCrewVisual child, then call Configure with its Animator. Reads only player root
    /// displacement, so it does not send motion back into CharacterController or NetworkTransform.
    /// The live crew rig adds a short leg tuck from the server-confirmed jump signal.
    /// </summary>
    public sealed class PrototypeCrewVisual : MonoBehaviour
    {
        [SerializeField] private Animator visualAnimator;
        private Animator _animator;
        private Transform _playerRoot;
        private Vector3 _previousPosition;
        private float _speed;
        private bool _initialized;

        private PrototypePlayer _crew;
        private Transform _leftThigh, _rightThigh, _leftShin, _rightShin;
        private Quaternion _lt, _rt, _ls, _rs;
        private float _tuck;
        internal bool JumpPoseActive { get; private set; }

        private void RestoreLegs()
        {
            if (!JumpPoseActive) return;
            JumpPoseActive = false;
            // Ragdoll takes ownership of the last visible pose on death.
            if (!_crew || !_crew.IsAlive || !_animator || !_animator.enabled) return;
            _leftThigh.localRotation = _lt;
            _rightThigh.localRotation = _rt;
            _leftShin.localRotation = _ls;
            _rightShin.localRotation = _rs;
        }

        private void Update() => RestoreLegs();
        private void OnDisable() { RestoreLegs(); _tuck = 0; }

        private void PoseJump(float dt)
        {
            if (!_crew || !_crew.IsAlive || !_leftThigh || !_rightThigh || !_leftShin || !_rightShin)
            { _tuck = 0; return; }
            _tuck = Mathf.MoveTowards(_tuck, _crew.Jumping ? 1 : 0, dt * (_crew.Jumping ? 6 : 9));
            if (_tuck <= 0) return;
            _lt = _leftThigh.localRotation;
            _rt = _rightThigh.localRotation;
            _ls = _leftShin.localRotation;
            _rs = _rightShin.localRotation;
            // Rotate around the character's right axis, independent of imported joint axes.
            var axis = _crew.transform.right;
            _leftThigh.Rotate(axis, -32 * _tuck, Space.World);
            _rightThigh.Rotate(axis, -18 * _tuck, Space.World);
            _leftShin.Rotate(axis, 48 * _tuck, Space.World);
            _rightShin.Rotate(axis, 38 * _tuck, Space.World);
            JumpPoseActive = true;
        }

        private void Awake()
        {
            if (visualAnimator == null) visualAnimator = GetComponentInChildren<Animator>(true);
            _crew = GetComponentInParent<PrototypePlayer>();
            if (visualAnimator)
                foreach (var bone in visualAnimator.GetComponentsInChildren<Transform>(true))
                    switch (bone.name)
                    {
                        case "Left_UpperLeg": _leftThigh = bone; break;
                        case "Right_UpperLeg": _rightThigh = bone; break;
                        case "Left_LowerLeg": _leftShin = bone; break;
                        case "Right_LowerLeg": _rightShin = bone; break;
                    }
            _animator = visualAnimator;
            if (_animator != null) _animator.applyRootMotion = false;
            _playerRoot = transform.parent;
            _previousPosition = _playerRoot != null ? _playerRoot.position : transform.position;
            _initialized = true;
        }

        /// <summary>Assigns and serializes the imported rig Animator; root motion is always disabled.</summary>
        public void Configure(Animator animator)
        {
            visualAnimator = animator;
            _animator = animator;
            if (_animator != null) _animator.applyRootMotion = false;
            _playerRoot = transform.parent;
            _previousPosition = _playerRoot != null ? _playerRoot.position : transform.position;
            _initialized = true;
        }

        private void LateUpdate()
        {
            if (_animator == null || !_animator.isActiveAndEnabled) return;
            if (_playerRoot == null) _playerRoot = transform.parent;
            if (_playerRoot == null) return;
            Vector3 position = _playerRoot.position;
            if (!_initialized) { _previousPosition = position; _initialized = true; }
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            Vector3 planar = Vector3.ProjectOnPlane(position - _previousPosition, Vector3.up);
            _previousPosition = position;
            float measured = planar.magnitude / dt;
            if (measured < 0.12f) measured = 0;
            _speed = Mathf.MoveTowards(_speed, measured, 12f * dt);
            _animator.SetFloat("MoveSpeed", _crew && _crew.Jumping ? 0 : Mathf.Clamp(_speed, 0, 6), 0.12f, dt);
            PoseJump(dt);
        }
    }
}
