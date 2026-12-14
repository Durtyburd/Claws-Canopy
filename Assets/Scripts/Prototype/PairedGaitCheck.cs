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
    // See Tools/Multiplayer/paired_gait.py. Files synchronize assertions only.
    // Initial placement only. The real host AI owns every step after release.
    [DefaultExecutionOrder(1000)]
    public sealed class PairedGaitCheck : MonoBehaviour
    {
        [Serializable]
        private sealed class Report
        {
            public string run, role, phase, error;
            public uint host, client, actor;
            public bool passed, hostSeen, guestSeen, planted, alwaysAnimate;
            public float guestZ, hostZ, guestRangeMargin, goalZ, startZ, endZ, maxStep, maxGap;
            public float maxLegDegrees, maxAdvance, longest;
            public string skin, legs;
            public double started, ended;
            public List<Sample> samples = new List<Sample>();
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
            if (!Debug.isDebugBuild || !args.Contains("-csdev") || !args.Contains("-cs-paired-gait-check")) return;
            string Value(string flag)
            {
                int i = Array.IndexOf(args, flag);
                return i >= 0 && i + 1 < args.Length ? args[i+1] : "";
            }
            string role = Value("-cs-paired-gait-role"), path = Value("-cs-paired-gait-dir"), run = Value("-cs-paired-gait-run");
            if (Application.isBatchMode || (role != "host" && role != "client") ||
                !Guid.TryParseExact(run, "N", out _) || !Path.IsPathRooted(path) || !Directory.Exists(path) ||
                !File.Exists(Path.Combine(path, run + ".start")) || File.Exists(Path.Combine(path, role + ".json")))
            {
                Debug.LogError("Invalid paired-gait check arguments or stale evidence");
                Application.Quit(2);
                return;
            }
            Application.runInBackground = true;
            var check = new GameObject("Paired gait check").AddComponent<PairedGaitCheck>();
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
                    Debug.LogError($"PairedGait {report.role} failed at {report.phase}: {error}");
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
        private sealed class Sample
        {
            public double time;
            public int frame, group;
            public float x, y, z, yaw, normalized, playback, legDegrees;
            public string clip, mode;
            public bool transition;
            public Quaternion left, right;
        }

        private readonly WaitForEndOfFrame rendered = new WaitForEndOfFrame();
        private readonly List<AnimatorClipInfo> clips = new List<AnimatorClipInfo>();
        private PrototypeHuntTarget actor;
        private Animator rig;
        private SkinnedMeshRenderer skin;
        private Transform left, right;
        private CharacterController motor;
        private static readonly int Walk = Animator.StringToHash("Base Layer.Iguanodon_Walk");
        private Vector3 Feet => actor.transform.position;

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

        private void Stage()
        {
            Vector3 start = Ground(100.5f);
            host.TreeStage(Ground(94) + Vector3.up * .12f, start + Vector3.up * 1.6f);
            host.TreeWhiteLens();
            // Tall grass 7 and the default red beam put the guest beyond visual range.
            client.RescuePlace(Ground(88) + Vector3.up * .12f);
            var prefab = manager.spawnPrefabs.Single(p => p && p.TryGetComponent<PrototypeCarcass>(out var c)
                && c.SpeciesKey == "Iguanodon");
            var instance = Instantiate(prefab, start + Vector3.up * .15f, Quaternion.LookRotation(Vector3.back));
            actor = instance.GetComponent<PrototypeHuntTarget>();
            actor.enabled = false;
            NetworkServer.Spawn(instance);
            motor = instance.GetComponent<CharacterController>();
            Physics.SyncTransforms();
            motor.Move(Vector3.down * .35f);
            actor.Animal.ProbeNeeds(.2f, .2f);
        }

        private void Bind()
        {
            rig = actor.GetComponentInChildren<Animator>(true);
            skin = actor.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .Single(s => s.name == "SuppliedIguanodonSkin" && s.enabled);
            Require(rig && rig.isInitialized && !rig.applyRootMotion && rig.HasState(0, Walk) &&
                skin.sharedMesh && skin.gameObject.activeInHierarchy, "Missing live supplied skin or walk controller");
            report.alwaysAnimate = rig.cullingMode == AnimatorCullingMode.AlwaysAnimate;
            Require(report.alwaysAnimate, "Source rig can be culled");
            var bones = skin.bones;
            var weights = skin.sharedMesh.boneWeights;
            Transform Weighted(string name)
            {
                int index = Array.FindIndex(bones, b => b && b.name == name && b.IsChildOf(rig.transform));
                Require(index >= 0 && weights.Any(w =>
                    (w.boneIndex0 == index && w.weight0 > 0) || (w.boneIndex1 == index && w.weight1 > 0) ||
                    (w.boneIndex2 == index && w.weight2 > 0) || (w.boneIndex3 == index && w.weight3 > 0)),
                    "No supplied vertices weighted to " + name);
                return bones[index];
            }
            left = Weighted("Knee_L");
            right = Weighted("Knee_R");
            report.skin = skin.name;
            report.legs = left.name + "," + right.name;
        }

        private void CheckObservers()
        {
            Require(Mathf.Abs(host.transform.position.z - 94) < .1f &&
                Mathf.Abs(client.transform.position.z - 88) < .1f &&
                Mathf.Abs(host.transform.position.x + 109) < .1f &&
                Mathf.Abs(client.transform.position.x + 109) < .1f &&
                host.ExposedOnFoot && client.ExposedOnFoot, "Observer moved");
            if (!Hosting) return;
            float margin = Vector3.Distance(Feet + Vector3.up * actor.SightHeight, client.ViewPosition) - 22 * client.Visibility;
            // XZ alone also bounds both chest and head rays from below.
            margin = Mathf.Min(margin, Feet.z - client.transform.position.z - 22 * client.Visibility);
            report.guestRangeMargin = Mathf.Min(report.guestRangeMargin, margin);
            report.guestSeen |= Seen(client);
            Require(!report.guestSeen && margin > 0 && host.TreeStanding && host.TreeWhiteReady,
                $"Guest could compete for sight or host lost stance, margin={margin:F3}");
            if (actor.TreeGoal.HasValue)
            {
                var goal = actor.TreeGoal.Value;
                report.goalZ = goal.z;
                Require(!actor.CoverTrunk && Mathf.Abs(goal.z - 104) < .05f && Mathf.Abs(goal.x + 109) < .05f,
                    "Goal differs from solo NW shelter " + goal);
            }
        }

        private IEnumerator Observe()
        {
            report.phase = "autonomous approach";
            Vector3 previous = Feet;
            float previousTime = Time.time;
            report.started = NetworkTime.time;
            int group = 0, advances = 0;
            Sample first = null, prior = null;
            bool proved = false;
            float until = Time.realtimeSinceStartup + 16;
            float next = -1;
            while (true)
            {
                yield return rendered;
                Require(Time.realtimeSinceStartup < until && actor && !actor.IsDead && actor.netId == report.actor &&
                    rig.isActiveAndEnabled && skin.enabled && !skin.forceRenderingOff &&
                    skin.gameObject.activeInHierarchy && RunState.IsNightActive, "Lost actor, rig or approach timeout");
                CheckObservers();
                var p = Feet;
                float dt = Time.time - previousTime;
                float step = Vector3.Distance(p, previous);
                report.maxStep = Mathf.Max(report.maxStep, step);
                report.maxGap = Mathf.Max(report.maxGap, dt);
                // Production stroll is 1.2 m/s with 5 mm accumulated strides.
                // Allow snapshot catch-up and 1 cm quantization, never a skipped segment.
                Require(step <= Mathf.Min(.24f, 2.4f * dt + .05f) && p.z >= previous.z - .015f &&
                    Mathf.Abs(p.x + 109) < .1f, $"Discontinuity {previous:F4} -> {p:F4} dt={dt:F4}");
                previousTime = Time.time;
                previous = p;
                var state = rig.GetCurrentAnimatorStateInfo(0);
                rig.GetCurrentAnimatorClipInfo(0, clips);
                string clip = clips.Count == 1 && clips[0].clip ? clips[0].clip.name : "blend";
                bool transition = rig.IsInTransition(0);
                bool stable = p.z >= 101.5f && p.z <= 103 && !transition &&
                    state.fullPathHash == Walk && clip == "Iguanodon_Walk" && rig.speed > 0 &&
                    Mathf.Abs(Mathf.DeltaAngle(0, actor.transform.eulerAngles.y)) < 5 &&
                    (!Hosting || (actor.SampleMovementMode == "FogApproach" && motor.isGrounded));
                if (!stable || dt > .2f) first = prior = null;
                if (Time.time >= next || (stable && prior == null) || actor.FogHiding)
                {
                    var row = new Sample
                    {
                        time = NetworkTime.time, frame = Time.frameCount,
                        x = p.x, y = p.y, z = p.z, yaw = actor.transform.eulerAngles.y,
                        clip = clip, normalized = state.normalizedTime, playback = rig.speed,
                        transition = transition, mode = Hosting ? actor.SampleMovementMode : "replica",
                        left = left.localRotation, right = right.localRotation
                    };
                    report.samples.Add(row);
                    next = Time.time + .065f;
                    if (stable)
                    {
                        if (prior == null || row.z <= prior.z || row.normalized <= prior.normalized ||
                            row.time - prior.time > .2)
                        {
                            first = row;
                            group++;
                            advances = 0;
                        }
                        else
                        {
                            row.legDegrees = Mathf.Max(Quaternion.Angle(prior.left, row.left),
                                Quaternion.Angle(prior.right, row.right));
                            report.maxLegDegrees = Mathf.Max(report.maxLegDegrees, row.legDegrees);
                            report.maxAdvance = Mathf.Max(report.maxAdvance, row.normalized - prior.normalized);
                            if (row.legDegrees > .5f) advances++;
                            report.longest = Mathf.Max(report.longest, row.z - first.z);
                            if (row.z - first.z >= .5f && advances >= 2) proved = true;
                        }
                        row.group = group;
                        prior = row;
                    }
                }
                if (actor.FogHiding) break;
            }
            report.ended = NetworkTime.time;
            report.endZ = Feet.z;
            report.planted = actor.FogHiding && Mathf.Abs(report.endZ - 104) < .15f;
            Debug.Log($"PairedGait {report.role} #{report.actor} longest={report.longest:F4} " +
                $"maxStep={report.maxStep:F4} knee={report.maxLegDegrees:F3} advance={report.maxAdvance:F5}");
            Require(report.planted && proved && (!Hosting || (actor.SampleMovementMode == "FogHide" &&
                motor.isGrounded && Mathf.Abs(report.goalZ - 104) < .05f)), "Missing planted autonomous stride");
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
            report.phase = "grounded staging";
            if (Hosting) Stage();
            else
            {
                yield return Until("registered animal", () =>
                {
                    actor = FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None).SingleOrDefault();
                    return actor && actor.netId != 0;
                });
            }
            yield return Until("observer staging", () => Mathf.Abs(client.transform.position.z - 88) < .1f &&
                Mathf.Abs(host.transform.position.z - 94) < .1f && Mathf.Abs(Feet.z - 100.5f) < .05f);
            yield return new WaitForSeconds(.65f);
            yield return rendered;
            report.hostZ = host.transform.position.z;
            report.guestZ = client.transform.position.z;
            report.startZ = Feet.z;
            report.actor = actor.netId;
            report.guestRangeMargin = Hosting ? 100 : 0;
            Require(report.actor != 0 && actor.isServer == Hosting &&
                actor.GetComponent<PrototypeCarcass>().SpeciesKey == "Iguanodon" &&
                actor.GetComponent<CharacterController>().enabled == Hosting &&
                FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None).Length == 1,
                "Unexpected actor or simulation authority");
            Bind();
            Debug.Log($"PairedGait {report.role} #{report.actor} host={host.transform.position:F3} guest={client.transform.position:F3} start={Feet:F3}");
            CheckObservers();
            if (Hosting)
            {
                report.hostSeen = Seen(host);
                Require(report.hostSeen && motor.isGrounded && !actor.Animal.NeedsAttention &&
                    !actor.TreeGoal.HasValue && Vector3.Dot(host.LookDirection,
                    (Feet + Vector3.up * actor.SightHeight - host.ViewPosition).normalized) > .9f,
                    "Expected fresh neutral animal with real sight of host");
            }
            yield return Barrier("bound-" + report.actor);
            if (Hosting) actor.enabled = true;
            yield return Observe();
            yield return Barrier("planted");
        }
    }
}
#endif
