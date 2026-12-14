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
    // Only the guest walks. The optional driver trial replaces the jump with a
    // parked cab round trip. Both modes use private, slotless loopback sessions.
    [DefaultExecutionOrder(1000)]
    public sealed class GuestStepCheck : MonoBehaviour
    {
        [Serializable]
        private sealed class Report
        {
            public string run, role, phase, error;
            public string scope, endpoint;
            public bool driver, slotless;
            public uint truck;
            public List<Checkpoint> points = new List<Checkpoint>();
            public List<EntryProbe> entryRays = new List<EntryProbe>();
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
        private string root;
        private CampaignLoopback loop;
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
            check.report.driver = args.Contains("-cs-guest-step-driver");
            check.StartCoroutine(check.Guard());
        }

        private void Isolation(bool inspect)
        {
            Require(manager && manager == NetworkManager.singleton && manager.SaveCheckClosed &&
                manager.SaveCheckPinned(root) && loop && loop.Port == 17985 &&
                manager.transport == loop && Transport.active == loop, "Guest step isolation lost");
            if (!inspect) return;
            Require((File.GetAttributes(root) & FileAttributes.ReparsePoint) == 0 &&
                !Directory.EnumerateFileSystemEntries(root).Any(), "Unexpected save scope contents");
            if (!string.IsNullOrEmpty(report.endpoint))
                Require(loop.VerifyEndpoint(Hosting) == report.endpoint, "Guest step socket changed");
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
                    if (root != null) Isolation(false);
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
            // Keep the listening socket alive until the guest has checked its
            // endpoint and written the report, including in ordinary jump mode.
            if (Hosting && report.error == null)
            {
                float until = Time.realtimeSinceStartup + 15;
                while (!File.Exists(FileAt("client.json")) && Time.realtimeSinceStartup < until)
                    yield return null;
                if (!File.Exists(FileAt("client.json"))) report.error = "No final client report";
            }
            report.passed = report.error == null;
            try
            {
                if (report.passed)
                {
                    Isolation(true);
                    report.slotless = true;
                }
                File.WriteAllText(FileAt(report.role + ".json"), JsonUtility.ToJson(report, true));
            }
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
                if (local.isLocalPlayer && !aiming)
                    local.StepInput(driving ? (returning ? Vector2.down : Vector2.up) : Vector2.zero, "walk");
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
                if (report.driver) Require(audioSteps.Played == previousCount, "Step during " + phase);
                Sample(phase, floor, surface);
                Require(floor && !client.Jumping && (!Hosting || motor.isGrounded) &&
                    Vector3.Distance(origin, Feet) < .05f, "Not stationary on forest during " + phase);
            } while (Time.time - start < .75f);
            if (phase == "idle") report.idleSeconds = Time.time - start;
            else report.stopSeconds = Time.time - start;
            report.checks.Add(phase);
        }

        [Serializable]
        private sealed class Checkpoint
        {
            public string phase, support;
            public int frame, played, listeners;
            public uint vehicle;
            public float x, z, ray, viewError;
            public bool driven;
        }

        private PrototypeTruck truck;
        private bool aiming, returning;
        private AudioListener ear;
        private Camera view;
        private PrototypePlayer Local => Hosting ? host : client;

        // Use the real north terrain on both peers. Only the host positions the
        // existing truck. The driver walks to it and must exit without a snap RPC.
        private void Park()
        {
            var destination = StartPoint + Vector3.forward * 5;
            Require(Physics.Raycast(destination + Vector3.up * 8, Vector3.down, out var ground,
                16, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                ground.collider.name == Forest && ground.normal.y > .707107f, "Unmapped exit lane");
            var body = truck.Body;
            var offset = truck.transform.InverseTransformPoint(truck.ExitPoint.position);
            body.interpolation = RigidbodyInterpolation.None;
            body.isKinematic = true;
            body.transform.SetPositionAndRotation(ground.point - new Vector3(offset.x,0,offset.z) +
                Vector3.up * 5, Quaternion.identity);
            Physics.SyncTransforms();
            float bottom = truck.GetComponentsInChildren<Collider>().Where(c => c.enabled &&
                !c.isTrigger && c.attachedRigidbody == body).Min(c => c.bounds.min.y);
            body.transform.position += Vector3.up * (ground.point.y - bottom);
            Physics.SyncTransforms();
            Require(!truck.IsDriven && truck.TryDriverExit(out var exit) &&
                Vector3.Distance(exit,ground.point) < .2f, "Obstructed driver exit on north lane");
        }

        private IEnumerator Sync(string phase)
        {
            Isolation(true);
            File.WriteAllText(Marker(phase, report.role), report.run);
            string other = Marker(phase, Hosting ? "client" : "host");
            yield return Until(phase, () => File.Exists(other), 30);
        }

        private void Point(string phase, bool cab = false, float ray = 0)
        {
            string support = "";
            int listeners = FindObjectsByType<AudioListener>(FindObjectsSortMode.None)
                .Count(a => a.isActiveAndEnabled);
            Require(view && Camera.main == view && view.isActiveAndEnabled && ear && ear.isActiveAndEnabled &&
                ear.transform == view.transform && listeners == 1 && Local.isLocalPlayer &&
                Local.isOwned && Local.StepAudio == audioSteps && (Hosting ? client : host).StepAudio == null &&
                host.netId == report.host && client.netId == report.client && truck.netId == report.truck &&
                RunState.IsNightActive && host.IsAlive && client.IsAlive && host.DriverId == 0 &&
                client.DriverId == (cab ? report.truck : 0u) && truck.IsDriven == cab &&
                client.DriverHasViewTruck == cab && motor.enabled == (Hosting && !cab) &&
                audioSteps.Played == previousCount, "Owner, vehicle or step changed at " + phase);
            if (!cab) Require(client.ExposedOnFoot && !client.Jumping && Supported(out support) &&
                (!Hosting || motor.isGrounded), "No stable north support at " + phase);
            float error = Vector3.Distance(view.transform.position, !Hosting && cab ?
                truck.DriverViewPosition : Local.ViewPosition);
            Require(error < .02f, "View mismatch at " + phase);
            report.points.Add(new Checkpoint { phase=phase, support=support, frame=Time.frameCount,
                played=previousCount, listeners=listeners, vehicle=client.DriverId, driven=truck.IsDriven,
                x=Feet.x, z=Feet.z, ray=ray, viewError=error });
        }

        private IEnumerator Leg(string phase, int direction)
        {
            float start = Feet.z, sent = -1, deadline = Time.realtimeSinceStartup + 10;
            previousZ = windowZ = start;
            windowTime = Time.time;
            returning = direction < 0;
            driving = !Hosting;
            report.phase = phase;
            string stop = Marker(phase + "-stop", "client");
            do
            {
                yield return frame;
                float distance = (Feet.z - start) * direction;
                Require(Time.realtimeSinceStartup < deadline && distance < 6.5f &&
                    Mathf.Abs(Feet.x - StartPoint.x) < .3f && !client.Jumping &&
                    Supported(out _) && (!Hosting || motor.isGrounded),
                    $"Lost support or lane during {phase} at {Feet:F3}");
                Sample(phase, true, Forest);
                if (!Hosting && driving && distance >= 5)
                {
                    driving = false;
                    client.StepInput(Vector2.zero, "walk");
                    File.WriteAllText(stop, report.run);
                }
                if (sent < 0 && File.Exists(stop) && distance >= 4.9f) sent = Time.time;
            } while (sent < 0 || Time.time - sent < .6f);
            if (!Hosting)
            {
                var contacts = report.contacts.Where(c => c.phase == phase).ToArray();
                Require(contacts.Length >= 2 && contacts.Any(c => c.playing) &&
                    contacts.All(c => c.clip.StartsWith("leaves_walk_", StringComparison.Ordinal)),
                    $"Insufficient walking starts during {phase}: {contacts.Length}");
            }
            Point(phase);
        }

        [Serializable]
        private sealed class EntryProbe
        {
            public string aim, firstHit;
            public int frame;
            public uint hitTruck;
            public Vector3 feet, eye, pivot, bodyPosition, target, hitPoint, chassisMin, chassisMax;
            public float targetDistance, hitDistance, chassisDistance;
        }

        // Compare the former low aim and collider center from the same settled
        // pose. Only the normal 4 m first non-self hit can authorize the attempt.
        // The direct box test measures geometry even behind another obstruction.
        private EntryProbe ProbeEntry(string label, Vector3 target, BoxCollider chassis)
        {
            Vector3 eye = client.ViewPosition;
            Vector3 direction = (target - eye).normalized;
            bool found = client.InteractionRay(eye, direction, out var hit, 4f, ~0,
                QueryTriggerInteraction.Ignore);
            var vehicle = found ? hit.collider.GetComponentInParent<PrototypeTruck>() : null;
            var probe = new EntryProbe {
                aim=label, frame=Time.frameCount, feet=Feet, eye=eye, pivot=truck.transform.position,
                bodyPosition=truck.Body.position, target=target, targetDistance=Vector3.Distance(eye,target),
                chassisMin=chassis.bounds.min, chassisMax=chassis.bounds.max,
                firstHit=found ? hit.collider.name : "none", hitTruck=vehicle ? vehicle.netId : 0u,
                hitPoint=found ? hit.point : Vector3.zero, hitDistance=found ? hit.distance : -1f,
                chassisDistance=chassis.Raycast(new Ray(eye,direction), out var boxHit, 10f)
                    ? boxHit.distance : -1f
            };
            report.entryRays.Add(probe);
            Debug.Log($"GuestStep {report.role} entry " + JsonUtility.ToJson(probe));
            return probe;
        }

        private IEnumerator DriverTrial(PrototypePlayer local)
        {
            view = Camera.main;
            ear = local.GetComponentInChildren<AudioListener>();
            Require(view && ear && ear.transform == view.transform && report.truck != 0, "No local view or truck");
            yield return Quiet("idle");
            Point("idle");
            yield return Sync("north");
            yield return Leg("approach", 1);
            yield return Quiet("parked");
            var chassis = truck.GetComponentsInChildren<BoxCollider>().Single(c =>
                c.name == "Chassis" && c.enabled && !c.isTrigger && c.attachedRigidbody == truck.Body);
            ProbeEntry("low", truck.transform.position + Vector3.up * .55f, chassis);
            var entry = ProbeEntry("center", chassis.transform.TransformPoint(chassis.center), chassis);
            Require(entry.hitTruck == report.truck && entry.hitDistance > 0 && entry.hitDistance <= 4f,
                $"Entry at {Feet:F3}: first={entry.firstHit} distance={entry.hitDistance:F4} " +
                $"truck={entry.hitTruck} chassis={entry.chassisDistance:F4} target={entry.targetDistance:F4}");
            Vector3 aim = entry.target - entry.eye;
            Point("parked", false, entry.hitDistance);
            yield return Sync("enter");
            if (!Hosting)
            {
                aiming = true;
                var angles = Quaternion.LookRotation(aim).eulerAngles;
                client.PodInput(Vector2.zero, angles.y, Mathf.DeltaAngle(0,angles.x), false);
                client.PodAction(0);
            }
            yield return Until("cab", () => truck.IsDriven && client.DriverId == report.truck &&
                !motor.enabled && Vector3.Distance(Feet, truck.Seat.position) < .15f);
            aiming = false;
            yield return new WaitForSecondsRealtime(.35f);
            yield return frame;
            Point("cab", true);
            yield return Sync("exit");
            if (!Hosting) client.PodAction(0);
            yield return Until("exit", () => !truck.IsDriven && client.DriverId == 0 &&
                client.ExposedOnFoot && Supported(out _) && (!Hosting || motor.isGrounded) &&
                Mathf.Abs(Feet.x - StartPoint.x) < .03f && Mathf.Abs(Feet.z - (StartPoint.z + 5)) < .05f);
            yield return Quiet("exited");
            Point("exited");
            yield return Sync("return");
            yield return Leg("return", -1);
            yield return Quiet("stop");
            Point("stop");
            yield return Sync("done");
        }

        private IEnumerator Run()
        {
            yield return null;
            manager = FindAnyObjectByType<PrototypeSessionManager>();
            Require(manager && manager == NetworkManager.singleton && manager.LobbyReady &&
                manager.mode == NetworkManagerMode.Offline && manager.SaveCheckClosed, "Expected slotless lobby");
            root = manager.CreateSaveCheckRoot();
            report.scope = Path.GetFileName(root);
            loop = gameObject.AddComponent<CampaignLoopback>();
            manager.transport = Transport.active = loop;
            Isolation(true);
            yield return null;
            if (Hosting) { NetworkServer.listen = true; manager.StartHost(); }
            else { manager.networkAddress = "127.0.0.1"; manager.StartClient(); }
            yield return Until("owner", () => NetworkClient.ready && NetworkClient.localPlayer && RunState, 35);
            report.endpoint = loop.VerifyEndpoint(Hosting);
            Isolation(true);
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
            if (report.driver)
            {
                truck = FindObjectsByType<PrototypeTruck>(FindObjectsSortMode.None).Single();
                report.truck = truck.netId;
                if (Hosting) Park();
            }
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
            if (report.driver)
            {
                yield return DriverTrial(local);
                yield break;
            }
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
