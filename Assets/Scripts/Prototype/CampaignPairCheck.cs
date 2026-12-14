#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using kcp2k;
using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    // The stock KCP bind uses Any even for a loopback client. Keep the server
    // callbacks and socket settings, replacing only socket creation for this trial.
    internal sealed class CampaignLoopback : KcpTransport
    {
        private static readonly IPEndPoint Endpoint = new IPEndPoint(IPAddress.Loopback, 17985);

        private sealed class LocalServer : KcpServer
        {
            internal LocalServer(Action<int, IPEndPoint> connected,
                Action<int, ArraySegment<byte>, KcpChannel> data, Action<int> disconnected,
                Action<int, kcp2k.ErrorCode, string> error, KcpConfig settings)
                : base(connected, data, disconnected, error, settings) { }

            public override void Start(ushort port)
            {
                if (IsActive() || config.DualMode || port != Endpoint.Port)
                    throw new InvalidOperationException("Invalid campaign listener");
                var bound = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                try
                {
                    bound.ExclusiveAddressUse = true;
                    bound.Bind(Endpoint);
                    bound.Blocking = false;
                    kcp2k.Common.ConfigureSocketBuffers(bound, config.RecvBufferSize, config.SendBufferSize);
                    if (!Endpoint.Equals(bound.LocalEndPoint)) throw new IOException("Nonlocal listener");
                    socket = bound;
                }
                catch { bound.Dispose(); throw; }
            }
        }

        protected override void Awake()
        {
            DualMode = false;
            Port = 17985;
            base.Awake();
        }

        public override void ServerStart()
        {
            if (server.IsActive()) throw new InvalidOperationException("Duplicate listener");
            server = new LocalServer(
                (id, ep) => OnServerConnectedWithAddress.Invoke(id, ep.PrettyAddress()),
                (id, msg, channel) => OnServerDataReceived.Invoke(id, msg, FromKcpChannel(channel)),
                id => OnServerDisconnected.Invoke(id),
                (id, error, reason) => OnServerError.Invoke(id, ToTransportError(error), reason), config);
            server.Start(Port);
        }

        public override void ClientConnect(Uri uri) => throw new InvalidOperationException("Literal IP only");

        public override void ClientConnect(string address)
        {
            if (address != "127.0.0.1" || Port != Endpoint.Port || config.DualMode)
                throw new IOException("Invalid campaign destination");
            base.ClientConnect(address);
        }

        internal string VerifyEndpoint(bool hosting)
        {
            var local = (hosting ? server.LocalEndPoint : client.LocalEndPoint) as IPEndPoint;
            if (local == null || !IPAddress.Loopback.Equals(local.Address) || local.Port <= 0 ||
                !Endpoint.Equals(hosting ? local : client.remoteEndPoint))
                throw new IOException("Unexpected KCP endpoint");
            return local.ToString();
        }
    }

    public sealed partial class PrototypeSessionManager
    {
        internal string PinCampaignRoot(Guid id, bool guest)
        {
            if (!SaveCheckClosed || _saveRoot != null || !LobbyReady || mode != NetworkManagerMode.Offline)
                throw new InvalidOperationException("Existing save or session");
            string folder = Path.Combine(Path.GetTempPath(), "campaign-pair-" + id.ToString("N"));
            string path = Path.Combine(folder, guest ? "guest" : "slots");
            string start = Path.Combine(folder, "token.start");
            foreach (string item in new[] { folder, path, start })
                if ((File.GetAttributes(item) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Redirected campaign path");
            if (File.ReadAllText(start) != id.ToString("N")) throw new IOException("Invalid campaign token");
            return _saveRoot = path;
        }

        internal bool CampaignCommitted => _slot == 1 && _slotLock != null &&
            _pendingCheckpoint == null && string.IsNullOrEmpty(SaveError);
    }

    public sealed class CampaignPairCheck : MonoBehaviour
    {
        [Serializable]
        private sealed class Sample
        {
            public string token, role, phase, endpoint;
            public int pid, cash, day, cycle, credit, target;
            public uint hostId, guestId;
            public float hostHp, guestHp, seconds;
            public bool hunt, offline;
        }

        private string folder, root, role, token, phase;
        private PrototypeSessionManager manager;
        private CampaignLoopback transport;
        private PrototypePlayer host, guest;
        private bool observedOffline;
        private bool Hosting => role != "client";
        private string Slot => Path.Combine(root, "camp-1.json");
        private string PathFor(string name) => Path.Combine(folder, name);
        private bool Seen(string name) => File.Exists(PathFor(name)) && File.ReadAllText(PathFor(name)) == token;
        private static void Check(bool ok, string why)
        {
            if (!ok) throw new InvalidOperationException(why);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartRequested()
        {
            var args = Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || !args.Contains("-csdev") || !args.Contains("-cs-campaign-pair-check")) return;
            try
            {
                var flags = new[] { "-csdev", "-cs-campaign-pair-check", "-cs-campaign-role", "-cs-campaign-run" };
                Check(!Application.isBatchMode && flags.All(f => args.Count(a => a == f) == 1) &&
                    !args.Any(a => a.StartsWith("-cs", StringComparison.OrdinalIgnoreCase) && !flags.Contains(a)),
                    "Use the dedicated campaign launcher");
                string token = args[Array.IndexOf(args, flags[3]) + 1];
                string role = args[Array.IndexOf(args, flags[2]) + 1];
                var id = Guid.ParseExact(token, "N");
                Check(id.ToString("N") == token && token[12] == '4' && "89ab".Contains(token[16]) &&
                    (role == "host" || role == "client" || role == "fresh"), "Invalid run or role");
                var manager = FindAnyObjectByType<PrototypeSessionManager>();
                Check(manager && manager == NetworkManager.singleton, "Missing manager");
                string root = manager.PinCampaignRoot(id, role == "client");
                Application.runInBackground = true;
                var fixture = new GameObject("Campaign recovery check").AddComponent<CampaignPairCheck>();
                fixture.manager = manager;
                fixture.root = root;
                fixture.folder = Directory.GetParent(root).FullName;
                fixture.token = token;
                fixture.role = role;
                fixture.transport = fixture.gameObject.AddComponent<CampaignLoopback>();
                manager.transport = Transport.active = fixture.transport;
                fixture.StartCoroutine(fixture.Guard());
            }
            catch (Exception e) { Debug.LogException(e); Application.Quit(2); }
        }

        private void Publish(string name, string value = null)
        {
            string path = PathFor(name);
            File.WriteAllText(path + ".tmp", value ?? token);
            File.Move(path + ".tmp", path);
        }

        private void Scope()
        {
            Check(manager && manager == NetworkManager.singleton && manager.SaveCheckPinned(root) &&
                manager.transport == transport && Transport.active == transport, "Isolation lost");
            Check(Hosting || manager.SaveCheckClosed, "Guest opened slot");
            Check(!Directory.EnumerateFileSystemEntries(PathFor("guest")).Any(), "Guest save created");
            foreach (string path in Directory.EnumerateFileSystemEntries(PathFor("slots")))
            {
                string name = Path.GetFileName(path);
                Check((name == "camp-1.json" || name == "camp-1.json.bak" || name == "camp-1.json.lock" ||
                    (!Hosting && name == "camp-1.json.tmp")) &&
                    (File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == 0,
                    "Unexpected slot entry " + name);
            }
        }

        // Each yielded predicate is a bounded barrier. Abort remains cooperative
        // even when the launcher cannot safely terminate the original host.
        private IEnumerator Guard()
        {
            using var steps = Trial();
            Func<bool> waiting = null;
            float until = 0;
            while (true)
            {
                try
                {
                    Check(!Seen("abort"), "Launcher cancelled");
                    if (waiting == null || waiting())
                    {
                        Scope();
                        if (!steps.MoveNext()) break;
                        waiting = steps.Current;
                        until = Time.realtimeSinceStartup + 65;
                    }
                    Check(Time.realtimeSinceStartup < until, "Timeout");
                }
                catch (Exception e)
                {
                    Debug.LogError(role + " " + phase + " " + e);
                    try { Publish(role + ".failure", phase + " " + e); }
                    catch (Exception io) { Debug.LogException(io); }
                    Application.Quit(1);
                    yield break;
                }
                yield return null;
            }
            Application.Quit(0);
        }

        private Func<bool> Wait(string label, Func<bool> predicate)
        {
            phase = label;
            Debug.Log("Campaign " + role + " " + phase);
            return predicate;
        }

        private void VerifyCopies()
        {
            Check(File.ReadAllBytes(Slot).SequenceEqual(File.ReadAllBytes(PathFor("guest-paid.camp"))) &&
                File.ReadAllBytes(Slot + ".bak").SequenceEqual(File.ReadAllBytes(PathFor("host-paid.camp"))),
                "Primary or backup changed");
        }

        private void Shop(int purchases, string copy = null)
        {
            Check(manager.CampaignCommitted && !manager.Run.IsNightActive && host.InShip, "Uncommitted shop");
            var camp = manager.SaveCheckRead(root, 1);
            var q = camp.economy;
            Check(JsonUtility.ToJson(q) == JsonUtility.ToJson(manager.Run.CaptureShop()) &&
                camp.hostHealth == host.ShopHealth && camp.hostHealth == (purchases == 0 ? 100 : 125) &&
                q.Cash == 100 - 40 * purchases && q.Day == 1 && q.Cycle == 1 && !q.RunFailed &&
                q.InitialQuota == 500 && q.QuotaTarget == 500 && q.QuotaCredit == 0 && q.DaysPerQuota == 3 &&
                q.StarterCash == 100 && q.DeliveryReceipts.Length == 0 &&
                q.PurchaseReceipts.Length == purchases && q.PurchaseReceipts.Distinct().Count() == purchases,
                "Checkpoint differs from expected live shop");
            if (copy != null) File.Copy(Slot, PathFor(copy + ".camp"));
            if (purchases == 2) VerifyCopies();
        }

        private PrototypePlayer Local => NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
        private bool Connected() => NetworkClient.ready && NetworkClient.localPlayer && manager.Run;
        private bool State(int cash, int ownerHp, int guestHp, bool hunt = false)
        {
            var run = manager.Run;
            return Connected() && host && guest && host.IsAlive && guest.IsAlive &&
                host.ShopHealth == ownerHp && guest.ShopHealth == guestHp &&
                host.InShip != hunt && guest.InShip != hunt && run.IsNightActive == hunt &&
                run.Cash == cash && run.Day == 1 && run.Cycle == 1 && !run.RunFailed &&
                run.QuotaCredit == 0 && run.QuotaTarget == 500 && !run.BoardingWarning &&
                (hunt ? run.SecondsRemaining > 0 : run.SecondsRemaining == 0);
        }

        private void Record(string stage)
        {
            var run = manager.Run;
            Check(Local == (Hosting ? host : guest) && Local.isOwned && Local.isLocalPlayer &&
                Local.isServer == Hosting && NetworkClient.connection.owned.Contains(Local.netIdentity) &&
                Local.PodRoster.Count == 2 && Local.PodRoster.Contains(host) && Local.PodRoster.Contains(guest) &&
                Local.PodRoster.Count(p => p.isOwned) == 1 && !Local.PodTarget && !Local.SpectatingCrew,
                "Invalid crew, camera or ownership");
            if (Hosting)
                Check(NetworkServer.connections.Count == 2 && host.connectionToClient == NetworkServer.localConnection &&
                    guest.connectionToClient.address == "127.0.0.1", "Unexpected server peer");
            Publish(role + "-" + stage + ".json", JsonUtility.ToJson(new Sample
            {
                token = token, role = role, phase = stage, pid = System.Diagnostics.Process.GetCurrentProcess().Id,
                endpoint = transport.VerifyEndpoint(Hosting), hostId = host.netId, guestId = guest.netId,
                hostHp = host.ShopHealth, guestHp = guest.ShopHealth, cash = run.Cash,
                day = run.Day, cycle = run.Cycle, target = run.QuotaTarget, credit = run.QuotaCredit,
                hunt = run.IsNightActive, seconds = run.SecondsRemaining, offline = observedOffline
            }));
        }

        private void Connect()
        {
            Check(manager.LobbyReady && manager.SaveCheckClosed && manager.SaveCheckPinned(root), "Not offline");
            manager.networkAddress = "127.0.0.1";
            manager.StartClient();
        }

        private IEnumerator<Func<bool>> Trial()
        {
            Publish(role + ".started");
            yield return Wait("isolated startup", () => manager.LobbyReady && manager.SaveCheckClosed);
            bool restored = role == "fresh";
            if (Hosting)
            {
                if (restored)
                {
                    Check(Seen("host-ended") && Seen("client-offline"), "Premature replacement");
                    VerifyCopies();
                }
                else Check(!Directory.EnumerateFileSystemEntries(root).Any(), "Nonempty original scope");
                NetworkServer.listen = true;
                Check(manager.TryHostSlot(1), "Slot open failed " + manager.SaveError);
                yield return Wait("solo host", () => Connected() && Local.InShip && Local.IsAlive);
                host = Local;
                Check(host.PodRoster.Count == 1 && host.isServer && host.isOwned, "Unexpected initial roster");
                transport.VerifyEndpoint(true);
                Shop(restored ? 2 : 0, restored ? null : "initial");
                Publish(role + "-ready");
            }

            if (!Hosting)
            {
                yield return Wait("host ready", () => Seen("host-ready"));
                Connect();
            }
            yield return Wait("pair", () => Connected() && Local.PodRoster.Count == 2);
            var peer = Local.PodRoster.Single(p => p != Local);
            host = Hosting ? Local : peer;
            guest = Hosting ? peer : Local;
            if (!restored)
            {
                yield return Wait("fresh crew", () => State(100, 100, 100));
                Record("joined");
                if (Hosting)
                {
                    yield return Wait("guest ready", () => Seen("client-ready") && host.RescueActionReady);
                    host.PodAction(7);
                }
                else Publish("client-ready");

                yield return Wait("host purchase", () => State(60, 125, 100));
                Record("paid");
                if (Hosting)
                {
                    Shop(1, "host-paid");
                    yield return Wait("guest cooldown", () => guest.RescueActionReady);
                    Publish("buy");
                }
                else
                {
                    yield return Wait("guest purchase authorized", () => Seen("buy"));
                    guest.PodAction(7);
                }
                yield return Wait("guest purchase", () => State(20, 125, 125));
                Record("both");
                if (Hosting)
                {
                    Shop(2, "guest-paid");
                    yield return Wait("both paid", () => Seen("client-paid"));
                    manager.BeginOrEndNight(host);
                }
                else Publish("client-paid");

                yield return Wait("live hunt", () => State(20, 125, 125, true) &&
                    FindAnyObjectByType<PrototypeHuntTarget>());
                if (Hosting)
                {
                    VerifyCopies();
                    Check(manager.CampaignCommitted, "Write pending at host loss");
                }
                Record("armed");
                if (Hosting)
                {
                    yield return Wait("disposable host awaiting loss", () =>
                    {
                        Check(State(20, 125, 125, true) && manager.CampaignCommitted, "Hunt ended before loss");
                        return false;
                    });
                    throw new InvalidOperationException("Original must not resume");
                }

                var previous = NetworkClient.connection;
                var roster = guest.PodRoster;
                yield return Wait("offline", () => Seen("host-ended") && manager.LobbyReady &&
                    manager.mode == NetworkManagerMode.Offline && !NetworkClient.ready &&
                    NetworkClient.connection == null && !NetworkClient.localPlayer && previous.owned.Count == 0 &&
                    NetworkClient.spawned.Count == 0 && !host && !guest && roster.Count == 0 &&
                    PrototypePlayer.Active.Count == 0);
                observedOffline = true;
                Publish("client-offline");
                yield return Wait("replacement", () => Seen("fresh-ready"));
                Connect();
                yield return Wait("new connection", () => Connected() && Local.PodRoster.Count == 2);
                Check(!ReferenceEquals(previous, NetworkClient.connection), "Connection reused");
                guest = Local;
                host = guest.PodRoster.Single(p => p != guest);
            }

            yield return Wait("restored shop", () => State(20, 125, 100));
            if (Hosting) Shop(2);
            Record("restored");
            Publish(role + "-done");
            yield return Wait("both verified", () => Seen(Hosting ? "client-done" : "fresh-done"));
        }
    }
}
#endif
