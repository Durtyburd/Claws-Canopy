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
    public sealed partial class PrototypeHuntTarget : NetworkBehaviour, IDamageable
    {
        [SerializeField, Min(1)] private float maxHealth = 60;
        [Header("Perception")]
        [SerializeField, Min(1)] private float sightRange = 22;
        [SerializeField, Range(1, 180)] private float halfFieldOfView = 80;
        [SerializeField, Min(0)] private float searchSeconds = 4;
        [SyncVar] private float health = 60;
        [SyncVar] private bool dead;
        // Replicate transitions only. Observers animate locally without streaming bone poses.
        [SyncVar] private Wildlife.Activity _meal;
        internal Wildlife.Activity Meal => _meal;
        internal Wildlife Animal { get; private set; }
        // Only the authority can start a warning. Observers receive the last
        // visible eye point, never a handle to a concealed player's transform.
        [SyncVar] private Vector3 _watchPoint;
        [SyncVar] private bool _watching;
        private float _watchUntil, _watchAgain;
        internal bool Watching => _watching && !dead;
        internal Vector3 WatchPoint => _watchPoint;
        private float _coverUntil;
        private PrototypeGrass _previousPatch;
        private bool _provoked;
        private CharacterController _controller;
        private PrototypeCarcass _cargo;
        private float _thinkTimer, _attackTimer;
        private PrototypePlayer _target;
        private PerceptionMemory _memory;
        private bool _seesTarget;
        private float _breakCoverUntil;
        private PrototypeGrass _shelter;
        private Vector3? _stalkPoint;
        private const float StalkSpeed = 0.65f; // Metres per second, well below pursuit speed.
        private const float StalkTurnRate = 55f; // Degrees per second.
        public bool WaitingInCover { get; private set; }

        // A brain can report Rest while cover or crew pursuit owns the controller.
        // Sample the last actual update branch. No additional perception queries.
        internal string SampleMovementMode => !isActiveAndEnabled || dead || !_controller ||
            !_controller.enabled ? "Inactive" : _movementMode;
        private string _movementMode="Inactive";

        [System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private void RecordMovementMode(string mode) => _movementMode=mode;
        public bool IsDead => dead;
        public float MaxHealth => maxHealth;
        public float CurrentHealth => health;
        private bool CanMutate => isServer || (!NetworkClient.active && !NetworkServer.active);

        private void Awake() { _controller = GetComponent<CharacterController>(); _cargo = GetComponent<PrototypeCarcass>(); }
        public override void OnStartServer()
        {
            health = maxHealth;
            _cargo.Body.isKinematic = true;
            Animal = new Wildlife(this,_cargo,_controller);
        }

        public override void OnStopServer() { EndAmbush(); Animal?.Remove(); }

        internal void AnimalAttack() { if (isServer) RpcPlayAttack(); }
        internal void WildBite(float amount)
        {
            if (!isServer || dead) return;
            bool provokedByCrew = _provoked;
            TakeDamage(amount);
            _provoked=provokedByCrew;
            if (dead) _cargo.WildlifeKill();
        }
        public override void OnStartClient() { if (!isServer) _controller.enabled = false; }
        public void TakeDamage(float damage)
        {
            if (!CanMutate || dead || damage <= 0 || !float.IsFinite(damage)) return;
            EndAmbush();
            _watching=false;
            WaitingInCover = false;
            _breakCoverUntil = Time.time + 5;
            // Death stops Update, so clear both the local decision and observer pose here.
            if (_meal != Wildlife.Activity.Rest || Animal?.Meal != Wildlife.Activity.Rest)
                Animal?.Interrupt();
            _meal = Wildlife.Activity.Rest;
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
                _cargo.PrepareArticulation();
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
            if (shooter && damage>0) { MarkGroupProvoked(); MarkRaptorProvoked(); }
            TakeDamage(damage);
        }

        // A footstep can turn an animal, but cannot supply sight or an attack target.
        private float _listenUntil, _listenAgain;
        private Vector3 _stepPoint;
        private void ListenForCrew()
        {
            if (Time.time<_listenAgain || _provoked || _strikeVictim || AmbushActive ||
                HerdFleeing || TreeGoal.HasValue || _raptorAction!=RaptorAction.None ||
                Animal?.State is Wildlife.Activity.Flee or Wildlife.Activity.Hunt) return;
            float nearest=float.PositiveInfinity;
            foreach(var person in PrototypePlayer.Active)
            {
                float reach=person.FootstepReach;
                if (reach<=0) continue;
                var foot=person.transform.position;
                float distance=Vector3.Distance(foot,transform.position);
                if(distance>=nearest || distance>reach) continue;
                nearest=distance;
                _stepPoint=foot;
            }
            if(float.IsPositiveInfinity(nearest)) return;
            _listenUntil=Time.time+1.15f;
            _listenAgain=Time.time+4;
        }

        // Publish state transitions only. Tree cover has its own shared peek clock.
        [SyncVar] private bool _lowCover;
        internal bool Concealing => !dead && (TreeHiding || FogHiding || _lowCover);
        private void LateUpdate()
        {
            if (!isServer) return;
            _lowCover=!dead && !_provoked && !_strikeVictim && !Leaping &&
                (_raptorAction is RaptorAction.Stalk or RaptorAction.Freeze ||
                 (WaitingInCover && _cargo.SpeciesKey is "Compsognathus" or "Pachycephalosaurus" or "Raptor"));
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
            SampleTravelSteps();
#endif
        }

        private void Update()
        {
            if (!CanMutate || dead || !_controller.enabled) return;
            Animal?.Age(Time.deltaTime);
            RefreshGroup();
            if (AdvanceLeap(Time.deltaTime)) return;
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
                // A grazer or Pachy may freeze before defending its space.
                // Avoid trapping an animal in an endless stare or stopping flight.
                bool defensive=_cargo.SpeciesKey is "Iguanodon" or "Parasaurolophus" or "Pachycephalosaurus";
                if (seen)
                {
                    _listenUntil=0;
                    AlertGroup(seen,nearest);
                }
                else ListenForCrew();
                ObserveEncounter(seen,nearest);
                ObserveTreeCover(seen,nearest);
                if(!TreeGoal.HasValue && !AmbushActive && !HerdFleeing && defensive && seen && !_provoked && Animal?.State!=Wildlife.Activity.Flee)
                {
                    if(nearest<=2.5f)
                    {
                        _provoked=true;
                        _breakCoverUntil=Time.time+5;
                    }
                    else if(Time.time>=_watchAgain)
                    {
                        _watchUntil=Time.time+(_cargo.IsLarge ? 3.6f : 2.4f);
                        _watchAgain=_watchUntil+6;
                        Animal?.Interrupt();
                    }
                    _watching=!_provoked && Time.time<_watchUntil;
                    if(_watching) _watchPoint=seen.transform.position+Vector3.up*seen.EyeHeight;
                }
                else _watching=false;
                // Stalk inside real foliage. Approach within five metres or direct
                // damage flushes the animal. Foliage never disables its mesh or hitbox.
                _shelter = Time.time >= _breakCoverUntil ? PrototypeGrass.FindAmbushPatch(_cargo) : null;
                if (_shelter!=_previousPatch)
                {
                    _previousPatch=_shelter;
                    _coverUntil=Time.time+12;
                }
                // After the five-second grace, sight alone must not keep a
                // defensive animal stalking instead of tending to its needs.
                WaitingInCover = _shelter != null && (seen || Time.time<_coverUntil) &&
                    (Animal==null || !Animal.NeedsAttention || Time.time<_coverUntil-7 ||
                     (seen && (!defensive || _provoked || nearest<=2.5f)));
                if (!AmbushActive && !HerdFleeing && WaitingInCover && seen != null && nearest <= (defensive ? 2.5f : 5f))
                {
                    _provoked = true;
                    WaitingInCover = false;
                    _breakCoverUntil = Time.time + 5;
                }
                // Store a sight sample, never the hidden player's live location. A missed
                // perception tick clears the sample and immediately stops the stalk.
                _stalkPoint = WaitingInCover && seen != null ? seen.transform.position : (Vector3?)null;
                // A Rex can pursue a sighting without permanent provocation.
                bool huntCrew = _cargo.SpeciesKey=="TRex" && seen && seen.ExposedOnFoot &&
                    (!WaitingInCover && (nearest<=10 || !TreeGoal.HasValue));
                if (huntCrew && nearest<=10)
                {
                    if (TreeGoal.HasValue) LeaveTree();
                    WaitingInCover=false;
                    _breakCoverUntil=Time.time+5;
                }
                if (!WaitingInCover && (_provoked || huntCrew) && seen != null)
                {
                    if (_target != seen) _memory.Clear();
                    _target = seen; _seesTarget = true;
                    _memory.SetSight(seen.transform.position, Time.time);
                }
            }
            if (UpdateEncounter()) return;
            if (TickTreeCover(Time.deltaTime)) return;
            if (HerdFleeing) { MoveHerdFlight(Time.deltaTime); return; }
            if(Time.time<_listenUntil && !_provoked && !_strikeVictim && !WaitingInCover &&
                _meal==Wildlife.Activity.Rest && (_target==null || !_memory.HasRecentEvidence(Time.time, searchSeconds)))
            {
                var sound=_stepPoint-transform.position;
                sound.y=0;
                if(sound.sqrMagnitude>.01f)
                    transform.rotation=Quaternion.RotateTowards(transform.rotation,Quaternion.LookRotation(sound),160*Time.deltaTime);
                RecordMovementMode("Listen");
                return;
            }
            if(Watching && !_provoked)
            {
                RecordMovementMode("Watch");
                _meal=Wildlife.Activity.Rest;
                Vector3 toEye=Vector3.ProjectOnPlane(_watchPoint-transform.position,Vector3.up);
                if(toEye.sqrMagnitude>.001f)
                {
                    float yaw=Vector3.SignedAngle(transform.forward,toEye,Vector3.up);
                    float step=Mathf.Clamp(yaw-Mathf.Clamp(yaw,-47f,47f),-42f*Time.deltaTime,42f*Time.deltaTime);
                    if(Mathf.Abs(step)>.001f)
                    {
                        Quaternion next=Quaternion.AngleAxis(step,Vector3.up)*transform.rotation;
                        if(!WaitingInCover || _shelter.ContainsPose(_cargo,transform.position,next*Vector3.forward))
                            transform.rotation=next;
                    }
                }
                return;
            }
            if (WaitingInCover)
            {
                RecordMovementMode(_stalkPoint.HasValue && _shelter!=null ? "Stalk" : "Cover");
                _meal = Wildlife.Activity.Rest;
                if (_stalkPoint.HasValue && _shelter != null)
                {
                    Animal?.Interrupt();
                    StalkInCover(_stalkPoint.Value);
                }
                return;
            }
            if ((!_provoked && _cargo.SpeciesKey!="TRex") || _target == null || !_target.IsAlive || !_memory.HasRecentEvidence(Time.time, searchSeconds))
            {
                RecordMovementMode("Ecology");
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
                _ordinaryFrame = Time.frameCount;
#endif
                Animal?.Move(Time.deltaTime);
                _meal = Animal?.Meal ?? Wildlife.Activity.Rest;
                return;
            }
            RecordMovementMode("CrewPursuit");
            Animal?.Interrupt();
            _meal = Wildlife.Activity.Rest;
            // Never refresh a pursuit destination from the live hidden target Transform.
            Vector3 delta = _memory.LastKnownPosition - transform.position; delta.y = 0;
            if (TryLeap(delta)) return;
            if (delta.sqrMagnitude > 2.5f * 2.5f)
                _controller.Move((delta.normalized * (Stampeding ? 4.5f : 3f) + Vector3.down * 9) * Time.deltaTime);
            else if (_attackTimer <= 0 && _seesTarget && HasSight(_target) &&
                Vector3.Distance(transform.position, _target.transform.position) <= 2.5f)
            {
                StrikeCrew(delta);
            }
            if (delta.sqrMagnitude > 0.01f) transform.rotation = Quaternion.RotateTowards(transform.rotation,Quaternion.LookRotation(delta),Time.deltaTime*165);
        }

        /// <summary>Server movement stays in one patch. Test turning separately because a
        /// long tail can leave cover even when the animal has not moved its feet.</summary>
        private void StalkInCover(Vector3 lastSeen)
        {
            Vector3 feet = transform.position;
            Vector3 direction = lastSeen - feet;
            direction.y = 0;
            if (direction.sqrMagnitude <= 0.01f) return;
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            var facing = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction), StalkTurnRate * dt);
            var forward = facing * Vector3.forward;
            if (!_shelter.ContainsPose(_cargo, feet, forward)) return;
            transform.rotation = facing;
            if (Vector3.Dot(forward, direction.normalized) < 0.9f) return;

            Vector3 stride = forward * (StalkSpeed * dt);
            if (!_shelter.ContainsPose(_cargo, feet + stride, forward)) return;
            _controller.Move(stride + Vector3.down * (9f * dt));
            // Collision response can deflect a planned step. Never retain the concealment
            // state outside its actual volume or resize the visible body to make it fit.
            WaitingInCover = _shelter.ContainsPose(_cargo, transform.position, forward);
        }

        [ClientRpc]
        private void RpcPlayAttack()
        {
            GetComponent<PrototypeDinosaurVisual>()?.PlayAttack();
        }

        private bool HasSight(PrototypePlayer player)
        {
            return PrototypeSight.CanSee(transform, transform.position + Vector3.up * SightHeight,
                player, sightRange, halfFieldOfView);
        }
    }
}
