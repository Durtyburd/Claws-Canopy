using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>Concealment trigger for the isolated yard; overlapping volumes are counted on the server player.</summary>
    [RequireComponent(typeof(Collider))]
    public sealed class PrototypeGrass : MonoBehaviour
    {
        private void OnTriggerEnter(Collider other) { other.GetComponent<PrototypePlayer>()?.EnterGrass(); }
        private void OnTriggerExit(Collider other) { other.GetComponent<PrototypePlayer>()?.ExitGrass(); }
    }
}
