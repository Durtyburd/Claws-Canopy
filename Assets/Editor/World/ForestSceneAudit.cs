using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Records saved forest geometry and light counts without editing it. This is a budget inventory,
    /// not an FPS/GPU-memory benchmark; validate final performance in the packaged multiplayer game.
    /// Shared meshes are counted once and also per instance to expose costly repeated foliage.
    /// </summary>
    public static class ForestSceneAudit
    {
        public static void Inspect()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
            var scene=SceneManager.GetSceneByPath(LoggingForestBlockoutBuilder.ScenePath);
            bool loaded=scene.IsValid()&&scene.isLoaded;
            if(!loaded)scene=EditorSceneManager.OpenScene(LoggingForestBlockoutBuilder.ScenePath,OpenSceneMode.Additive);
            try
            {
                int renderers=0,colliders=0,staticRenderers=0,lights=0,shadowLights=0;
                long instancedTriangles=0,uniqueTriangles=0;
                var meshes=new HashSet<Mesh>();var materials=new HashSet<Material>();
                foreach(var root in scene.GetRootGameObjects())
                {
                    foreach(var renderer in root.GetComponentsInChildren<Renderer>(false))
                    {
                        if(!renderer.enabled)continue;
                        renderers++;if(renderer.gameObject.isStatic)staticRenderers++;
                        foreach(var material in renderer.sharedMaterials)if(material!=null)materials.Add(material);
                        var filter=renderer.GetComponent<MeshFilter>();
                        Mesh mesh=filter!=null?filter.sharedMesh:(renderer as SkinnedMeshRenderer)?.sharedMesh;
                        if(mesh==null)continue;
                        long triangles=0;for(int i=0;i<mesh.subMeshCount;i++)
                            if(mesh.GetTopology(i)==MeshTopology.Triangles)triangles+=(long)mesh.GetIndexCount(i)/3;
                        instancedTriangles+=triangles;if(meshes.Add(mesh))uniqueTriangles+=triangles;
                    }
                    foreach(var collider in root.GetComponentsInChildren<Collider>(false))if(collider.enabled)colliders++;
                    foreach(var light in root.GetComponentsInChildren<Light>(false))if(light.enabled)
                    {lights++;if(light.shadows!=LightShadows.None)shadowLights++;}
                }
                var report=new StringBuilder("# Forest budget inventory\n\nGenerated "+DateTime.UtcNow.ToString("O")+" from the saved scene. This is not a frame-rate benchmark.\n\n");
                report.Append("| Metric | Count |\n|---|---:|\n")
                    .Append("| Active renderers | ").Append(renderers).Append(" |\n")
                    .Append("| Static renderers | ").Append(staticRenderers).Append(" |\n")
                    .Append("| Unique meshes | ").Append(meshes.Count).Append(" |\n")
                    .Append("| Unique materials | ").Append(materials.Count).Append(" |\n")
                    .Append("| Triangles across all instances | ").Append(instancedTriangles).Append(" |\n")
                    .Append("| Triangles across unique meshes | ").Append(uniqueTriangles).Append(" |\n")
                    .Append("| Enabled colliders | ").Append(colliders).Append(" |\n")
                    .Append("| Enabled lights | ").Append(lights).Append(" |\n")
                    .Append("| Shadow-casting lights | ").Append(shadowLights).Append(" |\n\n")
                    .Append("Scenery is assembled in the Editor; it has no per-tree scatter/update scripts. Distant scenery should have no collision. Dense foliage remains a draw/overdraw concern; static flags alone do not prove batching or adequate performance. Profile headlights, creature simulation, loaded truck physics and 1–4 players together in the player build.\n");
                Directory.CreateDirectory("Docs");File.WriteAllText("Docs/ForestPerformance.md",report.ToString());
                Debug.Log("Forest geometry/light budget recorded in Docs/ForestPerformance.md");
            }
            finally{if(!loaded&&scene.IsValid()&&scene.isLoaded)EditorSceneManager.CloseScene(scene,true);}
        }
    }
}
