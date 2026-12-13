using System.Collections.Generic;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Called once by the delivery bay on each peer. Join the two authored terrain edges
    /// to the river bed with matching walkable meshes. The original water remains visual
    /// only, and the bridge decks and their driving colliders stay above both banks.
    /// </summary>
    internal static class ForestRiverBanks
    {
        private const float Water = -0.62f;
        private const float Bed = -2.75f;
        private const float Run = 7.6f; // Leave the existing bed exposed in the centre.
        private const int Rows = 4;

        internal static void Build(Transform parent)
        {
            var south = GameObject.Find("South shaped forest terrain");
            var north = GameObject.Find("North shaped forest terrain");
            if (!south || !north) return; // The isolated recovery yard has no river.

            BuildSide(parent, south, 1);
            BuildSide(parent, north, -1);
            foreach (var root in parent.gameObject.scene.GetRootGameObjects())
            foreach (var box in root.GetComponentsInChildren<BoxCollider>())
                if (box.name == "South bank edge cue" || box.name == "North bank edge cue")
                    box.gameObject.SetActive(false);
        }

        private static void BuildSide(Transform parent, GameObject terrain, int direction)
        {
            // Read the original collision mesh. Static batching can combine the rendered
            // mesh with unrelated scenery. Follow its exact edge, including every seam.
            var source = terrain.GetComponent<MeshCollider>().sharedMesh;
            float edgeZ = direction > 0 ? source.bounds.max.z : source.bounds.min.z;
            var edge = new List<Vector3>();
            foreach (var v in source.vertices)
                if (Mathf.Abs(v.z - edgeZ) < 0.001f)
                    edge.Add(terrain.transform.TransformPoint(v));
            edge.Sort((a,b) => a.x.CompareTo(b.x));
            if (edge.Count < 2) throw new System.InvalidOperationException("Missing river edge on " + terrain.name);

            // Split each 3 m terrain interval into three smaller segments. The waterline
            // varies independently on each side. Even at the longest reach there is at
            // least 3.75 m of horizontal run for the 2.13 m underwater descent.
            int intervals = (edge.Count - 1) * 3;
            var vertices = new Vector3[(intervals+1)*Rows];
            var triangles = new int[intervals*(Rows-1)*6];
            int index = 0;
            for (int i = 0; i <= intervals; i++)
            {
                int segment = Mathf.Min(i/3,edge.Count-2);
                Vector3 land = Vector3.Lerp(edge[segment],edge[segment+1],(i-segment*3)/3f);
                float x = land.x;
                float reach = 2.6f + 0.76f*Mathf.Sin(0.12f*x + direction*1.7f)
                    + 0.34f*Mathf.Sin(0.34f*x - direction) + 0.15f*Mathf.Sin(0.79f*x + direction*3.6f);
                int a = i*Rows;
                vertices[a] = land;
                vertices[a+1] = new Vector3(x,Mathf.Lerp(land.y,Water,0.35f),land.z+direction*reach*0.52f);
                vertices[a+2] = new Vector3(x,Water,land.z+direction*reach);
                vertices[a+3] = new Vector3(x,Bed,land.z+direction*Run);
                if (i == intervals) break;
                for (int j = a; j < a+Rows-1; j++)
                {
                    // Mirror winding across the channel to keep both collision faces up.
                    int across = j + (direction > 0 ? 1 : Rows);
                    int along = j + (direction > 0 ? Rows : 1);
                    triangles[index++] = j;
                    triangles[index++] = across;
                    triangles[index++] = along;
                    triangles[index++] = along;
                    triangles[index++] = across;
                    triangles[index++] = j+Rows+1;
                }
            }

            string label = (direction > 0 ? "South" : "North") + " sloping riverbank";
            var mesh = new Mesh { name = label, vertices = vertices, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var bank = new GameObject(label);
            // Vertices are in world metres, independent of the bay's local position.
            bank.transform.SetParent(parent,true);
            bank.AddComponent<MeshFilter>().sharedMesh = mesh;
            bank.AddComponent<MeshRenderer>().sharedMaterial = terrain.GetComponent<MeshRenderer>().sharedMaterial;
            bank.AddComponent<MeshCollider>().sharedMesh = mesh;
        }
    }
}
