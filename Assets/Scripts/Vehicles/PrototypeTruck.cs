using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Rigidbody truck for the isolated recovery prototype. The host/offline simulation owns
    /// motion, charge and damage; player input must first be validated by the network player.
    /// Configure seat/exit/winch anchors and add a server-to-client NetworkTransform for co-op.
    /// </summary>
    [RequireComponent(typeof(Rigidbody), typeof(NetworkIdentity))]
    public sealed class PrototypeTruck : NetworkBehaviour
    {
        [Header("Driver and recovery anchors")]
        [SerializeField] private Transform seat;
        [SerializeField] private Transform exitPoint;
        [SerializeField] private Transform winchPoint;

        [Header("Driving")]
        [Tooltip("Prototype forward speed cap in metres per second.")]
        [SerializeField] private float topSpeed = 13f;
        [SerializeField] private float acceleration = 7f;
        [SerializeField] private float reverseSpeed = 5f;
        [SerializeField] private float steeringAcceleration = 3f;
        [SerializeField] private float brakingAcceleration = 12f;
        [SerializeField] private LayerMask groundLayers = ~0;

        [Header("Power and damage")]
        [Tooltip("Battery units consumed per second while driving. Headlights/work lights are not independently metered yet.")]
        [SerializeField] private float driveDrain = 0.3f;
        [SerializeField] private float batteryCapacity = 100f;
        [SerializeField] private float maxHealth = 200f;
        [SyncVar] private float _charge = 100f;
        [SyncVar] private float _health = 200f;
        [SyncVar] private bool _isDriven;

        private Rigidbody _body;
        private float _throttle;
        private float _steer;
        private bool _brake;
        private float _lastInputTime;
        private PhysicsMaterial _slidingContactMaterial;
        private bool _grounded;
        public float BrushResistance { get; private set; }
        private readonly RaycastHit[] _groundHits = new RaycastHit[12];

        public Transform Seat => seat != null ? seat : transform;
        // The imported cab has opaque glass. Anchor the camera on the clear side
        // of the upper windscreen, in metres relative to the driver feet. Rotate
        // with the chassis on slopes without moving the crew or collision anchor.
        public Vector3 DriverViewPosition => Seat.position + transform.rotation * new Vector3(0,1.75f,.32f);

        public Transform ExitPoint => exitPoint != null ? exitPoint : transform;
        public Transform WinchPoint => winchPoint != null ? winchPoint : transform;
        public Rigidbody Body => _body;
        public bool IsDriven => _isDriven;
        public float BatteryFraction => Mathf.Clamp01(_charge / Mathf.Max(1f, batteryCapacity));
        public float HealthFraction => Mathf.Clamp01(_health / Mathf.Max(1f, maxHealth));
        public bool CanDrive => _charge > 0f && _health > 0f;
        /// <summary>Authority diagnostic: contact result from the latest physics tick.</summary>
        public bool IsGroundedForDriving => _grounded;
        public float SpeedMetresPerSecond => _body != null ? _body.linearVelocity.magnitude : 0f;
        private bool CanSimulate => NetworkServer.active || !NetworkClient.active;

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _body.mass = 1400f;
            _body.centerOfMass = new Vector3(0f, -0.45f, 0f);
            _body.linearDamping = 0.4f;
            _body.angularDamping = 3f;
            _body.interpolation = RigidbodyInterpolation.Interpolate;
            _body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            ConfigureSlidingContacts();
        }

        private void ConfigureSlidingContacts()
        {
            // These wheel proxies are rigid parts of the chassis, not freely rotating WheelColliders.
            // Default contact friction therefore fights propulsion like a parked sled. Model grip and
            // braking explicitly below and remove solver friction from this simplified vehicle only.
            _slidingContactMaterial = new PhysicsMaterial("Prototype truck sliding contacts")
            {
                staticFriction = 0f,
                dynamicFriction = 0f,
                bounciness = 0f,
                frictionCombine = PhysicsMaterialCombine.Minimum,
                bounceCombine = PhysicsMaterialCombine.Minimum
            };
            foreach (Collider collider in GetComponentsInChildren<Collider>())
                if (!collider.isTrigger && collider.attachedRigidbody == _body)
                    collider.sharedMaterial = _slidingContactMaterial;
        }

        public override void OnStartClient()
        {
            // A NetworkTransform supplies remote poses. Never run a second client-side truck simulation.
            if (!isServer) _body.isKinematic = true;
        }

        public void Configure(Transform driverSeat, Transform driverExit, Transform cableAnchor)
        {
            seat = driverSeat;
            exitPoint = driverExit;
            winchPoint = cableAnchor;
        }

        /// <summary>Host-only seat state. Clearing it also stops stale acceleration.</summary>
        public void SetDriven(bool driven)
        {
            if (!CanSimulate) return;
            _isDriven = driven;
            if (!driven) { _throttle = 0f; _steer = 0f; _brake = true; }
        }

        /// <summary>Accept validated driver input, normalized to [-1, 1]. Expires if the driver stops sending.</summary>
        public void SetDriverInput(float throttle, float steer, bool brake)
        {
            if (!CanSimulate || !_isDriven) return;
            if (float.IsNaN(throttle) || float.IsInfinity(throttle) || float.IsNaN(steer) || float.IsInfinity(steer)) return;
            _throttle = Mathf.Clamp(throttle, -1f, 1f);
            _steer = Mathf.Clamp(steer, -1f, 1f);
            _brake = brake;
            _lastInputTime = Time.time;
        }

        private void FixedUpdate()
        {
            if (!CanSimulate || _body.isKinematic) return;
            bool freshInput = _isDriven && Time.time - _lastInputTime < 0.5f;
            float throttle = freshInput && CanDrive ? _throttle : 0f;
            float steer = freshInput && CanDrive ? _steer : 0f;
            bool brake = !freshInput || !CanDrive || _brake;
            _grounded = IsGrounded();
            if (!_grounded) return;

            Vector3 velocity = _body.linearVelocity;
            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            float speed = Vector3.Dot(velocity, forward);
            // Rolling resistance rises across the verge. Keep low-speed torque for
            // reversing out, without abruptly clamping a fast truck at the road edge.
            float limit = Mathf.Lerp(throttle >= 0f ? topSpeed : reverseSpeed,
                throttle >= 0f ? 4f : 3f, BrushResistance);
            if (BrushResistance > 0f)
            {
                var horizontal = Vector3.ProjectOnPlane(velocity,Vector3.up);
                _body.AddForce(-horizontal * (1.65f * BrushResistance),ForceMode.Acceleration);
            }
            if (Mathf.Abs(speed) < limit || Mathf.Sign(throttle) != Mathf.Sign(speed))
                _body.AddForce(forward * (throttle * acceleration), ForceMode.Acceleration);

            // Lateral grip is deliberately simple; suspension/wheel simulation is a later tuning step.
            _body.AddForce(-right * (Vector3.Dot(velocity, right) * 5f), ForceMode.Acceleration);
            float turnScale = Mathf.Clamp01(Mathf.Abs(speed) / 2f) * Mathf.Sign(speed);
            _body.AddTorque(Vector3.up * (steer * turnScale * steeringAcceleration), ForceMode.Acceleration);
            if (brake)
            {
                Vector3 flat = Vector3.ProjectOnPlane(velocity, Vector3.up);
                _body.AddForce(-flat.normalized * Mathf.Min(brakingAcceleration, flat.magnitude / Time.fixedDeltaTime), ForceMode.Acceleration);
            }
            if (Mathf.Abs(throttle) > 0.01f)
                _charge = Mathf.Max(0f, _charge - driveDrain * Time.fixedDeltaTime * Mathf.Abs(throttle));
        }

        private bool IsGrounded()
        {
            // Start above the undercarriage rather than near the contact plane: a brief reset overlap
            // or uneven terrain must not put the ray origin inside the ground and suppress all driving.
            int count = Physics.RaycastNonAlloc(transform.position + Vector3.up * 1.25f, Vector3.down,
                _groundHits, 3.2f, groundLayers, QueryTriggerInteraction.Ignore);
            int closest = -1;
            for (int i = 0; i < count; i++)
            {
                Transform hit = _groundHits[i].collider.transform;
                if (hit.IsChildOf(transform) || _groundHits[i].normal.y <= 0.4f) continue;
                if (closest < 0 || _groundHits[i].distance < _groundHits[closest].distance) closest=i;
            }
            BrushResistance = 0;
            if (closest < 0) return false;
            var contact = _groundHits[closest];
            if (contact.collider.TryGetComponent<ForestDrivingSurface>(out var surface))
                BrushResistance = surface.Resistance(contact);
            return true;
        }

        /// <summary>Add battery units at a validated charging station. Negative/nonfinite amounts are ignored.</summary>
        public void Recharge(float amount)
        {
            if (!CanSimulate || !IsPositiveFinite(amount)) return;
            _charge = Mathf.Min(batteryCapacity, _charge + amount);
        }

        /// <summary>Host-authorized damage; reaction/seat extraction is coordinated by the attack/player systems.</summary>
        public void TakeDamage(float amount)
        {
            if (!CanSimulate || !IsPositiveFinite(amount)) return;
            _health = Mathf.Max(0f, _health - amount);
        }

        public void Repair(float amount)
        {
            if (!CanSimulate || !IsPositiveFinite(amount)) return;
            _health = Mathf.Min(maxHealth, _health + amount);
        }

        /// <summary>
        /// Authority-only settlement recovery for the test yard. Crew/cargo must be cleared first.
        /// Restores the starter truck so a flat battery, rollover or destruction cannot softlock this slice.
        /// Production towing/repair penalties remain a separate economy decision.
        /// </summary>
        public void ResetAtBase(Vector3 position, Quaternion rotation)
        {
            if (!CanSimulate) return;
            SetDriven(false);
            _throttle = 0f;
            _steer = 0f;
            _brake = true;
            _lastInputTime = float.NegativeInfinity;
            _body.isKinematic = false;
            _body.linearVelocity = Vector3.zero;
            _body.angularVelocity = Vector3.zero;
            _body.position = position;
            _body.rotation = rotation;
            _charge = Mathf.Max(1f, batteryCapacity);
            _health = Mathf.Max(1f, maxHealth);
            _body.WakeUp();
        }

        private static bool IsPositiveFinite(float value) => value > 0f && !float.IsInfinity(value) && !float.IsNaN(value);

        private void OnDestroy()
        {
            if (_slidingContactMaterial != null) Destroy(_slidingContactMaterial);
        }
    }
}
