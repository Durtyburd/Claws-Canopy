using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>Host-owned delivery area. Requires a trigger collider and a run ledger in the scene.</summary>
    [RequireComponent(typeof(Collider))]
    public sealed class PrototypeDeliveryBay : MonoBehaviour
    {
        private PrototypeRun _run;
        private void Start() { _run = FindAnyObjectByType<PrototypeRun>(FindObjectsInactive.Include); }
        private void OnTriggerStay(Collider other)
        {
            if (NetworkClient.active && !NetworkServer.active) return;
            if (_run == null) _run = FindAnyObjectByType<PrototypeRun>(FindObjectsInactive.Include);
            var cargo = other.GetComponentInParent<PrototypeCarcass>();
            if (cargo != null) cargo.TryDeliver(_run);
        }
    }
}
