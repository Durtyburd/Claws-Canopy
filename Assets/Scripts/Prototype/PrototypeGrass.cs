using System.Collections.Generic;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>Real grass patches. Players use the existing visibility meter. An animal
    /// may wait in ambush only when its oriented standing footprint fits a single patch.</summary>
    [RequireComponent(typeof(Collider))]
    public sealed class PrototypeGrass : MonoBehaviour
    {
        private static readonly HashSet<PrototypeGrass> Patches = new();
        private Collider _volume;
        private void OnEnable() { _volume = GetComponent<Collider>(); Patches.Add(this); }
        private void OnDisable() => Patches.Remove(this);
        private void OnTriggerEnter(Collider other) { other.GetComponent<PrototypePlayer>()?.EnterGrass(); }
        private void OnTriggerExit(Collider other) { other.GetComponent<PrototypePlayer>()?.ExitGrass(); }

        public static bool CanAmbush(PrototypeCarcass animal) => FindAmbushPatch(animal) != null;

        /// <summary>Resolve the actual shelter once per perception tick. A stalk must fit
        /// inside this patch, even if an adjacent volume would accept the next step.</summary>
        public static PrototypeGrass FindAmbushPatch(PrototypeCarcass animal)
        {
            foreach (var patch in Patches)
            {
                if (!patch._volume.enabled) continue;
                var bounds = patch._volume.bounds;
                var position = animal.transform.position;
                if (!bounds.Contains(new Vector3(position.x,bounds.center.y,position.z))) continue;
                if (Fits(bounds, position, animal.transform.forward, animal.FittedDimensionsMetres, animal.SpeciesKey))
                    return patch;
            }
            return null;
        }

        public bool ContainsPose(PrototypeCarcass animal, Vector3 feet, Vector3 forward)
        {
            return isActiveAndEnabled && _volume.enabled &&
                Fits(_volume.bounds, feet, forward, animal.FittedDimensionsMetres, animal.SpeciesKey);
        }

        public static bool Fits(Bounds patch, Vector3 feet, Vector3 forward, Vector3 size, string species)
        {
            Vector3 offset = feet - patch.center;
            if (feet.y < patch.min.y - 0.3f || feet.y > patch.max.y ||
                Mathf.Abs(offset.x) > patch.extents.x || Mathf.Abs(offset.z) > patch.extents.z) return false;
            // The requested Iguanodon exception changes behaviour only. Never erase visible geometry.
            if (species == "Iguanodon") return true;
            float x = Mathf.Abs(forward.x), z = Mathf.Abs(forward.z);
            return Mathf.Max(patch.min.y, feet.y) + size.y <= patch.max.y &&
                2 * Mathf.Abs(offset.x) + size.x*z + size.z*x <= patch.size.x &&
                2 * Mathf.Abs(offset.z) + size.x*x + size.z*z <= patch.size.z;
        }
    }
}
