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
    // Independent local development fixture. See Tools/Multiplayer/paired_gait_audio.md.
    [DefaultExecutionOrder(1000)]
    public sealed class PairedStepAudioCheck : MonoBehaviour
    {
        internal static PairedStepAudioCheck Observer { get; private set; }

        [Serializable]
        private sealed class Event
        {
            public uint actor, sequence;
            public uint epoch;
            public double eventTime;
            public int contact;
            public string species, mode, gait;
            public bool ordinary, grounded, phaseCrossing, hide, stalk, ambush, attack, meal, leap, dead, discontinuity;
            public Vector3 position;
        }

        [Serializable]
        private sealed class Receipt
        {
            public uint actor, sequence;
            public uint localEpoch;
            public double realtime;
            public double eventTime, receivedAt, playedAt;
            public int contact, plays;
            public string species, clip, decision;
            public bool active;
            public float distance;
            public Vector3 listener, position;
        }

        [Serializable]
        private sealed class Change
        {
            public uint actor, previous, current, sequence;
            public int before, after, starts;
            public double time, realtime;
        }

        [Serializable]
        private sealed class Quiet
        {
            public string id = "fog", species;
            public uint actor, sends;
            public int plays, receipts, approachFrames;
            public double start, end, hideStart, hideDuration, observedHide;
            public float startZ, endZ;
            public bool hostSeen, guestSeen, fogHiding;
        }

        [Serializable]
        private sealed class Report
        {
            public string schema = "gait-audio-v1", scenario = "fog-rex", run, role, phase, error, species;
            public bool complete, despawned, stagedGoal;
            public bool transition, rested, resumed;
            public int latencyMs, quietFrames;
            public List<Change> changes = new List<Change>();
            public List<Receipt> echoes = new List<Receipt>();
            public uint host, client, actor, sends;
            public int received, plays;
            public double started, ended;
            public Vector3 start, finish, goal;
            public List<Event> events = new List<Event>();
            public List<Receipt> receipts = new List<Receipt>();
            public List<Quiet> silence = new List<Quiet>();
            public List<string> checks = new List<string>();
        }

        private PrototypeHuntTarget actor;
        private CharacterController motor;
        private AudioListener listener;
        private Quiet quiet;
        private string fault;
        private int startCount;
        private double lastStart;
        private uint lastPlayed;
        private Change muted, resumed;
        private LatencySimulation delay;
        private Vector3 Feet => actor.transform.position;
        private readonly WaitForEndOfFrame rendered = new WaitForEndOfFrame();

        private readonly Report report = new Report();
        private string folder;
        private PrototypeSessionManager manager;
        private PrototypePlayer host, client;
        private PrototypeRun RunState => manager.Run;
        private bool Hosting => report.role == "host";
        private string FileAt(string name) => Path.Combine(folder, name);


        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Launch()
        {
            var args = Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || !args.Contains("-csdev") || !args.Contains("-cs-dino-steps") || !args.Contains("-cs-paired-step-audio-check")) return;
            string Value(string flag)
            {
                int i = Array.IndexOf(args, flag);
                return i >= 0 && i + 1 < args.Length ? args[i+1] : "";
            }
            string role = Value("-cs-paired-step-audio-role"), path = Value("-cs-paired-step-audio-dir"), run = Value("-cs-paired-step-audio-run");
            if (Application.isBatchMode || (role != "host" && role != "client") ||
                !Guid.TryParseExact(run, "N", out _) || !Path.IsPathRooted(path) || !Directory.Exists(path) ||
                !File.Exists(Path.Combine(path, run + ".start")) || File.Exists(Path.Combine(path, role + ".audio.json")))
            {
                Debug.LogError("Invalid paired-step-audio check arguments or stale evidence");
                Application.Quit(2);
                return;
            }
            Application.runInBackground = true;
            var check = new GameObject("Paired step audio check").AddComponent<PairedStepAudioCheck>();
            check.report.transition = args.Contains("-cs-step-transition");
            check.folder = path;
            check.report.role = role;
            check.report.run = run;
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
                    if (!stack.Peek().MoveNext()) { stack.Pop(); continue; }
                    wait = stack.Peek().Current;
                    if (wait is IEnumerator nested) { stack.Push(nested); continue; }
                }
                catch (Exception error)
                {
                    report.error = error.ToString();
                    Debug.LogError($"PairedStepAudio {report.role} failed at {report.phase}: {error}");
                    break;
                }
                yield return wait;
            }
            Observer = null;
            // LatencySimulation.OnDisable touches wrap.enabled unconditionally.
            // Run it before Unity begins destroying the separate KCP object.
            // Leave Mirror's own quit path responsible for network shutdown.
            try { DisableDelay(); }
            catch (Exception error)
            {
                report.error = (report.error ?? "") + "\nTransport cleanup failed: " + error;
                Debug.LogError(report.error);
            }
            report.complete = report.error == null;
            try { File.WriteAllText(FileAt(report.role + ".audio.json"), JsonUtility.ToJson(report, true)); }
            catch (Exception error) { Debug.LogError(error); report.complete = false; }
            Application.Quit(report.complete ? 0 : 1);
        }

        private void DisableDelay()
        {
            if (!delay || !delay.enabled) return;
            Require(delay.wrap, "Wrapped transport already gone");
            delay.enabled = false;
        }

        private void OnApplicationQuit()
        {
            // Also cover an external close before the coroutine finishes.
            if (Observer == this) Observer = null;
            if (delay && delay.wrap) DisableDelay();
        }

        private static void Require(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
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

        private IEnumerator Barrier(string step)
        {
            File.WriteAllText(Marker(step, report.role), report.run);
            yield return Until(step, () => File.Exists(Marker(step, Hosting ? "client" : "host")));
            report.checks.Add(step);
        }

        private static Vector3 Ground(float z)
        {
            Require(Physics.Raycast(new Vector3(-109, 7, z), Vector3.down, out var hit, 12,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                hit.collider.name == "North shaped forest terrain", $"Missing NW ground at {z}");
            return hit.point;
        }

        private bool Seen(PrototypePlayer p) =>
            PrototypeSight.CanSee(actor.transform, Feet + Vector3.up * actor.SightHeight, p, 22, 80);

        // Observe the real send and receive branches. Never throw into the RPC.
        internal void Sent(PrototypeHuntTarget source, uint sequence, double stamp, byte contact,
            bool ordinary, bool grounded, bool hide, bool stalk, bool ambush, bool attack, bool meal, bool leap, bool dead)
        {
            if (source != actor || !Hosting) { fault = "Unexpected step sender"; return; }
            if (quiet != null) { fault = "Send during fog control"; return; }
            report.events.Add(new Event
            {
                actor = source.netId, species = source.GetComponent<PrototypeCarcass>().SpeciesKey, epoch = source.AudioEpoch,
                sequence = sequence, eventTime = stamp, contact = contact, position = Feet,
                mode = source.SampleMovementMode, gait = contact <= 2 ? "walk" : "run",
                ordinary = ordinary, grounded = grounded, hide = hide, stalk = stalk,
                ambush = ambush, attack = attack, meal = meal, leap = leap, dead = dead,
                // Sample returns nonzero only after its continuity and beat guards.
                phaseCrossing = contact >= 1 && contact <= 4, discontinuity = contact == 0
            });
        }

        internal void Received(PrototypeHuntTarget source, uint sequence, double stamp, byte contact,
            double received, string decision, int starts)
        {
            if (source != actor) { fault = "Unexpected step receiver"; return; }
            if (quiet != null) { quiet.receipts++; fault = "Receipt during fog control"; return; }
            if (Hosting && !report.transition) return;
            bool listening = listener && listener.isActiveAndEnabled && !AudioListener.pause;
            Vector3 ear = listening ? listener.transform.position : Vector3.zero;
            float distance = listening ? Vector3.Distance(ear, Feet) : -1;
            if (!Hosting) report.received++;
            var row = new Receipt
            {
                localEpoch = source.AudioEpoch, realtime = Time.realtimeSinceStartupAsDouble,
                actor = source.netId, species = source.GetComponent<PrototypeCarcass>().SpeciesKey,
                sequence = sequence, eventTime = stamp, contact = contact, receivedAt = received,
                playedAt = starts > 0 ? NetworkTime.time : 0, plays = starts, decision = decision,
                clip = starts > 0 ? DinosaurSteps.LastClip : "", active = starts > 0,
                listener = ear, position = Feet, distance = distance
            };
            (Hosting ? report.echoes : report.receipts).Add(row);
            if (report.transition && starts > 0)
            {
                if (starts != 1 || sequence <= lastPlayed || (row.localEpoch & 1) == 0 ||
                    (muted != null && (resumed == null || sequence <= muted.sequence)))
                    fault = "Unexpected restart or duplicate";
                lastStart = row.realtime;
                lastPlayed = sequence;
            }
            if (!(distance >= 0 && distance < 30)) fault = "Guest listener unavailable or out of range";
        }

        internal void EpochChanged(PrototypeHuntTarget source, uint previous, uint current, int before, int after)
        {
            if (!report.transition || quiet != null || source != actor) return;
            var change = new Change
            {
                actor = source.netId, previous = previous, current = current, sequence = lastPlayed,
                before = before, after = after, time = NetworkTime.time,
                realtime = Time.realtimeSinceStartupAsDouble, starts = DinosaurSteps.PlaybackStarts - startCount
            };
            report.changes.Add(change);
            if (after != 0) fault = "Voice survived epoch change";
            if ((current & 1) == 0)
            {
                if (muted != null || lastPlayed == 0 || before <= 0 || change.realtime - lastStart >= .5)
                    fault = $"No unique live stop during clip, sequence={lastPlayed} before={before} age={change.realtime-lastStart:F4}";
                muted = change;
            }
            else if (muted != null)
            {
                if (resumed != null || change.starts != muted.starts || before != 0) fault = "Restart during quiet";
                resumed = change;
            }
        }

        private IEnumerator Bind(string species)
        {
            report.phase = "stage " + species;
            if (Hosting)
            {
                var start = Ground(100.5f);
                if (species == "Iguanodon")
                {
                    host.TreeStage(Ground(94) + Vector3.up * .12f, start + Vector3.up * 1.6f);
                    host.TreeWhiteLens();
                    client.RescuePlace(Ground(88) + Vector3.up * .12f);
                }
                var prefab = manager.spawnPrefabs.Single(p => p && p.TryGetComponent<PrototypeCarcass>(out var c)
                    && c.SpeciesKey == species);
                var facing = species == "Iguanodon" ? Vector3.back : Vector3.forward;
                var instance = Instantiate(prefab, start + Vector3.up * .15f, Quaternion.LookRotation(facing));
                actor = instance.GetComponent<PrototypeHuntTarget>();
                actor.enabled = false;
                NetworkServer.Spawn(instance);
                motor = actor.GetComponent<CharacterController>();
                Physics.SyncTransforms();
                motor.Move(Vector3.down * .35f);
                actor.Animal.ProbeNeeds(.2f, .2f);
            }
            else
            {
                yield return Until("spawn " + species, () =>
                {
                    actor = FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None).SingleOrDefault();
                    return actor && actor.netId != 0;
                });
                motor = actor.GetComponent<CharacterController>();
            }
            yield return Until("grounded staging", () => Mathf.Abs(client.transform.position.z - 88) < .1f &&
                Mathf.Abs(host.transform.position.z - 94) < .1f && Mathf.Abs(Feet.z - 100.5f) < .05f);
            yield return new WaitForSeconds(.65f);
            yield return rendered;
            Require(actor && !actor.IsDead && actor.netId != 0 && actor.isServer == Hosting &&
                actor.GetComponent<PrototypeCarcass>().SpeciesKey == species && motor.enabled == Hosting &&
                FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None).Length == 1,
                "Wrong isolated animal or authority");
            if (Hosting) Require(motor.isGrounded && !actor.Animal.NeedsAttention && actor.AudioSendCount == 0,
                "Bad initial support, needs or step count");
        }

        private void CheckTrial()
        {
            Require(fault == null, fault);
            Require(actor && !actor.IsDead && host && client && host.ExposedOnFoot && client.ExposedOnFoot &&
                RunState.IsNightActive && NetworkClient.isConnected, "Lost actor or pair");
        }

        private IEnumerator Fog()
        {
            yield return Bind("Iguanodon");
            quiet = new Quiet { actor = actor.netId, species = "Iguanodon", start = NetworkTime.time,
                startZ = Feet.z, hideDuration = actor.AudioHideDuration };
            report.silence.Add(quiet);
            int before = DinosaurSteps.PlaybackStarts;
            Observer = this;
            yield return Barrier("fog-" + quiet.actor);
            if (Hosting)
            {
                quiet.hostSeen = Seen(host);
                quiet.guestSeen = Seen(client);
                Require(quiet.hostSeen && !quiet.guestSeen && host.TreeStanding && host.TreeWhiteReady,
                    "Expected isolated sight of host");
                actor.enabled = true;
            }
            report.phase = "fog approach and hold";
            float until = Time.realtimeSinceStartup + 20;
            while (true)
            {
                yield return rendered;
                quiet.sends = actor.AudioSendCount;
                quiet.plays = DinosaurSteps.PlaybackStarts - before;
                quiet.end = NetworkTime.time;
                quiet.endZ = Feet.z;
                CheckTrial();
                Require(Time.realtimeSinceStartup < until, $"Fog timeout at {Feet} mode={actor.SampleMovementMode}");
                Require(quiet.plays == 0 && quiet.sends == 0 && quiet.receipts == 0, "Fog was audible");
                if (Hosting && actor.SampleMovementMode == "FogApproach")
                {
                    Require(actor.TreeGoal.HasValue && !actor.CoverTrunk &&
                        Mathf.Abs(actor.TreeGoal.Value.z - 104) < .05f && !Seen(client), "Unexpected fog goal");
                    quiet.approachFrames++;
                }
                if (actor.FogHiding)
                {
                    if (!quiet.fogHiding)
                    {
                        quiet.hideStart = actor.AudioHideStart;
                        quiet.observedHide = NetworkTime.time;
                        quiet.fogHiding = true;
                    }
                    Require(quiet.hideStart == actor.AudioHideStart && Mathf.Abs(Feet.z - 104) < .15f,
                        "Fog hold restarted or moved");
                }
                // Replicated flags can arrive ahead of the guest's buffered clock.
                // Keep checking for silence until its timeline covers the full host interval.
                else if (quiet.fogHiding && (Hosting || quiet.end >= quiet.hideStart + quiet.hideDuration))
                    break;
            }
            Require(quiet.end >= quiet.hideStart + quiet.hideDuration &&
                (!Hosting || quiet.approachFrames > 0), "Incomplete fog approach or hold");
            yield return Barrier("held");
            Require(fault == null, fault);
            Observer = null;
            uint prior = actor.netId;
            if (Hosting) NetworkServer.Destroy(actor.gameObject);
            yield return Until("fog despawn", () => !actor && !NetworkClient.spawned.ContainsKey(prior));
            report.despawned = true;
            yield return Barrier("removed");
            quiet = null;
        }
        private IEnumerator Transition()
        {
            // The guest signals only a live voice. No step, sequence or audio
            // is injected. A natural clip end cannot satisfy the hook proof.
            report.phase = "same Rex live entry";
            float deadline = Time.realtimeSinceStartup + 15;
            while (true)
            {
                yield return rendered;
                CheckTrial();
                Require(Time.realtimeSinceStartup < deadline, "No common active Rex contact");
                if (lastPlayed == 0 || DinosaurSteps.ActiveCount(report.actor) == 0) continue;
                string live = Marker("live-" + lastPlayed, "client");
                if (!Hosting) File.WriteAllText(live, report.run);
                else
                {
                    if (!File.Exists(live)) continue;
                    actor.Animal.StageStepRest();
                    report.rested = actor.Animal.State == Wildlife.Activity.Rest;
                    Require(report.rested, "Rest staging failed");
                }
                break;
            }
            report.phase = "replicated Rex mute";
            deadline = Time.realtimeSinceStartup + 5;
            while (muted == null || Time.realtimeSinceStartupAsDouble - muted.realtime < .5)
            {
                yield return rendered;
                CheckTrial();
                Require(Time.realtimeSinceStartup < deadline, "No replicated mute");
                if (muted == null) continue;
                Require(actor.AudioEpoch == muted.current && DinosaurSteps.ActiveCount(report.actor) == 0 &&
                    DinosaurSteps.PlaybackStarts - startCount == muted.starts &&
                    (!Hosting || (actor.Animal.State == Wildlife.Activity.Rest && actor.AudioSendCount == muted.sequence)),
                    "Unexpected activity during staged rest");
                report.quietFrames++;
            }
            yield return Barrier("silent-" + report.actor);
            CheckTrial();
            if (Hosting) actor.Animal.StageRoam(report.goal, 1, true);
            yield return Until("same Rex resumed", () => resumed != null || fault != null, 5);
            CheckTrial();
            report.resumed = true;
        }

        private IEnumerator Positive()
        {
            yield return Bind("TRex");
            report.actor = actor.netId;
            report.species = "TRex";
            report.start = Feet;
            Require(report.actor != report.silence[0].actor, "Reused animal ID");
            if (Hosting)
            {
                Require(!Seen(host) && !Seen(client), "Rex has initial crew sight");
                report.goal = Ground(110);
                actor.Animal.StageRoam(report.goal, 1, true);
                report.stagedGoal = actor.Animal.State == Wildlife.Activity.Roam;
                Require(report.stagedGoal, "Roam staging unavailable");
            }
            if (!Hosting || report.transition)
            {
                listener = (Hosting ? host : client).GetComponentsInChildren<AudioListener>().Single(l => l.isActiveAndEnabled);
                Require(!AudioListener.pause, "Paused local listener");
            }
            int before = DinosaurSteps.PlaybackStarts;
            startCount = before;
            Observer = this;
            yield return Barrier("rex-" + report.actor);
            if (Hosting) actor.enabled = true;
            if (report.transition) yield return Transition();
            report.phase = "ordinary travel";
            float until = Time.realtimeSinceStartup + 15;
            string heard = Marker("heard", "client");
            while (true)
            {
                yield return rendered;
                CheckTrial();
                report.finish = Feet;
                report.plays = DinosaurSteps.PlaybackStarts - before;
                report.sends = actor.AudioSendCount;
                Require(Time.realtimeSinceStartup < until,
                    $"Travel timeout position={Feet} mode={actor.SampleMovementMode} sends={report.sends} received={report.received} plays={report.plays}");
                if (report.transition && lastPlayed <= muted.sequence) continue;
                if (Hosting)
                {
                    if (report.sends >= 2 && File.Exists(heard)) break;
                }
                else if (report.plays >= 2 && report.finish.z > report.start.z)
                {
                    File.WriteAllText(heard, report.run);
                    break;
                }
            }
            Require(DinosaurSteps.ActiveCount(report.actor) > 0,
                "No active voice to test at the despawn barrier");
            if (report.transition)
                Require(delay && delay.isActiveAndEnabled && Transport.active == delay &&
                    delay.latency == report.latencyMs, "Latency wrapper lost");
            double tailStart = Time.realtimeSinceStartupAsDouble;
            // Stop the trial only after the guest observed live starts. Keep
            // recording through despawn so the final delivery is accounted for.
            if (Hosting)
            {
                Require(report.finish.z > report.start.z && report.sends == report.events.Count,
                    "Missing advancing host travel or incomplete sends");
                NetworkServer.Destroy(actor.gameObject);
            }
            yield return Until("rex despawn", () => !actor && !NetworkClient.spawned.ContainsKey(report.actor));
            double elapsed = Time.realtimeSinceStartupAsDouble - tailStart;
            Require(DinosaurSteps.ActiveCount(report.actor) == 0,
                "An active contact outlived its despawned owner");
            Debug.Log($"DinoStep despawn owner={report.actor} active=0 elapsed={elapsed:F4}");
            Observer = null;
            report.plays = DinosaurSteps.PlaybackStarts - before;
            report.ended = NetworkTime.time;
            Require(fault == null, fault);
            yield return Barrier("complete");
        }

        private IEnumerator Run()
        {
            yield return null;
            manager = FindAnyObjectByType<PrototypeSessionManager>();
            Require(manager && manager.mode == NetworkManagerMode.Offline && manager.transport is PortTransport,
                "Expected offline session with port transport");
            ((PortTransport)manager.transport).Port = 17985;
            if (report.transition)
            {
                // LatencySimulation.Awake validates wrap, so configure it while
                // inactive. The manager singleton has already assigned active.
                Require(!(manager.transport is LatencySimulation), "Already simulating delay");
                var go = new GameObject("Local step latency");
                go.SetActive(false);
                delay = go.AddComponent<LatencySimulation>();
                delay.wrap = manager.transport;
                report.latencyMs = 60;
                delay.latency = report.latencyMs;
                delay.jitter = delay.unreliableLoss = delay.unreliableScramble = 0;
                go.SetActive(true);
                manager.transport = delay;
                Transport.active = delay;
            }
            if (Hosting) manager.StartHost();
            else { manager.networkAddress = "127.0.0.1"; manager.StartClient(); }
            yield return Until("owner", () => NetworkClient.localPlayer && RunState, 35);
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
                    NetworkServer.Destroy(target.gameObject);
            }
            yield return Until("deployed", () => RunState.IsNightActive && !host.InShip && !client.InShip &&
                !NetworkClient.spawned.Values.Any(id => id && id.GetComponent<PrototypeHuntTarget>()));
            yield return Barrier("isolated");
            report.started = NetworkTime.time;
            yield return Fog();
            yield return Positive();
        }
    }
}
#endif
