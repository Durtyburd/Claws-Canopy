using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Small isolated hunt proof, not a replacement for the existing species AI.
    /// Sight is blocked by world geometry. A hurt target follows last-seen evidence for a short search;
    /// death disables its controller and releases the cargo Rigidbody for recovery.
    /// </summary>
    [RequireComponent(typeof(CharacterController), typeof(PrototypeCarcass))]
    public sealed class PrototypeHuntTarget : NetworkBehaviour, IDamageable
    {
        [SerializeField, Min(1)] private float maxHealth = 60;
        [Header("Perception")]
        [SerializeField, Min(1)] private float sightRange = 22;
        [SerializeField, Range(1, 180)] private float halfFieldOfView = 80;
        [SerializeField, Min(0)] private float searchSeconds = 4;
        [SyncVar] private float health = 60;
        [SyncVar] private bool dead;
        private bool _provoked;
        private CharacterController _controller;
        private PrototypeCarcass _cargo;
        private float _thinkTimer, _attackTimer;
        private PrototypePlayer _target;
        private PerceptionMemory _memory;
        private bool _seesTarget;
        private float _breakCoverUntil;
        public bool WaitingInCover { get; private set; }
        public bool IsDead => dead;
        public float MaxHealth => maxHealth;
        public float CurrentHealth => health;
        private bool CanMutate => isServer || (!NetworkClient.active && !NetworkServer.active);

        private void Awake() { _controller = GetComponent<CharacterController>(); _cargo = GetComponent<PrototypeCarcass>(); }
        public override void OnStartServer() { health = maxHealth; _cargo.Body.isKinematic = true; }
        public override void OnStartClient() { if (!isServer) _controller.enabled = false; }
        public void TakeDamage(float damage)
        {
            if (!CanMutate || dead || damage <= 0 || !float.IsFinite(damage)) return;
            WaitingInCover = false;
            _breakCoverUntil = Time.time + 5;
            health = Mathf.Max(0, health - damage); _provoked = true;
            if (health > 0) return;
            Vector3 deathVelocity = _controller.enabled ? _controller.velocity : Vector3.zero;
            dead = true; _controller.enabled = false;
            GetComponent<PrototypeCorpseHull>()?.Activate();
            _cargo.Body.isKinematic = false;
            _cargo.Body.linearVelocity = Vector3.ClampMagnitude(deathVelocity, 8);
            var ragdoll = GetComponent<PrototypeCreatureRagdoll>();
            if (ragdoll != null)
            {
                ragdoll.Activate();
                // A small roll starts collapse out of an otherwise perfectly balanced idle pose;
                // articulated limbs and terrain contacts determine the resulting fall.
                _cargo.Body.AddTorque(transform.forward * 0.7f, ForceMode.VelocityChange);
            }
            else _cargo.Body.AddTorque(transform.right * 100, ForceMode.Impulse);
        }

        /// <summary>A validated shot gives one source-location snapshot, not permanent wall tracking.</summary>
        public void ReceiveShot(float damage, PrototypePlayer shooter)
        {
            if (!CanMutate || dead) return;
            if (shooter != null && shooter.IsAlive)
            {
                if (_target != shooter) _memory.Clear();
                _target = shooter; _memory.SetNoise(shooter.transform.position, Time.time, 0.7f);
            }
            TakeDamage(damage);
        }

        private void Update()
        {
            if (!CanMutate || dead) return;
            _attackTimer -= Time.deltaTime; _thinkTimer -= Time.deltaTime;
            if (_thinkTimer <= 0)
            {
                _thinkTimer = 0.2f; _seesTarget = false; float nearest = sightRange * 1.5f;
                PrototypePlayer seen = null;
                foreach (var player in PrototypePlayer.Active)
                {
                    float range = Vector3.Distance(transform.position, player.transform.position);
                    if (!player.IsAlive || range >= nearest || !HasSight(player)) continue;
                    nearest = range; seen = player;
                }
                // Hold still in real foliage. Approach within five metres or direct
                // damage flushes the animal. Foliage never disables its mesh or hitbox.
                WaitingInCover = Time.time >= _breakCoverUntil && PrototypeGrass.CanAmbush(_cargo);
                if (WaitingInCover && seen != null && nearest <= 5f)
                {
                    _provoked = true;
                    WaitingInCover = false;
                    _breakCoverUntil = Time.time + 5;
                }
                if (!_provoked || WaitingInCover) return;
                if (seen != null)
                {
                    if (_target != seen) _memory.Clear();
                    _target = seen; _seesTarget = true;
                    _memory.SetSight(seen.transform.position, Time.time);
                }
            }
            if (!_provoked || WaitingInCover || _target == null || !_target.IsAlive || !_memory.HasRecentEvidence(Time.time, searchSeconds)) return;
            // Never refresh a pursuit destination from the live hidden target Transform.
            Vector3 delta = _memory.LastKnownPosition - transform.position; delta.y = 0;
            if (delta.sqrMagnitude > 2.5f * 2.5f)
                _controller.Move((delta.normalized * 3 + Vector3.down * 9) * Time.deltaTime);
            else if (_attackTimer <= 0 && _seesTarget && HasSight(_target) &&
                Vector3.Distance(transform.position, _target.transform.position) <= 2.5f)
            {
                _attackTimer = 1.5f;
                // Send cosmetic feedback before damage can end the expedition and destroy targets.
                if (NetworkServer.active) RpcPlayAttack();
                else GetComponent<PrototypeDinosaurVisual>()?.PlayAttack();
                _target.ReceiveImpact(18, delta.normalized * 8 + Vector3.up * 3);
            }
            if (delta.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(delta);
        }

        [ClientRpc]
        private void RpcPlayAttack()
        {
            GetComponent<PrototypeDinosaurVisual>()?.PlayAttack();
        }

        private bool HasSight(PrototypePlayer player)
        {
            return PrototypeSight.CanSee(transform, transform.position + Vector3.up * 1.2f,
                player, sightRange, halfFieldOfView);
        }
    }
}
