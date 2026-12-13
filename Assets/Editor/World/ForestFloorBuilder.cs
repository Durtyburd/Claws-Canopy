using System.Collections.Generic;
using ClawCanopy.Prototype;
using UnityEditor;
using UnityEngine;

namespace ClawCanopy.EditorTools
{
    /// <summary>Visual understory only. Called after the meadow and physical cover are baked.
    /// Distances are metres. Each layer shares a single mesh, sorted into small instanced cells.</summary>
    internal static class ForestFloorBuilder
    {
        private const string Folder = "Assets/Art/Vegetation/";
        private sealed class Layer
        {
            private readonly Dictionary<Vector2Int,List<Vector4>> cells = new();
            internal void Plant(Vector3 point, float scale)
            {
                var key = new Vector2Int(Mathf.FloorToInt(point.x/12),Mathf.FloorToInt(point.z/12));
                if (!cells.TryGetValue(key,out var items)) cells[key] = items = new List<Vector4>();
                items.Add(new Vector4(point.x,point.y-0.025f,point.z,scale));
            }

            internal void Save(Transform root, string label, Mesh mesh, Material material, float range, float width)
            {
                var layer = new GameObject(label).AddComponent<ForestMeadow>();
                layer.transform.SetParent(root,false);
                layer.fan = mesh;
                layer.sedge = material;
                layer.drawDistance = range;
                layer.widthScale = width;
                var result = new List<ForestMeadow.Cell>();
                int count = 0;
                foreach (var pair in cells)
                {
                    count += pair.Value.Count;
                    result.Add(new ForestMeadow.Cell { center = new Vector3(pair.Key.x*12+6,0,pair.Key.y*12+6),
                        sites = pair.Value.ToArray() });
                }
                layer.cells = result.ToArray();
                Debug.Log($"Ground layer {label}: {count} planted sites.");
            }
        }

        internal static void Bake(Transform root, Collider[] terrain, List<Bounds> stones, ForestMeadow meadow)
        {
            // Keep the source terrain and all vendor materials unchanged.
            var turf = AssetDatabase.LoadAssetAtPath<Texture2D>(Folder+"LeafyGrass.jpg");
            if (!turf) throw new System.InvalidOperationException("Import LeafyGrass.jpg before grading.");
            foreach (var materialId in AssetDatabase.FindAssets("t:Material",new[]{"Assets/Art/ForestEnvironment/Materials"}))
            {
                var material=AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(materialId));
                if (!material || material.shader.name!="ClawCanopy/ForestGround") continue;
                material.SetTexture("_GrassTex",turf);
                EditorUtility.SetDirty(material);
            }
            const string palettePath=Folder+"BladeGradient.asset";
            var gradient=AssetDatabase.LoadAssetAtPath<Texture2D>(palettePath);
            if (!gradient)
            {
                gradient=new Texture2D(16,1,TextureFormat.RGBA32,false) {name="Blade gradient",wrapMode=TextureWrapMode.Clamp};
                AssetDatabase.CreateAsset(gradient,palettePath);
            }
            for (int i=0;i<16;i++) gradient.SetPixel(i,0,Color.Lerp(
                new Color(0.39f,0.49f,0.37f),new Color(1,0.96f,0.79f),i/15f));
            gradient.Apply();
            EditorUtility.SetDirty(gradient);
            var bladeMaterial=Palette("Bracken",new Color(0.43f,0.59f,0.24f));
            bladeMaterial.SetTexture("_BaseMap",gradient);
            meadow.sedge=bladeMaterial;
            var roads = new List<MeshCollider>();
            foreach (var obj in root.gameObject.scene.GetRootGameObjects())
            foreach (var road in obj.GetComponentsInChildren<MeshCollider>())
                if (road.name.StartsWith("Dirt route -")) roads.Add(road);
            var grass = new Layer();
            var litter = new Layer();
            var fringe = new Layer();
            var edgeRandom = new System.Random(85931);
            var leaves = new Layer();
            var ferns = new Layer();
            var random = new System.Random(7931);
            float Next() => (float)random.NextDouble();
            // Sample the solid surface, including bank slopes and the road shoulder.
            // Crossroads use the least planting allowed by either intersecting lane.
            for (int i=0; i<145000; i++)
            {
                float x = Next()*286-143, z = Next()*191-25;
                if (Mathf.Abs(z-70)<9f || (Mathf.Abs(x)<20 && z<13)) continue;
                var ray = new Ray(new Vector3(x,100,z),Vector3.down);
                Vector3 p = new Vector3(x,-100,z);
                bool level = false;
                foreach (var ground in terrain)
                    if (ground.Raycast(ray,out var hit,150)) { p=hit.point; level=hit.normal.y>0.999f; break; }
                if (p.y < -10) continue;
                float verge = 1;
                bool middle = false;
                foreach (var road in roads)
                {
                    var b = road.bounds;
                    if (Mathf.Abs(x-b.center.x)>b.extents.x || Mathf.Abs(z-b.center.z)>b.extents.z) continue;
                    if (!road.Raycast(ray,out var contact,150)) continue;
                    if (contact.point.y >= p.y) level = contact.normal.y > 0.999f;
                    p.y = Mathf.Max(p.y,contact.point.y);
                    bool alongX = b.size.x>b.size.z;
                    float along = alongX ? x : z;
                    float across = alongX ? z-b.center.z : x-b.center.x;
                    // Same meander as ForestGround so the tyre marks remain bare.
                    float bend = Mathf.Sin(along*0.027f+0.8f)*0.52f + Mathf.Sin(along*0.061f-0.4f)*0.24f;
                    float d = Mathf.Abs(across-bend);
                    bool curved = ForestRidgeRoad.Curved(road.name);
                    if (curved)
                    {
                        Vector3 centre = ForestRidgeRoad.Centre(road.name,along);
                        d = Mathf.Abs((alongX ? z-centre.z : x-centre.x)-bend);
                    }
                    float edge = curved ? 4 : Mathf.Min(b.extents.x,b.extents.z)*0.5f;
                    float t = Mathf.InverseLerp(edge-1.35f,edge+0.95f,d);
                    if (t < verge)
                    {
                        verge = t;
                        middle = d<0.31f && (curved || p.y>b.max.y-0.006f) && !road.name.Contains("turnout");
                    }
                }
                float clear = ForestMeadowBuilder.Clearance(stones,p);
                // Fallen leaves and ankle-high plants occupy the otherwise bare apron.
                // Keep all taller growth out of the driver's view of solid obstacles.
                if (verge > 0.12f)
                {
                    float fall = Mathf.PerlinNoise(x*0.36f+10,z*0.36f+33);
                    if (level && (fall > 0.55f || (clear<0.85f && edgeRandom.NextDouble()<0.62)))
                        litter.Plant(p+Vector3.up*0.042f,0.48f+(float)edgeRandom.NextDouble()*0.39f);
                    if (clear<0.8f && fall>0.27f)
                        fringe.Plant(p,0.12f+(float)edgeRandom.NextDouble()*0.14f);
                }
                if (clear < 0.04f) continue;
                float patch = Mathf.PerlinNoise(x*0.19f+84,z*0.19f+12);
                float lush = Mathf.PerlinNoise(x*0.068f+18,z*0.068f+64);
                if (verge <= 0)
                {
                    if (middle && patch>0.4f && clear>0.8f) grass.Plant(p,0.09f+Next()*0.12f);
                    continue;
                }
                float amount = Mathf.Clamp01(verge * clear * (0.4f+patch));
                if (Next()<amount)
                    grass.Plant(p,(0.18f+lush*0.84f+Next()*0.21f)*amount);
                if (amount<0.49f) continue;
                if (patch>0.42f && Next()<0.58f)
                    leaves.Plant(p,(0.51f+Next()*0.84f)*amount);
                if (verge>0.8f && clear>0.8f && lush>0.39f && patch>0.49f && Next()<0.22f)
                    ferns.Plant(p,0.7f+Next()*0.99f);
            }
            litter.Save(root,"Fallen leaves",LeafFall(),Palette("Rust",new Color(0.53f,0.325f,0.14f)),31,1);
            var rosette = Rosette();
            fringe.Save(root,"Low creeping groundcover",rosette,Palette("Moss",new Color(0.47f,0.55f,0.19f)),42,1.4f);
            var vergeMaterial=Palette("Verge",new Color(0.47f,0.59f,0.24f));
            vergeMaterial.SetTexture("_BaseMap",gradient);
            grass.Save(root,"Fine verge grass",meadow.fan,vergeMaterial,54,1.15f);
            leaves.Save(root,"Sorrel colonies",rosette,Palette("Sorrel",new Color(0.38f,0.61f,0.21f)),55,1.12f);
            // Reuse the supplied fern's lightweight mesh for the numerous small plants.
            foreach (var group in root.GetComponentsInChildren<LODGroup>())
            {
                if (group.transform.lossyScale.y>10) continue;
                var renderer = group.GetLODs()[2].renderers[0];
                ferns.Save(root,"Fern drifts",renderer.GetComponent<MeshFilter>().sharedMesh,renderer.sharedMaterial,46,1.36f);
                break;
            }
        }

        private static Material Palette(string label, Color tint)
        {
            string path = Folder+"Materials/"+label+".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat,path);
            }
            mat.SetColor("_BaseColor",tint);
            mat.SetFloat("_Smoothness",0.08f);
            mat.SetFloat("_Cull",0);
            mat.enableInstancing=true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // A handful of fallen leaves on one instanced mesh. The low raised ridge
        // keeps the silhouette readable under grazing light on uneven ground.
        private static Mesh LeafFall()
        {
            const string path = Folder+"LeafFall.asset";
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!mesh) { mesh=new Mesh {name="Forest duff"}; AssetDatabase.CreateAsset(mesh,path); }
            var v=new List<Vector3>();
            var triangles=new List<int>();
            for (int i=0;i<8;i++)
            {
                float a = i*2.4f;
                var mid = new Vector3(Mathf.Sin(a),0,Mathf.Cos(a))*(0.08f+i*0.056f);
                var along = new Vector3(Mathf.Sin(a*3),0,Mathf.Cos(a*3))*(0.056f+0.012f*(i%4));
                var side = Vector3.Cross(Vector3.up,along)*0.52f;
                int n=v.Count;
                v.Add(mid-along); v.Add(mid-side+Vector3.up*0.021f);
                v.Add(mid+along); v.Add(mid+side);
                triangles.AddRange(new[]{n,n+1,n+2,n,n+2,n+3});
            }
            mesh.Clear(); mesh.SetVertices(v); mesh.SetTriangles(triangles,0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); EditorUtility.SetDirty(mesh);
            return mesh;
        }

        // Fold each leaf along its midrib so the flashlight picks out alternating facets.
        private static Mesh Rosette()
        {
            const string path = Folder+"Sorrel.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!mesh) { mesh=new Mesh { name="Forest sorrel" }; AssetDatabase.CreateAsset(mesh,path); }
            var v = new List<Vector3>();
            var indices = new List<int>();
            for (int i=0;i<10;i++)
            {
                float a=i*2.4f;
                var axis=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                var side=Vector3.Cross(Vector3.up,axis)*(0.105f+i%3*0.025f);
                float reach=0.34f+i%4*0.091f;
                float height=0.55f-0.4f*reach;
                int n=v.Count;
                Vector3 mid=axis*reach*0.63f+Vector3.up*height;
                v.Add(Vector3.zero); v.Add(mid-side); v.Add(mid+Vector3.up*0.065f);
                v.Add(mid+side); v.Add(axis*reach+Vector3.up*(height-0.06f));
                indices.AddRange(new[]{n,n+1,n+2,n,n+2,n+3,n+1,n+4,n+2,n+2,n+4,n+3});
            }
            mesh.Clear(); mesh.SetVertices(v); mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); EditorUtility.SetDirty(mesh);
            return mesh;
        }
    }
}
