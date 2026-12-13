using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ClawCanopy.EditorTools
{
    /// <summary>Read-only inventory of the user's original terrain style; never changes its data.</summary>
    public static class OriginalTerrainInspection
    {
        public static void Inspect()
        {
            var data=AssetDatabase.LoadAssetAtPath<TerrainData>("Assets/New Terrain.asset");
            if(data==null)throw new InvalidOperationException("Original terrain data could not be loaded.");
            var report=new StringBuilder("# Original terrain style reference\n\nRead-only inspection "+DateTime.UtcNow.ToString("O")+". Source terrain remains intact.\n\n");
            report.Append("Size: ").Append(data.size).Append("; heightmap resolution: ").Append(data.heightmapResolution)
                .Append("; planted tree instances: ").Append(data.treeInstanceCount).Append(".\n\nGround layers:\n\n");
            foreach(var layer in data.terrainLayers)
                if(layer!=null)report.Append("- ").Append(AssetDatabase.GetAssetPath(layer)).Append("; diffuse: ")
                    .Append(AssetDatabase.GetAssetPath(layer.diffuseTexture)).Append("; tiling metres: ").Append(layer.tileSize).Append(".\n");
            report.Append("\nTree prototypes:\n\n");
            foreach(var tree in data.treePrototypes)report.Append("- ").Append(AssetDatabase.GetAssetPath(tree.prefab)).Append("\n");
            report.Append("\nDetail prototypes:\n\n");
            foreach(var detail in data.detailPrototypes)report.Append("- Mesh: ").Append(AssetDatabase.GetAssetPath(detail.prototype))
                .Append("; texture: ").Append(AssetDatabase.GetAssetPath(detail.prototypeTexture)).Append("\n");
            float min=float.MaxValue,max=float.MinValue;
            for(int z=0;z<=32;z++)for(int x=0;x<=32;x++)
            {float height=data.GetInterpolatedHeight(x/32f,z/32f);min=Mathf.Min(min,height);max=Mathf.Max(max,height);}
            report.Append("\nSampled height range (33x33 samples, not an exact extremum): ").Append(min.ToString("F2")).Append(" to ").Append(max.ToString("F2")).Append(" m.\n");
            Directory.CreateDirectory("Docs");File.WriteAllText("Docs/OriginalTerrainReference.md",report.ToString());
            Debug.Log("Original terrain layers, vegetation and shape recorded without modification.");
        }
    }
}
