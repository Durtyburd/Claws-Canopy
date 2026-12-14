using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Recoverable prototype cargo. Attach to a network root with a Rigidbody and simple colliders.
    /// The server owns claims, securing and delivery; visual rigs can be replaced without changing identity.
    /// </summary>
    [RequireComponent(typeof(Rigidbody), typeof(NetworkIdentity))]
    public sealed class PrototypeCarcass : NetworkBehaviour
    {
        [SerializeField, Min(1)] private int value = 80;
        [SerializeField] private bool isLarge;
        [SerializeField, Tooltip("Authored species dimensions used by recovery clearance; source art keeps uniform proportions.")]
        private CreatureScaleProfile scaleProfile;
        [SerializeField, Tooltip("Measured standing art bounds in metres; used to keep development spawns clear of geometry.")]
        private Vector3 fittedDimensions = new Vector3(1.4f, 1.8f, 3f);
        [SyncVar] private string cargoId;
        [SyncVar] private bool delivered;
        [SyncVar] private bool attached;
        [SyncVar] private bool secured;
        [SyncVar] private uint ownerId;
        private Rigidbody _body;
        private Rigidbody[] _parts;

        // Give every segment the same acceleration. The mass-weighted velocity
        // filters swinging feet and tails without steering individual bones.
        internal void PullTowards(Vector3 point,float slack,float speed,float limit,bool lift)
        {
            if(!CanMutate || Body.isKinematic || delivered) return;
            Vector3 offset=point-Body.worldCenterOfMass;
            if(!lift) offset.y=0;
            float distance=offset.magnitude;
            if(distance<=slack) return; // A slack line cannot push cargo.
            _parts ??= GetComponentsInChildren<Rigidbody>();
            Vector3 momentum=Vector3.zero;
            float mass=0;
            foreach(var part in _parts)
            {
                if(!part || part.isKinematic) continue;
                momentum+=part.linearVelocity*part.mass;
                mass+=part.mass;
            }
            if(mass<=0) return;
            Vector3 direction=offset/distance;
            float closing=Vector3.Dot(momentum/mass,direction);
            float target=Mathf.Min(speed,(distance-slack)*2.4f);
            float tension=Mathf.Clamp((target-closing)*10f,0,limit);
            if(tension<=0) return;
            // A small bias at the torso naturally turns a trailing body.
            foreach(var part in _parts)
                if(part && !part.isKinematic)
                    part.AddForce(direction*(tension*(part==Body ? 1f : .92f)),ForceMode.Acceleration);
        }

        // Existing prefabs were authored with a fixed 8 cm tolerance even
        // for a one-metre Compy. Scale the limit and apply solver settings
        // at runtime because Unity does not serialize per-body iterations.
        internal void PrepareArticulation()
        {
            _parts=GetComponentsInChildren<Rigidbody>();
            float tolerance=Mathf.Clamp(BodyLengthMetres*.003f,.004f,.018f);
            foreach(var part in _parts)
            {
                part.solverIterations=16;
                part.solverVelocityIterations=6;
                if(!part.TryGetComponent<ConfigurableJoint>(out var joint)) continue;
                joint.projectionDistance=tolerance;
                joint.projectionAngle=4;
                // Preserve the animated pivot at handoff. A bind-pose anchor
                // can pull an offset hip or neck apart when the clip stops.
                joint.connectedAnchor=joint.connectedBody.transform.InverseTransformPoint(part.transform.position);
                bool spine=part.name.StartsWith("Spine");
                bool hinge=part.name.StartsWith("Knee") || part.name.StartsWith("Ankle");
                bool hip=part.name.StartsWith("Hip");
                float bend=spine ? 9 : hinge ? 27 : hip ? 19 : 16;
                float swing=spine ? 8 : hinge ? 12 : hip ? 16 : 17;
                joint.lowAngularXLimit=new SoftJointLimit {limit=-bend};
                joint.highAngularXLimit=new SoftJointLimit {limit=bend};
                joint.angularYLimit=joint.angularZLimit=new SoftJointLimit {limit=swing};
                joint.rotationDriveMode=RotationDriveMode.Slerp;
                joint.slerpDrive=new JointDrive { positionSpring=2f*part.mass,
                    positionDamper=.45f*part.mass, maximumForce=4f*part.mass };
            }
        }
        // Only unclaimed corpses can be fed on. Keep the last remains recoverable.
        [SyncVar] private bool naturalKill;
        [SyncVar] private byte meals;
        public int Value => Mathf.Max(1,Mathf.RoundToInt(value*((naturalKill ? .75f : 1f)-meals*.15f)));
        internal bool Edible => !delivered && !secured && !attached && meals<4 &&
            TryGetComponent<PrototypeHuntTarget>(out var target) && target.IsDead;
        internal void WildlifeKill() { if (CanMutate) naturalKill=true; }
        internal bool TryFeed()
        {
            if (!CanMutate || !Edible) return false;
            meals++;
            return true;
        }
        public bool IsLarge => isLarge;
        public string SpeciesKey => scaleProfile != null ? scaleProfile.ProfileKey : (isLarge ? "Iguanodon" : "Raptor");
        public float BodyLengthMetres => scaleProfile != null && scaleProfile.BodyLength > 0 ? scaleProfile.BodyLength : (isLarge ? 6.5f : 3f);
        public Vector3 FittedDimensionsMetres => fittedDimensions;
        public bool IsDelivered => delivered;
        public bool IsAttached => attached;
        public bool IsSecured => secured;
        /// <summary>Tests the exclusive server cargo claim shared by winch and on-foot drag.</summary>
        public bool IsClaimedBy(uint claimant) => attached && ownerId == claimant;
        public string CargoId => cargoId;
        public Rigidbody Body => _body != null ? _body : (_body = GetComponent<Rigidbody>());
        private bool CanMutate => isServer || (!NetworkServer.active && !NetworkClient.active);

        private void Awake() { _body = GetComponent<Rigidbody>(); }
        public override void OnStartServer() { cargoId = System.Guid.NewGuid().ToString("N"); }
        // Remote kinematic bodies can report their pivot as worldCenterOfMass.
        // For a single root capsule its geometric center is also its mass center.
        // Leave compound bodies, authority and all physics calculations alone.
        private CapsuleCollider _remoteRootCapsule;
        internal Vector3 RecoveryCenter
        {
            get
            {
                var shape = _remoteRootCapsule;
                if (isClient && !isServer && shape && shape.enabled && !shape.isTrigger &&
                    shape.gameObject.activeInHierarchy && shape.attachedRigidbody == Body)
                    return shape.transform.TransformPoint(shape.center);
                return Body.worldCenterOfMass;
            }
        }

        public override void OnStartClient()
        {
            _remoteRootCapsule = null;
            if (!isServer) Body.isKinematic = true;
        }

        internal void CacheRecoveryCenter()
        {
            _remoteRootCapsule = null;
            if (!isClient || isServer) return;
            // Wait for hull activation so disabled placeholders cannot make
            // a single live root shape look like a compound body.
            foreach (var shape in GetComponentsInChildren<Collider>())
            {
                if (!shape.enabled || !shape.gameObject.activeInHierarchy || shape.isTrigger ||
                    shape is CharacterController || shape.attachedRigidbody != Body) continue;
                if (_remoteRootCapsule || !(shape is CapsuleCollider capsule))
                {
                    _remoteRootCapsule = null;
                    return;
                }
                _remoteRootCapsule = capsule;
            }
        }

        /// <summary>Builder configuration, before networking starts.</summary>
        public void Configure(int price, bool large) { value = Mathf.Max(1, price); isLarge = large; }

        /// <summary>Editor prefab setup; recovery reads dimensions from the same authored profile as art.</summary>
        public void ConfigureScale(CreatureScaleProfile profile, Vector3 dimensions)
        {
            scaleProfile = profile;
            fittedDimensions = Vector3.Max(dimensions, Vector3.one * 0.1f);
        }

        /// <summary>Atomically claim a free carcass for a truck; zero is allowed for an offline truck.</summary>
        public bool TryClaim(uint claimant)
        {
            if (!CanMutate || delivered || attached || (TryGetComponent<PrototypeHuntTarget>(out var target) && !target.IsDead)) return false;
            if (string.IsNullOrEmpty(cargoId)) cargoId = System.Guid.NewGuid().ToString("N");
            ownerId = claimant; attached = true;
            return true;
        }

        // Change owners without exposing the held body as loose cargo.
        internal bool TryTransferClaim(uint expectedOwner, uint newOwner)
        {
            if (!CanMutate || delivered || secured || expectedOwner == 0 || newOwner == 0 ||
                expectedOwner == newOwner || !IsClaimedBy(expectedOwner)) return false;
            ownerId = newOwner;
            return true;
        }

        public void SetSecured(bool state)
        {
            if (!CanMutate || delivered || (state && !attached)) return;
            secured = state;
            if (state && !Body.isKinematic) { Body.linearVelocity = Vector3.zero; Body.angularVelocity = Vector3.zero; }
            Body.isKinematic = state;
            GetComponent<PrototypeCreatureRagdoll>()?.RefreshTransportState();
        }

        public void ReleaseClaim()
        {
            if (!CanMutate || delivered) return;
            secured = false; attached = false; ownerId = 0; Body.isKinematic = false;
            GetComponent<PrototypeCreatureRagdoll>()?.RefreshTransportState();
        }

        /// <summary>Delivery only commits after the ledger accepts this body's unique receipt.</summary>
        public bool TryDeliver(PrototypeRun run)
        {
            if (!CanMutate || delivered || run == null || !run.IsNightActive) return false;
            if (TryGetComponent<PrototypeHuntTarget>(out var target) && !target.IsDead) return false;
            if (string.IsNullOrEmpty(cargoId)) cargoId = System.Guid.NewGuid().ToString("N");
            bool contract = run.MatchesContract(SpeciesKey);
            if (!run.TryDeliver(cargoId, Value, contract)) return false;
            if (contract) run.CloseContract();
            delivered = true; secured = false; attached = false;
            if (NetworkServer.active) NetworkServer.Destroy(gameObject); else Destroy(gameObject);
            return true;
        }
    }
}
