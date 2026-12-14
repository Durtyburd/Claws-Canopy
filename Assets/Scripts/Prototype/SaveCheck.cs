#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ClawCanopy.Prototype
{
    // Terminal single-process host restarts. The lobby's real slot entry point
    // is used only after pinning the original manager to a fresh temporary root.
    public sealed class SaveCheck : MonoBehaviour
    {
        private PrototypeSessionManager manager;
        private PrototypePlayer player;
        private Keyboard keyboard;
        private readonly List<string> notes = new List<string>();
        private string root, result, phase = "isolation", receipt;
        private int managerId;
        private float deadline;
        private bool finished;
        private string hudPrefix;
        private string returnPrefix;
        private int returnFrames;
        private FileStream hudLock;
        private int pendingExitPixels;
        private PrototypeRun RunState => manager.Run;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartRequested()
        {
            var args = Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || !args.Contains("-csdev") || !args.Contains("-cs-save-check")) return;
            if (Application.isBatchMode) { Debug.LogError("Save check requires player input"); Application.Quit(2); return; }
            var check = new GameObject("Isolated host save check").AddComponent<SaveCheck>();
            check.result = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "SaveChecks", "result.txt");
            // -csdev -cs-save-check -cs-return-hud-check uses the existing day 2 and 3 wipes.
            if (args.Contains("-cs-return-hud-check"))
                check.returnPrefix = DateTime.UtcNow.ToString("yyyy-MM-dd_HH-mm-ss-fff") + "_UTC_return-";
            // Add both -cs-save-retry and -cs-save-hud-check to the normal isolated check.
            if (args.Contains("-cs-save-hud-check"))
            {
                if (!args.Contains("-cs-save-retry"))
                {
                    Debug.LogError("Save HUD check requires -cs-save-retry");
                    Destroy(check.gameObject);
                    Application.Quit(2);
                    return;
                }
                check.hudPrefix = DateTime.UtcNow.ToString("yyyy-MM-dd_HH-mm-ss-fff") + "_UTC_save-";
            }
            check.deadline = Time.realtimeSinceStartup + 100;
            Application.runInBackground = true;
            check.StartCoroutine(check.Guard());
        }

        private static void Require(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        private void Note(string line)
        {
            notes.Add(line);
            Debug.Log("SaveCheck " + line);
        }

        private void Update()
        {
            if (!finished && Time.realtimeSinceStartup > deadline) Finish(false, "100 second deadline");
        }

        private IEnumerator Guard()
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(Run());
            while (!finished && stack.Count > 0)
            {
                object wait;
                try
                {
                    if (root != null) CheckIsolation();
                    if (!stack.Peek().MoveNext()) { stack.Pop(); continue; }
                    wait = stack.Peek().Current;
                    if (wait is IEnumerator nested) { stack.Push(nested); continue; }
                }
                catch (Exception error) { Finish(false, error.ToString()); yield break; }
                yield return wait;
            }
            Finish(true, "Fresh slot, paid Buy, isolated reloads, three wipes and saved quota restart");
        }

        private bool expectingWriteError;

        private void CheckIsolation()
        {
            Require(manager && manager.GetInstanceID() == managerId && NetworkManager.singleton == manager,
                $"Original manager {managerId} lost or replaced during {phase}. No further slots opened.");
            Require(manager.SaveCheckPinned(root), "Temporary scope lost. No further slots opened.");
            Require(expectingWriteError || string.IsNullOrEmpty(manager.SaveError), "Save error: " + manager.SaveError);
        }

        private string PathFor(int slot) => Path.Combine(root, $"camp-{slot}.json");

        private void EmptyThird()
        {
            CheckIsolation();
            Require(!Directory.EnumerateFileSystemEntries(root, "camp-3*").Any() &&
                manager.SlotLabel(3).Contains("NEW RUN"), "Slot 3 was written or no longer empty");
        }

        private IEnumerator Until(string description, Func<bool> done)
        {
            float limit = Time.realtimeSinceStartup + 12;
            while (!done())
            {
                Require(Time.realtimeSinceStartup < limit, $"Timeout {description}, mode={manager.mode} " +
                    $"server={NetworkServer.active} client={NetworkClient.active} crew={PrototypePlayer.Active.Count}");
                yield return null;
            }
        }

        // Exercise real Mirror partial initialization without opening a network port.
        private void RejectBind(string before)
        {
            var original = manager.transport;
            var obj = new GameObject("Save check failing transport");
            var fail = obj.AddComponent<FailedBindTransport>();
            try
            {
                manager.transport = Transport.active = fail;
                NetworkServer.listen = true;
                Require(!manager.TryHostSlot(1) && fail.attempted && fail.stopped &&
                    manager.LobbyReady && manager.SaveCheckClosed && !string.IsNullOrEmpty(manager.SaveError),
                    "Failed host did not return to a clean retry state");
                Require(File.ReadAllText(PathFor(1)) == before, "Failed host changed the checkpoint");
                Note("Rejected transport startup, slot intact and unlocked");
            }
            finally
            {
                NetworkServer.listen = false;
                manager.transport = Transport.active = original;
                Destroy(obj);
            }
        }

        private IEnumerator Open(int slot, bool fresh, string failBeforeRetry = null)
        {
            phase = $"open slot {slot} fresh={fresh}";
            CheckIsolation();
            Require(manager.LobbyReady && !NetworkClient.active &&
                !NetworkServer.active && manager.SaveCheckClosed, "Previous host or lock still active");
            Require(File.Exists(PathFor(slot)) != fresh, "Unexpected pre-open file state");
            EmptyThird();
            if (failBeforeRetry != null) RejectBind(failBeforeRetry);
            NetworkServer.listen = false; // Mirror resets this on every shutdown.
            Require(manager.TryHostSlot(slot), "Slot activation failed: " + manager.SaveError);
            yield return Until("host spawn", () => NetworkClient.ready && NetworkClient.localPlayer && RunState);
            player = NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            Require(player && player.isOwned && player.isLocalPlayer && player.isServer && player.InShip &&
                player.IsAlive && !NetworkServer.listen && NetworkServer.connections.Count == 1 &&
                PrototypePlayer.Active.Count == 1, "Not a fresh listener-disabled host");
            Note($"{phase} manager={managerId} player={player.GetInstanceID()} netId={player.netId}");
        }

        private IEnumerator Close()
        {
            phase = "StopHost and verify manager survival";
            CheckIsolation();
            manager.StopHost();
            yield return null;
            yield return Until("shutdown", () => manager.mode == NetworkManagerMode.Offline &&
                !NetworkClient.active && !NetworkServer.active && !NetworkClient.localPlayer &&
                PrototypePlayer.Active.Count == 0 && manager.SaveCheckClosed && !player);
            yield return null;
            CheckIsolation();
            EmptyThird();
            Note($"Host stopped. Original manager {managerId} retained, player destroyed, slot released");
        }

        private void CheckShop(int slot, int day, float hp, bool bought)
        {
            CheckIsolation();
            EmptyThird();
            Require(!RunState.IsNightActive && !RunState.RunFailed && player.InShip && player.IsAlive &&
                player.ShopHealth == hp && !File.Exists(PathFor(slot)+".tmp"), "Invalid settled shop");
            var camp = manager.SaveCheckRead(root, slot);
            var q = camp.economy;
            var live = RunState.CaptureShop();
            Require(camp.hostHealth == hp && JsonUtility.ToJson(live) == JsonUtility.ToJson(q),
                "Persisted health or validated ledger differs from live shop");
            Require(q.Cycle == 1 && q.Day == day && !q.RunFailed && q.DaysPerQuota == 3 &&
                q.StarterCash == 100 && q.InitialQuota == 500 && q.QuotaTarget == q.InitialQuota &&
                q.Cash == q.StarterCash - (bought ? 40 : 0) && q.QuotaCredit == 0 &&
                q.DeliveryReceipts.Length == 0 && q.PurchaseReceipts.Length == (bought ? 1 : 0),
                "Unexpected progression, balance or receipts");
            Require(RunState.Cash == q.Cash && RunState.Day == q.Day && RunState.Cycle == q.Cycle &&
                RunState.QuotaCredit == q.QuotaCredit && RunState.QuotaTarget == q.QuotaTarget,
                "Published run differs from checkpoint");
            if (bought)
            {
                receipt ??= q.PurchaseReceipts[0];
                Require(receipt == q.PurchaseReceipts[0], "Purchase receipt changed on reload or wipe");
            }
            Note($"slot={slot} day={q.Day} cycle={q.Cycle} hp={hp} cash={q.Cash} " +
                $"credit={q.QuotaCredit} target={q.QuotaTarget} purchases={q.PurchaseReceipts.Length}");
        }

        private IEnumerator Buy()
        {
            phase = "virtual keyboard purchase";
            var key = FieldKeys.For(FieldAction.Buy);
            Note($"Buy binding={key} (virtual keyboard, saved mapping unchanged)");
            keyboard = InputSystem.AddDevice<Keyboard>();
            keyboard.MakeCurrent();
            var end = new WaitForEndOfFrame();
            yield return end;
            keyboard.MakeCurrent();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return end;
            Require(Keyboard.current == keyboard && keyboard[key].wasPressedThisFrame,
                "No Buy edge on current virtual keyboard");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return end;
            Require(!keyboard[key].isPressed, "Buy release missing");
            yield return Until("live purchase", () => player.ShopHealth == 125 && RunState.Cash == 60);
            RemoveKeyboard();
            if (!expectingWriteError) CheckShop(1, 1, 125, true);
        }

        private IEnumerator Wipe(int day, bool switchDuringFall = false)
        {
            phase = "wipe day " + day;
            Require(RunState.Day == day && RunState.QuotaCredit == 0, "Wrong day before deployment");
            string previous = File.ReadAllText(PathFor(1));
            manager.BeginOrEndNight(player);
            yield return Until("deployed", () => RunState.IsNightActive && player.IsAlive && !player.InShip);
            Require(File.ReadAllText(PathFor(1)) == previous, "Deployment overwrote settled checkpoint");
            player.ReceiveImpact(1000, Vector3.zero);
            Require(!player.IsAlive && !player.IsSpectator, "Impact did not wipe active crew");
            yield return Until("crew wipe settlement", () => !RunState.IsNightActive);
            Require(!player.IsAlive && RunState.Day == Math.Min(3, day+1) && RunState.RunFailed == (day == 3),
                "Expected exactly one day advance or third-day quota failure");
            var saved = manager.SaveCheckRead(root,1);
            Require(saved.hostHealth == 100 && saved.economy.Day == (day == 3 ? 1 : day+1) &&
                    !saved.economy.RunFailed && saved.economy.Cash == (day == 3 ? 100 : 60) &&
                    saved.economy.PurchaseReceipts.Length == (day == 3 ? 0 : 1),
                    "Settled checkpoint missing during fall");
            Note($"wipe={day} observed day={RunState.Day} failed={RunState.RunFailed} saved day={saved.economy.Day} before reset");
            if (switchDuringFall)
            {
                float started = Time.time;
                yield return Close();
                yield return Open(2,false);
                Require(Time.time-started < 3f,"Host switch missed fall window");
                player.ReceiveImpact(1,Vector3.zero);
                Require(player.ShopHealth == 99,"Could not stage slot 2 health sentinel");
                yield return new WaitForSeconds(3.1f);
                Require(player.ShopHealth == 99 && RunState.Day == 1 && manager.SaveCheckRead(root,2).hostHealth == 100,
                        "Old fall reset leaked into slot 2");
                Note("Switched slots during fall. Slot 2 player and save remained unchanged.");
                yield break;
            }
            if (returnPrefix != null) yield return CaptureReturn(day);
            else yield return Until("shop reset", () => player.IsAlive && player.InShip && !RunState.RunFailed);
            CheckShop(1, day == 3 ? 1 : day+1, 100, day != 3);
        }

        private IEnumerator CaptureReturn(int day)
        {
            Require(day==2 || day==3, "Unexpected return capture day");
            float started = Time.time, observed = Time.realtimeSinceStartup;
            var end = new WaitForEndOfFrame();
            yield return end;
            ReturnFrame(day,true);
            yield return Until("rendered shop reset", () =>
            {
                Require(player && !RunState.IsNightActive && !player.IsSpectator, "Lost active crew during return");
                if (player.IsAlive && player.InShip && !RunState.RunFailed) return true;
                Require(!player.IsAlive && player.ReturningToShip(RunState) && RunState.RunFailed==(day==3),
                    "Return state changed before relocation");
                return false;
            });
            float elapsed = Time.time-started;
            Note($"wipe={day} observed return {elapsed:F3}s game time, {Time.realtimeSinceStartup-observed:F3}s real time");
            Require(elapsed >= 3f-.05f, "Wipe returned before the three-second fall");
            yield return end;
            ReturnFrame(day,false);
        }

        private void ReturnFrame(int day, bool returning)
        {
            bool failed = returning && day==3;
            Require(NetworkServer.active && !NetworkServer.listen && NetworkClient.ready &&
                player && player.isServer && player.isLocalPlayer && player.netIdentity==NetworkClient.localPlayer &&
                !player.IsSpectator && !player.Menu.Open && !PrototypeEnvironmentBuildCheck.HideInspectionHud &&
                !RunState.IsNightActive && RunState.RunFailed==failed && player.ReturningToShip(RunState)==returning &&
                player.IsAlive!=returning && player.InShip!=returning && RunState.Day==(returning || day==2 ? 3 : 1) &&
                (returning || player.ShopHealth==100), "Wrong host, quota or return state");
            var image = ScreenCapture.CaptureScreenshotAsTexture();
            Require(image, "Missing return HUD frame");
            try
            {
                int y = returning ? 610 : 510;
                // Solid prompt stripes use raw UI colors. Font tints follow the render color space.
                Color accent = failed ? FieldMenu.Coral : FieldMenu.Amber;
                // At y610 only the band between the y581 and y620 prompts is unambiguous.
                int stripeStart = TintPixels(image,false,338,y+5,3,4,accent,false);
                int stripe = TintPixels(image,false,338,y,3,33,accent,false);
                int header = TintPixels(image,false,1084,22,158,40,FieldMenu.Amber);
                int label = TintPixels(image,false,354,y,580,33,failed ? FieldMenu.Coral : FieldMenu.Paper);
                string stage = returning ? (failed ? "quota-failed" : "returning") : "shop";
                string name = $"{returnPrefix}day{day}-{stage}.png";
                byte[] png = image.EncodeToPNG();
                Require(png != null && png.Length>0, "Missing return PNG");
                using (var file = File.Open(Path.Combine(Path.GetDirectoryName(result),name),FileMode.CreateNew))
                    file.Write(png,0,png.Length);
                Note($"{name} {image.width}x{image.height} day={RunState.Day} failed={failed} hp={player.ShopHealth} " +
                    $"stripeStart={stripeStart} stripe={stripe} header={header} label={label}");
                Require(stripeStart>=2 && stripe>=6 && header>=20 && label>=20, "Missing return HUD colors at " + stage);
                returnFrames++;
            }
            finally { Destroy(image); }
        }

        private void CheckExit(FieldMenu menu)
        {
            Require(NetworkServer.active && !NetworkServer.listen && NetworkClient.ready &&
                player && player.isLocalPlayer && player.isServer && player.IsAlive &&
                NetworkClient.localPlayer == player.netIdentity && player.Menu == menu &&
                menu.SaveCheckOnExit && RunState.IsNightActive && !player.InShip,
                "Unexpected leave, page change or host reset during save retry");
        }

        // HUD coordinates are centered. FieldMenu draws from the left edge even on ultrawide.
        // Sample the warning and the persistent exit action separately to reject a blank cleared frame.
        private static int CoralPixels(Texture2D image, bool exit, int x, int y, int width, int height)
            => TintPixels(image,exit,x,y,width,height,FieldMenu.Coral);

        private static int TintPixels(Texture2D image, bool exit, int x, int y, int width, int height,
            Color color, bool glyph=true)
        {
            float scale = Mathf.Min(image.width/1280f, image.height/720f);
            int left = Mathf.RoundToInt(exit ? x*scale : image.width*.5f + (x-640)*scale);
            int bottom = Mathf.RoundToInt(image.height*.5f + (360-y-height)*scale);
            // Compare in screenshot byte space. Linear rendering maps the UI tint
            // (249,162,144) to approximately (241,92,71) in the captured image.
            Color32 tint = glyph && QualitySettings.activeColorSpace == ColorSpace.Linear
                ? color.linear : color;
            int count = 0;
            foreach (Color32 c in image.GetPixels(left,bottom,Mathf.RoundToInt(width*scale),Mathf.RoundToInt(height*scale)))
                if (Math.Abs(c.r-tint.r)<=18 && Math.Abs(c.g-tint.g)<=18 &&
                    Math.Abs(c.b-tint.b)<=18) count++;
            return count;
        }

        private void SaveHudFrame(string stage, int top, bool exit=false, bool pending=true)
        {
            Require(player && player.isServer && player.isLocalPlayer && player.IsAlive &&
                !PrototypeEnvironmentBuildCheck.HideInspectionHud && player.Menu.Open==exit &&
                manager.SaveCheckRetryPending==pending && !string.IsNullOrEmpty(player.HostSaveWarning)==pending,
                "Unexpected warning or HUD state at " + stage);
            var image = ScreenCapture.CaptureScreenshotAsTexture();
            Require(image, "Failed to read " + stage);
            try
            {
                int pixels = exit ? CoralPixels(image,true,68,top,480,42) : CoralPixels(image,false,354,top,580,33);
                string name = hudPrefix + stage + ".png";
                byte[] png = image.EncodeToPNG();
                Require(png != null && png.Length > 0, "Missing PNG data");
                using (var output = File.Open(Path.Combine(Path.GetDirectoryName(result),name),FileMode.CreateNew))
                    output.Write(png,0,png.Length);
                Note($"{name} {image.width}x{image.height} pending={pending} coralPixels={pixels} {player.HostSaveWarning}");
                if (exit) Require(CoralPixels(image,true,84,394,335,46)>=20, "Exit action not rendered");
                if (pending)
                {
                    Require(pixels >= 20, "Missing rendered warning at " + stage);
                    if (exit) pendingExitPixels = pixels;
                }
                else Require(pixels*5 < pendingExitPixels, "Exit warning still visible after successful retry");
            }
            finally { Destroy(image); }
        }

        private IEnumerator CaptureRetry(FieldMenu menu)
        {
            phase = "render pending checkpoint";
            var end = new WaitForEndOfFrame();
            yield return null;
            yield return end;
            Require(player.InShip && !RunState.IsNightActive, "Expected shop before deploying");
            SaveHudFrame("shop-pending",581);
            manager.BeginOrEndNight(player);
            yield return Until("pending deployment", () => RunState.IsNightActive && player.IsAlive && !player.InShip);
            yield return null;
            yield return end;
            SaveHudFrame("field-pending",138);
            player.OpenSaveCheckExit();
            yield return null;
            yield return end;
            CheckExit(menu);
            SaveHudFrame("exit-pending",330,true);
        }

        private IEnumerator Run()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(result));
            File.WriteAllText(result, "RUNNING " + DateTime.UtcNow.ToString("O"));
            manager = FindAnyObjectByType<PrototypeSessionManager>();
            Require(manager && manager == NetworkManager.singleton && manager.mode == NetworkManagerMode.Offline &&
                !NetworkServer.active && !NetworkClient.active, "Original offline manager required");
            managerId = manager.GetInstanceID();
            root = manager.CreateSaveCheckRoot();
            CheckIsolation();
            Note("Temporary checkpoints " + root);
            Note("Single process, fresh Mirror host sessions. No lobby navigation or physical keyboard input.");
            yield return null;
            yield return Open(1, true);
            CheckShop(1, 1, 100, false);
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-cs-save-retry") >= 0)
            {
                // Windows denies replacement while this temporary file lacks delete sharing.
                string original = File.ReadAllText(PathFor(1));
                expectingWriteError = true;
                FieldMenu exitMenu = null;
                string snapshot = null;
                float observed = 0;
                using (var locked = File.Open(PathFor(1), FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (hudPrefix != null) hudLock = locked;
                    yield return Buy();
                    Require(!string.IsNullOrEmpty(manager.SaveError) && File.ReadAllText(PathFor(1)) == original,
                        "Purchase did not hit the intended replacement failure");
                    Note("Temporary slot locked, live purchase committed, original unchanged");
                    if (hudPrefix != null)
                    {
                        observed = Time.realtimeSinceStartup;
                        exitMenu = player.Menu;
                        snapshot = File.ReadAllText(PathFor(1)+".tmp");
                        yield return CaptureRetry(exitMenu);
                    }
                }
                hudLock = null;
                var began = Time.realtimeSinceStartup;
                if (hudPrefix == null)
                    yield return Until("automatic save retry", () => string.IsNullOrEmpty(manager.SaveError));
                else
                {
                    // Slow readback may have caused the first retry to encounter the lock again.
                    while (!string.IsNullOrEmpty(manager.SaveError))
                    {
                        CheckExit(exitMenu);
                        Require(Time.realtimeSinceStartup-began < 40, "Automatic retry timeout on exit page");
                        yield return null;
                    }
                    float cleared = Time.realtimeSinceStartup;
                    Note($"Retry cleared {cleared-observed:F3}s after observed failure, {cleared-began:F3}s after unlock");
                    yield return new WaitForEndOfFrame();
                    CheckExit(exitMenu);
                    Require(File.ReadAllText(PathFor(1)) == snapshot, "Retry changed the pending shop snapshot");
                    SaveHudFrame("exit-cleared",330,true,false);
                }
                expectingWriteError = false;
                Require(File.ReadAllText(PathFor(1)+".bak") == original, "Retry lost original backup");
                if (hudPrefix != null)
                {
                    // Stop directly with the page open. Never click confirmation or close via preferences.
                    yield return Close();
                    yield return Open(1,false);
                }
                CheckShop(1, 1, 125, true);
                if (hudPrefix == null) Note($"Automatic recovery after {Time.realtimeSinceStartup-began:F2}s with one receipt");
            }
            else yield return Buy();
            string first = File.ReadAllText(PathFor(1));
            yield return Close();

            // A new slot in between forces the live manager away from slot one's ledger.
            yield return Open(2, true);
            CheckShop(2, 1, 100, false);
            string second = File.ReadAllText(PathFor(2));
            yield return Close();
            Require(File.ReadAllText(PathFor(1)) == first, "Slot 2 changed slot 1");
            yield return Open(1, false, first);
            CheckShop(1, 1, 125, true);
            yield return Wipe(1, switchDuringFall:true);
            yield return Close();
            yield return Open(1, false);
            CheckShop(1, 2, 100, true);
            yield return Wipe(2);
            yield return Wipe(3);
            if (returnPrefix != null) Require(returnFrames==4, "Incomplete return HUD captures");
            yield return Close();
            yield return Open(1, false);
            CheckShop(1, 1, 100, false);
            yield return Close();
            Require(File.ReadAllText(PathFor(2)) == second, "Slot 1 changed slot 2");
            EmptyThird();
            Note("Slot 2 checkpoint content unchanged. Slot 3 empty, no lock, backup or temporary files.");
        }

        private void RemoveKeyboard()
        {
            if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
            keyboard = null;
        }

        private void OnDestroy() => RemoveKeyboard();

        private void Finish(bool pass, string detail)
        {
            if (finished) return;
            finished = true;
            hudLock?.Dispose();
            hudLock = null;
            RemoveKeyboard();
            string summary = $"{(pass ? "PASS" : "FAIL")} {phase} {detail}\n" + string.Join("\n", notes);
            try { File.WriteAllText(result, summary); }
            catch (Exception error) { Debug.LogError(error); pass = false; }
            if (!pass) Debug.LogError(summary);
            Application.Quit(pass ? 0 : 1);
        }
    }

    internal sealed partial class FieldMenu
    {
        internal bool SaveCheckOnExit => Open && _page==4 && !_showKeys && !_confirmLeave;
        internal void SelectSaveCheckExit() => Select(4);
    }

    public sealed partial class PrototypePlayer
    {
        internal void OpenSaveCheckExit()
        {
            if (_menu.Open || _debugMenu) throw new InvalidOperationException("Expected closed menus");
            _menu.Toggle();
            _menu.SelectSaveCheckExit();
            if (!_menu.SaveCheckOnExit) throw new InvalidOperationException("Exit page not open");
            SetFieldCursor();
            _sendTimer = 0;
        }
    }

    public sealed partial class PrototypeSessionManager
    {
        internal bool SaveCheckRetryPending => _pendingCheckpoint != null;
        internal bool SaveCheckClosed => _slotLock == null && _campPath == null && _loaded == null && _slot == 0;

        // Neither the path nor the slot filename can be supplied by a launch argument.
        // Leave the override installed through process exit, including any failed restart.
        internal string CreateSaveCheckRoot()
        {
            if (!SaveCheckClosed || _saveRoot != null || mode != NetworkManagerMode.Offline)
                throw new InvalidOperationException("Existing save scope");
            string path = Path.Combine(Path.GetTempPath(), "crew-save-" + Guid.NewGuid().ToString("N"));
            if (Directory.Exists(path) || File.Exists(path)) throw new IOException("Temporary path collision");
            Directory.CreateDirectory(path);
            _saveRoot = path;
            return path;
        }

        internal bool SaveCheckPinned(string root) => !string.IsNullOrEmpty(root) && _saveRoot == root &&
            (_campPath == null || (_slot >= 1 && _slot <= 2 && _campPath == Path.Combine(root, $"camp-{_slot}.json")));

        internal Camp SaveCheckRead(string root, int slot)
        {
            if (!SaveCheckPinned(root) || _slotLock == null || _slot != slot || _campPath == null)
                throw new InvalidOperationException("Unexpected checkpoint scope");
            return ReadCamp(_campPath, slot);
        }
    }
}
#endif
