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
    // See Tools/Multiplayer/rescue_pair.py. Files synchronize assertions only.
    // Host stages positions and damage. Player commands go through Mirror.
    public sealed class RescuePairCheck : MonoBehaviour
    {
        private const string Isolation = "rescue-loopback-slotless-v1";
        private const string ReelFlag = "-cs-rescue-reel";

        [Serializable]
        private sealed class Probe
        {
            public string step;
            public uint generation, bound;
            public int frame;
            public bool reel, interact;
            public float range, inputBefore, inputAfter, refreshBefore, refreshAfter, fixedBefore, fixedAfter;
        }
        [Serializable]
        private sealed class Report
        {
            public string run, role, phase, error, endpoint, isolation, scope;
            public bool slotless;
            public bool reel, restored;
            public uint original, revived, truck;
            public List<Probe> probes = new List<Probe>();
            public uint host, client;
            public bool passed;
            public int cash, credit, afterCash, afterCredit;
            public int shipCash, shipCredit, paidCash, paidCredit;
            public float podHp, shipHp, paidHp;
            public List<int> deathFrames = new List<int>();
            public List<string> checks = new List<string>();
        }

        private readonly Report report = new Report();
        private string folder, cameraError, root;
        private PrototypeSessionManager manager;
        private CampaignLoopback loop;
        private PrototypePlayer host, client;
        private PrototypeRun RunState => manager.Run;
        private bool Hosting => report.role == "host";
        private string FileAt(string name) => Path.Combine(folder, name);
        private readonly WaitForEndOfFrame frame = new WaitForEndOfFrame();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Launch()
        {
            var args = Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || !args.Contains("-csdev") || !args.Contains("-cs-rescue-check")) return;
            string Value(string flag)
            {
                int i = Array.IndexOf(args, flag);
                return i >= 0 && i + 1 < args.Length ? args[i+1] : "";
            }
            string role = Value("-cs-rescue-role"), path = Value("-cs-rescue-dir"), run = Value("-cs-rescue-run");
            string[] flags = { "-csdev", "-cs-rescue-check", "-cs-rescue-role", "-cs-rescue-dir", "-cs-rescue-run" };
            bool reel = args.Contains(ReelFlag);
            if (reel) flags = flags.Append(ReelFlag).ToArray();
            if (Application.isBatchMode || (role != "host" && role != "client") ||
                flags.Any(f => args.Count(a => a == f) != 1) ||
                args.Any(a => a.StartsWith("-cs", StringComparison.OrdinalIgnoreCase) && !flags.Contains(a)) ||
                !Guid.TryParseExact(run, "N", out _) || !Path.IsPathRooted(path) || !Directory.Exists(path) ||
                !File.Exists(Path.Combine(path, run + ".start")) || File.Exists(Path.Combine(path, role + ".json")))
            {
                Debug.LogError("Invalid rescue check arguments or stale evidence");
                Application.Quit(2);
                return;
            }
            Application.runInBackground = true;
            var check = new GameObject("Paired rescue check").AddComponent<RescuePairCheck>();
            check.folder = path;
            check.report.role = role;
            check.report.run = run;
            check.report.reel = reel;
            check.StartCoroutine(check.Guard());
        }

        private IEnumerator Guard()
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(Run());
            while (stack.Count > 0)
            {
                object wait;
                try
                {
                    Require(cameraError == null, cameraError);
                    Require(packetError == null, packetError);
                    if (root != null) CheckIsolation(false);
                    if (!stack.Peek().MoveNext()) { stack.Pop(); continue; }
                    wait = stack.Peek().Current;
                    if (wait is IEnumerator nested) { stack.Push(nested); continue; }
                }
                catch (Exception error)
                {
                    report.error = error.ToString();
                    Debug.LogError($"Rescue {report.role} failed at {report.phase}: {error}");
                    break;
                }
                yield return wait;
            }
            try
            {
                RestoreProbe();
                CheckIsolation(true);
                report.slotless = true;
            }
            catch (Exception error)
            {
                report.error = (report.error ?? "") + " Exit cleanup: " + error;
                Debug.LogError(report.error);
            }
            report.passed = report.error == null;
            try { File.WriteAllText(FileAt(report.role + ".json"), JsonUtility.ToJson(report, true)); }
            catch (Exception error) { Debug.LogError(error); report.passed = false; }
            Application.Quit(report.passed ? 0 : 1);
        }

        private static void Require(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        private void CheckIsolation(bool inspect)
        {
            Require(manager && manager == NetworkManager.singleton && manager.SaveCheckClosed &&
                manager.SaveCheckPinned(root) && loop && manager.transport == loop &&
                Transport.active == loop && loop.Port == 17985, "Rescue transport or slot changed");
            if (inspect)
                Require((File.GetAttributes(root) & FileAttributes.ReparsePoint) == 0 &&
                    !Directory.EnumerateFileSystemEntries(root).Any(), "Rescue scope changed or contains files");
        }

        private IEnumerator Until(string phase, Func<bool> predicate, float seconds = 15)
        {
            report.phase = phase;
            float deadline = Time.realtimeSinceStartup + seconds;
            while (!predicate())
            {
                Require(Time.realtimeSinceStartup < deadline, "Timeout " + phase);
                yield return null;
            }
        }

        private string Marker(string step, string role) => FileAt(report.run + "." + step + "." + role);

        private IEnumerator Checkpoint(string step)
        {
            CheckIsolation(true);
            Require(loop.VerifyEndpoint(Hosting) == report.endpoint && NetworkClient.ready &&
                (Hosting ? NetworkServer.connections.Count == 2 : !NetworkServer.active),
                "Rescue loopback peer changed");
            Require(host && client && host.netId == report.host && client.netId == report.client &&
                !host.IsSpectator && !client.IsSpectator && host.isLocalPlayer == Hosting &&
                client.isLocalPlayer != Hosting && host.PodRoster.Count == 2, "Pair changed");
            if (step != "ship" && step != "purchase")
                Require(RunState.IsNightActive && RunState.Cash == report.cash && RunState.QuotaCredit == report.credit,
                    "Night ended or balance changed");
            Debug.Log($"Rescue {report.role} {step} host={host.PodState()} client={client.PodState()} " +
                $"hp={client.RescueHp} held={client.IsCarriedByCrew} cash={RunState.Cash} credit={RunState.QuotaCredit}");
            report.checks.Add(step);
            File.WriteAllText(Marker(step, report.role), report.role);
            yield return Until(step + " peer", () => File.Exists(Marker(step, Hosting ? "client" : "host")), 35);
        }

        // Observe before the first down. Never poll until a delayed camera switch succeeds.
        private IEnumerator WatchDeaths()
        {
            bool alive = true;
            while (client && host)
            {
                yield return frame;
                if (!client || !host) yield break;
                if (alive && !client.IsAlive)
                {
                    report.deathFrames.Add(Time.frameCount);
                    if (!client.RecoverableBody || !client.SpectatingCrew || client.PodTarget != host ||
                        !client.PodCameraMatches(host))
                        cameraError = "No immediate first-person host view on dead frame " + Time.frameCount;
                }
                alive = client.IsAlive;
            }
        }

        private bool Linked => host.CarryingCrew && client.IsCarriedByCrew && client.CrewCarrier == host &&
            client.RecoverableBody && host.IsAlive;
        private bool Released => !host.CarryingCrew && !client.IsCarriedByCrew && !client.CrewCarrier;

        private IEnumerator Down(int number)
        {
            if (Hosting)
            {
                Require(client.IsAlive && host.IsAlive && Released, "Invalid down setup");
                client.ReceiveImpact(1000, Vector3.zero);
                Require(client.RecoverableBody, "Impact did not down client");
            }
            yield return Until("down " + number, () => client.RecoverableBody &&
                (Hosting || report.deathFrames.Count == number));
            Require(Released && host.IsAlive && (Hosting || client.SpectatingCrew), "Invalid death state");
            yield return Checkpoint("down" + number);
        }

        private void Aim(Vector3 point)
        {
            var angles = Quaternion.LookRotation(point - host.ViewPosition).eulerAngles;
            host.PodInput(Vector2.zero, angles.y, Mathf.DeltaAngle(0, angles.x), false);
        }

        private IEnumerator Walk(float sign, float targetX)
        {
            float deadline = Time.realtimeSinceStartup + 8;
            while ((targetX - host.transform.position.x) * sign > 0)
            {
                Require(Time.realtimeSinceStartup < deadline, "Pad walk blocked");
                Require(sign > 0 ? Linked : Released, "Carry state changed during walk");
                host.PodInput(Vector2.right * sign, 0, 0, false);
                yield return null;
            }
            host.PodInput(Vector2.zero, 0, 0, false);
            yield return new WaitForSeconds(.3f);
        }

        private IEnumerator Extract()
        {
            // Use a different hatch lane to keep the fallen player out of the seat ray.
            host.PodPlace(2.25f);
            var seat = GameObject.Find("OrbitalSeat3").GetComponent<Collider>();
            float until = Time.realtimeSinceStartup + .4f;
            do { Aim(seat.bounds.center); yield return null; } while (Time.realtimeSinceStartup < until);
            Aim(seat.bounds.center);
            host.PodAction(0);
            yield return Until("seat", () => host.PodSeat == 4);
            float deadline = Time.realtimeSinceStartup + 10;
            while (RunState.IsNightActive)
            {
                Require(Time.realtimeSinceStartup < deadline && client.RecoverableBody && host.Seated,
                    "Unrecovered departure failed");
                host.PodInput(Vector2.zero, 0, -27, true);
                yield return null;
            }
        }

        private IEnumerator Run()
        {
            // Pin a private empty scope before the first GUI frame, including
            // connection failure and teardown. Never select a campaign slot.
            manager = FindAnyObjectByType<PrototypeSessionManager>();
            Require(manager && manager == NetworkManager.singleton && manager.LobbyReady &&
                manager.mode == NetworkManagerMode.Offline && !NetworkServer.active && !NetworkClient.active &&
                manager.SaveCheckClosed, "Expected slotless offline manager");
            root = manager.CreateSaveCheckRoot();
            report.scope = Path.GetFileName(root);
            report.isolation = Isolation;
            loop = gameObject.AddComponent<CampaignLoopback>();
            manager.transport = Transport.active = loop;
            CheckIsolation(true);
            yield return null;
            Require(manager.LobbyReady && manager.mode == NetworkManagerMode.Offline &&
                !NetworkServer.active && !NetworkClient.active, "Unexpected session before rescue");
            if (Hosting) { NetworkServer.listen = true; manager.StartHost(); }
            else
            {
                Require(File.ReadAllText(Marker("ready", "host")) == report.run, "Wrong host run");
                manager.networkAddress = "127.0.0.1";
                manager.StartClient();
            }
            yield return Until("owner", () => NetworkClient.ready && NetworkClient.localPlayer && RunState, 35);
            report.endpoint = loop.VerifyEndpoint(Hosting);
            CheckIsolation(true);
            Debug.Log("Rescue IPv4 loopback verified " + report.endpoint);
            var local = NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            Require(local && local.isLocalPlayer && local.isOwned && local.isServer == Hosting, "Wrong authority");
            if (Hosting) File.WriteAllText(Marker("ready", "host"), report.run);
            yield return Until("pair aboard", () => local.PodRoster.Count == 2 &&
                local.PodRoster.All(p => p && p.InShip && p.IsAlive), 45);
            var peer = local.PodRoster.Single(p => p != local);
            host = Hosting ? local : peer;
            client = Hosting ? peer : local;
            report.host = host.netId;
            report.client = client.netId;
            Require(!RunState.IsNightActive, "Unexpected active hunt");
            File.WriteAllText(Marker("aboard", report.role), report.role);
            if (Hosting)
            {
                yield return Until("peer aboard", () => File.Exists(Marker("aboard", "client")));
                manager.BeginOrEndNight(host);
                foreach (var target in FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None))
                    target.enabled = false;
            }
            yield return Until("deployment", () => RunState.IsNightActive && AtHatch(host) && AtHatch(client));
            report.cash = RunState.Cash;
            report.credit = RunState.QuotaCredit;
            Require(RunState.LaunchTime == 0 && Released, "Expected fresh launch state");
            if (!Hosting) StartCoroutine(WatchDeaths());
            yield return Checkpoint("deployed");

            var bay = PrototypeDeliveryBay.Current;
            float x = bay.transform.position.x;
            float z = bay.transform.position.z;
            if (Hosting)
            {
                host.RescuePlace(new Vector3(x-7, .3f, z+1));
                client.RescuePlace(new Vector3(x-7, .3f, z+3));
                yield return new WaitForSeconds(.6f);
            }
            yield return Until("outside pad", () => !host.RescueOnPad && !client.RescueOnPad &&
                Mathf.Abs(host.transform.position.x-(x-7)) < .25f &&
                Mathf.Abs(client.transform.position.x-(x-7)) < .25f &&
                Mathf.Abs(client.transform.position.z-(z+3)) < .25f);
            yield return Checkpoint("outside");
            if (report.reel) report.original = client.RescueGeneration;
            yield return Down(1);
            if (Hosting)
            {
                Aim(client.transform.position + Vector3.up * .5f);
                host.PodAction(0);
            }
            yield return Until("linked outside", () => Linked && !host.RescueOnPad && !client.RescueOnPad &&
                Vector3.Distance(host.transform.position, client.transform.position) < .25f);
            yield return Checkpoint("pickup");
            if (Hosting) yield return Walk(1, x-3);
            yield return Until("carried inside", () => Linked && host.RescueOnPad && client.RescueOnPad &&
                Vector3.Distance(host.transform.position, client.transform.position) < .25f);
            yield return Checkpoint("carried");
            if (Hosting)
            {
                // Probe the pad directly while the sole living crew member is holding
                // the body. Use on the carrier would drop it before reaching the switch.
                string result = bay.Launch(RunState);
                Debug.Log("Rescue held launch: " + result);
                Require(result == "Place a loose carcass or fallen crewmate on the pad" &&
                    RunState.LaunchTime == 0 && Linked, "Held body counted or unrelated launch interlock");
                File.WriteAllText(Marker("attempt", "host"), result);
            }
            yield return Until("held launch attempted", () => File.Exists(Marker("attempt", "host")));
            Require(Linked && RunState.LaunchTime == 0 && client.RescueOnPad, "Held launch accepted");
            yield return Checkpoint("held_excluded");

            if (Hosting) host.PodAction(0);
            yield return Until("drop", () => Released && client.RecoverableBody && client.RescueOnPad);
            yield return Checkpoint("dropped");
            if (Hosting) yield return Walk(-1, x-7);
            yield return Until("operator clear", () => !host.RescueOnPad && host.IsAlive &&
                client.RecoverableBody && client.RescueOnPad && Released);
            yield return Checkpoint("clear");
            if (Hosting)
            {
                string result = bay.Launch(RunState);
                Debug.Log("Rescue crew launch: " + result);
                Require(RunState.LaunchTime > 0 && client.IsAlive && host.IsAlive, "Crew launch failed");
            }
            yield return Until("revival", () => RunState.LaunchTime > 0 && AtHatch(client) && client.IsAlive);
            yield return frame;
            report.podHp = client.RescueHp;
            report.afterCash = RunState.Cash;
            report.afterCredit = RunState.QuotaCredit;
            Require(report.podHp == 1 && Released && host.IsAlive && !client.RecoverableBody &&
                (Hosting || !client.PodTarget), "Pod life or observer state");
            yield return Checkpoint("revived");
            if (report.reel) yield return ReelTrial();
            yield return Down(2);
            if (Hosting) yield return Extract();
            yield return Until("ship return", () => !RunState.IsNightActive && client.IsAlive && client.InShip &&
                host.IsAlive && host.InShip && !host.Seated, 25);
            yield return frame;
            report.shipHp = client.RescueHp;
            report.shipCash = RunState.Cash;
            report.shipCredit = RunState.QuotaCredit;
            Require(report.shipHp == 1 && Released && !client.Seated &&
                (Hosting || (report.deathFrames.Count == 2 && !client.PodTarget)), "Ship life or observer state");
            Require(report.shipCash >= 40, "Insufficient ship funds for health purchase");
            if (Hosting) yield return Until("client action cooldown", () => client.RescueActionReady);
            yield return Checkpoint("ship");

            // The owner buys once, only after the server has observed cooldown expiry
            // and both peers have captured the post-settlement ledger.
            if (!Hosting) client.PodAction(7);
            yield return Until("rescue purchase", () => client.RescueHp == 26 &&
                RunState.Cash == report.shipCash - 40);
            report.paidHp = client.RescueHp;
            report.paidCash = RunState.Cash;
            report.paidCredit = RunState.QuotaCredit;
            Require(!RunState.IsNightActive && client.InShip && client.IsAlive && !client.Seated &&
                report.paidCredit == report.shipCredit, "Purchase changed quota or ship state");
            yield return Checkpoint("purchase");
            CheckIsolation(true);
        }

        // Delay the old generation as an argument. Mirror still delivers all
        // commands reliably and in order. No transport delay or physical key injection.
        private PrototypeWinch winch;
        private Rigidbody body;
        private Vector3 parked, velocity, angular, staged;
        private Quaternion rotation;
        private RigidbodyConstraints constraints;
        private RigidbodyInterpolation interpolation;
        private bool moved, timerHeld, fenced;
        private float timer;
        private string expected, packetError;
        private Probe incoming;
        private System.Reflection.FieldInfo refreshField;
        private float RefreshTime => (float)refreshField.GetValue(winch);

        private void StageTruck()
        {
            var truck = winch.GetComponent<PrototypeTruck>();
            body = truck.Body;
            Require(!truck.IsDriven && !body.isKinematic && !winch.HasHookTargetId &&
                winch.SecuredCount == 0 && !client.RescueBound && !client.RescueReeling,
                "Expected idle empty truck and unbound guest");
            parked = body.position;
            rotation = body.rotation;
            velocity = body.linearVelocity;
            angular = body.angularVelocity;
            constraints = body.constraints;
            interpolation = body.interpolation;
            staged = client.transform.position + Vector3.forward * 4 + Vector3.up;
            Require(Vector3.Distance(parked, client.transform.position) > 5, "Already in range");
            moved = true;
            body.interpolation = RigidbodyInterpolation.None;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            body.constraints = RigidbodyConstraints.FreezeAll;
            body.position = staged;
            body.rotation = Quaternion.Euler(0, 90, 0);
            // The range query reads Transform before the next simulation step.
            body.transform.SetPositionAndRotation(staged, Quaternion.Euler(0, 90, 0));
            Physics.SyncTransforms();
            Require(Vector3.Distance(body.transform.position, staged) < .001f && Vector3.Distance(body.position, staged) < .001f, $"Staged truck transform mismatch target={staged:F4} physics={body.position:F4} scene={body.transform.position:F4}");
            foreach (var part in truck.GetComponentsInChildren<Collider>())
            {
                if (part.isTrigger || part.attachedRigidbody != body) continue;
                foreach (var other in Physics.OverlapBox(part.bounds.center, part.bounds.extents,
                    Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (other.attachedRigidbody == body) continue;
                    Require(!Physics.ComputePenetration(part, part.transform.position, part.transform.rotation,
                        other, other.transform.position, other.transform.rotation, out _, out _),
                        "Truck intersects " + other.name);
                }
            }
            Require(client.RescueNearest == winch && body.linearVelocity.sqrMagnitude == 0, $"Unreachable truck distance={Vector3.Distance(client.transform.position, winch.transform.position):R} velocity={body.linearVelocity:F6} id={winch.netId}");
            Debug.Log($"Rescue Reel truck {winch.netId} parked={parked:F3} staged={staged:F3}");
        }

        private void RestoreProbe()
        {
            NetworkDiagnostics.InMessageEvent -= Incoming;
            if (timerHeld)
            {
                client.RescueTimer = timer;
                Require(client.RescueTimer == timer, "Timer restore failed");
                timerHeld = false;
            }
            if (!moved) return;
            body.position = parked;
            body.rotation = rotation;
            body.constraints = constraints;
            body.linearVelocity = velocity;
            body.angularVelocity = angular;
            body.transform.SetPositionAndRotation(parked, rotation);
            body.interpolation = interpolation;
            Physics.SyncTransforms();
            Require(Vector3.Distance(body.position, parked) < .001f && Quaternion.Angle(body.rotation, rotation) < .1f &&
                body.constraints == constraints && body.interpolation == interpolation &&
                (body.linearVelocity - velocity).sqrMagnitude < .0001f &&
                (body.angularVelocity - angular).sqrMagnitude < .0001f, "Truck restoration failed");
            moved = false;
        }

        private void OnDestroy() => RestoreProbe();

        private void Incoming(NetworkDiagnostics.MessageInfo info)
        {
            if (!(info.message is CommandMessage cmd) || !client || cmd.netId != client.netId ||
                cmd.componentIndex != client.ComponentIndex ||
                Mirror.RemoteCalls.RemoteProcedureCalls.GetDelegate(cmd.functionHash)?.Method.Name
                    .StartsWith("InvokeUserCode_CmdFieldInput__", StringComparison.Ordinal) != true) return;
            try
            {
                var reader = new NetworkReader(cmd.payload);
                Vector2 move = reader.ReadVector2();
                float yaw = reader.ReadFloat(), pitch = reader.ReadFloat();
                bool sprint = reader.ReadBool(), low = reader.ReadBool(), reel = reader.ReadBool(),
                    drag = reader.ReadBool(), brake = reader.ReadBool(), interact = reader.ReadBool();
                uint generation = reader.ReadVarUInt();
                // Ignore traffic already in flight before the tagged neutral fence.
                if (!fenced && yaw != PrototypePlayer.RescueProbeYaw) return;
                bool press = expected == "stale" || expected == "fresh";
                Require(expected != null && incoming == null && info.channel == Channels.Reliable &&
                    reader.Remaining == 0 && move == Vector2.zero && yaw == PrototypePlayer.RescueProbeYaw &&
                    pitch == 0 && !sprint && !low && !drag && brake && reel == press && interact == press &&
                    generation == (expected == "stale" ? report.original : report.revived),
                    "Unexpected, duplicate or interleaved guest input");
                Require(AtHatch(client) && client.RescueNearest == winch && client.RescueGeneration == report.revived &&
                    client.RescueHp == 1 && !client.IsDragging, "Lost revived guest or hatch range");
                fenced = true;
                incoming = new Probe {
                    step = expected, frame = Time.frameCount, generation = generation, fixedBefore = Time.fixedTime,
                    inputBefore = client.RescueLastInput, refreshBefore = RefreshTime,
                    range = Vector3.Distance(client.transform.position, winch.transform.position)
                };
            }
            catch (Exception e) { packetError = e.ToString(); }
        }

        private void Signal(string step)
        {
            string path = Marker(step, report.role);
            File.WriteAllText(path + ".tmp", report.run);
            File.Move(path + ".tmp", path);
        }

        private bool PeerSignal(string step)
        {
            string path = Marker(step, Hosting ? "client" : "host");
            return File.Exists(path) && File.ReadAllText(path) == report.run;
        }

        private IEnumerator ReelTrial()
        {
            report.revived = client.RescueGeneration;
            Require(report.revived == unchecked(report.original + 1u) && AtHatch(client), "Missing revival generation");
            winch = NetworkClient.spawned.Values.Select(n => n.GetComponent<PrototypeWinch>()).Single(w => w);
            report.truck = winch.netId;
            Require(report.truck != 0 && winch.isServer == Hosting, "Wrong winch authority");
            if (Hosting)
            {
                refreshField = typeof(PrototypeWinch).GetField("_lastReelRequest",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                Require(refreshField != null, "Missing Reel diagnostics");
                yield return Until("guest timer held", () => PeerSignal("timer-held"));
                StageTruck();
                NetworkDiagnostics.InMessageEvent += Incoming;
            }
            else
            {
                parked = winch.transform.position;
                timer = client.RescueTimer;
                timerHeld = true;
                client.RescueTimer = 60;
                Signal("timer-held");
            }

            foreach (string step in new[] { "fence", "stale", "fresh", "neutral" })
            {
                if (Hosting)
                {
                    expected = step;
                    Signal("arm-" + step);
                    yield return Until("receive " + step, () => incoming != null);
                    // OnReceive occurs just before command dispatch. Check state
                    // after dispatch and after at least one real server fixed step.
                    var probe = incoming;
                    yield return Until("tick " + step, () => Time.fixedTime > probe.fixedBefore);
                    probe.fixedAfter = Time.fixedTime;
                    probe.inputAfter = client.RescueLastInput;
                    probe.refreshAfter = RefreshTime;
                    probe.bound = client.RescueWinchId;
                    probe.reel = client.RescueReeling;
                    probe.interact = client.RescueHolding;
                    report.probes.Add(probe);
                    bool fresh = step == "fresh", bound = fresh || step == "neutral";
                    Require(AtHatch(client) && client.RescueNearest == winch &&
                        Vector3.Distance(body.position, staged) < .01f &&
                        client.RescueBound == bound && probe.bound == (bound ? report.truck : 0u) &&
                        probe.reel == fresh && probe.interact == fresh &&
                        (fresh ? probe.refreshAfter > probe.refreshBefore : probe.refreshAfter == probe.refreshBefore) &&
                        (step == "stale" ? probe.inputBefore == probe.inputAfter :
                            step == "fence" || probe.inputAfter > probe.inputBefore), "Reel gate " + step);
                    Debug.Log("Rescue Reel " + JsonUtility.ToJson(probe));
                    incoming = null;
                    expected = null;
                }
                else
                {
                    yield return Until("armed " + step, () => PeerSignal("arm-" + step) &&
                        Vector3.Distance(client.transform.position, winch.transform.position) < 5);
                    Require(AtHatch(client) && client.RescueTimer > 0 && client.isOwned, "Guest input staging lost");
                    client.RescueProbe(step, report.original);
                }
            }
            if (Hosting)
            {
                RestoreProbe();
                Signal("restored");
            }
            else
            {
                yield return Until("restore truck", () => PeerSignal("restored") &&
                    Vector3.Distance(winch.transform.position, parked) < .25f);
                RestoreProbe();
            }
            Require(Vector3.Distance(winch.transform.position, client.transform.position) > 5,
                "Restored truck still near guest");
            report.restored = true;
            Signal("reel-complete");
            yield return Until("reel complete", () => PeerSignal("reel-complete"));
        }

        private static bool AtHatch(PrototypePlayer p)
        {
            var offset = p.transform.position - PrototypeDeliveryBay.Pod;
            return p.IsAlive && !p.Seated && Mathf.Abs(offset.y) < .4f &&
                Mathf.Abs(offset.z - 2.05f) < .25f && Mathf.Abs(offset.x) < 2.6f;
        }
    }

    public sealed partial class PrototypePlayer
    {
        internal float RescueHp => health;
        internal uint RescueGeneration => _revivalGeneration;
        internal float RescueTimer { get => _sendTimer; set => _sendTimer = value; }
        internal bool RescueReeling => _reel;
        internal bool RescueHolding => _holdingScreen;
        internal float RescueLastInput => _lastInput;
        internal bool RescueBound => _winch != null;
        internal uint RescueWinchId => winchId;
        internal PrototypeWinch RescueNearest => NearestWinch(5);
        internal const float RescueProbeYaw = 13.375f;

        internal void RescueProbe(string step, uint original)
        {
            if (!isLocalPlayer || isServer) throw new InvalidOperationException("Guest only");
            if (step == "stale")
                CmdFieldInput(Vector2.zero, RescueProbeYaw, 0, false, false, true, false, true, true, original);
            else
            {
                bool press = step == "fresh";
                CmdInput(Vector2.zero, RescueProbeYaw, 0, false, false, press, false, true, press);
            }
        }
        internal bool RescueActionReady => isServer && Time.time >= _actionTime;
        internal bool RescueOnPad => OnCargoPad();
        internal void RescuePlace(Vector3 position)
        {
            if (!isServer) throw new InvalidOperationException("Server placement required");
            MoveCrew(position);
        }
    }
}
#endif
