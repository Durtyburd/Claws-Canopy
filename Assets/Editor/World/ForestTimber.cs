using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ClawCanopy.EditorTools
{
    /// <summary>Shared faceted logging timber. Both the shelter and the west trail
    /// use the same metre-long mesh, aligned down local Z with visible cut ends.</summary>
    internal static class ForestTimber
    {
        private const string Folder = "Assets/Art/Vegetation/";

        internal static Material Matte(string name, Color color)
        {
            string path = Folder + "Materials/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { enableInstancing = true };
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", 0);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        public static void Place(Transform parent, string name, Vector3 center, Vector3 size, bool solid)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            if (size.x > size.z)
            {
                go.transform.rotation = Quaternion.Euler(0,90,0);
                size = new Vector3(size.z, size.y, size.x);
            }
            go.transform.localScale = size;
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(Folder + "Sawlog.asset");
            if (mesh == null) mesh = MakeLog();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = new[] {
                Matte("Bark", new Color(0.31f,0.16f,0.10f)),
                Matte("BarkRidge", new Color(0.43f,0.235f,0.13f)),
                Matte("Sapwood", new Color(0.79f,0.53f,0.31f)),
                Matte("Heartwood", new Color(0.60f,0.33f,0.18f)) };
            if (solid) go.AddComponent<MeshCollider>().sharedMesh = mesh;
        }

        private static Mesh MakeLog()
        {
            var vertices = new List<Vector3>();
            var indices = new[] { new List<int>(), new List<int>(), new List<int>(), new List<int>() };
            void Face(int slot, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int v = vertices.Count;
                vertices.AddRange(new[]{a,b,c,d});
                indices[slot].AddRange(new[]{v,v+1,v+2,v,v+2,v+3});
            }
            Vector3 Rim(int i, float z, float radius)
            {
                float angle = (i % 14) * Mathf.PI / 7;
                float r = radius * (i % 2 == 0 ? 1 : 0.95f);
                return new Vector3(Mathf.Cos(angle) * r, Mathf.Sin(angle) * r, z);
            }
            for (int i=0; i<14; i++)
            {
                Face(i % 2, Rim(i,-0.5f,0.5f), Rim(i+1,-0.5f,0.5f), Rim(i+1,0.5f,0.47f), Rim(i,0.5f,0.47f));
                foreach (int side in new[]{-1,1})
                {
                    int a = side > 0 ? i : i+1, b = side > 0 ? i+1 : i;
                    float z = side * 0.5f, outer = side > 0 ? 0.47f : 0.5f;
                    float[] rings = { outer, 0.41f, 0.32f, 0.28f, 0.17f, 0 };
                    for (int j=0; j<5; j++)
                        Face(j == 0 ? 0 : 2+(j-1)%2, Rim(a,z,rings[j]), Rim(b,z,rings[j]),
                            Rim(b,z,rings[j+1]), Rim(a,z,rings[j+1]));
                }
            }
            var mesh = new Mesh { name = "Cut redwood" };
            mesh.SetVertices(vertices);
            mesh.subMeshCount = indices.Length;
            for (int i=0; i<indices.Length; i++) mesh.SetTriangles(indices[i], i);
            mesh.RecalculateNormals();
            AssetDatabase.CreateAsset(mesh, Folder + "Sawlog.asset");
            return mesh;
        }
    }
}
