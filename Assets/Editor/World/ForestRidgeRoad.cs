using System;
using ClawCanopy.Prototype;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClawCanopy.EditorTools
{
    /// <summary>Shared metre-based alignment for the northern logging loop. The same
    /// curves drive the road mesh, terrain, planting, clearance checks and cameras.</summary>
    internal static class ForestRidgeRoad
    {
        internal const string Ridge = "Dirt route - North loop crossroad";
        internal const string East = "Dirt route - North bridge approach";
        internal const string West = "Dirt route - North haul road";
        internal static bool Curved(string road) => road == Ridge || road == East || road == West;

        // Zero slope where sections meet bridges and intersections.
        private static float Hill(float s, float from, float to)
        {
            float w = Mathf.Sin(Mathf.PI * Mathf.InverseLerp(from,to,s));
            return w*w;
        }

        internal static Vector3 Centre(string road, float s)
        {
            if (road == Ridge)
                return new Vector3(s,3.15f*Hill(s,8,57)+2.05f*Hill(s,73,114),
                    140+8.4f*Hill(s,8,57)-6.9f*Hill(s,73,114));
            if (road == East)
                return new Vector3(65-7.6f*Hill(s,86,132),2.65f*Hill(s,86,132),s);
            // Swing toward the existing west spur, leaving a flat apron where it joins.
            return new Vector3(-6.4f*Hill(s,86,133),1.1f*Hill(s,86,108),s);
        }

        internal static void Bake(Scene scene)
        {
            MeshCollider bank = null;
            foreach (var root in scene.GetRootGameObjects())
            foreach (var item in root.GetComponentsInChildren<MeshCollider>())
                if (item.name == "North shaped forest terrain") bank = item;
            if (!bank) throw new InvalidOperationException("Northern terrain required for ridge grading.");
            GradeBank(bank);
            Physics.SyncTransforms();
            int count = 0;
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var box in root.GetComponentsInChildren<BoxCollider>())
                    if (Curved("Dirt route - "+box.name)) box.enabled = false;
                foreach (var road in root.GetComponentsInChildren<MeshCollider>())
                {
                    bool bankSurface = road.name.EndsWith("shaped forest terrain");
                    bool track = road.name.StartsWith("Dirt route - ") && !road.name.Contains("turnout") &&
                        !road.name.Contains("yard") && !road.name.Contains("bridge") && !road.name.Contains("elbow");
                    if (bankSurface || track || Curved(road.name))
                    {
                        if (!road.TryGetComponent<ForestDrivingSurface>(out var surface))
                            surface = road.gameObject.AddComponent<ForestDrivingSurface>();
                        surface.forest=bankSurface;
                        surface.curved=Curved(road.name);
                    }
                    if (!Curved(road.name)) continue;
                    BuildStrip(road,bank);
                    count++;
                }
            }
            if (count != 3) throw new InvalidOperationException("Missing north road segment.");
        }

        private static void GradeBank(MeshCollider bank)
        {
            // Preserve the original hills beyond the verges and avoid compounding on rebake.
            const string path = "Assets/Art/ForestEnvironment/NorthTerrainBaseline.asset";
            Mesh bed = bank.sharedMesh;
            Mesh original = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!original)
            {
                original = UnityEngine.Object.Instantiate(bed);
                AssetDatabase.CreateAsset(original,path);
            }
            if (original.vertexCount != bed.vertexCount) throw new InvalidOperationException("North terrain topology changed.");
            var points = original.vertices;
            string[] names = { Ridge, East, West };
            for (int i=0;i<points.Length;i++)
            {
                Vector3 p = points[i];
                float distance = float.MaxValue;
                float elevation = 0;
                foreach (string name in names)
                {
                    bool horizontal = name == Ridge;
                    float s = horizontal ? p.x : p.z;
                    if (horizontal ? s < -6.5f || s > 122.5f : s < 80 || s > 140) continue;
                    var c = Centre(name,s);
                    float d = Mathf.Abs(horizontal ? p.z-c.z : p.x-c.x);
                    if (d >= distance) continue;
                    distance = d;
                    elevation = c.y;
                }
                if (distance>19) continue;
                float t = Mathf.SmoothStep(0,1,Mathf.InverseLerp(9,19,distance));
                points[i].y = Mathf.Lerp(elevation-0.14f,p.y,t);
            }
            bed.vertices=points;
            Refresh(bed,bank);
        }

        private static void BuildStrip(MeshCollider road, MeshCollider bank)
        {
            bool horizontal = road.name == Ridge;
            float start = horizontal ? -6.5f : 80;
            float end = horizontal ? 122.5f : road.name == East ? 133 : 144;
            int steps = Mathf.CeilToInt((end-start)*2);
            const int stride = 19;
            var points = new Vector3[(steps+1)*stride];
            var alignment = new Vector2[points.Length];
            var triangles = new int[steps*(stride-1)*6];
            int index = 0;
            for (int i=0; i<=steps; i++)
            {
                float s = Mathf.Lerp(start,end,i/(float)steps);
                Vector3 c = Centre(road.name,s);
                for (int j=0;j<stride;j++)
                {
                    float lateral = j-9;
                    var p = c + (horizontal ? Vector3.forward : Vector3.right)*lateral;
                    float height = c.y + (horizontal ? 0.117f : 0.113f);
                    if (Mathf.Abs(lateral)>5 && bank.Raycast(new Ray(p+Vector3.up*50,Vector3.down),out var soil,100))
                        height = Mathf.Lerp(height,soil.point.y-0.04f,Mathf.InverseLerp(5,9,Mathf.Abs(lateral)));
                    p.y = height;
                    int a = i*stride+j;
                    points[a] = p;
                    // Negative flag distinguishes signed distance from basin wetness.
                    alignment[a] = new Vector2(lateral,-2);
                    if (i==steps || j==stride-1) continue;
                    int b=horizontal ? a+1 : a+stride;
                    int d=horizontal ? a+stride : a+1;
                    triangles[index++]=a; triangles[index++]=b; triangles[index++]=d;
                    triangles[index++]=d; triangles[index++]=b; triangles[index++]=a+stride+1;
                }
            }
            var mesh = road.sharedMesh;
            mesh.Clear(); mesh.vertices=points; mesh.uv2=alignment; mesh.triangles=triangles;
            Refresh(mesh,road);
        }

        private static void Refresh(Mesh mesh, MeshCollider collider)
        {
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            collider.sharedMesh=null; collider.sharedMesh=mesh;
        }
    }
}
