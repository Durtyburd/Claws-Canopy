#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    // A single host and a single guest process. No replacement player or server process.
    public sealed class SameHostRejoinCheck : MonoBehaviour
    {
        [Serializable] private sealed class Sample
        {
            public string phase, endpoint;
            public uint host, guest, owner, target;
            public int frame, day, roster, seat;
            public double realtime;
            public float remaining;
            public bool night, waiting, alive, controller, rig, view, listener;
            public Vector3 hostFeet, guestFeet;
        }

        [Serializable] private sealed class Report
        {
            public string run, role, scope, phase, error = "";
            public int pid, blocked, forward, neutral;
            public double stableSeconds;
            public bool complete, slotless, restored;
            public List<Sample> samples = new List<Sample>();
        }

        private readonly Report report = new Report();
        private readonly WaitForEndOfFrame rendered = new WaitForEndOfFrame();
        private readonly HashSet<uint> guestIds = new HashSet<uint>();
        private PrototypeSessionManager manager;
        private CampaignLoopback loop;
        private PrototypePlayer host, guest;
        private Camera view;
        private AudioListener ear;
        private Dictionary<Renderer, bool> hidden;
        private string folder, root, failure;
        private uint hostId, guestId;
        private int day;
        private double deadline;
        private bool watchWaiting, watchHunt, expectBlocked, walking;
        private float blockedAt, inputBefore;
        private Vector3 blockedPosition;
        private const float ProbeYaw = 17.375f, WalkPitch = 3.375f;
        private bool Hosting => report.role == "host";
        private PrototypePlayer Local => Hosting ? host : guest;
        private PrototypeRun Run => manager.Run;
        private static double Now => Time.realtimeSinceStartupAsDouble;
        private string At(string name) => Path.Combine(folder, name);
        private static void Check(bool ok, string why)
        {
            if (!ok) throw new InvalidOperationException(why);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Requested()
        {
            var args = Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || !args.Contains("-csdev") || !args.Contains("-cs-same-host-rejoin")) return;
            try
            {
                string[] flags = { "-csdev", "-cs-same-host-rejoin", "-cs-rejoin-role", "-cs-rejoin-run" };
                Check(!Application.isBatchMode && flags.All(f => args.Count(a => a == f) == 1) &&
                    args.All(a => !a.StartsWith("-cs", StringComparison.OrdinalIgnoreCase) || flags.Contains(a)),
                    "Dedicated rejoin launcher required");
                string role = args[Array.IndexOf(args, flags[2]) + 1];
                string token = args[Array.IndexOf(args, flags[3]) + 1];
                Check((role == "host" || role == "guest") && Guid.ParseExact(token, "N").ToString("N") == token &&
                    token[12] == '4' && "89ab".Contains(token[16]), "Invalid rejoin arguments");
                string path = Path.Combine(Path.GetTempPath(), "same-host-rejoin-" + token);
                Check((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0 &&
                    File.ReadAllText(Path.Combine(path, "run.txt")) == token &&
                    !File.Exists(Path.Combine(path, role + ".json")), "Invalid evidence directory");
                Application.runInBackground = true;
                var test = new GameObject("Same host rejoin").AddComponent<SameHostRejoinCheck>();
                test.folder = path;
                test.report.run = token;
                test.report.role = role;
                test.report.pid = System.Diagnostics.Process.GetCurrentProcess().Id;
                test.deadline = Now + 150;
                test.StartCoroutine(test.Guard());
            }
            catch (Exception e) { Debug.LogException(e); Application.Quit(2); }
        }

        private void Mark(string name)
        {
            File.WriteAllText(At(name + ".tmp"), report.run);
            File.Move(At(name + ".tmp"), At(name));
        }

        private bool Seen(string name)
        {
            if (!File.Exists(At(name))) return false;
            Check(File.ReadAllText(At(name)) == report.run, "Stale marker " + name);
            return true;
        }

        private void Isolation(bool inspect)
        {
            Check(manager && manager == NetworkManager.singleton && manager.SaveCheckPinned(root) &&
                manager.SaveCheckClosed && loop && loop.Port == 17985 &&
                manager.transport == loop && Transport.active == loop, "Isolation lost");
            if (inspect) Check((File.GetAttributes(root) & FileAttributes.ReparsePoint) == 0 &&
                !Directory.EnumerateFileSystemEntries(root).Any(), "Save scope changed");
        }

        private void OnDestroy() => NetworkDiagnostics.InMessageEvent -= Incoming;

        private void Update()
        {
            if (Now > deadline) { Debug.LogError("Rejoin watchdog " + report.phase); Application.Quit(2); }
        }

        private IEnumerator Guard()
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(Trial());
            while (stack.Count > 0)
            {
                object wait;
                try
                {
                    Check(failure == null, failure);
                    Check(!File.Exists(At("abort")), "Peer cancelled");
                    if (root != null) Isolation(false);
                    if (watchHunt) Check(Run && Run.IsNightActive && Run.Day == day && host &&
                        host.netId == hostId && host.IsAlive, "Hunt or host changed");
                    if (watchWaiting) Waiting();
                    if (!stack.Peek().MoveNext()) { stack.Pop(); continue; }
                    wait = stack.Peek().Current;
                    if (wait is IEnumerator nested) { stack.Push(nested); continue; }
                }
                catch (Exception e)
                {
                    report.error = report.phase + " " + e;
                    Debug.LogError(report.error);
                    break;
                }
                yield return wait;
            }
            NetworkDiagnostics.InMessageEvent -= Incoming;
            try
            {
                if (report.error == "") { Isolation(true); report.slotless = report.complete = true; }
                File.WriteAllText(At(report.role + ".json"), JsonUtility.ToJson(report, true));
                Mark(report.role + (report.complete ? ".done" : ".failure"));
                Application.Quit(report.complete ? 0 : 1);
            }
            catch (Exception e) { Debug.LogException(e); Application.Quit(2); }
        }

        private IEnumerator Until(string label, Func<bool> predicate, double limit = 15)
        {
            report.phase = label;
            double end = Now + limit;
            while (!predicate())
            {
                Check(Now < end, "Timeout " + label);
                yield return null;
            }
        }

        private IEnumerator Barrier(string phase)
        {
            Mark(report.role + "." + phase);
            yield return Until(phase, () => Seen((Hosting ? "guest." : "host.") + phase), 45);
        }

        private void View()
        {
            view = Local.GetComponentInChildren<Camera>();
            ear = Local.GetComponentInChildren<AudioListener>();
            Check(view && view.isActiveAndEnabled && Camera.main == view &&
                ear && ear.isActiveAndEnabled && ear.transform == view.transform &&
                FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Count(a => a.isActiveAndEnabled) == 1 &&
                FindObjectsByType<Camera>(FindObjectsSortMode.None).Count(c => c.isActiveAndEnabled &&
                    c.GetComponentInParent<PrototypePlayer>() && c.CompareTag("MainCamera")) == 1, "Wrong local view");
        }

        private void Waiting()
        {
            Check(guest && guest.netId == guestId && guest.IsSpectator && !guest.IsAlive &&
                !guest.RecoverableBody && !guest.Seated && !guest.GetComponent<CharacterController>().enabled &&
                !guest.transform.Find("SuppliedCrewVisual").gameObject.activeSelf, "Waiting guest became active");
        }

        private void SampleAt(string phase, bool offline = false)
        {
            Isolation(true);
            var row = new Sample { phase = phase, host = hostId, guest = guestId, frame = Time.frameCount,
                realtime = Now, endpoint = "" };
            if (!offline || Hosting)
            {
                Check(host && host.netId == hostId && Local.isLocalPlayer && Local.isOwned &&
                    NetworkClient.ready && NetworkClient.localPlayer == Local.netIdentity &&
                    NetworkClient.connection.owned.Contains(Local.netIdentity) &&
                    Local.PodRoster.Count == (offline ? 1 : 2) && Local.PodRoster.Count(p => p.isOwned) == 1 &&
                    Local.PodRoster.Contains(host) && (offline || (guest && guest.netId == guestId &&
                    Local.PodRoster.Contains(guest))), "Roster or authority mismatch");
                if (Hosting) Check(NetworkServer.active && NetworkServer.connections.Count == Local.PodRoster.Count &&
                    PrototypePlayer.Active.Count == Local.PodRoster.Count, "Host connection count");
                else Check(!NetworkServer.active, "Unexpected guest server");
                View();
                row.endpoint = loop.VerifyEndpoint(Hosting);
                row.roster = Local.PodRoster.Count;
                row.owner = Local.netId;
                row.day = Run.Day;
                row.night = Run.IsNightActive;
                row.remaining = Run.SecondsRemaining;
                row.hostFeet = host.transform.position;
                row.seat = host.PodSeat;
                row.view = view.isActiveAndEnabled;
                row.listener = ear.isActiveAndEnabled;
                row.target = Local.PodTarget ? Local.PodTarget.netId : 0;
                if (!offline)
                {
                    row.waiting = guest.IsSpectator;
                    row.alive = guest.IsAlive;
                    row.guestFeet = guest.transform.position;
                    row.controller = guest.GetComponent<CharacterController>().enabled;
                    row.rig = guest.transform.Find("SuppliedCrewVisual").gameObject.activeInHierarchy;
                }
            }
            report.samples.Add(row);
            Debug.Log("SameHost " + JsonUtility.ToJson(row));
        }

        private void Incoming(NetworkDiagnostics.MessageInfo info)
        {
            if ((!expectBlocked && !walking) || !(info.message is CommandMessage msg) ||
                !guest || msg.netId != guestId || msg.componentIndex != guest.ComponentIndex ||
                Mirror.RemoteCalls.RemoteProcedureCalls.GetDelegate(msg.functionHash)?.Method.Name
                    .StartsWith("InvokeUserCode_CmdFieldInput__", StringComparison.Ordinal) != true) return;
            try
            {
                var r = new NetworkReader(msg.payload);
                Vector2 move = r.ReadVector2();
                float yaw = r.ReadFloat(), pitch = r.ReadFloat();
                if (expectBlocked ? yaw != ProbeYaw : pitch != WalkPitch) return;
                Check(info.channel == Channels.Reliable && !r.ReadBool() && !r.ReadBool() && !r.ReadBool() &&
                    !r.ReadBool() && !r.ReadBool() && !r.ReadBool() &&
                    r.ReadVarUInt() == guest.RescueGeneration && r.Remaining == 0, "Unexpected input payload");
                if (expectBlocked)
                {
                    Waiting();
                    Check(move == Vector2.up && pitch == 0, "Wrong waiting input");
                    blockedAt = Time.fixedTime;
                    inputBefore = guest.RescueLastInput;
                    blockedPosition = guest.transform.position;
                    report.blocked++;
                }
                else if (move == Vector2.up) report.forward++;
                else if (move == Vector2.zero && report.forward > 0) report.neutral++;
                else throw new InvalidOperationException("Unexpected walk command");
            }
            catch (Exception e) { failure = e.ToString(); }
        }
        private static bool Hatch(PrototypePlayer p)
        {
            var d = p.transform.position - PrototypeDeliveryBay.Pod;
            return p.IsAlive && !p.Seated && Mathf.Abs(d.y) < .4f && Mathf.Abs(d.z - 2.05f) < .25f &&
                Mathf.Abs(d.x) < 2.6f;
        }

        private bool Deployed() => Run.IsNightActive && Hatch(host) && Hatch(guest) &&
            Mathf.Abs(host.transform.position.x - guest.transform.position.x) > 1;

        private void OpenGuest()
        {
            Check(!Hosting && manager.LobbyReady && manager.mode == NetworkManagerMode.Offline, "Expected lobby");
            manager.networkAddress = "127.0.0.1";
            manager.StartClient();
        }

        private bool Ready() => NetworkClient.ready && NetworkClient.localPlayer && Run;

        private void BindPair(bool waiting)
        {
            var local = NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            Check(local && local.isLocalPlayer && local.isOwned && local.isServer == Hosting &&
                local.PodRoster.Count == 2, "Local ownership");
            var other = local.PodRoster.Single(p => p != local);
            host = Hosting ? local : other;
            guest = Hosting ? other : local;
            if (!waiting) { hostId = host.netId; day = Run.Day; }
            guestId = guest.netId;
            Check(host.netId == hostId && guestId != 0 && guestId != hostId && guestIds.Add(guestId) &&
                Run.Day == day && Run.IsNightActive == waiting, "Unexpected identity or day");
            if (waiting)
            {
                Waiting();
                watchHunt = watchWaiting = true;
            }
        }

        private IEnumerator Rejoin(int cycle)
        {
            uint oldId = guestId;
            var previous = NetworkClient.connection;
            var oldRoster = Local.PodRoster;
            var oldGuest = guest;
            var oldHost = host;
            var oldView = view;
            var oldEar = ear;
            watchWaiting = false;
            if (Hosting)
            {
                Mark("leave" + cycle);
                yield return Until("server removal", () => PrototypePlayer.Active.Count == 1 &&
                    host.PodRoster.Count == 1 && !NetworkServer.spawned.ContainsKey(oldId) &&
                    !NetworkClient.spawned.ContainsKey(oldId) && !oldGuest && NetworkServer.connections.Count == 1);
                Check(host == oldHost && host.PodRoster[0] == host && NetworkClient.connection == previous,
                    "Host changed during disconnect");
            }
            else
            {
                yield return Until("permit disconnect", () => Seen("leave" + cycle));
                if (cycle == 2) Check(guest.SpectatingCrew && guest.PodTarget == host, "Left without following");
                watchHunt = false;
                manager.StopClient();
                yield return Until("offline", () => !NetworkClient.active && manager.LobbyReady &&
                    manager.mode == NetworkManagerMode.Offline);
                yield return null;
                yield return rendered;
                Check(!NetworkClient.ready && NetworkClient.connection == null && !NetworkClient.localPlayer &&
                    previous.owned.Count == 0 && NetworkClient.spawned.Count == 0 && oldRoster.Count == 0 &&
                    !oldGuest && !oldHost && !oldView && !oldEar, "Old identities, view or ownership retained");
                hidden = null;
            }
            SampleAt("offline" + cycle, true);
            yield return Barrier("offline" + cycle);
            if (Hosting)
                yield return Until("new observer", () => host.PodRoster.Count == 2 && PrototypePlayer.Active.Count == 2, 40);
            else
            {
                OpenGuest();
                yield return Until("first ready snapshot", Ready, 40);
                Check(!ReferenceEquals(previous, NetworkClient.connection), "Old connection retained");
            }
            BindPair(true);
            Check(Hosting ? oldHost == host : !oldHost, "Unexpected host instance");
            Check(!NetworkClient.spawned.ContainsKey(oldId), "Removed identity returned");
            SampleAt("ready" + cycle);
            yield return rendered;
            if (!Hosting)
            {
                Check(guest.SpectatingCrew && guest.PodTarget == host && !host.isOwned &&
                    guest.PodCameraMatches(host), "First observer frame missed host");
                hidden = guest.PodRenderState();
            }
            SampleAt("follow" + cycle);
            if (Hosting) expectBlocked = true;
            yield return Barrier("follow" + cycle);
            if (Hosting)
            {
                yield return Until("waiting command receipt", () => report.blocked == cycle);
                yield return Until("waiting physics", () => Time.fixedTime > blockedAt);
                Check(guest.RescueLastInput == inputBefore && guest.transform.position == blockedPosition &&
                    !guest.RescueHolding && !guest.RescueReeling, "Waiting input affected player");
                expectBlocked = false;
                Mark("rejected" + cycle);
            }
            else
            {
                guest.PodInput(Vector2.up, ProbeYaw, 0, false);
                yield return Until("rejection", () => Seen("rejected" + cycle));
                Check(guest.PodTarget == host && guest.PodCameraMatches(host), "Observer camera moved");
            }
            SampleAt("blocked" + cycle);
            yield return Barrier("blocked" + cycle);
        }

        private IEnumerator Board()
        {
            if (Hosting)
            {
                Check(Hatch(host), "Host left first hatch");
                var seat = GameObject.Find("OrbitalSeat0").GetComponent<Collider>();
                double until = Now + .4;
                while (true)
                {
                    var angles = Quaternion.LookRotation(seat.bounds.center - host.ViewPosition).eulerAngles;
                    host.PodInput(Vector2.zero, angles.y, Mathf.DeltaAngle(0, angles.x), false);
                    if (Now >= until) break;
                    yield return null;
                }
                host.PodAction(0);
            }
            yield return Until("real seat", () => host.PodSeat == 1);
            yield return rendered;
            if (!Hosting) Check(guest.PodTarget == host && guest.PodCameraMatches(host), "Seated view");
            SampleAt("seated");
            watchHunt = false;
            yield return Barrier("seated");
            double began = Now;
            while (Run.IsNightActive)
            {
                Check(Now - began < 10 && host.IsAlive && host.Seated, "Observer delayed boarding");
                if (Hosting) host.PodInput(Vector2.zero, 0, -27, true);
                yield return null;
            }
            yield return Until("shop", () => host.IsAlive && !host.Seated && host.InShip && Run.Day == day + 1);
            yield return rendered;
            if (!Hosting)
            {
                Check(!guest.PodTarget && !guest.SpectatingCrew &&
                    Vector3.Distance(view.transform.position, guest.ViewPosition) < .02f &&
                    hidden != null && hidden.All(kv => kv.Key && kv.Key.forceRenderingOff == kv.Value),
                    "Observer target, view or renderer state retained");
                report.restored = true;
            }
            SampleAt("shop");
            watchWaiting = false;
            yield return Barrier("shop");
        }

        private IEnumerator Trial()
        {
            report.phase = "start";
            manager = FindAnyObjectByType<PrototypeSessionManager>();
            Check(manager && manager == NetworkManager.singleton && manager.LobbyReady &&
                manager.mode == NetworkManagerMode.Offline && manager.SaveCheckClosed, "Expected slotless start");
            root = manager.CreateSaveCheckRoot();
            report.scope = Path.GetFileName(root);
            loop = gameObject.AddComponent<CampaignLoopback>();
            manager.transport = Transport.active = loop;
            Isolation(true);
            yield return null;
            if (Hosting)
            {
                NetworkServer.listen = true;
                manager.StartHost();
                NetworkDiagnostics.InMessageEvent += Incoming;
            }
            else { Check(Seen("listening"), "No host"); OpenGuest(); }
            yield return Until("owner", Ready, 40);
            loop.VerifyEndpoint(Hosting);
            if (Hosting) Mark("listening");
            yield return Until("ship pair", () => NetworkClient.localPlayer.GetComponent<PrototypePlayer>()
                .PodRoster.Count == 2, 60);
            BindPair(false);
            Check(host.InShip && guest.InShip && host.IsAlive && guest.IsAlive, "Expected two ship occupants");
            yield return Barrier("aboard");
            if (Hosting) manager.BeginOrEndNight(host);
            yield return Until("deployment", Deployed);
            watchHunt = true;
            SampleAt("deployed");
            yield return Barrier("deployed");
            yield return Rejoin(1);
            yield return Rejoin(2);
            yield return Board();
            if (Hosting) manager.BeginOrEndNight(host);
            yield return Until("return to play", Deployed);
            double stable = Now;
            do
            {
                yield return rendered;
                Check(Deployed() && !guest.IsSpectator && !guest.PodTarget && !guest.SpectatingCrew &&
                    guest.netId == guestId && guest.GetComponent<CharacterController>().enabled == Hosting &&
                    guest.transform.Find("SuppliedCrewVisual").gameObject.activeInHierarchy, "Unstable handoff");
                if (Hosting)
                    Check(guest.transform.Find("SuppliedCrewVisual").GetComponentsInChildren<Renderer>()
                        .Any(r => r.enabled && !r.forceRenderingOff), "Guest rig not visible");
                else Check(Vector3.Distance(view.transform.position, guest.ViewPosition) < .02f &&
                    guest.PodInputReady, "Local view or input not restored");
            } while (Now - stable < .35);
            report.stableSeconds = Now - stable;
            SampleAt("active");
            Vector3 stationary = host.transform.position;
            if (Hosting) walking = true;
            yield return Barrier("active");
            double began = Now;
            if (!Hosting)
            {
                while ((guest.transform.position - PrototypeDeliveryBay.Pod).z < 4.5f)
                {
                    Check(Now - began < 4, "Guest walk did not advance");
                    guest.PodInput(Vector2.up, 0, WalkPitch, false);
                    yield return null;
                }
                guest.PodInput(Vector2.zero, 0, WalkPitch, false);
                Mark("neutral");
            }
            yield return Until("walk and release", () => Seen("neutral") &&
                (!Hosting || (report.forward > 0 && report.neutral == 1)) &&
                (guest.transform.position - PrototypeDeliveryBay.Pod).z >= 4.5f);
            yield return new WaitForSecondsRealtime(.35f);
            Check(guest.IsAlive && guest.PodProgressClear && Hatch(host) &&
                Vector3.Distance(stationary, host.transform.position) < .2f && Run.IsNightActive,
                "Walk changed host or crew");
            SampleAt("walk");
            yield return Barrier("walk");
        }
    }
}
#endif
