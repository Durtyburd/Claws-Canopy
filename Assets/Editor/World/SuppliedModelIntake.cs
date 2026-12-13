using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Records Unity's actual imported GLB objects after glTFast installation. No sources or scenes
    /// are changed. Bounds, materials and skeleton/clip counts establish import, not art/rig readiness.
    /// Run after Package Manager and asset import finish, before integrating visuals into gameplay.
    /// </summary>
    public static class SuppliedModelIntake
    {
        public static void Inspect()
        {
            var report = new StringBuilder("# Unity model import evidence\n\nGenerated " + DateTime.UtcNow.ToString("O") +
                ". These counts establish Unity import only. Deformation, collisions, rig mapping, animations and ragdolls require further integration.\n\n");
            foreach (string file in new[] { "camp", "truck", "soldier character 3d model", "raptor", "iguanodon model", "Parasaurolophus", "trex" })
            {
                string path = "Assets/Art/ImportedModels/" + file + ".glb";
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                report.Append("## ").Append(file).Append("\n\n");
                if (asset == null) { report.Append("Not imported as a Unity GameObject yet.\n\n"); continue; }
                var instance = UnityEngine.Object.Instantiate(asset);
                instance.hideFlags = HideFlags.HideAndDontSave;
                try
                {
                    var renderers = instance.GetComponentsInChildren<Renderer>(true);
                    var bounds = renderers.Length == 0 ? new Bounds() : renderers[0].bounds;
                    int materials = 0, missing = 0;
                    foreach (var renderer in renderers)
                    {
                        bounds.Encapsulate(renderer.bounds);
                        foreach (var material in renderer.sharedMaterials)
                        { materials++; if (material == null || material.shader == null || !material.shader.isSupported) missing++; }
                    }
                    var skins = instance.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                    var bones = new System.Collections.Generic.HashSet<Transform>();
                    foreach (var skin in skins) foreach (var bone in skin.bones) if (bone != null) bones.Add(bone);
                    int clips = 0;
                    var clipNames = new System.Collections.Generic.List<string>();
                    foreach (var subAsset in AssetDatabase.LoadAllAssetsAtPath(path))
                        if (subAsset is AnimationClip clip) { clips++; clipNames.Add(clip.name + " (" + clip.length.ToString("F2") + " s)"); }
                    report.Append("Imported GameObject; renderers: ").Append(renderers.Length)
                        .Append("; skinned renderers: ").Append(skins.Length).Append("; unique bones: ").Append(bones.Count)
                        .Append("; animation clips: ").Append(clips).Append(".\n\n")
                        .Append("Renderer bounds in imported units: ").Append(bounds.size.ToString("F3"))
                        .Append("; material slots: ").Append(materials).Append("; missing/unsupported materials: ").Append(missing).Append(".\n\n");
                    if (clipNames.Count > 0) report.Append("Clips: ").Append(string.Join(", ", clipNames)).Append(".\n\n");
                }
                finally { UnityEngine.Object.DestroyImmediate(instance); }
            }
            Directory.CreateDirectory("Docs");
            File.WriteAllText("Docs/ModelImportReport.md", report.ToString());
            Debug.Log("Unity GLB intake recorded in Docs/ModelImportReport.md. Import is not rig/ragdoll acceptance.");
        }
    }
}
