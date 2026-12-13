using System.Collections.Generic;
using ClawCanopy.Prototype;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClawCanopy.EditorTools
{
    /// <summary>Bake the playable forest floor onto terrain, leaving roadbeds and rock aprons open.</summary>
    internal static class ForestMeadowBuilder
    {
        internal static List<Bounds> Obstacles(Scene scene)
        {
            var result = new List<Bounds>();
            foreach (var root in scene.GetRootGameObjects())
            foreach (var collider in root.GetComponentsInChildren<Collider>())
            {
                if (!collider.enabled || collider.isTrigger || collider.attachedRigidbody) continue;
                var b = collider.bounds;
                if (b.size.y < 0.18f || b.size.y > 20 || b.size.x > 25 || b.size.z > 25) continue;
                result.Add(b);
            }
            return result;
        }

        internal static float Clearance(List<Bounds> obstacles, Vector3 p)
        {
            float d = 2.4f;
            foreach (var b in obstacles)
            {
                float dx = Mathf.Abs(p.x - b.center.x) - b.extents.x;
                if (dx >= d) continue;
                d = Mathf.Min(d, Mathf.Max(dx, Mathf.Abs(p.z - b.center.z) - b.extents.z));
            }
            return Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.65f, 2.4f, d));
        }

        internal static void Bake(Transform parent, Collider[] terrain, List<Bounds> roads,
            List<Bounds> stones, Material sedge)
        {
            var meadow = parent.gameObject.AddComponent<ForestMeadow>();
            meadow.sedge = sedge;
            meadow.fan = Cluster();
            var cells = new Dictionary<Vector2Int,List<Vector4>>();
            var rng = new System.Random(37003);
            float Jitter() => (float)rng.NextDouble() - 0.5f;
            bool Soil(float x, float z, out Vector3 p)
            {
                p = default;
                if (Mathf.Abs(z - 70) < 10) return false;
                foreach (var b in roads)
                    if (Mathf.Abs(x-b.center.x) < b.extents.x && Mathf.Abs(z-b.center.z) < b.extents.z) return false;
                foreach (var ground in terrain)
                    if (ground.Raycast(new Ray(new Vector3(x,100,z),Vector3.down),out var hit,150))
                    { p = hit.point; return true; }
                return false;
            }
            void Plant(Vector3 p, float height)
            {
                var key = new Vector2Int(Mathf.FloorToInt(p.x/16),Mathf.FloorToInt(p.z/16));
                if (!cells.TryGetValue(key,out var list)) cells[key] = list = new List<Vector4>();
                list.Add(new Vector4(p.x,p.y - 0.035f,p.z,height));
            }
            // Jittered grass clumps, with smaller blades beside physical obstacles.
            for (int x = -143; x < 144; x++)
            for (int z = -25; z < 166; z++)
            {
                if (!Soil(x + Jitter(), z + Jitter(), out var p)) continue;
                float noise = Mathf.PerlinNoise(p.x * 0.09f + 35,p.z * 0.09f + 10);
                float h = (0.15f + noise * 0.58f + Jitter() * 0.15f) * Clearance(stones,p);
                if (h > 0.1f) Plant(p,h);
            }
            // Only create a concealment volume when every sample fits the terrain.
            int patches = 0;
            var sites = new List<Vector3>();
            for (int x = -130; x < 140; x += 17)
            for (int z = -18; z < 162; z += 16)
            {
                float cx = x + Jitter()*7, cz = z + Jitter()*7;
                if (!Soil(cx,cz,out var center)) continue;
                int radius = patches % 3 == 1 ? 3 : 6;
                float height = radius == 3 ? 1.48f : 2.48f;
                sites.Clear();
                bool clear = true;
                for (int i = -radius; i <= radius && clear; i++)
                for (int j = -radius; j <= radius; j++)
                {
                    if (!Soil(cx+i*0.5f,cz+j*0.5f,out var p) || Mathf.Abs(p.y-center.y)>0.28f || Clearance(stones,p)<1)
                    { clear=false; break; }
                    sites.Add(p);
                }
                if (!clear) continue;
                foreach (var p in sites) Plant(p, height * (1.04f + Jitter()*0.18f));
                var patch = new GameObject("Tall grass " + ++patches);
                patch.transform.SetParent(parent,false);
                patch.transform.position = center;
                var box = patch.AddComponent<BoxCollider>();
                box.size = new Vector3(radius,height,radius);
                box.center = Vector3.up * height * 0.5f;
                box.isTrigger = true;
                patch.AddComponent<PrototypeGrass>();
            }
            var groups = new List<ForestMeadow.Cell>();
            foreach (var pair in cells)
                groups.Add(new ForestMeadow.Cell { center = new Vector3(pair.Key.x*16+8,0,pair.Key.y*16+8),
                    sites = pair.Value.ToArray() });
            meadow.cells = groups.ToArray();
            ForestFloorBuilder.Bake(parent,terrain,stones,meadow);
            if (patches < 2) throw new System.InvalidOperationException("Insufficient grass cover.");
            Debug.Log($"Forest meadow baked {patches} tall patches across {groups.Count} cells.");
        }

        // One shared tuft instead of storing tens of thousands of duplicated blade meshes.
        private static Mesh Cluster()
        {
            const string path = "Assets/Art/Vegetation/MeadowFan.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!mesh) { mesh = new Mesh { name = "Meadow tuft" }; AssetDatabase.CreateAsset(mesh,path); }
            var v = new Vector3[72];
            var indices = new int[v.Length];
            for (int i = 0; i < v.Length; i += 3)
            {
                float a = (i/3) * 2.4f;
                var radial = new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                var foot = radial * (0.06f + (i%7)*0.065f);
                var width = new Vector3(-radial.z,0,radial.x) * (0.045f + (i%5)*0.009f);
                v[i] = foot - width; v[i+1] = foot + width;
                v[i+2] = foot + radial * 0.18f + Vector3.up * (0.65f + (i%8)*0.05f);
                indices[i]=i; indices[i+1]=i+1; indices[i+2]=i+2;
            }
            mesh.Clear(); mesh.vertices=v; mesh.triangles=indices;
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); EditorUtility.SetDirty(mesh);
            return mesh;
        }
    }
}
