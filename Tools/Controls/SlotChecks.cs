// The runner includes PrototypeSessionManager.Saves.cs in this isolated namespace.
// Use the real slot files, checksum, lock, replacement and ledger validation, with
// public-field JSON and synchronous stand-ins for host startup and player creation.
using System;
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
    }
    enum NetworkManagerMode { Offline }
    static class NetworkClient { public static bool active; }
    static class NetworkServer
    {
        public static bool active;
        public static readonly Connection localConnection = new();
    }
    class Connection { public PrototypePlayer identity; }
    public sealed partial class PrototypePlayer
    {
        bool isServer => NetworkServer.active;
        Connection connectionToClient => NetworkServer.localConnection;
        public float health = 100;
        public bool IsAlive => health > 0;
        public bool InShip = true;
        public T GetComponent<T>() where T : class => this as T;
        public static implicit operator bool(PrototypePlayer player) => player != null;
    }
    class Shop
    {
        public bool IsNightActive;
        public QuotaLedger ledger;
        public QuotaSnapshot CaptureShop() => ledger.Capture();
        public static implicit operator bool(Shop shop) => shop != null;
    }

    public sealed partial class PrototypeSessionManager
    {
        NetworkManagerMode mode => NetworkManagerMode.Offline;
        readonly Shop Run = new();
        PrototypePlayer Player => NetworkServer.localConnection.identity;
        int starts;

        void StartHost()
        {
            starts++;
            NetworkServer.active = true;
            NetworkServer.localConnection.identity = new PrototypePlayer();
            Run.ledger = _loaded == null ? new QuotaLedger(100,3,25,50) : QuotaLedger.Restore(_loaded.economy);
            if (_loaded != null) Player.LoadHostHealth(_loaded.hostHealth);
            else SaveShop();
            _loaded = null;
        }
        void StopHost()
        {
            CloseSlot();
            NetworkServer.active = false;
            NetworkServer.localConnection.identity = null;
        }
        static void Require(bool ok,string reason)
        {
            if (!ok) throw new Exception(reason);
        }
        void Open(int number)
        {
            Require(TryHostSlot(number) && _slotLock != null && SaveError == null,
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

        void Exercise(string scenario)
        {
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
