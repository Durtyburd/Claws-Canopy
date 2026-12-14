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
    /// <summary>
    /// Tools/Multiplayer/capacity_pair.py starts a disposable host and one late guest.
    /// Direct winch operations test observer capacity, without driver input or towing.
    /// The host pauses scaled time after startup. Mirror and deadlines use real time.
    /// Optional motion phases set host velocity and invoke the production winch
    /// FixedUpdate by reflection. No physics step or guest velocity inference.
    /// Revision mode delays captured guest arguments before the woven command.
    /// Only the disposable guest's server cooldown is expired during the pause.
    /// </summary>
    public sealed class CapacityPairCheck : MonoBehaviour
    {
        private static readonly string[] Phases =
            { "joined", "large", "small", "hook", "unhook", "two", "full", "pop", "last", "empty" };
        // Spawn order Raptor A, TRex, Raptor B, Raptor C. Bits denote secured loads only.
        private static readonly int[] Masks = { 1, 2, 1, 1, 1, 5, 13, 5, 1, 0 };
        private const string MotionFlag = "-cs-capacity-motion";
        private const string RevisionFlag = "-cs-capacity-revision";
        private bool _revision;
        private bool _motion, _manualTick;
        private Vector3 _stagedVelocity;

        // A negative change index is a motion-only barrier. Every original
        // capacity operation still runs once in order, with the same load IDs.
        private IEnumerable<(string name, int change, Vector3? velocity)> Plan()
        {
            for (int i = 0; i < Phases.Length; i++)
            {
                if (!_motion) { yield return (Phases[i], i, null); continue; }
                if (i == 0)
                {
                    yield return ("joined", i, Vector3.right * 2);
                    yield return ("stopped", -1, Vector3.zero);
                }
                else if (i == 3)
                {
                    yield return ("hook", i, Vector3.zero);
                    yield return ("fast", -1, Vector3.right * 1.01f);
                    yield return ("limit", -1, Vector3.left);
                    yield return ("edge", -1, new Vector3(1f, .0004f, 0));
                    yield return ("idle", -1, Vector3.zero);
                }
                else yield return (Phases[i], i, null);
            }
        }

        [Serializable]
        private sealed class Sample
        {
            public string run, role, phase, endpoint;
            public int pid, frame, beginFrame, count, mask;
            public uint truck, hook;
            public uint guest;
            public string revision, sent;
            public int intent, received;
            public float before, after, distance;
            public uint[] ids;
            public string[] cargo;
            public bool smallFits, largeFits;
            public bool motion, motionBlocked, reflectedTick;
            // Host staging inputs only. Widen the float result before JSON formatting
            // to preserve the one-ULP difference between the limit and edge cases.
            public float velocityX, velocityY, velocityZ;
            public double squared;
            public string status;
            public float scale;
            public double scaled, clock, remote;
        }

        private string _run, _role, _folder, _phase;
        private PrototypeSessionManager _manager;
        private CampaignLoopback _loop;
        private PrototypeWinch _winch;
        private PrototypeTruck _truck;
        private PrototypePlayer _actor;
        private PrototypeCarcass[] _loads;
        private float _originalScale;
        private bool _paused, _watchOne;
        private int _beginFrame;
        private double _frozenAt;
        private bool Hosting => _role == "host";
        private string FileFor(string name) => Path.Combine(_folder, name);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Requested()
        {
            var args = Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || !args.Contains("-csdev") || !args.Contains("-cs-capacity-pair-check")) return;
            try
            {
                string[] flags = { "-csdev", "-cs-capacity-pair-check", "-cs-capacity-role", "-cs-capacity-run" };
                bool motion = args.Contains(MotionFlag);
                bool revision = args.Contains(RevisionFlag);
                Require(!motion || !revision, "Choose one capacity extension");
                if (revision) flags = flags.Append(RevisionFlag).ToArray();
                if (motion) flags = flags.Append(MotionFlag).ToArray();
                Require(!Application.isBatchMode && flags.All(f => args.Count(a => a == f) == 1) &&
                    args.All(a => !a.StartsWith("-cs", StringComparison.OrdinalIgnoreCase) || flags.Contains(a)),
                    "Use dedicated capacity launcher");
                string run = args[Array.IndexOf(args, flags[3]) + 1];
                string role = args[Array.IndexOf(args, flags[2]) + 1];
                Require(Guid.ParseExact(run, "N").ToString("N") == run && run[12] == '4' &&
                    "89ab".Contains(run[16]) && (role == "host" || role == "guest"), "Invalid arguments");
                string folder = Path.Combine(Path.GetTempPath(), "capacity-pair-" + run);
                Require((File.GetAttributes(folder) & FileAttributes.ReparsePoint) == 0 &&
                    File.ReadAllText(Path.Combine(folder, "run.txt")) == run, "Wrong evidence folder");
                Application.runInBackground = true;
                var test = new GameObject("Capacity observer check").AddComponent<CapacityPairCheck>();
                test._run = run;
                test._folder = folder;
                test._role = role;
                test._motion = motion;
                test._revision = revision;
                test.StartCoroutine(test.Guard());
            }
            catch (Exception e) { Debug.LogException(e); Application.Quit(2); }
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }

        private void Write(string name, string value)
        {
            string path = FileFor(name);
            Require(!File.Exists(path + ".tmp"), "Incomplete " + name);
            File.WriteAllText(path + ".tmp", value);
            File.Move(path + ".tmp", path);
        }

        private bool Signal(string name)
        {
            if (!File.Exists(FileFor(name))) return false;
            Require(File.ReadAllText(FileFor(name)) == _run, "Stale " + name);
            return true;
        }

        private void Restore()
        {
            if (_revision && Hosting) NetworkDiagnostics.InMessageEvent -= Incoming;
            if (!_paused) return;
            if (_motion && _truck && _truck.Body && !_truck.Body.isKinematic)
                _truck.Body.linearVelocity = Vector3.zero;
            Time.timeScale = _originalScale;
            _paused = false;
            Debug.Log($"Capacity host restored timeScale={Time.timeScale}");
        }

        private void OnDestroy() => Restore();
        private void OnApplicationQuit() => Restore();

        private IEnumerator Guard()
        {
            using var trial = Trial();
            Func<bool> ready = null;
            double deadline = 0;
            while (true)
            {
                try
                {
                    Require(!Signal("abort"), "Cancelled");
                    if (_manager)
                        Require(_manager == NetworkManager.singleton && _manager.SaveCheckClosed &&
                            _manager.transport == _loop && Transport.active == _loop, "Isolation lost");
                    if (_watchOne) Require(_winch && _winch.SecuredCount == 1, "Intermediate count during swaps");
                    if (ready == null || ready())
                    {
                        if (!trial.MoveNext())
                        {
                            Restore();
                            Require(!Hosting || Time.timeScale == _originalScale, "Scaled time not restored");
                            Write(_role + ".done", _run);
                            break;
                        }
                        ready = trial.Current;
                        deadline = Time.realtimeSinceStartupAsDouble + 60;
                    }
                    if (Time.realtimeSinceStartupAsDouble >= deadline)
                        throw new TimeoutException(Describe());
                }
                catch (Exception e)
                {
                    Restore();
                    Debug.LogError(_role + " " + _phase + " " + e);
                    try { Write(_role + ".failure", _phase + " " + e); }
                    catch (Exception io) { Debug.LogException(io); }
                    Application.Quit(1);
                    yield break;
                }
                yield return null;
            }
            Application.Quit(0);
        }

        private string Describe() => !_winch ? "waiting for winch" :
            $"count={_winch.SecuredCount} small={_winch.CanFit(false)} large={_winch.CanFit(true)} status={_winch.Status}" +
            (_revision ? $" revision={_winch.OperationRevision} sent={_sent} received={_received} inRange={InRange()}" : "");

        private void BindTruck()
        {
            _winch = NetworkClient.spawned.Values.Select(id => id.GetComponent<PrototypeWinch>()).Single(w => w);
            _truck = _winch.GetComponent<PrototypeTruck>();
            Require(_truck && _winch.netId != 0 && _winch.isServer == Hosting, "Wrong truck authority");
        }

        private void Stage()
        {
            BindTruck();
            Require(_winch.SecuredCount == 0 && !_winch.Target && _winch.CanFit(false) && _winch.CanFit(true),
                "Winch not empty");
            _actor = NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            _truck.ResetAtBase(new Vector3(0, 250, 0), Quaternion.identity);
            _loads = new PrototypeCarcass[4];
            for (int i = 0; i < _loads.Length; i++)
            {
                string key = i == 1 ? "TRex" : "Raptor";
                var prefab = _manager.spawnPrefabs.Single(p => p &&
                    p.TryGetComponent<PrototypeCarcass>(out var c) && c.SpeciesKey == key);
                var obj = Instantiate(prefab, Parking(i), Quaternion.identity);
                NetworkServer.Spawn(obj);
                Physics.SyncTransforms();
                obj.GetComponent<PrototypeHuntTarget>().TakeDamage(10000);
                _loads[i] = obj.GetComponent<PrototypeCarcass>();
            }
            Physics.SyncTransforms();
            Require(ValidRoster(), "Invalid staged roster");
        }

        private static Vector3 Parking(int i) => new Vector3(30 + 20 * i, 250, 0);

        private bool ValidRoster()
        {
            for (int i = 0; i < 4; i++)
            {
                var c = _loads[i];
                if (!c || c.netId == 0 || c.isServer != Hosting || c.IsDelivered ||
                    !c.GetComponent<PrototypeHuntTarget>().IsDead || string.IsNullOrEmpty(c.CargoId) ||
                    c.IsLarge != (i == 1) || c.SpeciesKey != (i == 1 ? "TRex" : "Raptor")) return false;
            }
            return _loads.Select(c => c.CargoId).Distinct().Count() == 4;
        }

        private void Attach(int index)
        {
            var c = _loads[index];
            var point = _truck.WinchPoint.position;
            float side = index == 0 ? -2 : index == 2 ? 2 : 0;
            var goal = point + new Vector3(side, 0, -2.4f);
            var rig = c.GetComponent<PrototypeCreatureRagdoll>();
            Require(rig && rig.IsActive && !c.IsAttached && !c.IsSecured, "Invalid incoming carcass");
            rig.Relocate(c.Body.position + (goal - c.Body.worldCenterOfMass), c.Body.rotation);
            _actor.RescuePlace(goal + Vector3.back * 2);
            Physics.SyncTransforms();
            Require(_winch.TryAttach(c, _actor.transform) && _winch.Target == c &&
                c.IsClaimedBy(_winch.netId) && !c.IsSecured,
                $"Attach {index} gap={Vector3.Distance(point, c.Body.worldCenterOfMass)} " + Describe());
        }

        private void Secure(int index)
        {
            Attach(index);
            Require(_winch.TrySecure() && !_winch.Target && _loads[index].IsSecured &&
                _loads[index].IsClaimedBy(_winch.netId), "Secure " + index + " " + Describe());
        }

        private void Release(int index)
        {
            var c = _loads[index];
            _winch.Release();
            Require(!c.IsAttached && !c.IsSecured && !_winch.Target, "Release " + index);
            c.GetComponent<PrototypeCreatureRagdoll>().Relocate(Parking(index), c.Body.rotation);
        }

        private void Change(int phase)
        {
            _beginFrame = Time.frameCount;
            switch (phase)
            {
                case 0: Secure(0); break;
                case 1:
                case 2:
                    Release(phase == 1 ? 0 : 1);
                    Require(Matches(0, -1), "Swap must pass through empty on host");
                    Secure(phase == 1 ? 1 : 0);
                    break;
                case 3: Attach(2); break;
                case 4: Release(2); break;
                case 5: Secure(2); break;
                case 6: Secure(3); break;
                case 7: Release(3); break;
                case 8: Release(2); break;
                case 9: Release(0); break;
                default: throw new InvalidOperationException("Unknown phase");
            }
            Require(Time.frameCount == _beginFrame && Matches(Masks[phase], phase == 3 ? 2 : -1),
                "Server transition " + Describe());
        }

        private int Mask()
        {
            int bits = 0;
            for (int i = 0; i < _loads.Length; i++)
                if (_loads[i].IsSecured) bits |= 1 << i;
            return bits;
        }

        private bool Matches(int bits, int hook)
        {
            if (_revision && _winch.HasHookTargetId != (hook >= 0)) return false;
            if (!ValidRoster() || Mask() != bits || _winch.Target != (hook < 0 ? null : _loads[hook])) return false;
            int count = 0;
            for (int i = 0; i < _loads.Length; i++)
            {
                bool secured = (bits & (1 << i)) != 0;
                bool claimed = secured || hook == i;
                var c = _loads[i];
                if (c.IsAttached != claimed || c.IsClaimedBy(_winch.netId) != claimed) return false;
                if (secured) count++;
            }
            return _winch.SecuredCount == count && _winch.CanFit(false) == (bits != 2 && count < 3) &&
                _winch.CanFit(true) == (count == 0);
        }

        private void SampleMotion(Vector3 velocity)
        {
            Require(Hosting && _motion && _paused && Time.timeScale == 0 && !_truck.Body.isKinematic,
                "Motion requires paused dynamic host truck");
            var tick = typeof(PrototypeWinch).GetMethod("FixedUpdate",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Require(tick != null, "Missing production winch tick");
            _truck.Body.linearVelocity = velocity;
            tick.Invoke(_winch, null);
            _manualTick = true;
            _stagedVelocity = _truck.Body.linearVelocity;
            Require(_stagedVelocity.Equals(velocity) && _winch.MotionBlocked == (velocity.sqrMagnitude > 1f),
                "Staged velocity or production gate mismatch");
            Debug.Log($"Capacity {_phase}: paused reflected PrototypeWinch.FixedUpdate " +
                $"squared={_stagedVelocity.sqrMagnitude:R} blocked={_winch.MotionBlocked}");
        }

        private bool MotionMatches(bool blocked, int hook) => !_motion ||
            (_winch.MotionBlocked == blocked && (hook < 0 ||
                _winch.Status == (blocked ? "Stop truck to operate winch" : "Ready to secure")));

        private void Record()
        {
            Require(NetworkClient.ready && NetworkClient.localPlayer && NetworkClient.connection != null &&
                _manager && _manager.SaveCheckClosed, "Peer unavailable");
            if (Hosting)
                Require(_paused && Time.timeScale == 0 && Time.timeAsDouble == _frozenAt &&
                    NetworkServer.connections.Count == (_phase == "joined" ? 1 : 2), "Host timing or roster");
            else Require(!NetworkServer.active && NetworkClient.localPlayer.isOwned &&
                _loads.All(c => !c.isOwned) && !_winch.isOwned, "Observer authority");
            var sample = new Sample
            {
                run = _run, role = _role, phase = _phase, endpoint = _loop.VerifyEndpoint(Hosting),
                pid = System.Diagnostics.Process.GetCurrentProcess().Id, frame = Time.frameCount,
                beginFrame = _beginFrame, count = _winch.SecuredCount, mask = Mask(), truck = _winch.netId,
                hook = _winch.Target ? _winch.Target.netId : 0, ids = _loads.Select(c => c.netId).ToArray(),
                cargo = _loads.Select(c => c.CargoId).ToArray(), smallFits = _winch.CanFit(false),
                guest = _guest ? _guest.netId : 0, intent = _intent, received = _received,
                revision = _winch.OperationRevision.ToString(), sent = _sent.ToString(),
                before = _before, after = _after,
                distance = _guest ? Vector3.Distance(_guest.transform.position, _winch.transform.position) : 0,
                largeFits = _winch.CanFit(true), scale = Time.timeScale, scaled = Time.timeAsDouble,
                motion = _motion, motionBlocked = _winch.MotionBlocked, reflectedTick = _manualTick,
                velocityX = _stagedVelocity.x, velocityY = _stagedVelocity.y, velocityZ = _stagedVelocity.z,
                squared = _stagedVelocity.sqrMagnitude, status = _winch.Status,
                clock = NetworkTime.localTime, remote = NetworkClient.connection.remoteTimeStamp
            };
            Write(_role + "-" + _phase + ".json", JsonUtility.ToJson(sample));
        }

        private PrototypePlayer _guest;
        private ulong _observed, _replaced, _sent, _receivedRevision;
        private byte _intent, _receivedIntent;
        private uint _receivedTruck;
        private int _received;
        private float _before, _after;

        private void Incoming(NetworkDiagnostics.MessageInfo info)
        {
            if (!_guest || !(info.message is CommandMessage cmd) || cmd.netId != _guest.netId ||
                cmd.componentIndex != _guest.ComponentIndex ||
                Mirror.RemoteCalls.RemoteProcedureCalls.GetDelegate(cmd.functionHash)?.Method.Name
                    .StartsWith("InvokeUserCode_CmdWinchAction__", StringComparison.Ordinal) != true) return;
            _received++;
            _receivedTruck = 0;
            if (info.channel != Channels.Reliable) return;
            var reader = new NetworkReader(cmd.payload);
            uint truck = reader.ReadVarUInt();
            _receivedIntent = reader.ReadByte();
            _receivedRevision = reader.ReadVarULong();
            if (reader.Remaining == 0) _receivedTruck = truck;
        }

        private bool InRange() => _guest && _guest.IsAlive && !_guest.Seated &&
            Vector3.Distance(_guest.transform.position, _winch.transform.position) < 5f;

        private IEnumerable<Func<bool>> RevisionTrial()
        {
            const System.Reflection.BindingFlags flags =
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var command = typeof(PrototypePlayer).GetMethod("CmdWinchAction", flags);
            var timer = typeof(PrototypePlayer).GetField("_actionTime", flags);
            Require(command != null && timer != null, "Missing command or action timer");
            _guest = Hosting ? NetworkServer.connections.Values.Single(c => c.identity &&
                c.identity != NetworkClient.localPlayer).identity.GetComponent<PrototypePlayer>() :
                NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            if (Hosting)
            {
                _guest.RescuePlace(_truck.transform.position + Vector3.right * 4);
                NetworkDiagnostics.InMessageEvent += Incoming;
            }
            try
            {
                int commands = 0;
                foreach (string op in new[] { "detach", "secure", "unload" })
                {
                    bool bed = op == "unload", secure = op == "secure";
                    foreach (string step in new[] { "observed", "replaced", "stale", "retry" })
                    {
                        _phase = op + "-" + step;
                        bool original = step == "observed", retry = step == "retry";
                        bool send = step == "stale" || retry;
                        int bits = retry ? (secure ? 4 : 0) : bed ? (original ? 4 : 1) : 0;
                        int hook = bed || retry ? -1 : 2;
                        _sent = send ? (retry ? _replaced : _observed) : 0;
                        _before = _after = 0;
                        _beginFrame = Time.frameCount;
                        if (Hosting)
                        {
                            if (original && !bed) Attach(2);
                            if (step == "replaced")
                            {
                                Release(2);
                                if (bed) Secure(0); else Attach(2);
                            }
                            Require(InRange() && _received == commands, "Unexpected traffic or actor state");
                            if (send)
                            {
                                Require(Matches(bed ? 1 : 0, bed ? -1 : 2) &&
                                    _winch.OperationRevision == _replaced, "Pre-command drift");
                                // Scaled time is frozen. Expire this disposable guest's timer only.
                                timer.SetValue(_guest, Time.time);
                                _before = (float)timer.GetValue(_guest);
                                Require(_guest.RescueActionReady, "Guest cooldown not expired");
                                Debug.Log($"Fixture-only {_phase} guest action timer reset to {_before:R}");
                                Write("armed-" + _phase, _run);
                                commands++;
                                yield return () => _received >= commands;
                                _after = (float)timer.GetValue(_guest);
                                Require(_received == commands && _receivedTruck == _winch.netId &&
                                    _receivedRevision == _sent && _receivedIntent == _intent &&
                                    // Compare after single-precision storage, allowing for intermediate rounding.
                                    _before == Time.time && Mathf.Abs((_after - _before) - .12f) <= .000001f && InRange(),
                                    $"Guest payload or processed cooldown mismatch count={_received}/{commands} truck={_receivedTruck}/{_winch.netId} rev={_receivedRevision}/{_sent} intent={_receivedIntent}/{_intent} before={_before:R}/{Time.time:R} after={_after:R}/{Time.time+.12f:R} range={InRange()}");
                                _beginFrame = Time.frameCount;
                            }
                            Require(Matches(bits, hook), "Host command outcome " + Describe());
                        }
                        else
                        {
                            if (send)
                            {
                                yield return () => Signal("armed-" + _phase);
                                Require(InRange() && _guest.isOwned && _winch.OperationRevision == _replaced &&
                                    Matches(bed ? 1 : 0, bed ? -1 : 2), "Guest pre-command drift");
                                command.Invoke(_guest, new object[] { _winch.netId, _intent, _sent });
                            }
                            yield return () => Signal("host-" + _phase + ".ready") && InRange() &&
                                Matches(bits, hook) && (step != "replaced" || _winch.OperationRevision > _observed);
                        }
                        ulong current = _winch.OperationRevision;
                        if (original)
                        {
                            _observed = current;
                            _intent = (byte)_winch.ObservedIntent(secure);
                            Require(current > 0 && _intent == (byte)(bed ? PrototypeWinch.Intent.Unload :
                                secure ? PrototypeWinch.Intent.Secure : PrototypeWinch.Intent.Unhook), "Intent mismatch");
                        }
                        else if (step == "replaced")
                        {
                            _replaced = current;
                            Require(current > _observed && (byte)_winch.ObservedIntent(secure) == _intent,
                                "Replacement did not preserve intent and change revision");
                        }
                        else Require(retry ? current > _replaced : current == _replaced, "Revision outcome");
                        Record();
                        if (Hosting)
                        {
                            Write("host-" + _phase + ".ready", _run);
                            yield return () => Signal("guest-" + _phase + ".ok");
                            Require(Matches(bits, hook) && _winch.OperationRevision == current &&
                                _received == commands, "Post-command drift");
                        }
                        else Write("guest-" + _phase + ".ok", _run);
                    }
                }
            }
            finally { if (Hosting) NetworkDiagnostics.InMessageEvent -= Incoming; }
        }

        private IEnumerator<Func<bool>> Trial()
        {
            Write(_role + ".started", _run);
            _phase = "startup";
            yield return () => true;
            _manager = FindAnyObjectByType<PrototypeSessionManager>();
            Require(_manager && _manager == NetworkManager.singleton && _manager.LobbyReady &&
                _manager.mode == NetworkManagerMode.Offline && _manager.SaveCheckClosed, "Offline manager required");
            _loop = gameObject.AddComponent<CampaignLoopback>();
            _manager.transport = Transport.active = _loop;
            if (Hosting)
            {
                NetworkServer.listen = true;
                _manager.StartHost();
            }
            else
            {
                Require(Signal("host-joined.ready"), "Guest must join after secure");
                _manager.networkAddress = "127.0.0.1";
                _manager.StartClient();
            }
            yield return () => NetworkClient.ready && NetworkClient.localPlayer;
            _loop.VerifyEndpoint(Hosting);
            if (Hosting)
            {
                _originalScale = Time.timeScale;
                Require(_originalScale > 0, "Already paused");
                _paused = true;
                Time.timeScale = 0;
                yield return () => true;
                _frozenAt = Time.timeAsDouble;
                Stage();
            }
            else
            {
                BindTruck();
                _loads = NetworkClient.spawned.Values.Select(id => id.GetComponent<PrototypeCarcass>())
                    .Where(c => c).OrderBy(c => c.netId).ToArray();
                Require(_loads.Length == 4 && Matches(1, -1), "Initial spawn missed secured small " + Describe());
                Require(!_motion || _winch.MotionBlocked, "Initial moving winch missing on guest");
            }

            int bits = 0, hook = -1;
            foreach (var step in Plan())
            {
                _phase = step.name;
                if (step.change >= 0)
                {
                    bits = Masks[step.change];
                    hook = step.change == 3 ? 2 : -1;
                }
                bool blocked = step.velocity.GetValueOrDefault().sqrMagnitude > 1f;
                _beginFrame = Time.frameCount;
                if (Hosting)
                {
                    _manualTick = false;
                    if (step.change >= 0) Change(step.change);
                    if (step.velocity.HasValue) SampleMotion(step.velocity.Value);
                    Require(Matches(bits, hook) && MotionMatches(blocked, hook), "Host staged state mismatch");
                    Record();
                    Write("host-" + _phase + ".ready", _run);
                    yield return () => Signal("guest-" + _phase + ".ok");
                    Require(Matches(bits, hook) && MotionMatches(blocked, hook), "Host drift during barrier");
                }
                else
                {
                    yield return () => Signal("host-" + _phase + ".ready") &&
                        Matches(bits, hook) && MotionMatches(blocked, hook);
                    Require(NetworkClient.connection.remoteTimeStamp > 0, "No remote time");
                    Record();
                    if (step.change >= 0) _watchOne = step.change < 2;
                    Write("guest-" + _phase + ".ok", _run);
                }
            }
            if (_revision)
                foreach (var wait in RevisionTrial()) yield return wait;
            if (Hosting) Write("verified", _run);
            else yield return () => Signal("verified");
        }
    }
}
#endif
