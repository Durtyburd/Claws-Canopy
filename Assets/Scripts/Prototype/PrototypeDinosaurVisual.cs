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
        private const float GaitFadeSeconds = .12f;
        private const float MinPlayback = .45f, MaxPlayback = 1.60f;

        [SerializeField, Tooltip("Animator on the cosmetic dinosaur child. Root motion is disabled at runtime.")]
        private Animator serializedAnimatorRef;

        [SerializeField, Range(0, 15), Tooltip("Maximum tail lag in degrees. Head lag is capped at 55% of this. Zero disables both.")]
        private float turnLagDegrees = 8;

        private PrototypeHuntTarget _target;
        private Animator _animator;
        private Vector3 _lastPosition;
        private float _attackRemaining;
        private float _smoothedSpeed;
        private float _lastYaw, _yawRate;
        private bool _pivoting, _running, _gaitChecked, _gaitReady;
        private float _walkReference, _runReference, _pivotRadius, _runThreshold;
        private int _idleHash, _walkHash, _runHash, _attackHash;
        private bool _directStrike;
        private bool _deathPlayed;
        private bool _hasWalking, _hasRunning, _hasIdling, _hasAttacking, _hasDead;
        private bool _isVelociraptor;
        private string _deathState;
        private PrototypeCreatureRagdoll _ragdoll;

        private WildlifeStrikePose _strikePose;
        private WildlifeHidePose _hidePose;
        private WildlifeMealPose _mealPose;
        private WildlifeTurnPose _turnPose;
        private readonly Transform[] _leapBones = new Transform[7];
        private readonly Quaternion[] _leapRest = new Quaternion[7];
        private bool _leapApplied;
        internal bool LeapPoseActive => _leapApplied && _leapBones[0] && _leapBones[1] &&
            _leapBones[2] && _leapBones[3] && _leapBones[4] && _leapBones[5] && _leapBones[6];
        private float _landing;
        private static readonly string[] LeapNames = { "Hip_L","Hip_R","Knee_L","Knee_R","Tail1_M","Neck1_M","Head_M" };

        private void PoseLeap(bool airborne)
        {
            if (airborne) _landing = 1;
            else _landing = Mathf.MoveTowards(_landing,0,Time.deltaTime*7);
            if (_landing<=0) return;
            float phase=airborne ? _target.LeapPhase : 1;
            float tuck=Mathf.Sin(Mathf.PI*phase);
            float pitch=Mathf.Lerp(-12,10,phase)*_landing;
            // Small Compys use the same bone chain, with a faster, lower arc.
            for(int i=0;i<_leapBones.Length;i++)
            {
                var bone=_leapBones[i];
                if (!bone) continue;
                _leapRest[i]=bone.localRotation;
                float angle=i switch {
                    0 => -24*tuck, 1 => -19*tuck,
                    2 => 37*tuck, 3 => 32*tuck,
                    4 => -pitch, 5 => pitch*.6f, _ => pitch*.4f
                };
                bone.Rotate(transform.right,angle,Space.World);
            }
            _leapApplied=true;
        }

        private void Update() => RestoreLivePose();

        private void RestoreLivePose()
        {
            if (!_target || _target.IsDead) return;
            _strikePose?.Restore();
            if (_leapApplied)
            {
                for (int i=0;i<_leapBones.Length;i++)
                    if (_leapBones[i]) _leapBones[i].localRotation=_leapRest[i];
                _leapApplied=false;
            }
            _hidePose?.Restore();
            _turnPose?.Restore();
            _mealPose?.Restore();
        }

        private void OnDisable()
        {
            if (_animator) _animator.speed = 1f;
            RestoreLivePose();
            _turnPose?.Reset(transform.eulerAngles.y);
        }

        private void OnEnable()
        {
            _lastPosition = transform.position;
            _lastYaw = transform.eulerAngles.y;
            _smoothedSpeed = _yawRate = 0;
            _pivoting = _running = _directStrike = false;
            _attackRemaining = 0;
        }

        private void Awake()
        {
            CacheReferences();
            if (_animator)
            {
                // The visible replacement skin is a sibling of the imported rig.
                // Unity only sees disabled source renderers below this Animator.
                _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                foreach(var bone in _animator.GetComponentsInChildren<Transform>(true))
                {
                    int index=System.Array.IndexOf(LeapNames,bone.name);
                    if (index>=0) _leapBones[index]=bone;
                }
                _hidePose = new WildlifeHidePose(_animator,transform,GetComponent<PrototypeCarcass>()?.SpeciesKey);
                _strikePose = new WildlifeStrikePose(_animator,transform,GetComponent<PrototypeCarcass>()?.SpeciesKey);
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
        public void PlayAttack(bool finishing=false)
        {
            if (_animator == null || _target == null || _target.IsDead || !_hasAttacking) return;
            _animator.speed = 1f;
            _strikePose?.Begin(finishing);
            _attackRemaining = AttackWindowSeconds;
            // The controller's authored idle transition can exceed the entire hit window.
            // Start the fitted strike from any gait, including a chase or a defensive pivot.
            _directStrike = _animator.isInitialized && _attackHash != 0 && _animator.HasState(0, _attackHash);
            if (_directStrike)
            {
                _animator.SetBool("isAttacking", true);
                _animator.CrossFadeInFixedTime(_attackHash, .065f, 0, 0f);
            }
        }

        private void LateUpdate()
        {
            if (_target == null || _animator == null) return;

            if (_target.IsDead)
            {
                if (!_deathPlayed) _animator.speed = 1f;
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
            bool teleported = delta.sqrMagnitude > 100;
            _smoothedSpeed = teleported ? 0 : Mathf.MoveTowards(_smoothedSpeed, delta.magnitude / deltaTime, deltaTime * 12f);
            float speed = _smoothedSpeed;
            _lastPosition = transform.position;

            _attackRemaining = Mathf.Max(0f, _attackRemaining - Time.deltaTime);
            if (_directStrike && _animator.isInitialized)
            {
                var state = _animator.GetCurrentAnimatorStateInfo(0);
                // Release on the actual strike recovery. Do not wait for a looping clip
                // or cut a longer defensive swing at the default timer.
                if (state.fullPathHash == _attackHash)
                    _attackRemaining = state.normalizedTime < .91f ? AttackWindowSeconds : 0;
                if (_attackRemaining <= 0) _directStrike = false;
            }
            bool attacking = _attackRemaining > 0f && _hasAttacking;
            bool eating = _target.Meal != Wildlife.Activity.Rest;
            float yaw = transform.eulerAngles.y;
            float turn = Mathf.DeltaAngle(_lastYaw, yaw);
            _lastYaw = yaw;
            bool airborne = _target.Leaping;
            bool blocked = _target.TreeHiding || airborne || attacking || eating || _mealPose.IsBlending || teleported;
            // Filter signed yaw so alternating snapshot noise does not start a walk.
            _yawRate = blocked || deltaTime > .2f || Mathf.Abs(turn) > 45f ? 0 :
                Mathf.Lerp(_yawRate, turn / deltaTime, 1f - Mathf.Exp(-14f * deltaTime));
            CheckGaitStates();
            _pivoting = _gaitReady && speed < MoveThreshold && Mathf.Abs(_yawRate) >= (_pivoting ? 15f : 30f);
            bool moving = (speed >= MoveThreshold || _pivoting) && !attacking && !eating && !airborne;
            _running = moving && _hasRunning && speed >= _runThreshold * (_running ? .9f : 1f);
            bool walking = moving && !_running && _hasWalking;
            SetBool("isRunning", _hasRunning, _running);
            SetBool("isWalking", _hasWalking, walking);
            // In the shared Raptor/Compy controller isIdling actually selects Eat.
            // Use the default idle state. WildlifeMealPose owns genuine meals.
            SetBool("isIdling", _hasIdling, false);
            SetBool("isAttacking", _hasAttacking, attacking);
            ApplyGait(blocked, walking, speed);
            _mealPose?.Sample(attacking || moving ? Wildlife.Activity.Rest : _target.Meal, Time.deltaTime);
            bool interruptHide = airborne || attacking || eating || teleported || _mealPose.IsBlending;
            bool hiding = _target.Concealing && !interruptHide;
            _turnPose?.Sample(yaw, Time.deltaTime, turnLagDegrees, interruptHide || hiding);
            _hidePose?.Sample(interruptHide ? .32f : Time.deltaTime, hiding, _target.CoverLean);
            PoseLeap(airborne);
            _strikePose?.Sample(Time.deltaTime);
        }

        private void CheckGaitStates()
        {
            if (_gaitChecked || !_animator.isInitialized) return;
            _gaitChecked = true;
            _gaitReady = _walkReference > 0 && _hasWalking && _hasRunning &&
                _animator.HasState(0, _idleHash) && _animator.HasState(0, _walkHash) &&
                _animator.HasState(0, _runHash);
        }

        private void ApplyGait(bool blocked, bool walking, float speed)
        {
            // Animator.speed also affects non-locomotion clips. Keep authored time
            // throughout transitions and whenever another layer owns the pose.
            if (!_gaitReady || blocked || !_animator.isInitialized || _animator.IsInTransition(0))
            {
                _animator.speed = 1f;
                return;
            }
            int current = _animator.GetCurrentAnimatorStateInfo(0).fullPathHash;
            int desired = _running ? _runHash : walking ? _walkHash : _idleHash;
            if (current != desired)
            {
                _animator.speed = 1f;
                if (current == _idleHash || current == _walkHash || current == _runHash || current == _attackHash)
                    _animator.CrossFadeInFixedTime(desired, GaitFadeSeconds, 0);
                return;
            }
            // Approximate the arc swept by a foot during a stationary pivot.
            if (_pivoting) speed = Mathf.Abs(_yawRate) * Mathf.Deg2Rad * _pivotRadius;
            _animator.speed = desired == _idleHash ? 1f :
                Mathf.Clamp(speed / (_running ? _runReference : _walkReference), MinPlayback, MaxPlayback);
        }

        private void CacheGait()
        {
            _gaitChecked = _gaitReady = false;
            _attackHash = 0;
            _runThreshold = RunThreshold;
            _walkReference = 0;
            var body = GetComponent<PrototypeCarcass>();
            if (!body) return;
            // Provisional m/s from backward toe motion near the ground at the
            // fitted prefab scale, including the controller's authored state rate.
            // Pivot radii approximate horizontal toe reach in metres.
            string state;
            switch (body.SpeciesKey)
            {
                case "Raptor": state = "Velociraptor"; SetRates(.80f, 5f, .38f); break;
                case "Compsognathus":
                    state = "Velociraptor";
                    SetRates(.27f, 1.67f, .13f);
                    _runThreshold = 1f;
                    break;
                case "Iguanodon": state = "Iguanodon"; SetRates(2.14f, 10.96f, 1.22f); break;
                case "Parasaurolophus": state = "T-Rex"; SetRates(2.30f, 8.68f, 1.2f); break;
                case "Pachycephalosaurus": state = "Pachycephalosaurus"; SetRates(2.05f, 3.94f, .9f); break;
                case "TRex": state = "T-Rex"; SetRates(5.50f, 16.35f, 2.7f); break;
                default: return;
            }
            _idleHash = Animator.StringToHash("Base Layer." + state + "_Idle");
            _walkHash = Animator.StringToHash("Base Layer." + state + "_Walk");
            _runHash = Animator.StringToHash("Base Layer." + state + "_Run");
            _attackHash = Animator.StringToHash("Base Layer." + (state == "T-Rex" ? "TRex" : state) + "_Attack");
        }

        private void SetRates(float walk, float run, float radius)
        {
            _walkReference = walk;
            _runReference = run;
            _pivotRadius = radius;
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
            CacheGait();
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
