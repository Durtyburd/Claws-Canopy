// The runner includes PrototypeSessionManager.Saves.cs in this isolated namespace.
// Use the real slot files, checksum, lock, replacement and ledger validation, with
// public-field JSON and synchronous stand-ins for host startup and player creation.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace ClawCanopy.Prototype.SlotFixture
{
    static class Application
    {
        public static string persistentDataPath => throw new Exception("Runtime save path forbidden");
    }
    static class JsonUtility
    {
        static readonly JsonSerializerOptions Options = new() { IncludeFields = true };
        public static string ToJson<T>(T value) => JsonSerializer.Serialize(value,Options);
        public static T FromJson<T>(string json) => JsonSerializer.Deserialize<T>(json,Options);
    }
    static class Debug
    {
        public static void LogWarning(string message) {}
        public static void LogError(string message) {}
        public static void LogError(string message,object context) => throw new Exception(message);
        public static void LogException(Exception error, object sender) => throw error;
    }
    enum NetworkManagerMode { Offline, Host }
    static class NetworkClient { public static bool active; }
    static class NetworkServer
    {
        public static bool active;
        public static readonly Connection localConnection = new();
        public static void Shutdown() => active=false;
    }
    class Connection { public PrototypePlayer identity; }
    public sealed partial class PrototypePlayer
    {
        bool isServer => NetworkServer.active;
        internal Connection connectionToClient;
        public float health = 100;
        public bool IsAlive => !IsSpectator && health > 0;
        public bool InShip = true;
        internal static readonly List<PrototypePlayer> Active = new();
        public void LostOnExpedition() => health = 0;
        public T GetComponent<T>() where T : class => this as T;
        public static implicit operator bool(PrototypePlayer player) => player != null;
    }
    partial class Shop
    {
        static class Mathf
        {
            public static int Max(int a,int b) => Math.Max(a,b);
            public static float Max(float a,float b) => Math.Max(a,b);
        }
        const int initialQuota=100, daysPerQuota=3, starterCash=25, quotaIncrease=50;
        bool _settling, isNightActive, runFailed, OfferPaid;
        float secondsRemaining;
        internal double DepartureTime, LaunchTime;
        int cash, quotaCredit, quotaTarget, day, cycle, SelectedOffer;
        readonly List<int> Offers = new();
        QuotaLedger _ledger;
        public QuotaLedger ledger => _ledger;
        public bool IsNightActive { get => isNightActive; set => isNightActive=value; }
        public bool RunFailed => runFailed;
        public bool ShopCleared => !IsNightActive && secondsRemaining == 0 && LaunchTime == 0 &&
                                   DepartureTime == 0 && !OfferPaid && SelectedOffer == -1 && Offers.Count == 0;
        public bool CanMutate => NetworkServer.active;
        public void Expire() => SettleNight(true);
        public static implicit operator bool(Shop shop) => shop != null;
    }

    public class ManagerBase
    {
        public virtual void OnStopServer() {}
        public virtual void Update() {}
    }
    record WaitForSeconds(float seconds);
    public sealed partial class PrototypeSessionManager : ManagerBase
    {
        NetworkManagerMode mode;
        bool failBind;
        internal readonly Shop Run = new();
        Shop _subscribedRun;
        readonly List<int> _spawnedTargets = new();
        bool _transitioning;
        uint _sessionGeneration;
        IEnumerator pending;
        int resets;
        void ClearExpeditionCargo() {}
        void ResetActorsAtBase(bool returning)
        {
            resets++;
            foreach (var p in PrototypePlayer.Active)
            {
                p.PrepareForNight(false,returning);
                p.InShip = true;
            }
        }
        void StartCoroutine(IEnumerator routine)
        {
            pending = routine;
            Require(pending.MoveNext(),"reset should yield before moving crew");
        }
        PrototypePlayer Player => NetworkServer.localConnection.identity;
        int starts;

        void StartHost()
        {
            starts++;
            mode=NetworkManagerMode.Host;
            if (failBind) throw new IOException("simulated bind error");
            NetworkServer.active = true;
            SubscribeToRun();
            Join(NetworkServer.localConnection);
        }
        void StopServer()
        {
            PrototypePlayer.Active.Clear();
            NetworkServer.localConnection.identity = null;
            OnStopServer();
            NetworkServer.Shutdown();
            mode=NetworkManagerMode.Offline;
        }
        static void Require(bool ok,string reason)
        {
            if (!ok) throw new Exception(reason);
        }
        void Open(int number)
        {
            Require(TryHostSlot(number) && _slotLock != null && SaveError == null && Run.ShopCleared,
                    $"cannot open slot {number}: {SaveError}");
        }
        void Refused(int number)
        {
            int before = starts;
            Require(!TryHostSlot(number) && starts == before && !NetworkServer.active &&
                    _slotLock == null && _campPath == null && _loaded == null && SaveError != null,
                    $"failed open leaked state or started host for slot {number}");
        }
        void InvalidFile(string text)
        {
            string path = SlotPath(1);
            File.WriteAllText(path,text);
            Require(SlotLabel(1).Contains("UNREADABLE"),"corrupt label");
            Refused(1);
            Require(File.ReadAllText(path) == text,"failed read overwrote original");
        }
        static string Encode(Camp camp)
        {
            var json = JsonUtility.ToJson(camp);
            return JsonUtility.ToJson(new Envelope { json = json, digest = Digest(json) });
        }

        internal static void CheckSlots(string scenario)
        {
            // Only accept a per-case child of the harness's temporary assembly folder.
            var cwd = new DirectoryInfo(Directory.GetCurrentDirectory());
            var bin = new DirectoryInfo(AppContext.BaseDirectory);
            Require(cwd.Parent != null && Path.GetRelativePath(bin.FullName,cwd.Parent.FullName) == "." &&
                    Path.GetRelativePath(Path.GetTempPath(),bin.Parent.FullName) == ".","outside test sandbox");
            var fixture = new PrototypeSessionManager { _saveRoot = Path.Combine(cwd.FullName,"sandbox") };
            try { fixture.Exercise(scenario); }
            finally { fixture.StopHost(); }
        }

        void Settlement(string scenario)
        {
            Open(1);
            bool failure = scenario.EndsWith("failure");
            bool returning = scenario.StartsWith("extract") || scenario == "lost";
            bool expiry = scenario.StartsWith("expiry");
            Require(Run.ledger.TryPurchase("prior",5),"initial purchase");
            if (failure)
            {
                Run.ledger.AdvanceDay();
                Run.ledger.AdvanceDay();
            }
            Player.health = 125;
            SaveShop();
            string first = _campPath;
            string before = File.ReadAllText(first);
            Player.InShip = false;
            Run.IsNightActive = true;
            if ((!returning && !expiry) || scenario == "lost") Player.LostOnExpedition();
            if (expiry)
            {
                Run.NightExpired += () => Require(File.ReadAllText(first) == before,
                    "expiry event wrote before ledger settlement");
                Run.Expire();
            }
            else
            {
                _transitioning = true;
                using (scenario == "retry" ? File.Open(first+".tmp",FileMode.Create,FileAccess.Write,FileShare.None) : null)
                {
                    if (returning) Run.EndNightEarly(); else Run.CrewWipe();
                }
                StartCoroutine(ResetCrewAfterSettlement(_sessionGeneration,!returning,returning));
            }
            Require(Run.RunFailed == failure && Run.ledger.Day == (failure ? 3 : 2) && !Player.InShip &&
                    _transitioning && resets == 0,"live state changed before delay");
            Require((pending.Current is WaitForSeconds {seconds:3}) == (!returning && !expiry),"wrong delay");
            Run.CrewWipe(); // A second cause on the same frame must not advance twice.
            if (scenario == "retry")
            {
                Require(SaveError != null && File.ReadAllText(first) == before,"failed save damaged prior slot");
            }
            else
            {
                var early = ReadCamp(first,1);
                Require(!early.economy.RunFailed && early.economy.Day == (failure ? 1 : 2) &&
                        early.economy.Cash == (failure ? 25 : 20) &&
                        early.economy.PurchaseReceipts.Length == (failure ? 0 : 1) &&
                        early.hostHealth == (scenario == "lost" ? 1 : 100),"wrong checkpoint during delay");
            }
            if (scenario == "switch")
            {
                StopHost();
                Open(2);
                Player.health = 123;
                SaveShop();
                string second = File.ReadAllText(_campPath);
                _transitioning = true;
                Require(!pending.MoveNext() && resets == 0 && _transitioning && Player.health == 123 &&
                        File.ReadAllText(_campPath) == second,"slot 1 reset leaked into slot 2");
                StopHost();
                Open(1);
                Require(Run.ledger.Day == 2 && Player.health == 100,"slot 1 lost settlement on immediate exit");
                return;
            }
            Require(!pending.MoveNext() && resets == 1 && !_transitioning && !Run.RunFailed &&
                    SaveError == null,"deferred reset or retry failed");
            var saved = ReadCamp(first,1);
            Require(saved.hostHealth == Player.ShopHealth &&
                    JsonUtility.ToJson(saved.economy) == JsonUtility.ToJson(Run.CaptureShop()),
                    "projected state differs from settled shop");
            Require(File.ReadAllText(first+".bak") == before,"duplicate checkpoint replaced backup");
        }

        void Exercise(string scenario)
        {
            if (scenario.StartsWith("flow-"))
            {
                CheckpointFlow(scenario.Substring(5));
                return;
            }
            if (scenario.StartsWith("input-"))
            {
                ShopInput(scenario.Substring(6));
                return;
            }
            if (scenario.StartsWith("guest-"))
            {
                GuestPurchase(scenario.Substring(6));
                return;
            }
            if (scenario.StartsWith("settle-"))
            {
                Settlement(scenario.Substring(7));
                return;
            }
            string path = SlotPath(1);
            if (scenario == "contender")
            {
                string original = File.ReadAllText(path);
                Refused(1);
                Open(2);
                Require(File.ReadAllText(path) == original,"second writer changed first slot");
                return;
            }
            if (scenario == "reopen")
            {
                Open(1);
                Require(Run.ledger.Cash == 124 && File.Exists(SlotPath(2)),"owner or independent slot lost");
                return;
            }
            if (scenario == "roundtrip")
            {
                Refused(0);
                Refused(4);
                for (int slot=1; slot<=3; slot++)
                {
                    Require(SlotLabel(slot).Contains("NEW RUN"),"slot was not empty");
                    Open(slot);
                    Player.health = 70+slot;
                    Require(Run.ledger.TryRecordDelivery("body",100*slot),"record delivery");
                    Run.ledger.AdvanceDay();
                    SaveShop();
                    Require(SaveError == null,"first replacement");
                    Require(Run.ledger.TryPurchase("shop",10),"record purchase");
                    SaveShop();
                    Require(SaveError == null && !File.Exists(_campPath+".tmp") &&
                            ReadCamp(_campPath+".bak",slot).economy.Cash == 25+100*slot,"backup rotation");
                    StopHost();
                }
                for (int slot=3; slot>=1; slot--)
                {
                    Open(slot);
                    Require(Player.health == 70+slot && Run.ledger.Cash == 15+100*slot &&
                            Run.ledger.QuotaCredit == 100*slot && Run.ledger.Day == 2 &&
                            SlotLabel(slot).Contains("$"+Run.ledger.Cash),"slot isolation");
                    Require(!Run.ledger.TryRecordDelivery("body",1) && !Run.ledger.TryPurchase("shop",1),
                            "restored receipt replay");
                    StopHost();
                }
                return;
            }
            Open(1);
            Require(Run.ledger.TryRecordDelivery("body",100) && Run.ledger.TryPurchase("shop",1),"seed save");
            SaveShop();
            Require(SaveError == null,"seed write failed");
            string saved = File.ReadAllText(path);
            switch (scenario)
            {
                case "startup":
                    StopHost();
                    byte[] original=File.ReadAllBytes(path);
                    failBind=true;
                    int before=starts;
                    for (int i=1;i<=2;i++)
                    {
                        Require(!TryHostSlot(1) && LobbyReady && starts==before+i &&
                                !NetworkServer.active && _slotLock==null && _loaded==null &&
                                _campPath==null && !string.IsNullOrEmpty(SaveError),"bind recovery");
                        using (File.Open(path+".lock",FileMode.Open,FileAccess.ReadWrite,FileShare.None)) {}
                        Require(original.AsSpan().SequenceEqual(File.ReadAllBytes(path)),"bind failure changed bytes");
                    }
                    failBind=false;
                    Open(1);
                    Require(Run.ledger.Cash==124 && original.AsSpan().SequenceEqual(File.ReadAllBytes(path)),
                            "retry changed original checkpoint");
                    return;
                case "owner":
                    Console.WriteLine("locked");
                    Require(Console.ReadLine() == "release","lost owner handshake");
                    Require(File.ReadAllText(path) == saved,"overlap corrupted owner file");
                    return;
                case "gates":
                    Player.health = 60;
                    Run.IsNightActive = true;
                    SaveShop();
                    Run.IsNightActive = false;
                    Player.InShip = false;
                    SaveShop();
                    Player.InShip = true;
                    Player.health = 0;
                    SaveShop();
                    Require(File.ReadAllText(path) == saved,"ineligible shop save");
                    StopHost();
                    NetworkClient.active = true;
                    Require(!TryHostSlot(1) && _slotLock == null,"guest took host slot");
                    return;
                case "failed-write":
                    Player.health = 77;
                    using (File.Open(path+".tmp",FileMode.Create,FileAccess.Write,FileShare.None))
                        SaveShop();
                    Require(SaveError != null && File.ReadAllText(path) == saved,"failed write damaged checkpoint");
                    SaveShop();
                    Require(SaveError == null && ReadCamp(path,1).hostHealth == 77,"write retry");
                    return;
            }
            StopHost();
            if (scenario == "failed-read")
            {
                using (File.Open(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None))
                {
                    Require(SlotLabel(1).Contains("UNREADABLE"),"locked file appeared empty");
                    Refused(1);
                }
                Require(File.ReadAllText(path) == saved,"locked read damaged file");
            }
            else if (scenario == "corrupt")
            {
                InvalidFile("{");
                var envelope = JsonUtility.FromJson<Envelope>(saved);
                envelope.json += " ";
                InvalidFile(JsonUtility.ToJson(envelope));
                foreach (Action<Camp> edit in new Action<Camp>[] {
                    c=>c.version++,c=>c.slot=2,c=>c.hostHealth=0,c=>c.hostHealth=151,
                    c=>c.economy=null,c=>c.economy.QuotaTarget++ })
                {
                    var bad = JsonUtility.FromJson<Camp>(envelope.json);
                    edit(bad);
                    InvalidFile(Encode(bad));
                }
                File.WriteAllText(path,saved);
                File.Copy(path,SlotPath(2));
                Refused(2);
            }
            else if (scenario == "duplicates")
            {
                var camp = ReadCamp(path,1);
                camp.economy.DeliveryReceipts = new[]{"body","body"};
                InvalidFile(Encode(camp));
                camp.economy.DeliveryReceipts = new[]{"body"};
                camp.economy.Cash--;
                camp.economy.PurchaseReceipts = new[]{"shop","shop"};
                InvalidFile(Encode(camp));
                File.WriteAllText(path,saved);
            }
            else throw new ArgumentException(scenario);
            Open(1);
            Require(Run.ledger.Cash == 124 && SaveError == null,"reopen after failed read");
        }
    }
}
