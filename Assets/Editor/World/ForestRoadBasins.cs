using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClawCanopy.EditorTools
{
    /// <summary>Editor-only grading. The visible dirt and drivable bed share a mesh.
    /// Water has no collider and intersects the banks below the dry road elevation.</summary>
    internal static class ForestRoadBasins
    {
        // World X, Z and two radii. Leave junctions, parking and recovery areas flat.
        private static readonly Vector4[] Camp = {
            new(1.45f, 22.8f, 0.96f, 2.3f), new(-0.78f, 26.3f, 0.69f, 1.25f),
            new(1.35f, 29.4f, 0.57f, 0.82f), new(-1.05f, 53.4f, 1.1f, 2.25f)
        };
        private static readonly Vector4[] West = {
            new(-34.2f, 37.1f, 1.9f, 0.84f), new(-40.1f, 39.05f, 2.35f, 1.06f),
            new(-44.5f, 38.9f, 0.8f, 0.55f)
        };

        internal static void Bake(Scene scene)
        {
            int count = 0;
            foreach (var root in scene.GetRootGameObjects())
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
            {
                bool west = filter.name == "Dirt route - Logging hunt spur" && filter.sharedMesh.bounds.center.z < 60;
                if (!west && filter.name != "Dirt route - Camp road") continue;
                var bounds = filter.sharedMesh.bounds;
                foreach (var supportRoot in scene.GetRootGameObjects())
                foreach (var box in supportRoot.GetComponentsInChildren<BoxCollider>(true))
                    if ("Dirt route - " + box.name == filter.name &&
                        (box.transform.position - bounds.center).sqrMagnitude < 1f) box.enabled = false;
                BakeRoad(filter, bounds, west);
                count++;
            }
            if (count != 2) throw new InvalidOperationException("Expected camp road and west spur for basin grading.");
        }

        private static void BakeRoad(MeshFilter filter, Bounds bounds, bool west)
        {
            var basins = west ? West : Camp;
            var vertices = new List<Vector3>();
            var masks = new List<Vector2>();
            var indices = new List<int>();
            float top = bounds.max.y;
            int nx = Mathf.CeilToInt(bounds.size.x * 6);
            int nz = Mathf.CeilToInt(bounds.size.z * 6);
            for (int z = 0; z <= nz; z++)
            for (int x = 0; x <= nx; x++)
            {
                float px = Mathf.Lerp(bounds.min.x, bounds.max.x, x / (float)nx);
                float pz = Mathf.Lerp(bounds.min.z, bounds.max.z, z / (float)nz);
                float edge = west ? bounds.extents.z - Mathf.Abs(pz - bounds.center.z)
                                  : bounds.extents.x - Mathf.Abs(px - bounds.center.x);
                float y = Mathf.Lerp(-0.035f, top, edge / 1.5f);
                float radius = 2;
                foreach (var b in basins)
                {
                    float dx = (px - b.x) / b.z, dz = (pz - b.y) / b.w;
                    radius = Mathf.Min(radius, Mathf.Sqrt(dx * dx + dz * dz));
                }
                // Break up the waterline without creating steep steps for wheel contact.
                radius += (Mathf.PerlinNoise(px * 1.6f + 80, pz * 1.6f) - 0.5f) * 0.49f;
                float depth = 0.083f * Mathf.SmoothStep(1, 0, Mathf.InverseLerp(0.15f, 1.19f, radius));
                vertices.Add(new Vector3(px, y - depth, pz));
                masks.Add(new Vector2(Mathf.SmoothStep(1, 0, Mathf.InverseLerp(0.63f, 1.43f, radius)), 0));
                if (z < nz && x < nx) Quad(indices, z * (nx + 1) + x, nx + 1);
            }
            var bed = filter.sharedMesh;
            Write(bed, vertices, masks, indices);
            var collision = filter.GetComponent<MeshCollider>();
            collision.sharedMesh = null;
            collision.sharedMesh = bed;

            vertices.Clear(); masks.Clear(); indices.Clear();
            foreach (var b in basins)
            {
                Quad(indices, vertices.Count, 2);
                for (int i = 0; i < 4; i++)
                {
                    vertices.Add(new Vector3(b.x + ((i & 1) * 2 - 1) * b.z * 1.28f,
                        top - 0.031f, b.y + (i / 2 * 2 - 1) * b.w * 1.28f));
                    masks.Add(Vector2.one);
                }
            }
            string path = "Assets/Art/ForestEnvironment/RoadMeshes/" + (west ? "West" : "Camp") + "Pools.asset";
            var water = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!water) { water = new Mesh { name = "Rainwater" }; AssetDatabase.CreateAsset(water, path); }
            Write(water, vertices, masks, indices);
            var child = filter.transform.Find("Collected rainwater");
            if (!child)
            {
                child = new GameObject("Collected rainwater", typeof(MeshFilter), typeof(MeshRenderer)).transform;
                child.SetParent(filter.transform, false);
            }
            child.GetComponent<MeshFilter>().sharedMesh = water;
            var renderer = child.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = filter.GetComponent<MeshRenderer>().sharedMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private static void Quad(List<int> indices, int a, int stride)
        {
            indices.Add(a); indices.Add(a + stride); indices.Add(a + 1);
            indices.Add(a + 1); indices.Add(a + stride); indices.Add(a + stride + 1);
        }

        private static void Write(Mesh mesh, List<Vector3> vertices, List<Vector2> masks, List<int> indices)
        {
            mesh.Clear();
            mesh.SetVertices(vertices); mesh.SetUVs(1, masks); mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); EditorUtility.SetDirty(mesh);
        }
    }
}
