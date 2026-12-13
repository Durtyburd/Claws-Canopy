using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClawCanopy.Prototype
{
    /// <summary>Static clumps are grouped into small world cells at authoring time.
    /// Only nearby cells submit draws. Grass has no per-blade behaviours or collision.</summary>
    public sealed class ForestMeadow : MonoBehaviour
    {
        [Serializable]
        public class Cell
        {
            public Vector3 center;
            public Vector4[] sites;
            [NonSerialized] public Matrix4x4[] instances;
        }

        public Cell[] cells;
        public Mesh fan;
        public Material sedge;
        public int VisibleSites { get; private set; }

        private void LateUpdate()
        {
            var camera = Camera.main;
            if (!camera || !SystemInfo.supportsInstancing) return;
            var parameters = new RenderParams(sedge) { camera = camera, receiveShadows = true,
                shadowCastingMode = ShadowCastingMode.Off };
            var eye = camera.transform.position;
            VisibleSites = 0;
            foreach (var cell in cells)
            {
                if ((cell.center - eye).sqrMagnitude > 78 * 78) continue;
                if (cell.instances == null)
                {
                    cell.instances = new Matrix4x4[cell.sites.Length];
                    for (int i = 0; i < cell.sites.Length; i++)
                    {
                        Vector4 p = cell.sites[i];
                        float breadth = Mathf.Clamp(p.w * 1.25f, 0.72f, 1.32f);
                        cell.instances[i] = Matrix4x4.TRS(new Vector3(p.x,p.y,p.z),
                            Quaternion.Euler(0, i * 137.51f, 0), new Vector3(breadth,p.w,breadth));
                    }
                }
                for (int i = 0; i < cell.instances.Length; i += 500)
                    Graphics.RenderMeshInstanced(parameters, fan, 0, cell.instances,
                        Mathf.Min(500, cell.instances.Length - i), i);
                VisibleSites += cell.instances.Length;
            }
        }
    }
}
