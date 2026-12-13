using System;
using System.Collections;
using System.IO;
using ClawCanopy.Prototype;
using Mirror;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ClawCanopy.EditorTools
{
    /// <summary>Editor host plus a real separately launched LAN client; never synthesizes a peer connection.</summary>
    [InitializeOnLoad]
    public static class RecoveryNetworkValidation
    {
        private const string Key = "ClawCanopy.NetworkVerification";
        static RecoveryNetworkValidation()
        {
            EditorApplication.playModeStateChanged += state => {
                if (state != PlayModeStateChange.EnteredEditMode || !SessionState.GetBool(Key + ".restore", false)) return;
                string path = SessionState.GetString(Key + ".previous", "");
                EditorSceneManager.playModeStartScene = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
                SessionState.SetBool(Key + ".restore", false);
            };
        }

        [MenuItem("Claw & Canopy/Prototype/Run Two Instance Connection Check")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Already playing");
            RecoveryYardBuilder.Validate();
            SessionState.SetString(Key + ".previous", EditorSceneManager.playModeStartScene == null ? "" : AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
            SessionState.SetBool(Key, true); SessionState.SetBool(Key + ".restore", true);
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(RecoveryYardBuilder.ScenePath);
            File.WriteAllText("prototype-network-result.txt", "RUNNING: waiting for a real client to join localhost");
            EditorApplication.isPlaying = true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Begin()
        {
            if (!SessionState.GetBool(Key, false)) return;
            SessionState.SetBool(Key, false);
            new GameObject("Network verification runner").AddComponent<RecoveryNetworkRunner>().StartCoroutine(Check());
        }

        private static IEnumerator Check()
        {
            var manager = UnityEngine.Object.FindAnyObjectByType<PrototypeSessionManager>();
            manager.StartHost();
            float end = Time.realtimeSinceStartup + 90;
            while (PrototypePlayer.Active.Count < 1 && Time.realtimeSinceStartup < end) yield return null;
            if (PrototypePlayer.Active.Count != 1) { Finish("FAIL: host player did not initialize"); yield break; }
            manager.BeginOrEndNight(PrototypePlayer.Active[0]);
            while (PrototypePlayer.Active.Count < 2 && Time.realtimeSinceStartup < end) yield return null;
            if (PrototypePlayer.Active.Count < 2) { Finish("FAIL: no real remote client joined within 90 seconds"); yield break; }
            yield return new WaitForSeconds(1);
            PrototypePlayer remote = null;
            foreach (var player in PrototypePlayer.Active) if (!player.isLocalPlayer) remote = player;
            if (remote == null || remote.connectionToClient == null || !remote.IsAtBase)
            { Finish("FAIL: remote connection or safe spawn invalid"); yield break; }
            Vector3 start = remote.transform.position;
            File.WriteAllText("prototype-network-result.txt", "CONNECTED: real remote client ready; checking remote movement input for 20 seconds");
            end = Time.realtimeSinceStartup + 20;
            while (remote != null && Vector3.Distance(remote.transform.position, start) < 0.08f && Time.realtimeSinceStartup < end) yield return null;
            if (remote == null || Vector3.Distance(remote.transform.position, start) < 0.08f)
            { Finish("FAIL: connection established but remote movement input not observed"); yield break; }
            Finish("PASS: real standalone client joined editor host during active night; separate spawn and remote server-authoritative movement observed. Full co-op recovery/latency tests remain pending.");
        }

        private static void Finish(string result)
        {
            File.WriteAllText("prototype-network-result.txt", result);
            Debug.Log(result);
            EditorApplication.isPlaying = false;
        }
    }
    internal sealed class RecoveryNetworkRunner : MonoBehaviour { }
}
