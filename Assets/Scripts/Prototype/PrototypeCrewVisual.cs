using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Presents replicated prototype player motion through an in-place full-body Animator. Add to the
    /// owned SuppliedCrewVisual child, then call Configure with its Animator. Reads only player root
    /// displacement, so it does not send motion back into CharacterController or NetworkTransform.
    /// Crouch, seated, downed and ragdoll states are not mapped by this first locomotion-only driver.
    /// </summary>
    public sealed class PrototypeCrewVisual : MonoBehaviour
    {
        [SerializeField] private Animator visualAnimator;
        private Animator _animator;
        private Transform _playerRoot;
        private Vector3 _previousPosition;
        private float _speed;
        private bool _initialized;

        private void Awake()
        {
            if (visualAnimator == null) visualAnimator = GetComponentInChildren<Animator>(true);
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
            _animator.SetFloat("MoveSpeed", Mathf.Clamp(_speed, 0, 6), 0.12f, dt);
        }
    }
}
