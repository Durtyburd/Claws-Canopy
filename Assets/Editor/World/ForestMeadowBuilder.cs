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
                float h = (0.26f + noise * 0.95f + Jitter() * 0.24f) * Clearance(stones,p);
                if (h > 0.1f) Plant(p,h);
            }
            // Reject tree bases separately from rocks. A leaning redwood's full bounds
            // include the distant crown, while only its foot can obstruct a hiding spot.
            var trunks = new List<Bounds>();
            foreach (var trunk in parent.GetComponentsInChildren<CapsuleCollider>())
            {
                if (trunk.isTrigger || !trunk.enabled || trunk.bounds.size.y < 20) continue;
                float diameter = 2 * trunk.radius * Mathf.Max(trunk.transform.lossyScale.x, trunk.transform.lossyScale.z);
                trunks.Add(new Bounds(trunk.transform.position, new Vector3(diameter,1,diameter)));
            }

            // Jitter one centre per 12 m cell. Try a 3 m crouching pocket when a
            // 6 m ambush bed would overlap a slope, road, trunk or obstacle apron.
            int patches = 0, ambushBeds = 0;
            var sites = new List<Vector3>(169);
            bool FitsBed(Vector3 center, int side)
            {
                sites.Clear();
                foreach (var trunk in trunks)
                    if (Mathf.Abs(center.x-trunk.center.x) < trunk.extents.x + side*0.5f &&
                        Mathf.Abs(center.z-trunk.center.z) < trunk.extents.z + side*0.5f) return false;
                for (int i = -side; i <= side; i++)
                for (int j = -side; j <= side; j++)
                {
                    if (!Soil(center.x+i*0.5f,center.z+j*0.5f,out var p) ||
                        Mathf.Abs(p.y-center.y)>0.28f || Clearance(stones,p)<1) return false;
                    sites.Add(p);
                }
                return true;
            }
            for (int x = -136; x <= 136; x += 12)
            for (int z = -20; z <= 160; z += 12)
            {
                float cx = x + Jitter()*5.5f, cz = z + Jitter()*5.5f;
                if (!Soil(cx,cz,out var center)) continue;
                int side = FitsBed(center,6) ? 6 : 3;
                if (side == 3 && !FitsBed(center,3)) continue;
                if (side == 6) ambushBeds++;
                float height = side == 3 ? 1.48f : 2.48f;
                foreach (var p in sites) Plant(p, height * (1.04f + Jitter()*0.18f));

                // Only the dense core grants stealth. Surround it with irregular,
                // progressively shorter tufts so the trigger outline is hard to see.
                int extent = side + 4;
                for (int i = -extent; i <= extent; i++)
                for (int j = -extent; j <= extent; j++)
                {
                    if (Mathf.Abs(i)<=side && Mathf.Abs(j)<=side) continue;
                    float dx = i*0.5f + Jitter()*0.36f, dz = j*0.5f + Jitter()*0.36f;
                    if (!Soil(cx+dx,cz+dz,out var p)) continue;
                    float distance = new Vector2(Mathf.Max(0,Mathf.Abs(dx)-side*0.5f),
                        Mathf.Max(0,Mathf.Abs(dz)-side*0.5f)).magnitude;
                    float spread = 0.75f + 1.65f*Mathf.PerlinNoise(p.x*0.39f+70,p.z*0.39f+30);
                    float fade = Mathf.SmoothStep(1,0,distance/spread);
                    float h = (0.22f + fade*height*0.65f) * Clearance(stones,p);
                    if (fade>0.05f && h>0.15f) Plant(p,h);
                }
                var patch = new GameObject("Tall grass " + ++patches);
                patch.transform.SetParent(parent,false);
                patch.transform.position = center;
                var box = patch.AddComponent<BoxCollider>();
                box.size = new Vector3(side,height,side);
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
            // Start one northern raptor in the closest usable bed to its clearing.
            // Keep the walk-in pocket and the other hunt starts unchanged.
            var hunt=GameObject.Find("Forest hunt locations/Small hunt 2");
            float nearest=18f;
            if (hunt)
            {
                foreach (var grass in parent.GetComponentsInChildren<PrototypeGrass>())
                {
                    var volume=grass.GetComponent<BoxCollider>();
                    if (!volume || volume.size.x<6) continue;
                    var site=grass.transform.position;
                    float d=Vector3.Distance(site,new Vector3(-60,0,109));
                    if (d>=nearest || Physics.CheckCapsule(site+Vector3.up*0.75f,site+Vector3.up*1.4f,
                        0.55f,~0,QueryTriggerInteraction.Ignore)) continue;
                    nearest=d;
                    hunt.transform.position=site+Vector3.up*0.15f;
                }
            }
            if (patches < 2) throw new System.InvalidOperationException("Insufficient grass cover.");
            Debug.Log($"Forest meadow baked {patches} tall patches across {groups.Count} cells. " +
                $"{ambushBeds} large ambush beds and {patches-ambushBeds} crouching pockets.");
        }

        // One shared tuft instead of storing tens of thousands of duplicated blade meshes.
        private static Mesh Cluster()
        {
            const string path = "Assets/Art/Vegetation/MeadowFan.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!mesh) { mesh = new Mesh { name = "Meadow tuft" }; AssetDatabase.CreateAsset(mesh,path); }
            // Bend blades outward at the joint. Root shading and warmer tips keep
            // tall tufts from reading as identical spikes under the flashlight.
            var v = new Vector3[18*5];
            var uv = new Vector2[v.Length];
            var indices = new List<int>(18*9);
            for (int blade=0;blade<18;blade++)
            {
                int i=blade*5;
                float a=blade*2.4f;
                var radial=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                var foot=radial*(0.045f+(blade%7)*0.071f);
                var width=Vector3.Cross(Vector3.up,radial)*(0.034f+(blade%5)*0.009f);
                float h=0.56f+((blade*5)%9)*0.055f;
                var joint=foot+Vector3.up*(h*0.63f)+radial*0.077f;
                v[i]=foot-width; v[i+1]=foot+width;
                v[i+2]=joint-width*0.68f; v[i+3]=joint+width*0.68f;
                v[i+4]=foot+radial*(0.18f+0.34f*(1-h))+Vector3.up*h;
                uv[i]=uv[i+1]=Vector2.zero;
                uv[i+2]=uv[i+3]=new Vector2(0.55f,0);
                uv[i+4]=new Vector2(0.77f+0.07f*(blade%4),0);
                indices.AddRange(new[]{i,i+2,i+1,i+1,i+2,i+3,i+2,i+4,i+3});
            }
            mesh.Clear(); mesh.vertices=v; mesh.uv=uv; mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); EditorUtility.SetDirty(mesh);
            return mesh;
        }
    }
}
