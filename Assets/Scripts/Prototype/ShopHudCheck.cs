#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>Rendered Windows development player, -csdev -cs-shop-hud-check alone.
    /// Uses a disposable local host without a save slot. Review the PNGs in ShopHudChecks
    /// beside the player for exact text and contrast. No scene setup or input required.</summary>
    public sealed class ShopHudCheck : MonoBehaviour
    {
        private string _folder, _prefix, _report;
        private float _deadline;
        private bool _finished;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartRequested()
        {
            const string flag = "-cs-shop-hud-check";
            var args = Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || Application.isBatchMode || !Array.Exists(args,a => a == "-csdev") ||
                !Array.Exists(args,a => a == flag) ||
                Array.Exists(args,a => a.StartsWith("-cs-",StringComparison.OrdinalIgnoreCase) && a != flag)) return;

            var check = new GameObject("Shop HUD capture").AddComponent<ShopHudCheck>();
            check._folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName,"ShopHudChecks");
            check._prefix = DateTime.UtcNow.ToString("yyyy-MM-dd_HH-mm-ss-fff") + "_UTC_";
            check._deadline = Time.realtimeSinceStartup + 60;
            check.StartCoroutine(check.Guard());
        }

        private void Update()
        {
            if (!_finished && Time.realtimeSinceStartup > _deadline) Finish(false,"Capture timeout");
        }

        private IEnumerator Guard()
        {
            var steps = Run();
            while (!_finished)
            {
                bool more;
                try { more = steps.MoveNext(); }
                catch (Exception error) { Finish(false,error.ToString()); yield break; }
                if (!more) { Finish(true,"Check exact labels and kiosk readability visually."); yield break; }
                yield return steps.Current;
            }
        }

        private void Finish(bool ok,string message)
        {
            _finished = true;
            string result = (ok ? "PASS" : "FAIL") + " " + _prefix + _report + "\n" + message;
            try { File.WriteAllText(Path.Combine(_folder,"result.txt"),result); }
            catch (Exception error) { Debug.LogError(error); ok = false; }
            if (!ok) Debug.LogError(result);
            Application.Quit(ok ? 0 : 1);
        }

        private static void Require(bool ok,string detail)
        {
            if (!ok) throw new InvalidOperationException(detail);
        }

        private IEnumerator Run()
        {
            Directory.CreateDirectory(_folder);
            File.WriteAllText(Path.Combine(_folder,"result.txt"),"RUNNING " + _prefix);
            yield return null;
            var manager = FindAnyObjectByType<PrototypeSessionManager>();
            Require(manager && manager == NetworkManager.singleton && manager.LobbyReady &&
                manager.mode == NetworkManagerMode.Offline && manager.SaveCheckClosed,"Expected offline, slot-free manager");
            NetworkServer.listen = false;
            manager.StartHost(); // Direct host leaves the checkpoint lock and path unset.
            while (!NetworkClient.ready || !NetworkClient.localPlayer) yield return null;
            yield return new WaitForSecondsRealtime(.5f);
            var player = NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            VerifyHost(manager,player);

            // Center the two displays at ship-local x +/-4.5. Return to normal walking HUD.
            var ship = PrototypeDeliveryBay.Ship;
            Require(player.ApplyDevelopmentAction(0) && player.DebugFlightActive &&
                player.StageDevelopmentView(ship + new Vector3(0,.25f,-5),ship + new Vector3(0,2,6)) &&
                player.ApplyDevelopmentAction(0) && !player.DebugFlightActive,"Cannot stage shop view");
            yield return new WaitForSecondsRealtime(.5f);

            foreach (var stage in new[] {
                (name:"standard", hp:100, cash:40, expected:"Buy 25 health ($40)"),
                (name:"partial", hp:149, cash:40, expected:"Buy 1 health ($40)"),
                (name:"full", hp:150, cash:40, expected:"Health full"),
                (name:"low-cash", hp:149, cash:39, expected:"Need $40 for health"),
                (name:"full-low-cash", hp:150, cash:39, expected:"Health full")
            })
            {
                VerifyHost(manager,player);
                int spend = manager.Run.Cash - stage.cash;
                Require(spend == 0 || (spend > 0 && manager.Run.TrySpend("shop-hud-" + stage.name,spend)),
                    "Cannot stage cash for " + stage.name);
                player.LoadHostHealth(stage.hp);
                yield return null;
                yield return new WaitForEndOfFrame();
                VerifyHost(manager,player);
                Require(player.ShopHealth == stage.hp && manager.Run.Cash == stage.cash,"Unexpected shop state");
                Capture(stage.name,stage.hp,stage.cash,stage.expected);
            }
        }

        private static void VerifyHost(PrototypeSessionManager manager,PrototypePlayer player)
        {
            Require(manager && manager == NetworkManager.singleton && manager.SaveCheckClosed &&
                !NetworkServer.listen && NetworkServer.connections.Count == 1 && player &&
                player.isLocalPlayer && player.isServer && player.InShip && manager.CanBuy() &&
                !PrototypeEnvironmentBuildCheck.HideInspectionHud,"Expected isolated slot-free host in shop with HUD");
        }

        // Check outer display corners from OrbitalArt.BuildShop, above the deployment row.
        private void Capture(string stage,int hp,int cash,string expected)
        {
            var camera = Camera.main;
            Require(camera,"Missing local camera");
            foreach (float x in new[] {-6.61f,6.61f})
            foreach (float y in new[] {1.27f,2.89f})
            {
                var p = camera.WorldToViewportPoint(PrototypeDeliveryBay.Ship + new Vector3(x,y,6.13f));
                Require(p.z > 0 && p.x > 0 && p.x < 1 && p.y > .3f && p.y < .8f,"Kiosk outside view");
            }
            var frame = ScreenCapture.CaptureScreenshotAsTexture();
            Require(frame,"Missing rendered frame");
            try
            {
                string name = _prefix + stage + ".png";
                var png = frame.EncodeToPNG();
                Require(png != null && png.Length > 0,"PNG encoding failed");
                using (var file = new FileStream(Path.Combine(_folder,name),FileMode.CreateNew))
                    file.Write(png,0,png.Length);
                bool deploy = HasStripe(frame,510), service = HasStripe(frame,620);
                _report += $"\n{name} {frame.width}x{frame.height} HP={hp} cash={cash} deploy={deploy} service={service} expected={expected}";
                Require(deploy && service,"Missing HUD row at " + stage);
            }
            finally { Destroy(frame); }
        }

        // Sample the amber stripe in the centered 1280x720 HUD coordinate system.
        private static bool HasStripe(Texture2D frame,int top)
        {
            float scale = Mathf.Min(frame.width/1280f,frame.height/720f);
            int x = Mathf.FloorToInt(frame.width*.5f + (339.5f-640)*scale);
            Color32 amber = FieldMenu.Amber;
            int matches = 0;
            for (int y = top+4; y <= top+28; y += 4)
            {
                int row = frame.height-1-Mathf.FloorToInt(frame.height*.5f + (y-360)*scale);
                Color32 pixel = frame.GetPixel(x,row);
                if (Math.Abs(pixel.r-amber.r)<=12 && Math.Abs(pixel.g-amber.g)<=12 &&
                    Math.Abs(pixel.b-amber.b)<=12) matches++;
            }
            return matches >= 6;
        }
    }
}
#endif
