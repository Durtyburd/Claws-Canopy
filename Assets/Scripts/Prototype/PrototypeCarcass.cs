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
        public override void OnStartClient() { if (!isServer) Body.isKinematic = true; }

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
