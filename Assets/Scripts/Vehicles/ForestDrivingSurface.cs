using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>Authored by ForestRidgeRoad on the forest and logging tracks only.
    /// 0 is firm road, 1 is deep understory. Ignore the flat supports below the top contact.</summary>
    public sealed class ForestDrivingSurface : MonoBehaviour
    {
        public bool forest;
        public bool curved;
        public float Resistance(RaycastHit contact)
        {
            if (forest) return 1;
            var b = contact.collider.bounds;
            bool alongX = b.size.x>b.size.z;
            float lateral = curved ? contact.textureCoord2.x :
                alongX ? contact.point.z-b.center.z : contact.point.x-b.center.x;
            return Mathf.SmoothStep(0,1,Mathf.InverseLerp(3.4f,6.2f,Mathf.Abs(lateral)));
        }
    }
}
