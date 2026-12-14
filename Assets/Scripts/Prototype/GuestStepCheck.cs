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
    // See Tools/Multiplayer/guest_step.py. Files synchronize assertions only.
    // Only the guest walks and jumps. Audio is observed after LateUpdate.
    [DefaultExecutionOrder(1000)]
    public sealed class GuestStepCheck : MonoBehaviour
    {
        [Serializable]
        private sealed class Report
        {
            public string run, role, phase, error;
            public uint host, client;
            public bool passed, motorEnabled, remoteSilent;
            public int jumpingFrames, idlePlays, airPlays, stopPlays, hostPlays, airFrames, unsupportedFrames;
            public float startZ, takeoffZ, landZ, endZ, peakHeight, idleSeconds, stopSeconds;
            public double requestedAt, airborneAt, landedAt, stoppedAt;
            public List<Contact> contacts = new List<Contact>();
            public List<string> checks = new List<string>();
        }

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
            if (!Debug.isDebugBuild || !args.Contains("-csdev") || !args.Contains("-cs-guest-step-check")) return;
            string Value(string flag)
            {
                int i = Array.IndexOf(args, flag);
                return i >= 0 && i + 1 < args.Length ? args[i+1] : "";
            }
            string role = Value("-cs-guest-step-role"), path = Value("-cs-guest-step-dir"), run = Value("-cs-guest-step-run");
            if (Application.isBatchMode || (role != "host" && role != "client") ||
                !Guid.TryParseExact(run, "N", out _) || !Path.IsPathRooted(path) || !Directory.Exists(path) ||
                !File.Exists(Path.Combine(path, run + ".start")) || File.Exists(Path.Combine(path, role + ".json")))
            {
                Debug.LogError("Invalid guest-step check arguments or stale evidence");
                Application.Quit(2);
                return;
            }
            Application.runInBackground = true;
            var check = new GameObject("Paired guest-step check").AddComponent<GuestStepCheck>();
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
                    Debug.LogError($"GuestStep {report.role} failed at {report.phase}: {error}");
                    break;
                }
                yield return wait;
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

        [Serializable]
        private sealed class Contact
        {
            public string phase, clip, support;
            public double time;
            public float z, frameSeconds, frameSpeed, windowSpeed, windowSeconds;
            public bool playing;
        }

        private readonly WaitForEndOfFrame frame = new WaitForEndOfFrame();
        private static readonly Vector3 StartPoint = new Vector3(-105, 1, 96);
        private const string Forest = "North shaped forest terrain";
        private CharacterController motor;
        private LocalFootsteps audioSteps;
        private bool driving;
        private int previousCount;
        private float windowTime, windowZ, previousZ;
        private Vector3 Feet => client.transform.position;

        // Keep normal input polling from overwriting the guest command between frames.
        private void Update()
        {
            if (motor && client && host)
            {
                var local = Hosting ? host : client;
                if (local.isLocalPlayer) local.StepInput(driving ? Vector2.up : Vector2.zero, "walk");
            }
        }

        private bool Supported(out string surface)
        {
            bool hitFloor = client.InteractionRay(Feet + Vector3.up * .32f, Vector3.down,
                out var hit, .56f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            surface = hitFloor ? hit.collider.name : "none";
            return hitFloor && hit.normal.y > .55f && surface == Forest;
        }

        private void Sample(string phase, bool supported, string surface)
        {
            Require(host && client && host.IsAlive && client.ExposedOnFoot && RunState.IsNightActive &&
                host.netId == report.host && client.netId == report.client && motor.enabled == Hosting &&
                host.PodRoster.Count == 2 && client.isLocalPlayer == !Hosting &&
                (Hosting ? client : host).StepAudio == null, "Lost ownership, pair or controller state");
            int count = audioSteps.Played;
            int delta = count - previousCount;
            float dt = Time.time - windowTime;
            if (delta != 0)
            {
                if (Hosting) report.hostPlays += delta;
                if (phase == "idle") report.idlePlays += delta;
                if (phase == "air") report.airPlays += delta;
                if (phase == "stop") report.stopPlays += delta;
                var contact = new Contact
                {
                    phase = phase, time = NetworkTime.time, z = Feet.z, support = surface,
                    clip = audioSteps.LastStep, playing = audioSteps.Playing,
                    frameSeconds = Time.deltaTime, frameSpeed = (Feet.z - previousZ) / Mathf.Max(Time.deltaTime, .00001f),
                    windowSpeed = (Feet.z - windowZ) / Mathf.Max(dt, .00001f), windowSeconds = dt
                };
                report.contacts.Add(contact);
                Debug.Log("GuestStep contact " + JsonUtility.ToJson(contact));
                Require(!Hosting && delta == 1 && supported && !client.Jumping &&
                    phase != "idle" && phase != "air" && phase != "stop" &&
                    contact.clip != null && contact.clip.StartsWith("leaves_", StringComparison.Ordinal),
                    "Unexpected playback " + JsonUtility.ToJson(contact));
            }
            previousCount = count;
            previousZ = Feet.z;
            if (dt >= .2f)
            {
                windowTime = Time.time;
                windowZ = Feet.z;
            }
        }

        private IEnumerator Quiet(string phase)
        {
            report.phase = phase;
            var origin = Feet;
            float start = Time.time;
            do
            {
                yield return frame;
                bool floor = Supported(out string surface);
                Sample(phase, floor, surface);
                Require(floor && !client.Jumping && (!Hosting || motor.isGrounded) &&
                    Vector3.Distance(origin, Feet) < .05f, "Not stationary on forest during " + phase);
            } while (Time.time - start < .75f);
            if (phase == "idle") report.idleSeconds = Time.time - start;
            else report.stopSeconds = Time.time - start;
            report.checks.Add(phase);
        }

        private IEnumerator Run()
        {
            yield return null;
            manager = FindAnyObjectByType<PrototypeSessionManager>();
            Require(manager && manager.mode == NetworkManagerMode.Offline && manager.transport is PortTransport,
                "Expected offline session with port transport");
            ((PortTransport)manager.transport).Port = 17985;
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
            if (Hosting) client.RescuePlace(StartPoint);
            yield return Until("forest", () => Mathf.Abs(Feet.x - StartPoint.x) < .1f &&
                Mathf.Abs(Feet.z - StartPoint.z) < .1f && Supported(out _));
            yield return new WaitForSeconds(.6f);
            yield return frame;
            motor = client.GetComponent<CharacterController>();
            audioSteps = local.StepAudio;
            report.motorEnabled = motor.enabled;
            report.remoteSilent = peer.StepAudio == null;
            Require(audioSteps != null && report.remoteSilent && motor.enabled == Hosting,
                "Expected local-only source and server-only guest motor");
            Debug.Log($"GuestStep {report.role} origin={Feet:F4} motor={motor.enabled} localPlays={audioSteps.Played}");
            previousCount = audioSteps.Played;
            report.startZ = previousZ = windowZ = Feet.z;
            windowTime = Time.time;
            yield return Quiet("idle");
            File.WriteAllText(Marker("armed", report.role), report.run);
            if (!Hosting)
            {
                yield return Until("host observing", () => File.Exists(Marker("armed", "host")));
                driving = true;
            }

            float startY = Feet.y;
            windowTime = Time.time;
            float deadline = Time.realtimeSinceStartup + 15;
            float stopSent = -1;
            report.phase = "walk";
            while (true)
            {
                yield return frame;
                bool floor = Supported(out string surface);
                bool air = client.Jumping || !floor;
                Require(Time.realtimeSinceStartup < deadline && Feet.z < StartPoint.z + 17 &&
                    Mathf.Abs(Feet.x - StartPoint.x) < .3f, $"Movement timeout or drift {Feet:F3} {surface}");
                if (client.Jumping) report.jumpingFrames++;
                if (air && report.airborneAt == 0)
                {
                    report.airborneAt = NetworkTime.time;
                    report.takeoffZ = Feet.z;
                    Require(report.takeoffZ - report.startZ > 3 && (Hosting || report.requestedAt > 0),
                        "Jump without a grounded walk and guest request");
                    report.checks.Add("walk");
                }
                if (air)
                {
                    Require(report.airborneAt > 0 && report.landedAt == 0,
                        $"Unexpected loss of forest support {Feet:F3} {surface}");
                    report.airFrames++;
                    if (!floor && surface == "none") report.unsupportedFrames++;
                    report.peakHeight = Mathf.Max(report.peakHeight, Feet.y - startY);
                }
                else if (report.airborneAt > 0 && report.landedAt == 0)
                {
                    report.landedAt = NetworkTime.time;
                    report.landZ = Feet.z;
                    Require(report.jumpingFrames > 0 && report.airFrames > 1 && report.unsupportedFrames > 0 &&
                        report.peakHeight > .3f && report.landZ > report.takeoffZ && (!Hosting || motor.isGrounded),
                        "No physical moving jump and landing");
                    report.checks.Add("air");
                }

                report.phase = air ? "air" : report.landedAt > 0 ? "resumed" :
                    report.requestedAt > 0 ? "request" : Feet.z - report.startZ < 1 ? "startup" : "walk";
                Sample(report.phase, floor, surface);
                if (!Hosting && report.requestedAt == 0 && Feet.z - report.startZ >= 5)
                {
                    Require(report.contacts.Any(c => c.phase == "walk" && c.playing &&
                        c.clip.StartsWith("leaves_walk_", StringComparison.Ordinal)), "No settled leaf walk playback");
                    report.requestedAt = NetworkTime.time;
                    client.PodAction(9);
                }
                if (!Hosting && driving && report.landedAt > 0 && Feet.z - report.landZ >= 4.5f)
                {
                    Require(report.contacts.Any(c => c.phase == "resumed" && c.playing && c.z > report.landZ),
                        "No renewed grounded playback");
                    driving = false;
                    client.StepInput(Vector2.zero, "walk");
                    stopSent = Time.time;
                    File.WriteAllText(Marker("brake", "client"), report.run);
                }
                if (Hosting && report.landedAt > 0 && stopSent < 0 && File.Exists(Marker("brake", "client"))) stopSent = Time.time;
                if (stopSent >= 0 && Time.time - stopSent >= .6f) break;
            }
            report.stoppedAt = NetworkTime.time;
            report.endZ = Feet.z;
            Require(report.landedAt > 0 && report.endZ - report.landZ > 3, "Missing post-landing travel");
            report.checks.Add("resumed");
            yield return Quiet("stop");
            File.WriteAllText(Marker("done", report.role), report.run);
            yield return Until("peer finished", () => File.Exists(Marker("done", Hosting ? "client" : "host")));
        }
    }
}
#endif
