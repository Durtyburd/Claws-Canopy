using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Drives an imported dinosaur Animator as cosmetic feedback for a prototype hunt target.
    /// Attach to the networked target root; assign its visual child Animator. The gameplay root remains
    /// responsible for movement, hit validation, death, colliders and cargo. Clients infer locomotion
    /// from the replicated root pose and read the target's replicated IsDead state. Attack playback
    /// must be invoked on each observing client (for example by a validated ClientRpc).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PrototypeDinosaurVisual : MonoBehaviour
    {
        private const float MoveThreshold = 0.12f;
        private const float RunThreshold = 2.2f;
        private const float AttackWindowSeconds = 0.6f;

        [SerializeField, Tooltip("Animator on the cosmetic dinosaur child. Root motion is disabled at runtime.")]
        private Animator serializedAnimatorRef;

        [SerializeField, Range(0, 15), Tooltip("Maximum tail lag in degrees. Head lag is capped at 55% of this. Zero disables both.")]
        private float turnLagDegrees = 8;

        private PrototypeHuntTarget _target;
        private Animator _animator;
        private Vector3 _lastPosition;
        private float _attackRemaining;
        private float _smoothedSpeed;
        private bool _deathPlayed;
        private bool _hasWalking, _hasRunning, _hasIdling, _hasAttacking, _hasDead;
        private bool _isVelociraptor;
        private string _deathState;
        private PrototypeCreatureRagdoll _ragdoll;

        private WildlifeMealPose _mealPose;
        private WildlifeTurnPose _turnPose;

        private void Update() => RestoreLivePose();

        private void RestoreLivePose()
        {
            if (!_target || _target.IsDead) return;
            _turnPose?.Restore();
            _mealPose?.Restore();
        }

        private void OnDisable()
        {
            RestoreLivePose();
            _turnPose?.Reset(transform.eulerAngles.y);
        }

        private void Awake()
        {
            CacheReferences();
            if (_animator)
            {
                _mealPose = new WildlifeMealPose(_animator, transform);
                _turnPose = new WildlifeTurnPose(_animator, transform.eulerAngles.y);
            }
            _ragdoll = GetComponent<PrototypeCreatureRagdoll>();
            if (_animator != null) _animator.applyRootMotion = false;
            _lastPosition = transform.position;
            CacheParameters();
        }

        /// <summary>Assigns the visual Animator when an editor builder creates the visual hierarchy.</summary>
        public void Configure(Animator animator)
        {
            serializedAnimatorRef = animator;
            CacheReferences();
            if (_animator != null) _animator.applyRootMotion = false;
            CacheParameters();
        }

        /// <summary>Starts a short local attack pose; call on observers after the server validates a hit.</summary>
        public void PlayAttack()
        {
            if (_animator == null || _target == null || _target.IsDead || !_hasAttacking) return;
            _attackRemaining = AttackWindowSeconds;
        }

        private void LateUpdate()
        {
            if (_target == null || _animator == null) return;

            if (_target.IsDead)
            {
                // Physics inherits the last pose. Never restore a dynamic bone.
                _turnPose?.Reset(transform.eulerAngles.y);
                if (_ragdoll != null) { _ragdoll.Activate(); return; }
                if (!_deathPlayed) PlayDeath();
                else if (_animator.enabled && !_animator.IsInTransition(0) &&
                    _animator.GetCurrentAnimatorStateInfo(0).normalizedTime >= 1)
                    _animator.enabled = false; // Preserve the final pose without evaluating dead rigs forever.
                _lastPosition = transform.position;
                return;
            }

            float deltaTime = Mathf.Max(Time.deltaTime, 0.0001f);
            Vector3 delta = transform.position - _lastPosition;
            delta.y = 0f;
            // Ignore teleport/spawn jumps, then soften transform-snapshot jitter on remote clients.
            float measuredSpeed = delta.sqrMagnitude > 100 ? 0 : delta.magnitude / deltaTime;
            _smoothedSpeed = Mathf.MoveTowards(_smoothedSpeed, measuredSpeed, deltaTime * 12f);
            float speed = _smoothedSpeed;
            _lastPosition = transform.position;

            _attackRemaining = Mathf.Max(0f, _attackRemaining - Time.deltaTime);
            bool attacking = _attackRemaining > 0f && _hasAttacking;
            bool moving = speed >= MoveThreshold && !attacking;
            bool running = moving && speed >= RunThreshold && _hasRunning;
            bool walking = moving && !running && _hasWalking;
            SetBool("isRunning", _hasRunning, running);
            SetBool("isWalking", _hasWalking, walking);
            SetBool("isIdling", _hasIdling, !moving && !attacking);
            SetBool("isAttacking", _hasAttacking, attacking);
            _mealPose?.Sample(attacking || moving ? Wildlife.Activity.Rest : _target.Meal, Time.deltaTime);
            _turnPose?.Sample(transform.eulerAngles.y, Time.deltaTime, turnLagDegrees,
                attacking || delta.sqrMagnitude > 100 || _mealPose.IsBlending);
        }

        private void PlayDeath()
        {
            _deathPlayed = true;
            SetBool("isWalking", _hasWalking, false);
            SetBool("isRunning", _hasRunning, false);
            SetBool("isIdling", _hasIdling, false);
            SetBool("isAttacking", _hasAttacking, false);
            SetBool("isDead", _hasDead, true);
            if (!string.IsNullOrEmpty(_deathState))
                _animator.CrossFade(_deathState, 0.08f, 0, 0f);
        }

        private void CacheReferences()
        {
            if (_target == null) _target = GetComponent<PrototypeHuntTarget>();
            if (serializedAnimatorRef == null) serializedAnimatorRef = GetComponentInChildren<Animator>(true);
            _animator = serializedAnimatorRef;
            if (_animator == null) return;
            _isVelociraptor = _animator.runtimeAnimatorController != null &&
                _animator.runtimeAnimatorController.name.Contains("Velociraptor_New");
            _deathState = _isVelociraptor ? "Base Layer.Velociraptor_Death" : "Base Layer.Iguanodon_Death";
        }

        private void CacheParameters()
        {
            _hasWalking = HasBool("isWalking");
            _hasRunning = HasBool("isRunning");
            _hasIdling = HasBool("isIdling");
            _hasAttacking = HasBool("isAttacking");
            _hasDead = HasBool("isDead");
        }

        private bool HasBool(string name)
        {
            if (_animator == null || _animator.runtimeAnimatorController == null) return false;
            foreach (var parameter in _animator.parameters)
                if (parameter.name == name && parameter.type == AnimatorControllerParameterType.Bool) return true;
            return false;
        }

        private void SetBool(string name, bool exists, bool value)
        {
            if (exists) _animator.SetBool(name, value);
        }
    }
}
