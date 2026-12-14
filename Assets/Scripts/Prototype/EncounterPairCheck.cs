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
    // See Tools/Multiplayer/encounter_pair.py. Files synchronize assertions only.
    // The active animal always uses normal sight, pursuit and damage.
    [DefaultExecutionOrder(1000)]
    public sealed class EncounterPairCheck : MonoBehaviour
    {
        [Serializable]
        private sealed class Report
        {
            public string run, role, phase, error;
            public uint host, client, turnAnimal, missAnimal;
            public bool passed, turnSight, missSight;
            public int warnings, downs, deadFrame, cameraFrame;
            public double turnWarning, turnClear, missWarning, missClear, downAt;
            public float initialHp, turnHp, finalHp, turnDegrees;
            public List<string> checks = new List<string>();
        }

        private readonly Report report = new Report();
        private string folder, cameraError;
        private PrototypeSessionManager manager;
        private PrototypePlayer host, client;
        private PrototypeRun RunState => manager.Run;
        private bool Hosting => report.role == "host";
        private string FileAt(string name) => Path.Combine(folder, name);


        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Launch()
        {
            var args = Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || !args.Contains("-csdev") || !args.Contains("-cs-encounter-check")) return;
            string Value(string flag)
            {
                int i = Array.IndexOf(args, flag);
                return i >= 0 && i + 1 < args.Length ? args[i+1] : "";
            }
            string role = Value("-cs-encounter-role"), path = Value("-cs-encounter-dir"), run = Value("-cs-encounter-run");
            if (Application.isBatchMode || (role != "host" && role != "client") ||
                !Guid.TryParseExact(run, "N", out _) || !Path.IsPathRooted(path) || !Directory.Exists(path) ||
                !File.Exists(Path.Combine(path, run + ".start")) || File.Exists(Path.Combine(path, role + ".json")))
            {
                Debug.LogError("Invalid encounter check arguments or stale evidence");
                Application.Quit(2);
                return;
            }
            Application.runInBackground = true;
            var check = new GameObject("Paired encounter check").AddComponent<EncounterPairCheck>();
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
                    Require(cameraError == null, cameraError);
                    if (!stack.Peek().MoveNext()) { stack.Pop(); continue; }
                    wait = stack.Peek().Current;
                    if (wait is IEnumerator nested) { stack.Push(nested); continue; }
                }
                catch (Exception error)
                {
                    report.error = error.ToString();
                    Debug.LogError($"Encounter {report.role} failed at {report.phase}: {error}");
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

        private PrototypeHuntTarget animal;
        private bool tracking, previousThreat, wasAlive = true;
        private float yaw, cancelled;
        private static readonly Vector3 Site = new Vector3(-5.5f, 0, 1);

        // Mirror input follows the ordinary owner path. The host never assigns victim yaw.
        private void Update()
        {
            if (tracking && !Hosting && client && client.IsAlive) client.EncounterLook(yaw);
        }

        private void LateUpdate()
        {
            if (!tracking || cameraError != null) return;
            try { Observe(); }
            catch (Exception error) { cameraError = error.ToString(); }
        }

        private void Observe()
        {
            Require(host && client && host.IsAlive && !host.RearThreat && RunState.IsNightActive &&
                !client.IsSpectator && host.PodRoster.Count == 2, "Lost pair, changed survivor or ended night");
            double now = NetworkTime.time;
            bool warning = client.RearThreat;
            if (warning && !previousThreat)
            {
                report.warnings++;
                Require(report.warnings <= 2 && client.RescueHp == report.initialHp, "Unexpected warning/damage");
                if (Hosting)
                {
                    Require(client.EncounterStanding && Vector3.Angle(client.LookDirection, Vector3.forward) < 1 &&
                        ClearSight(), "Warning not behind visible standing victim");
                    Require(animal.Animal != null && !animal.Animal.NeedsAttention, "Animal needs or flight interfered");
                }
                if (report.warnings == 1)
                {
                    report.turnWarning = now;
                    if (!Hosting) yaw = 180;
                }
                else report.missWarning = now;
                Debug.Log($"Encounter {report.role} warning={report.warnings} t={now:F6} frame={Time.frameCount}");
            }
            if (!warning && previousThreat)
            {
                if (report.warnings == 1)
                {
                    report.turnClear = now;
                    cancelled = Time.time;
                    report.turnDegrees = Vector3.Angle(Vector3.forward,
                        Hosting ? client.LookDirection : client.EncounterCameraForward);
                    Require(report.turnDegrees >= 100 && client.IsAlive, "Cleared without successful turn");
                    if (Hosting) Require(now < report.turnWarning + 1.2, "Turn did not cancel before expiry");
                }
                else
                {
                    report.missClear = now;
                    if (Hosting) Require(now >= report.missWarning + 1.2, "Missed warning expired early");
                }
            }
            // PrototypeSight requires a living target. Sample the visible wind-up,
            // leaving the actual contact check to the production encounter.
            if (Hosting && report.missWarning > 0 && client.IsAlive)
                Require(ClearSight() && Vector3.Angle(client.LookDirection, Vector3.forward) < 1,
                    "Victim turned or lost sight before contact");
            previousThreat = warning;

            if (wasAlive && !client.IsAlive)
            {
                report.downs++;
                report.downAt = now;
                report.deadFrame = Time.frameCount;
                Require(report.warnings == 2 && report.missClear > 0 && client.RecoverableBody,
                    "Death without missed warning");
                if (Hosting)
                {
                    Require(now >= report.missClear + .57, "Early lethal contact");
                }
                else
                {
                    Require(client.SpectatingCrew && client.PodTarget == host && client.PodCameraMatches(host),
                        "Missing host camera on first dead frame");
                    report.cameraFrame = Time.frameCount;
                }
            }
            wasAlive = client.IsAlive;
            Require(report.downs <= 1 && (report.downs == 0 ? client.RescueHp == report.initialHp : !client.IsAlive),
                "Unexpected damage or reactivation");
        }

        private bool ClearSight()
        {
            // LargeTarget.prefab sightRange and halfFieldOfView, same sensor height as HasSight.
            return animal && animal.isActiveAndEnabled && !animal.IsDead &&
                Vector3.Distance(animal.transform.position, client.transform.position) <= 2.65f &&
                PrototypeSight.CanSee(animal.transform, animal.transform.position + Vector3.up * animal.SightHeight,
                    client, 22, 80);
        }

        private static Vector3 Ground(Vector3 point)
        {
            Require(Physics.Raycast(point + Vector3.up * 6, Vector3.down, out var hit, 7, ~0,
                QueryTriggerInteraction.Ignore) && hit.normal.y > .99f && Mathf.Abs(hit.point.y) < .3f,
                "Expected flat staging ground at " + point);
            return hit.point;
        }

        private void Spawn()
        {
            // The same prefab used by the manager's registered large hunt target.
            GameObject prefab = manager.spawnPrefabs.Single(p => p && p.TryGetComponent<PrototypeCarcass>(out var c)
                && c.SpeciesKey == "Iguanodon");
            var instance = Instantiate(prefab, Ground(Site) + Vector3.up * .1f, Quaternion.identity);
            animal = instance.GetComponent<PrototypeHuntTarget>();
            animal.enabled = false; // Only while the remote peer confirms the spawn.
            NetworkServer.Spawn(instance);
            Require(animal.Animal != null && !PrototypeGrass.CanAmbush(instance.GetComponent<PrototypeCarcass>()),
                "Missing brain or staging site has grass");
            animal.Animal.ProbeNeeds(.2f, .2f);
            Physics.SyncTransforms();
        }

        private IEnumerator Trial(bool turn)
        {
            string step = turn ? "turn" : "miss";
            if (Hosting) Spawn();
            else
            {
                yield return Until(step + " registered actor", () =>
                {
                    foreach (var identity in NetworkClient.spawned.Values)
                        if (identity && identity.netId != report.turnAnimal &&
                            identity.TryGetComponent<PrototypeHuntTarget>(out var target) &&
                            target.GetComponent<PrototypeCarcass>().SpeciesKey == "Iguanodon")
                        { animal = target; return true; }
                    return false;
                });
            }
            if (turn) report.turnAnimal = animal.netId;
            else report.missAnimal = animal.netId;
            yield return Barrier(step + "-actor-" + animal.netId);
            if (Hosting)
            {
                yield return Until(step + " standing forward", () => client.EncounterStanding &&
                    Vector3.Angle(client.LookDirection, Vector3.forward) < 1);
                Vector3 offset = client.transform.position - animal.transform.position;
                Require(Mathf.Abs(offset.z - 2.4f) < .05f && Mathf.Abs(offset.x) < .05f &&
                    !animal.Animal.NeedsAttention, "Wrong staging geometry or active needs");
                animal.enabled = true;
                Require(ClearSight(), "No normal sight at activation");
                if (turn) report.turnSight = true; else report.missSight = true;
                Debug.Log($"Encounter {step} actor={animal.netId} position={animal.transform.position:F3} " +
                    $"victim={client.transform.position:F3} distance={offset.magnitude:F4} facing={client.LookDirection}");
            }
            if (turn)
            {
                yield return Until("warning cleared by turn", () => report.turnClear > 0);
                report.turnHp = client.RescueHp;
                Require(report.turnHp == report.initialHp && report.downs == 0, "Turn damaged client");
                if (Hosting)
                {
                    // Only move away after cancellation was observed. Keep normal AI running
                    // throughout the cooldown, then retire it before the independent miss.
                    var motor = animal.GetComponent<CharacterController>();
                    motor.enabled = false;
                    animal.transform.SetPositionAndRotation(Ground(Site - Vector3.forward * 5) +
                        Vector3.up * .1f, Quaternion.LookRotation(Vector3.left));
                    Physics.SyncTransforms();
                    motor.enabled = true;
                }
            }
            else
            {
                yield return Until("single lethal transition", () => report.downs == 1);
                report.finalHp = client.RescueHp;
                Require(report.finalHp == 0 && !client.RearThreat, "Lethal state missing");
            }
            yield return Checkpoint(step);
        }

        private IEnumerator Barrier(string step)
        {
            File.WriteAllText(Marker(step, report.role), report.role);
            yield return Until(step + " peer", () => File.Exists(Marker(step, Hosting ? "client" : "host")), 35);
        }

        private IEnumerator Checkpoint(string step)
        {
            report.checks.Add(step);
            yield return Barrier("checked-" + step);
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
            yield return Barrier("isolated");
            if (Hosting)
                client.RescuePlace(Ground(Site + Vector3.forward * 2.4f) + Vector3.up * .25f);
            yield return Until("stage", () => Vector3.Distance(client.transform.position,
                Site + Vector3.forward * 2.4f) < .35f && client.ExposedOnFoot && !client.RearThreat);
            report.initialHp = client.RescueHp;
            tracking = true;
            yield return Checkpoint("ready");
            yield return Trial(true);
            if (Hosting)
            {
                yield return Until("cooldown", () => Time.time >= cancelled + 6 &&
                    NetworkTime.time >= report.turnClear + 6);
                NetworkServer.Destroy(animal.gameObject);
            }
            yield return Until("first retired", () => !NetworkClient.spawned.ContainsKey(report.turnAnimal));
            Require(report.warnings == 1 && report.downs == 0 && client.RescueHp == report.initialHp,
                "Turn failed to protect client");
            yaw = 0;
            yield return Checkpoint("rearmed");
            yield return Trial(false);
            yield return new WaitForSecondsRealtime(2);
            Require(report.warnings == 2 && report.downs == 1 && client.RecoverableBody &&
                host.IsAlive && (Hosting || (client.SpectatingCrew && client.PodTarget == host &&
                client.PodCameraMatches(host))), "Unexpected post-grab state");
            tracking = false;
            yield return Checkpoint("spectating");
        }
    }

    public sealed partial class PrototypePlayer
    {
        internal Vector3 EncounterCameraForward => _camera.transform.forward;
        internal bool EncounterStanding => ExposedOnFoot && !low && grassZones == 0 &&
            _controller.enabled && _controller.isGrounded;
        internal void EncounterLook(float degrees)
        {
            _yaw = degrees;
            _pitch = 0;
            PodInput(Vector2.zero, degrees, 0, false);
        }
    }
}
#endif
