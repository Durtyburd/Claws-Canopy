using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Enables authored, bone-aligned compound collision when a target dies. The existing cargo
    /// Rigidbody remains the sole authority/transport body; these are not independent ragdoll joints.
    /// Living locomotion uses the CharacterController, avoiding collisions with its own visual rig.
    /// Full articulated ragdolls can reuse this collider fit in a subsequent physics integration.
    /// </summary>
    [RequireComponent(typeof(PrototypeHuntTarget), typeof(Rigidbody))]
    public sealed class PrototypeCorpseHull : MonoBehaviour
    {
        [SerializeField] private Collider[] corpseColliders;
        private PrototypeHuntTarget _target;
        private Rigidbody _body;
        private bool _active;

        private void Awake()
        {
            _target = GetComponent<PrototypeHuntTarget>();
            _body = GetComponent<Rigidbody>();
            SetEnabled(false);
        }

        /// <summary>Editor builder assignment; all supplied colliders start disabled for live movement.</summary>
        public void Configure(Collider[] colliders)
        {
            corpseColliders = colliders;
            SetEnabled(false);
        }

        /// <summary>Called before server death impulse; clients also enable their matching query hull.</summary>
        public void Activate()
        {
            if (_active) return;
            _active = true;
            SetEnabled(true);
            if (_body == null) _body = GetComponent<Rigidbody>();
            _body.ResetCenterOfMass();
            _body.ResetInertiaTensor();
        }

        private void LateUpdate()
        {
            if (!_active && _target != null && _target.IsDead) Activate();
        }

        private void SetEnabled(bool enabled)
        {
            if (corpseColliders == null) return;
            foreach (var collider in corpseColliders)
                if (collider != null) collider.enabled = enabled;
        }
    }
}
