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
    /// <summary>Opt-in packaged checks launched by Tools/Multiplayer/pod_pair.py.
    /// File barriers synchronize observations only. Gameplay travels through Mirror.
    /// Countdown needs a third client to keep the normal boarding window open.</summary>
    public sealed class PodPairCheck : MonoBehaviour
    {
        private string folder, scenario, role, phase;
        private PrototypeSessionManager manager;
        private PrototypePlayer local, host, client;
        private readonly List<string> passed = new List<string>();
        private bool Hosting => role == "host";
        private bool Countdown => scenario == "countdown";
        private string FileAt(string name) => Path.Combine(folder, name);
        private void Signal(string name) => File.WriteAllText(FileAt(name), role);
        private bool Seen(string name) => File.Exists(FileAt(name));
        private static Vector3 Relative(PrototypePlayer p) => p.transform.position - PrototypeDeliveryBay.Pod;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Launch()
        {
            var args = Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || !args.Contains("-csdev") || !args.Contains("-cs-pod-check")) return;
            string Value(string name)
            {
                int index = Array.IndexOf(args, name);
                return index >= 0 && index + 1 < args.Length ? args[index + 1] : "";
            }
            string path = Value("-cs-pod-dir"), test = Value("-cs-pod-case");
            var roles = new[] { "-cs-paired", "-cs-observe", "-cs-outside", "-cs-pod-alpha", "-cs-pod-beta", "-cs-pod-fresh" }
                .Where(args.Contains).ToArray();
            if (roles.Length != 1 || !Directory.Exists(path) || !Path.IsPathRooted(path) ||
                !new[] { "late", "countdown", "exit", "occupied", "disconnect", "switch", "host-loss" }.Contains(test) ||
                (roles[0] == "-cs-pod-fresh" && test != "host-loss") ||
                ((roles[0] == "-cs-pod-alpha" || roles[0] == "-cs-pod-beta") && test != "switch") ||
                (roles[0] == "-cs-outside" && test != "countdown"))
            {
                Debug.LogError("Invalid pod fixture arguments");
                Application.Quit(2);
                return;
            }
            Application.runInBackground = true;
            var check = new GameObject("Pod multiplayer check").AddComponent<PodPairCheck>();
            check.folder = path;
            check.scenario = test;
            check.role = roles[0] switch
            {
                "-cs-paired" => "host", "-cs-observe" => "client",
                "-cs-pod-alpha" => "alpha", "-cs-pod-beta" => "beta",
                "-cs-pod-fresh" => "fresh", _ => "outside"
            };
            check.StartCoroutine(check.Guard());
        }

        // Passive diagnostics for the release that doubled a seated pose. Compare
        // quantized baselines by netId across logs. Never reset or serialize a transform.
        private sealed class PoseWatch
        {
            public NetworkTransformReliable sync;
            public Vector3 position;
            public int frame, messages;
            public float since;
            public bool stable;
            public bool fromRpc;
        }

        private readonly Dictionary<uint, PoseWatch> watches = new Dictionary<uint, PoseWatch>();
        private static readonly System.Reflection.FieldInfo Sent = Baseline("lastSerializedPosition");
        private static readonly System.Reflection.FieldInfo Received = Baseline("lastDeserializedPosition");
        private static System.Reflection.FieldInfo Baseline(string name) =>
            typeof(NetworkTransformReliable).GetField(name, System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic);

        private void Pose(PrototypePlayer player, string point)
        {
            if (!player || !player.TryGetComponent<NetworkTransformReliable>(out var sync)) return;
            var queue = sync.clientSnapshots;
            string latest = queue.Count == 0 ? "none" : queue.Values[queue.Count - 1].position.ToString("F3");
            Debug.Log($"PodPose {scenario}/{role} frame={Time.frameCount} t={NetworkTime.time:F4} phase={phase} {point} " +
                $"{player.PodState()} rel={Relative(player):F3} yaw={player.transform.eulerAngles.y:F1} " +
                $"sentQ={Sent?.GetValue(sync)} receivedQ={Received?.GetValue(sync)} step={sync.positionPrecision} " +
                $"buffer={queue.Count} newest={latest}");
        }

        private void Outgoing(NetworkDiagnostics.MessageInfo info) => TraceMessage(info, true);
        private void Incoming(NetworkDiagnostics.MessageInfo info) => TraceMessage(info, false);

        private void Watch(PrototypePlayer player, NetworkTransformReliable sync, bool fromRpc)
        {
            watches[player.netId] = new PoseWatch
            {
                sync = sync, frame = Time.frameCount, position = player.transform.position,
                since = Time.realtimeSinceStartup, fromRpc = fromRpc
            };
        }

        // Mirror raises receive diagnostics before dispatch and send diagnostics
        // after serialization. Local host RPC dispatch can follow server broadcast.
        private void TraceMessage(NetworkDiagnostics.MessageInfo info, bool outgoing)
        {
            if (info.message is RpcMessage rpc &&
                NetworkClient.spawned.TryGetValue(rpc.netId, out var identity) && identity &&
                identity.TryGetComponent<NetworkTransformReliable>(out var sync) &&
                identity.TryGetComponent<PrototypePlayer>(out var player) &&
                (sync.ComponentIndex == rpc.componentIndex ||
                 (player.ComponentIndex == rpc.componentIndex &&
                  Mirror.RemoteCalls.RemoteProcedureCalls.GetDelegate(rpc.functionHash)?.Method.Name ==
                      "InvokeUserCode_RpcSnapCrewPose__Vector3")))
            {
                Pose(player, (outgoing ? "rpc-send " : "rpc-before-dispatch ") + rpc.functionHash);
                Watch(player, sync, true);
            }
            else if (info.message is EntityStateMessage state && watches.TryGetValue(state.netId, out var watch) &&
                watch.sync && watch.messages < 5)
            {
                watch.messages++;
                Pose(watch.sync.GetComponent<PrototypePlayer>(), outgoing ? "state-serialized" : "state-before-dispatch");
            }
        }

        private IEnumerator ObservePoses()
        {
            var end = new WaitForEndOfFrame();
            while (true)
            {
                yield return end;
                // Sample the live roster even if an RPC preceded observer registration
                // or no transform event fired. Ignore removed identities immediately.
                foreach (var player in Crew())
                {
                    if (!watches.TryGetValue(player.netId, out var watch) || !watch.sync ||
                        watch.sync.gameObject != player.gameObject)
                    {
                        if (!player.TryGetComponent<NetworkTransformReliable>(out var sync)) continue;
                        Watch(player, sync, false);
                        Pose(player, "roster-start");
                        continue;
                    }
                    int age = Time.frameCount - watch.frame;
                    Vector3 position = player.transform.position;
                    bool moved = (position - watch.position).sqrMagnitude > .0001f;
                    if (watch.fromRpc && age <= 2) Pose(player, "post-dispatch+" + age);
                    else if (moved && watch.stable) Pose(player, "moved-after-stable");
                    if (moved)
                    {
                        watch.position = position;
                        watch.since = Time.realtimeSinceStartup;
                        watch.stable = false;
                    }
                    else if (!watch.stable && age >= 3 && Time.realtimeSinceStartup - watch.since >= .35f)
                    {
                        Pose(player, "stable-350ms");
                        watch.stable = true;
                    }
                }
            }
        }

        private void OnDestroy()
        {
            NetworkDiagnostics.InMessageEvent -= Incoming;
            NetworkDiagnostics.OutMessageEvent -= Outgoing;
        }

        // Flatten nested enumerators so a thrown assertion always produces a failed report.
        private IEnumerator Guard()
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(Run());
            while (stack.Count > 0)
            {
                object wait;
                try
                {
                    if (!stack.Peek().MoveNext()) { stack.Pop(); continue; }
                    wait = stack.Peek().Current;
                    if (wait is IEnumerator nested) { stack.Push(nested); continue; }
                }
                catch (Exception error)
                {
                    Debug.LogError($"Pod {role} failed at {phase}: {error}");
                    Finish(false);
                    yield break;
                }
                yield return wait;
            }
            Finish(true);
        }

        private void Finish(bool success)
        {
            foreach (var watch in watches.Values)
                if (watch.sync) Pose(watch.sync.GetComponent<PrototypePlayer>(), success ? "finish" : "failure");
            string checks = string.Join(",", passed.Distinct().Select(key => "\"" + key + "\":true"));
            string json = "{\"case\":\"" + scenario + "\",\"role\":\"" + role +
                "\",\"pass\":" + (success ? "true" : "false") + ",\"checks\":{" + checks + "}}";
            File.WriteAllText(FileAt(role + ".json"), json);
            Debug.Log(json);
            Application.Quit(success ? 0 : 1);
        }

        private static void Require(bool condition, string reason)
        {
            if (!condition) throw new InvalidOperationException(reason);
        }

        private IEnumerator Until(string name, Func<bool> observed, float seconds = 12)
        {
            phase = name;
            float deadline = Time.realtimeSinceStartup + seconds;
            while (!observed())
            {
                Require(Time.realtimeSinceStartup < deadline, "Timeout " + name);
                yield return null;
            }
        }

        private void Record(string name)
        {
            passed.Add(name);
            if (name == "seat_exclusive" || name == "blocked_lane" || name == "pilot_seated" ||
                name == "stand" || name == "alternate_lane" || name == "seat_reused")
                foreach (var player in Crew()) Pose(player, name);
            Debug.Log($"Pod {role} {name} local={local?.netId} timer={manager.Run?.DepartureTime} " +
                string.Join(" ", Crew().Select(p => p.PodState())));
        }

        private static IEnumerable<PrototypePlayer> Crew()
        {
            foreach (var identity in NetworkClient.spawned.Values)
                if (identity && identity.TryGetComponent<PrototypePlayer>(out var p)) yield return p;
        }

        private IEnumerator Barrier(string name, bool three = false)
        {
            Signal(name + role);
            yield return Until(name, () => Seen(name + "host") && Seen(name + "client") &&
                (!three || Seen(name + "outside")), 35);
        }

        private IEnumerator Run()
        {
            if (scenario == "exit" || scenario == "occupied" || scenario == "disconnect")
            {
                // Mirror clears diagnostic delegates during AfterSceneLoad. Resume
                // after that phase, before starting either side of the connection.
                yield return null;
                NetworkDiagnostics.InMessageEvent += Incoming;
                NetworkDiagnostics.OutMessageEvent += Outgoing;
                StartCoroutine(ObservePoses());
                Debug.Log($"Pod {role} pose diagnostics subscribed before network start");
            }
            manager = FindAnyObjectByType<PrototypeSessionManager>();
            Require(manager && manager.transport is PortTransport, "Missing session or port transport");
            ((PortTransport)manager.transport).Port = 17985;
            if (Hosting || role == "fresh") manager.StartHost();
            else { manager.networkAddress = "127.0.0.1"; manager.StartClient(); }
            yield return Until("local spawn", () => NetworkClient.localPlayer && manager.Run, 30);
            local = NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            Require(local && local.isLocalPlayer, "Missing owner");
            // Publish identity atomically. Client-side Active is server-only.
            File.WriteAllText(FileAt(role + ".tmp"), local.netId.ToString());
            File.Move(FileAt(role + ".tmp"), FileAt(role + ".id"));
            if (scenario == "host-loss") { yield return HostLoss(); yield break; }
            if (scenario == "switch") { yield return SwitchCrew(); yield break; }
            if (Hosting && scenario != "late") Signal(Countdown ? "outside.txt" : "ready.txt");
            if (Hosting)
            {
                host = local;
                if (scenario != "late")
                    yield return Until("ship pair", () => PrototypePlayer.Active.Count == 2, 40);
                manager.BeginOrEndNight(host);
            }
            yield return Until("active night", () => manager.Run.IsNightActive);
            if (Hosting && scenario == "late") Signal("ready.txt");
            if (Countdown && Hosting)
            {
                yield return SitAndHold(0);
                Signal("ready.txt");
            }
            int count = Countdown ? 3 : 2;
            yield return Until("replicated crew", () => Crew().Count() == count &&
                Seen("host.id") && Seen("client.id"), 40);
            PrototypePlayer Find(string name) => Crew().Single(p => p.netId == uint.Parse(File.ReadAllText(FileAt(name + ".id"))));
            host = Find("host");
            client = Find("client");
            Require(host != client && (!Hosting || PrototypePlayer.Active.Count == count), "Roster mismatch");
            if (scenario == "late" || Countdown) yield return Spectator();
            else if (scenario == "disconnect") yield return DisconnectPilot();
            else yield return Exits();
            if (role != "outside" && scenario != "disconnect") yield return Barrier("finished");
        }

        // A separate launcher owns process lifetime. The old host never requests
        // a clean stop. Both hosts use the same loopback port, one at a time.
        private IEnumerator HostLoss()
        {
            if (Hosting)
            {
                manager.BeginOrEndNight(local);
                yield return Until("first night", () => manager.Run.IsNightActive && local.IsAlive);
                Signal("ready.txt");
                yield return Until("spectator registered", () => Crew().Count() == 2 &&
                    Crew().Any(p => p.IsSpectator && !p.IsAlive), 45);
                Record("host_armed");
                Signal("host-armed");
                // Only the launcher's original child handle may end this process.
                yield return Until("expected abrupt loss", () => false, 60);
                yield break;
            }

            if (role == "fresh")
            {
                Require(!manager.Run.IsNightActive && local.InShip && local.IsAlive, "Fresh host not in ship");
                Record("fresh_ship");
                Signal("fresh-ready");
                yield return Until("fresh crew", () => Crew().Count() == 2 &&
                    Crew().All(p => p.IsAlive && p.InShip && !p.IsSpectator), 45);
                Record("reconnected");
                Signal("fresh-confirmed");
                yield return Until("client confirmed", () => Seen("client-confirmed"));
                yield break;
            }

            yield return Until("spectating before loss", () => manager.Run.IsNightActive &&
                local.IsSpectator && local.SpectatingCrew && !local.IsAlive && local.isOwned &&
                Crew().Count() == 2 && Seen("host-armed"), 30);
            Record("observer_view");
            var previous = NetworkClient.connection;
            var roster = local.PodRoster;
            Require(previous.owned.Contains(local.netIdentity) && roster.Count == 2, "Initial authority or roster");
            Signal("client-armed");
            yield return Until("transport lost", () => Seen("host-ended") && !NetworkClient.active &&
                !NetworkServer.active && manager.mode == NetworkManagerMode.Offline, 45);
            yield return new WaitForEndOfFrame();
            Require(!NetworkClient.ready && NetworkClient.connection == null && !NetworkClient.localPlayer &&
                previous.owned.Count == 0 && NetworkClient.spawned.Count == 0, "Stale Mirror authority");
            passed.Add("authority_clear");
            Require(!local && roster.Count == 0 && !Crew().Any(), "Previous spectator or crew retained");
            passed.Add("spectator_clear");
            yield return Until("offline lobby", () => manager.isActiveAndEnabled &&
                Cursor.lockState == CursorLockMode.None && Cursor.visible && LobbyReset(manager));
            passed.Add("lobby");
            Debug.Log("Pod client offline, lobby reset, cursor visible, no owned or spawned identities");
            Signal("client-offline");
            yield return Until("replacement ready", () => Seen("fresh-ready"), 55);
            manager.networkAddress = "127.0.0.1";
            manager.StartClient();
            yield return Until("replacement connected", () => NetworkClient.ready && NetworkClient.localPlayer &&
                manager.Run && Crew().Count() == 2 && Seen("fresh-confirmed"), 35);
            local = NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            Require(!ReferenceEquals(previous, NetworkClient.connection) && local && local.isOwned &&
                local.isLocalPlayer && NetworkClient.connection.owned.Contains(local.netIdentity) &&
                Crew().Count(p => p.isOwned) == 1 && roster.Count == 2 &&
                Crew().All(p => roster.Contains(p) && !p.IsSpectator && p.IsAlive && p.InShip) &&
                !local.PodTarget && !local.SpectatingCrew && !manager.Run.IsNightActive,
                "Fresh session ownership, crew or view incorrect");
            Record("reconnected");
            Debug.Log("Fresh session only. Checkpoint restoration and physical lobby input were not exercised.");
            Signal("client-confirmed");
        }

        // Read the production lobby state without changing the menu or invoking IMGUI.
        private static bool LobbyReset(PrototypeSessionManager session)
        {
            object Read(object target, string name)
            {
                var field = target.GetType().GetField(name, System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic);
                if (field == null) throw new MissingFieldException(target.GetType().Name, name);
                return field.GetValue(target);
            }
            var lobby = Read(session, "_lobby");
            return !(bool)Read(lobby, "_joining") && !(bool)Read(lobby, "_focusAddress") &&
                (string)Read(lobby, "_notice") == "Disconnected from session.";
        }

        // Three living subjects make next and previous distinguishable. The late
        // spectator joins last and never writes the production follow pointer.
        private IEnumerator SwitchCrew()
        {
            if (Hosting)
            {
                Signal("alpha.txt");
                yield return Until("alpha spawn", () => Seen("alpha.id") && Crew().Count() == 2, 40);
                Signal("beta.txt");
                yield return Until("beta spawn", () => Seen("beta.id") && Crew().Count() == 3, 40);
                manager.BeginOrEndNight(local);
                yield return Until("crew deployed", () => manager.Run.IsNightActive && Crew().All(AtHatch));
                Signal("ready.txt");
            }
            yield return Until("four identities", () => Seen("client.id") && Crew().Count() == 4 &&
                manager.Run.IsNightActive, 90);
            PrototypePlayer Player(string key) => Crew().Single(p =>
                p.netId == uint.Parse(File.ReadAllText(FileAt(key + ".id"))));
            host = Player("host");
            client = Player("client");
            Require(client.IsSpectator && !client.IsAlive && Crew().Count(p => p.IsAlive) == 3, "Wrong switch roster");
            Record("roster");
            Signal("roster-" + role);
            if (role == "alpha" || role == "beta")
            {
                yield return Until("leave " + role, () => Seen("leave-" + role), 60);
                yield return Leave();
                yield break;
            }
            if (!Hosting)
            {
                yield return Until("rosters ready", () => Seen("roster-alpha") && Seen("roster-beta") &&
                    Seen("roster-host") && local.SpectatingCrew);
                yield return SwitchInput(Player("alpha"), Player("beta"));
                Signal("fallback-ok");
            }
            else yield return Until("client fallback", () => Seen("fallback-ok"), 65);
            yield return Until("only host and observer", () => Crew().Count() == 2 && host.IsAlive &&
                client.IsSpectator && manager.Run.IsNightActive);
            Record("removed");
            yield return Barrier("survivors");
            if (Hosting) host.ReceiveImpact(1000, Vector3.zero);
            yield return Until("switch settlement", () => !manager.Run.IsNightActive && host.IsAlive &&
                host.InShip && client.IsSpectator && !client.IsAlive && !client.PodTarget);
            Record("settlement");
            yield return Barrier("reset");
            if (Hosting) manager.BeginOrEndNight(host);
            yield return Until("switch redeploy", () => manager.Run.IsNightActive && AtHatch(host) &&
                AtHatch(client) && Separate() && !client.IsSpectator && !client.PodTarget);
            Record("next_deploy");
            yield return Barrier("finished");
        }

        private IEnumerator SwitchInput(PrototypePlayer alpha, PrototypePlayer beta)
        {
            yield return new WaitForEndOfFrame();
            var order = local.PodRoster.Where(p => p && p.IsAlive).ToArray();
            Require(order.Length == 3 && order.Contains(host) && order.Contains(alpha) && order.Contains(beta),
                "Incomplete view roster");
            Require(Keyboard.current != null && local.PodInputReady, "Observer input unavailable");
            int index = Array.IndexOf(order, local.PodTarget);
            Require(index >= 0, "Missing initial subject");
            CheckView(order[index]);
            Record("observer_view");
            // Use a dedicated virtual device. Press and release span separate dynamic
            // updates so the actual player Update and LateUpdate handle each event.
            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                for (int i = 0; i < order.Length; i++)
                {
                    index = (index + 1) % order.Length;
                    yield return Click(mouse, MouseButton.Left, order[index]);
                }
                Record("left");
                Record("wrap");
                Record("held");
                index = (index + order.Length - 1) % order.Length;
                yield return Click(mouse, MouseButton.Right, order[index]);
                Record("right");
                local.Menu.Toggle();
                yield return Click(mouse, MouseButton.Left, order[index]);
                Require(local.Menu.Open, "Menu closed during blocked click");
                local.Menu.Toggle();
                Record("menu");
                while (order[index] != beta)
                {
                    index = (index + 1) % order.Length;
                    yield return Click(mouse, MouseButton.Left, order[index]);
                }
            }
            finally { InputSystem.RemoveDevice(mouse); }
            Record("restored");
            Signal("leave-alpha");
            yield return Until("unviewed removed", () => Crew().Count() == 3 && !local.PodRoster.Contains(alpha));
            yield return new WaitForEndOfFrame();
            CheckView(beta);
            Record("unviewed");
            Signal("leave-beta");
            yield return Until("viewed removed", () => Crew().Count() == 2 && !local.PodRoster.Contains(beta));
            for (int i = 0; i < 4; i++)
            {
                yield return new WaitForEndOfFrame();
                CheckView(host);
            }
            Record("fallback");
        }

        private IEnumerator Click(Mouse mouse, MouseButton button, PrototypePlayer expected)
        {
            var previous = local.PodTarget;
            var restored = local.PodRenderState();
            phase = $"click {button} from {previous.netId} to {expected.netId}";
            Debug.Log(phase);
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(button));
            yield return new WaitForEndOfFrame();
            Require(Mouse.current == mouse && (button == MouseButton.Left ?
                mouse.leftButton : mouse.rightButton).wasPressedThisFrame, "Missing mouse press");
            CheckView(expected);
            if (previous != expected)
                Require(restored.All(pair => pair.Key && pair.Key.forceRenderingOff == pair.Value),
                    "Previous subject renderer state not restored");
            yield return new WaitForEndOfFrame();
            CheckView(expected);
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return new WaitForEndOfFrame();
            CheckView(expected);
        }

        private void CheckView(PrototypePlayer expected)
        {
            Require(local.isLocalPlayer && NetworkClient.localPlayer == local.netIdentity && !expected.isOwned &&
                local.IsSpectator && !local.IsAlive && local.SpectatingCrew && local.PodTarget == expected &&
                local.PodCameraMatches(expected), $"Observer target or pose mismatch, expected {expected.netId}, actual {local.PodTarget?.netId}");
        }


        private IEnumerator Spectator()
        {
            double expires = manager.Run.DepartureTime;
            Require(manager.Run.IsNightActive && host.IsAlive, "Missed live join");
            if (Countdown)
            {
                Require(host.Seated && expires > NetworkTime.time, "No active pilot countdown");
                Record("countdown");
            }
            else Record("active_night");
            bool Waiting() => client.IsSpectator && !client.IsAlive && !client.Seated;
            Require(Waiting(), "Late arrival admitted to play");
            if (role == "client")
            {
                yield return Until("observer view", () => local.SpectatingCrew && Waiting());
                Record("observer_view");
            }
            Record("spectate");
            yield return Barrier("observed", Countdown);
            if (role == "outside")
            {
                Require(local.IsAlive && !local.Seated, "Expected outside survivor");
                yield return Leave();
                yield break;
            }
            // Last living crew loss must wipe even with an observer. In countdown,
            // the pilot must depart before expiry when the outside survivor leaves.
            if (Hosting && !Countdown) host.ReceiveImpact(1000, Vector3.zero);
            yield return Until("settled ship", () =>
            {
                Require(Waiting(), "Spectator activated before deployment");
                if (Countdown) Require(NetworkTime.time < expires, "Spectator delayed departure");
                return !manager.Run.IsNightActive && host.InShip && host.IsAlive &&
                    !host.Seated && Crew().Count() == 2;
            });
            Record("settlement");
            yield return Barrier("ship");
            if (Hosting) manager.BeginOrEndNight(host);
            yield return Until("next deployment", () => manager.Run.IsNightActive &&
                client.IsAlive && !client.IsSpectator && AtHatch(client) && AtHatch(host));
            Require(Crew().Count() == 2 && client != host && Separate(), "Duplicate or overlapping deployment");
            Record("next_deploy");
        }

        private IEnumerator Leave()
        {
            manager.StopClient();
            yield return Until("client stopped", () => !NetworkClient.active);
            passed.Add("disconnect");
        }

        private IEnumerator SitAndHold(int seat)
        {
            yield return Aim(seat);
            UseSeat(seat);
            yield return Until("pilot seated", () => local.PodSeat == seat + 1);
            float end = Time.realtimeSinceStartup + 8;
            while (!manager.Run.BoardingWarning)
            {
                Require(Time.realtimeSinceStartup < end, "Console hold failed");
                local.PodInput(Vector2.zero, 0, -27, true);
                yield return null;
            }
        }

        private IEnumerator DisconnectPilot()
        {
            yield return Until("both deployed", () => AtHatch(host) && AtHatch(client));
            yield return Barrier("deployed");
            if (!Hosting) yield return SitAndHold(1);
            yield return Until("pilot countdown", () => client.PodSeat == 2 && manager.Run.BoardingWarning);
            Record("pilot_seated");
            Record("countdown");
            yield return Barrier("pilot");
            if (!Hosting) { yield return Leave(); yield break; }
            yield return Until("pilot removed", () => PrototypePlayer.Active.Count == 1 && Crew().Count() == 1);
            Record("disconnect");
            Record("removed");
            yield return Until("cancelled", () => !manager.Run.BoardingWarning && manager.Run.IsNightActive);
            Record("timer_cancelled");
            yield return Aim(1);
            Pose(local, "before-reuse");
            local.PodAction(0);
            yield return Until("reuse", () => local.PodSeat == 2);
            Record("seat_reused");
        }

        private static float Lane(int seat) => -2.25f + 1.5f * seat;
        private static bool AtHatch(PrototypePlayer p)
        {
            Vector3 offset = Relative(p);
            return p.IsAlive && !p.Seated && Mathf.Abs(offset.y) < .4f &&
                Mathf.Abs(offset.z - 2.05f) < .25f && Mathf.Abs(offset.x) < 2.6f;
        }

        private bool Separate() => Mathf.Abs(Relative(host).x - Relative(client).x) > 1;

        private void AimAt(Vector3 target)
        {
            var angles = Quaternion.LookRotation(target - local.transform.position - Vector3.up * local.EyeHeight).eulerAngles;
            local.PodInput(Vector2.zero, angles.y, Mathf.DeltaAngle(0, angles.x), false);
        }

        private void UseSeat(int seat)
        {
            // The other process may take longer than the normal input send period.
            // Refresh aim immediately before dispatching Use on the same channel.
            AimAt(GameObject.Find("OrbitalSeat" + seat).GetComponent<Collider>().bounds.center);
            Pose(local, "before-use-" + seat);
            local.PodAction(0);
        }

        private IEnumerator Aim(int seat)
        {
            // Aim at the cushion's gameplay collider with ordinary owner input.
            var target = GameObject.Find("OrbitalSeat" + seat).GetComponent<Collider>().bounds.center;
            float end = Time.realtimeSinceStartup + .35f;
            do
            {
                AimAt(target);
                yield return null;
            } while (Time.realtimeSinceStartup < end);
        }

        private IEnumerator Exits()
        {
            bool blocked = scenario == "occupied";
            yield return Until("deployment", () => AtHatch(host) && AtHatch(client) && Separate());
            if (!blocked) Record("deploy");
            yield return Barrier("deployment");
            for (int seat = 0; seat < 4; seat++)
            {
                // Stage both adjacent lanes. In the occupied case one player stays
                // on the desired exit. Alternate who owns the stand and walk.
                var blocker = seat % 2 == 0 ? host : client;
                var actor = blocker == host ? client : host;
                int adjacent = seat == 3 ? 2 : seat + 1;
                if (Hosting)
                {
                    Pose(blocker, "before-place-" + seat);
                    Pose(actor, "before-place-" + seat);
                    blocker.PodPlace(Lane(seat));
                    actor.PodPlace(Lane(adjacent));
                    Pose(blocker, "after-place-" + seat);
                    Pose(actor, "after-place-" + seat);
                    Signal("placed" + seat);
                }
                yield return Until("positions " + seat, () => Seen("placed" + seat) &&
                    AtHatch(blocker) && AtHatch(actor) && Mathf.Abs(Relative(blocker).x - Lane(seat)) < .2f &&
                    Mathf.Abs(Relative(actor).x - Lane(adjacent)) < .2f);
                bool attempt = !blocked || local == actor;
                if (attempt) yield return Aim(seat);
                yield return Barrier("aim" + seat);
                if (attempt) UseSeat(seat);
                yield return Until("seat claim", () => host.Seated || client.Seated);
                yield return Barrier("claimed" + seat);
                Require(host.Seated != client.Seated, "Duplicate seat");
                var winner = host.Seated ? host : client;
                Require(winner.PodSeat == seat + 1, "Wrong seat");
                if (blocked) Require(winner == actor && AtHatch(blocker), "Blocker moved");
                Record(blocked ? "blocked_lane" : "seat_exclusive");
                yield return Barrier("checked" + seat);
                Pose(winner, "before-stand-" + seat);
                if (local == winner) local.PodAction(8);
                int expected = winner == actor ? (seat + 1) % 4 : seat;
                yield return Until("stand " + seat, () => AtHatch(winner) && winner.PodProgressClear &&
                    Mathf.Abs(Relative(winner).x - Lane(expected)) < .2f && Separate());
                if (blocked) Require(Mathf.Abs(Relative(blocker).x - Lane(seat)) < .2f, "Displaced blocker");
                Record(blocked ? "alternate_lane" : "stand");
                yield return Barrier("stood" + seat);
                if (local == winner)
                {
                    float start = Time.time;
                    while (Relative(local).z < 4.5f)
                    {
                        Require(Time.time - start < 2, "Blocked forward walk");
                        local.PodInput(Vector2.up, 0, 0, false);
                        yield return null;
                    }
                    local.PodInput(Vector2.zero, 0, 0, false);
                }
                yield return Until("walk observed", () => Relative(winner).z >= 4.5f);
                Require(Mathf.Abs(Relative(winner).y) < .4f && winner.PodProgressClear, "Invalid walk");
                Record("walk");
                yield return Barrier("walk" + seat);
            }
        }
    }

    // Test-only access to existing private gameplay methods. No new network messages.
    public sealed partial class PrototypePlayer
    {
        internal int PodSeat => _chair;
        internal PrototypePlayer PodTarget => _following;
        internal IReadOnlyList<PrototypePlayer> PodRoster => ViewRoster;
        internal bool PodInputReady => _cursorLocked && !_menu.Open && !_debugMenu;
        internal bool PodCameraMatches(PrototypePlayer subject) =>
            Vector3.Distance(_camera.transform.position, subject.ViewPosition) < .02f &&
            Quaternion.Angle(_camera.transform.rotation, Quaternion.Euler(subject.viewPitch, subject.transform.eulerAngles.y, 0)) < .2f;
        internal Dictionary<Renderer, bool> PodRenderState()
        {
            if (_hiddenCrew == null || _hiddenCrew.Length == 0 || !_hiddenCrew.All(r => r && r.forceRenderingOff))
                throw new InvalidOperationException("Missing or visible observed rig");
            var state = new Dictionary<Renderer, bool>();
            for (int i = 0; i < _hiddenCrew.Length; i++) state.Add(_hiddenCrew[i], _previousHidden[i]);
            return state;
        }
        internal bool PodProgressClear => !Seated && _boarding == 0 && !low && !debugFlight;
        internal string PodState() => $"{netId} pos={transform.position} chair={_chair} alive={IsAlive} spectator={IsSpectator}";
        internal void PodPlace(float x)
        {
            if (!isServer) throw new InvalidOperationException("Server placement required");
            MoveCrew(PrototypeDeliveryBay.Pod + new Vector3(x, .06f, 2.05f));
        }
        internal void PodAction(int action) => CmdAction(action);
        internal void PodInput(Vector2 movement, float yaw, float pitch, bool hold)
        {
            _sendTimer = .15f;
            CmdInput(movement, yaw, pitch, false, false, false, false, false, hold);
        }
    }
}
#endif
