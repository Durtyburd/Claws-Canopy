using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Static forest only. SuppliedAssetRosterBuilder records the world transforms of each
    /// normalized LOD at authoring time. Re-bake after moving plants. Trunks and grass
    /// triggers stay in the scene for physics, independent of the local camera.
    /// </summary>
    public sealed class ForestInstances : MonoBehaviour
    {
        [Serializable]
        sealed class Batch
        {
            public Mesh mesh;
            public Material material;
            public Matrix4x4[] transforms;
            [NonSerialized] public Matrix4x4[] visible;
            [NonSerialized] public int count;
        }

        [SerializeField] Batch[] batches;
        [SerializeField] Vector3[] trees, ferns, secondTrees;
        [SerializeField] Renderer[] originals;
        Vector3 lastEye;
        bool sorted;
        public int TreesDrawn { get; private set; }
        public int SecondTreesDrawn { get; private set; }
        public int FernsDrawn { get; private set; }

#if UNITY_EDITOR
        // One single-material mesh per level is the import contract for all supplied GLBs.
        public void Bake()
        {
            var positions = new[] { new List<Vector3>(), new List<Vector3>(), new List<Vector3>() };
            batches = new Batch[9];
            var matrices = new List<Matrix4x4>[9];
            var renderers = new List<Renderer>();
            for (int i = 0; i < batches.Length; i++) matrices[i] = new List<Matrix4x4>();
            foreach (var group in GetComponentsInChildren<LODGroup>())
            {
                var levels = group.GetLODs();
                if (levels.Length != 3) throw new InvalidOperationException("Expected three vegetation levels");
                int kind = group.transform.lossyScale.y > 10f ? 0 : 1;
                // Keep the two distinct tree meshes in separate instancing batches.
                if (kind==0 && batches[0]!=null && levels[0].renderers[0].GetComponent<MeshFilter>().sharedMesh!=batches[0].mesh)
                    kind=2;
                positions[kind].Add(group.transform.position);
                for (int level = 0; level < 3; level++)
                {
                    int i = kind * 3 + level;
                    if (levels[level].renderers.Length != 1) throw new InvalidOperationException("Unexpected vegetation renderer count");
                    var renderer = levels[level].renderers[0];
                    var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                    var material = renderer.sharedMaterial;
                    if (batches[i] == null) batches[i] = new Batch { mesh = mesh, material = material };
                    if (mesh.subMeshCount != 1 || mesh != batches[i].mesh || material != batches[i].material || !material.enableInstancing)
                        throw new InvalidOperationException("Vegetation must share one instanced material and mesh per level");
                    matrices[i].Add(renderer.transform.localToWorldMatrix);
                    renderers.Add(renderer);
                }
            }
            trees = positions[0].ToArray();
            ferns = positions[1].ToArray();
            secondTrees = positions[2].ToArray();
            Debug.Log($"Instanced redwood groups: {trees.Length} and {secondTrees.Length}");
            if (trees.Length == 0 || ferns.Length == 0 || secondTrees.Length == 0) throw new InvalidOperationException("Empty forest layer");
            for (int i = 0; i < batches.Length; i++) batches[i].transforms = matrices[i].ToArray();
            originals = renderers.ToArray();
        }
#endif

        void OnEnable()
        {
            // Keep ordinary Unity LODs as a fallback on hardware without instancing.
            if (originals == null || !SystemInfo.supportsInstancing) { enabled = false; return; }
            foreach (var r in originals) r.forceRenderingOff = true;
            foreach (var b in batches) b.visible = new Matrix4x4[b.transforms.Length];
            sorted = false;
        }

        void OnDisable()
        {
            if (originals != null)
                foreach (var r in originals) if (r != null) r.forceRenderingOff = false;
        }

        void LateUpdate()
        {
            var camera = Camera.main;
            if (camera == null) return;
            var eye = camera.transform.position;
            if (!sorted || (eye - lastEye).sqrMagnitude >= 4f)
            {
                sorted = true;
                lastEye = eye;
                foreach (var b in batches) b.count = 0;
                // Keep the intact root flare until distance haze hides the simplified sections.
                TreesDrawn = Sort(trees, 0, 86, 155, 265);
                SecondTreesDrawn = batches.Length >= 9 ? Sort(secondTrees,6,86,155,265) : 0;
                TreesDrawn += SecondTreesDrawn;
                FernsDrawn = Sort(ferns, 3, 9, 26, 65);
            }
            for (int i = 0; i < batches.Length; i++)
            {
                var b = batches[i];
                var rp = new RenderParams(b.material) { camera = camera, receiveShadows = true,
                    shadowCastingMode = i == 0 || i == 6 ? ShadowCastingMode.On : ShadowCastingMode.Off };
                // With nonuniform scales Unity also supplies inverse matrices.
                for (int start = 0; start < b.count; start += 500)
                    Graphics.RenderMeshInstanced(rp, b.mesh, 0, b.visible, Mathf.Min(500, b.count - start), start);
            }
        }

        // Metres from the local camera. Turning in place needs no rebuild.
        int Sort(Vector3[] sites, int first, float near, float middle, float limit)
        {
            int count = 0;
            for (int i = 0; i < sites.Length; i++)
            {
                float d = (sites[i] - lastEye).sqrMagnitude;
                if (d > limit * limit) continue;
                var b = batches[first + (d < near * near ? 0 : d < middle * middle ? 1 : 2)];
                b.visible[b.count++] = b.transforms[i];
                count++;
            }
            return count;
        }
    }
}
