using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Read-only layout capture of the saved forest. Uses a temporary overview camera and inspection
    /// lighting to make routes visible; this is a scene overview, not nighttime gameplay evidence.
    /// Original scene objects and saved lighting are never edited. Output goes to updates/.
    /// </summary>
    public static class ForestOverviewCapture
    {
        public static void Capture()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode before capture.");
            var previous = SceneManager.GetActiveScene();
            var scene = SceneManager.GetSceneByPath(LoggingForestBlockoutBuilder.ScenePath);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(LoggingForestBlockoutBuilder.ScenePath, OpenSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            var oldAmbient = RenderSettings.ambientMode;
            Color oldColor = RenderSettings.ambientLight;
            bool oldFog = RenderSettings.fog;
            GameObject cameraObject = null, lightObject = null;
            RenderTexture texture = null;
            Texture2D pixels = null;
            var activeTexture = RenderTexture.active;
            try
            {
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.48f, 0.52f, 0.58f);
                RenderSettings.fog = false;
                cameraObject = new GameObject("Temporary map overview camera");
                SceneManager.MoveGameObjectToScene(cameraObject, scene);
                var camera = cameraObject.AddComponent<Camera>();
                camera.transform.position = new Vector3(205, 235, -155);
                camera.transform.LookAt(new Vector3(0, 0, 75));
                camera.fieldOfView = 57;
                camera.nearClipPlane = 0.5f; camera.farClipPlane = 900;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.12f, 0.16f, 0.20f);
                lightObject = new GameObject("Temporary map inspection light");
                SceneManager.MoveGameObjectToScene(lightObject, scene);
                var light = lightObject.AddComponent<Light>();
                light.type = LightType.Directional; light.intensity = 1.3f;
                light.color = new Color(1, 0.94f, 0.83f);
                light.transform.rotation = Quaternion.Euler(45, -30, 0);
                light.shadows = LightShadows.Soft;
                texture = new RenderTexture(1800, 1100, 24);
                camera.targetTexture = texture;
                camera.Render();
                RenderTexture.active = texture;
                pixels = new Texture2D(1800, 1100, TextureFormat.RGB24, false);
                pixels.ReadPixels(new Rect(0, 0, 1800, 1100), 0, 0); pixels.Apply();
                Directory.CreateDirectory("updates");
                string path = "updates/" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + "_forest-layout-overview.png";
                File.WriteAllBytes(path, pixels.EncodeToPNG());
                File.WriteAllText("forest-overview-result.txt", Path.GetFullPath(path));
            }
            finally
            {
                RenderTexture.active = activeTexture;
                if (cameraObject != null) UnityEngine.Object.DestroyImmediate(cameraObject);
                if (lightObject != null) UnityEngine.Object.DestroyImmediate(lightObject);
                if (pixels != null) UnityEngine.Object.DestroyImmediate(pixels);
                if (texture != null) { texture.Release(); UnityEngine.Object.DestroyImmediate(texture); }
                RenderSettings.ambientMode = oldAmbient; RenderSettings.ambientLight = oldColor; RenderSettings.fog = oldFog;
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
