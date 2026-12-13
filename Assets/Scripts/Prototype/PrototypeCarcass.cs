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
        [SyncVar] private string cargoId;
        [SyncVar] private bool delivered;
        [SyncVar] private bool attached;
        [SyncVar] private bool secured;
        [SyncVar] private uint ownerId;
        private Rigidbody _body;
        public int Value => value;
        public bool IsLarge => isLarge;
        public bool IsDelivered => delivered;
        public bool IsAttached => attached;
        public bool IsSecured => secured;
        public string CargoId => cargoId;
        public Rigidbody Body => _body != null ? _body : (_body = GetComponent<Rigidbody>());
        private bool CanMutate => isServer || (!NetworkServer.active && !NetworkClient.active);

        private void Awake() { _body = GetComponent<Rigidbody>(); }
        public override void OnStartServer() { cargoId = System.Guid.NewGuid().ToString("N"); }
        public override void OnStartClient() { if (!isServer) Body.isKinematic = true; }

        /// <summary>Builder configuration, before networking starts.</summary>
        public void Configure(int price, bool large) { value = Mathf.Max(1, price); isLarge = large; }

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
            if (state) { Body.linearVelocity = Vector3.zero; Body.angularVelocity = Vector3.zero; }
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
            if (!run.TryDeliver(cargoId, value)) return false;
            delivered = true; secured = false; attached = false;
            if (NetworkServer.active) NetworkServer.Destroy(gameObject); else Destroy(gameObject);
            return true;
        }
    }
}
