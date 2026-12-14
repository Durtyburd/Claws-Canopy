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
        [Serializable]
        private sealed class Report
        {
            public string run, role, phase, error;
            public uint host, client;
            public bool passed;
            public int cash, credit, afterCash, afterCredit;
            public int shipCash, shipCredit, paidCash, paidCredit;
            public float podHp, shipHp, paidHp;
            public List<int> deathFrames = new List<int>();
            public List<string> checks = new List<string>();
        }

        private readonly Report report = new Report();
        private string folder, cameraError;
        private PrototypeSessionManager manager;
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
            if (Application.isBatchMode || (role != "host" && role != "client") ||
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
                    Debug.LogError($"Rescue {report.role} failed at {report.phase}: {error}");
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

        private IEnumerator Checkpoint(string step)
        {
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
