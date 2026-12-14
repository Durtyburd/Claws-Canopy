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
    public sealed class GuestCoverPairCheck : MonoBehaviour
    {
        internal static GuestCoverPairCheck Observer { get; private set; }

        [Serializable] private sealed class Contact
        {
            public string species, mode, gait, clip, decision;
            public uint actor, sequence, epoch, localEpoch;
            public int contact, plays, cursor;
            public bool ordinary, grounded, hide, stalk, ambush, attack, meal, leap, dead,
                phaseCrossing, discontinuity, active;
            public double eventTime, realtime, receivedAt, playedAt, dsp;
            public Vector3 position, listener;
            public float distance;
        }

        [Serializable] private sealed class Change
        {
            public uint actor, sequence, previous, current;
            public int before, after, starts, cursorBefore, cursorAfter;
            public double time, realtime, dsp;
        }

        [Serializable] private sealed class Report
        {
            public string schema = "cover-audio-v1", species, role, run, error = "", cover = "Tree",
                mode, hideMode, pcmSha256, endpoint, phase;
            public int pid, quietFrames, quietViolations, sends, received, plays, rate, hideCursor, endCursor;
            public uint host, client, actor;
            public bool complete, rested = false, goal, groundedHide;
            public double started, ended, observedHide, hideStart, approach, hideRealtime, endRealtime;
            public double flagLost, flagLostRealtime, dspBefore, dspAfter;
            public List<Contact> events = new List<Contact>(), receipts = new List<Contact>();
            public Change mute;
        }

        private readonly Report report = new Report();
        private PrototypeHuntTarget actor;
        private AudioListener listener;
        private GuestCoverRecorder recorder;
        private int baseline;
        private string fault;
        private bool Hosting => report.role == "host";
        private static double Now => Time.realtimeSinceStartupAsDouble;

        internal void Sent(PrototypeHuntTarget source, uint sequence, double stamp, byte contact,
            bool ordinary, bool grounded, bool hide, bool stalk, bool ambush, bool attack, bool meal, bool leap, bool dead)
        {
            if (!Hosting || source != actor) { fault = "Wrong sender"; return; }
            report.events.Add(new Contact {
                actor = source.netId, species = report.species, sequence = sequence, eventTime = stamp,
                contact = contact, epoch = source.AudioEpoch, position = source.transform.position,
                mode = source.SampleMovementMode, gait = contact <= 2 ? "walk" : "run",
                ordinary = ordinary, grounded = grounded, hide = hide, stalk = stalk, ambush = ambush,
                attack = attack, meal = meal, leap = leap, dead = dead, phaseCrossing = contact >= 1 && contact <= 4,
                discontinuity = contact == 0, realtime = Now, dsp = AudioSettings.dspTime
            });
        }

        internal void Received(PrototypeHuntTarget source, uint sequence, double stamp, byte contact,
            double received, string decision, int starts)
        {
            if (source != actor || !listener) { fault = "Wrong receiver or missing listener"; return; }
            var ear = listener.transform.position;
            report.receipts.Add(new Contact {
                actor = source.netId, species = report.species, sequence = sequence, eventTime = stamp,
                contact = contact, localEpoch = source.AudioEpoch, realtime = Now, dsp = AudioSettings.dspTime,
                receivedAt = received, playedAt = starts > 0 ? NetworkTime.time : 0,
                decision = decision, plays = starts, active = DinosaurSteps.ActiveCount(source.netId) == 1,
                clip = starts > 0 ? DinosaurSteps.LastClip : "", cursor = Hosting ? 0 : recorder.Cursor,
                listener = ear, position = source.transform.position,
                distance = Vector3.Distance(ear, source.transform.position)
            });
        }

        internal void EpochChanged(PrototypeHuntTarget source, uint previous, uint current, int before, int after)
        {
            if (source != actor) { fault = "Wrong epoch owner"; return; }
            if (previous == 0 && current == 1) return;
            if (previous != 1 || current != 2 || report.mute != null)
            {
                // A replica can receive the end of cover ahead of its buffered clock.
                // Require the actual hide flag to clear by the frame observation below.
                if (report.hideStart <= 0 || previous != 2 || current != 3 || before != 0 || after != 0 ||
                    NetworkTime.time < report.hideStart + (Hosting ? 4 : 3.9)) fault = "Unexpected epoch";
                return;
            }
            var change = new Change {
                actor = source.netId, previous = previous, current = current, before = before, after = after,
                time = NetworkTime.time, realtime = Now, dsp = AudioSettings.dspTime,
                sequence = report.receipts.Count == 1 ? report.receipts[0].sequence : 0,
                starts = DinosaurSteps.PlaybackStarts - baseline
            };
            report.mute = change;
            if (!Hosting)
            {
                try { recorder.MarkMute(); }
                catch (Exception ex) { fault = ex.ToString(); }
            }
        }
        private PrototypeSessionManager manager;
        private PrototypePlayer host, guest, local;
        private CampaignLoopback loop;
        private CharacterController motor;
        private CapsuleCollider trunk;
        private string folder;
        private Vector3 start, goal, direction, guestSpot;
        private double deadline;
        private readonly List<string> frames = new List<string>(2048);
        private string At(string name) => Path.Combine(folder, name);

        private static void Require(bool ok, string why)
        {
            if (!ok) throw new InvalidOperationException(why);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Launch()
        {
            var args = Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || !args.Contains("-csdev") || !args.Contains("-cs-guest-cover")) return;
            try
            {
                string[] flags = { "-csdev", "-cs-guest-cover", "-cs-dino-steps", "-cs-cover-run", "-cs-cover-role" };
                Require(!Application.isBatchMode && !args.Contains("-noaudio") &&
                    flags.All(f => args.Count(a => a == f) == 1) &&
                    args.All(a => !a.StartsWith("-cs", StringComparison.OrdinalIgnoreCase) || flags.Contains(a)),
                    "Use dedicated audio launcher");
                string role = args[Array.IndexOf(args, flags[4]) + 1];
                string run = args[Array.IndexOf(args, flags[3]) + 1];
                Require((role == "host" || role == "client") && Guid.ParseExact(run, "N").ToString("N") == run &&
                    run[12] == '4' && "89ab".Contains(run[16]), "Invalid role or token");
                string path = Path.Combine(Path.GetTempPath(), "guest-cover-" + run);
                Require((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0 &&
                    File.ReadAllText(Path.Combine(path, "run.txt")) == run &&
                    !File.Exists(Path.Combine(path, role + ".cover.json")), "Wrong capture directory");
                Application.runInBackground = true;
                var check = new GameObject("Guest cover capture").AddComponent<GuestCoverPairCheck>();
                check.folder = path;
                check.report.role = role;
                check.report.run = run;
                check.report.pid = System.Diagnostics.Process.GetCurrentProcess().Id;
                check.StartCoroutine(check.Guard());
            }
            catch (Exception e) { Debug.LogException(e); Application.Quit(2); }
        }

        private void Mark(string name)
        {
            File.WriteAllText(At(name + ".tmp"), report.run);
            File.Move(At(name + ".tmp"), At(name));
        }

        private bool Marked(string name)
        {
            if (!File.Exists(At(name))) return false;
            Require(File.ReadAllText(At(name)) == report.run, "Wrong run " + name);
            return true;
        }

        private void OnDestroy() { if (Observer == this) Observer = null; }

        // WaitForEndOfFrame may stall while a player is minimized.
        private void Update()
        {
            if (deadline > 0 && Now >= deadline)
            {
                Debug.LogError("Guest cover watchdog at " + report.phase);
                Application.Quit(2);
            }
        }

        private IEnumerator Guard()
        {
            var trial = Trial();
            deadline = Now + 125;
            while (true)
            {
                try
                {
                    Require(Now < deadline && !File.Exists(At("abort")), "Cancelled or timed out");
                    if (manager) Require(manager == NetworkManager.singleton && manager.SaveCheckClosed &&
                        loop && manager.transport == loop && Transport.active == loop, "Slot or transport changed");
                    if (!trial.MoveNext()) { report.complete = true; break; }
                }
                catch (Exception e)
                {
                    report.error = report.phase + " " + e;
                    Debug.LogError(report.error);
                    break;
                }
                yield return trial.Current;
            }
            Observer = null;
            try
            {
                File.WriteAllLines(At(report.role + ".frames.tsv"), frames);
                File.WriteAllText(At(report.role + ".cover.json"), JsonUtility.ToJson(report, true));
                Mark(report.role + (report.complete ? ".done" : ".failure"));
            }
            catch (Exception error) { Debug.LogException(error); report.complete = false; }
            Application.Quit(report.complete ? 0 : 1);
        }

        private static Vector3 Ground(Vector3 at)
        {
            Require(Physics.Raycast(at + Vector3.up * 4, Vector3.down, out var hit, 9,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && hit.normal.y >= .8f &&
                !hit.rigidbody && !(hit.collider is CharacterController), "Unsupported ground " + at);
            return hit.point;
        }

        private void Prepare()
        {
            manager.BeginOrEndNight(host);
            var animals = FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None);
            actor = animals.Single(a => a.GetComponent<PrototypeCarcass>().SpeciesKey == "Iguanodon");
            actor.enabled = false;
            motor = actor.GetComponent<CharacterController>();
            motor.enabled = false;
            foreach (var other in animals) if (other != actor) NetworkServer.Destroy(other.gameObject);
        }

        private void Place()
        {
            trunk = GameObject.Find("Approved playable redwood 078").GetComponent<CapsuleCollider>();
            var center = trunk.bounds.center;
            center.y = trunk.bounds.min.y;
            var observer = Ground(center - Vector3.forward * 9);
            guestSpot = Ground(center - Vector3.forward * 10.5f);
            Vector3 waypoint = center + new Vector3(9, 0, 9);
            direction = new Vector3(-1, 0, -2).normalized;
            start = Ground(waypoint - direction * 1.7f);
            goal = Ground(waypoint + direction * 4);
            host.TreeStage(observer + Vector3.up * .12f, start + Vector3.up * 2);
            guest.RescuePlace(guestSpot + Vector3.up * .12f);
            Require(host.SetDevelopmentFlashlight(true, false), "Host lamp control unavailable");
            actor.transform.SetPositionAndRotation(start + Vector3.up * .1f, Quaternion.LookRotation(direction));
            motor.enabled = true;
            Physics.SyncTransforms();
            motor.Move(Vector3.down * .35f);
            actor.Animal.ProbeNeeds(.2f, .2f);
        }

        private bool Seen(PrototypePlayer player) => PrototypeSight.CanSee(actor.transform,
            actor.transform.position + Vector3.up * actor.SightHeight, player, 22, 80);

        private IEnumerator Trial()
        {
            report.phase = "startup";
            yield return null;
            manager = FindAnyObjectByType<PrototypeSessionManager>();
            Require(manager && manager.LobbyReady && manager.mode == NetworkManagerMode.Offline &&
                !NetworkServer.active && !NetworkClient.active && manager.SaveCheckClosed, "Expected slotless offline");
            loop = gameObject.AddComponent<CampaignLoopback>();
            manager.transport = Transport.active = loop;
            if (Hosting) { NetworkServer.listen = true; manager.StartHost(); }
            else
            {
                Require(Marked("listening"), "No paired host");
                manager.networkAddress = "127.0.0.1";
                manager.StartClient();
            }
            while (!NetworkClient.ready || !NetworkClient.localPlayer || !manager.Run) yield return null;
            report.endpoint = loop.VerifyEndpoint(Hosting);
            local = NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            Require(local && local.isLocalPlayer && local.isOwned && local.isServer == Hosting, "Wrong local authority");
            if (Hosting) Mark("listening");
            report.phase = "aboard";
            while (local.PodRoster.Count != 2 || !local.PodRoster.All(p => p && p.InShip && p.IsAlive))
                yield return null;
            var peer = local.PodRoster.Single(p => p != local);
            host = Hosting ? local : peer;
            guest = Hosting ? peer : local;
            report.host = host.netId;
            report.client = guest.netId;
            Require(!manager.Run.IsNightActive, "Already deployed");
            if (Hosting)
            {
                while (!Marked("aboard")) yield return null;
                Prepare();
                yield return null;
                Place();
                Mark("placed");
            }
            else
            {
                Mark("aboard");
                while (!Marked("placed") || !manager.Run.IsNightActive || host.InShip || guest.InShip ||
                    NetworkClient.spawned.Values.Count(id => id && id.GetComponent<PrototypeHuntTarget>()) != 1)
                    yield return null;
                actor = NetworkClient.spawned.Values.Select(id => id.GetComponent<PrototypeHuntTarget>()).Single(a => a);
                if (guest.BeamActive) guest.CoverLampOff();
            }
            report.phase = "settle";
            report.actor = actor.netId;
            report.species = actor.GetComponent<PrototypeCarcass>().SpeciesKey;
            Require(report.species == "Iguanodon" && actor.isServer == Hosting && report.actor != 0, "Wrong animal");
            listener = local.GetComponentInChildren<AudioListener>();
            while (!listener || !listener.isActiveAndEnabled || guest.BeamActive || host.BeamActive ||
                !listener.GetComponents<AudioSource>().Any(s => s.loop && s.clip &&
                    s.clip.name == "ancient_canopy_loop" && s.isPlaying) ||
                (Hosting && (!guest.TreeStanding || !host.TreeStanding))) yield return null;
            yield return new WaitForSecondsRealtime(.85f);
            if (!Hosting) guest.CoverAim(actor.transform.position + Vector3.up * 2);
            var rendered = new WaitForEndOfFrame();
            yield return rendered;
            if (Hosting)
            {
                Require(motor.isGrounded && !actor.Animal.NeedsAttention &&
                    !PrototypeGrass.CanAmbush(actor.GetComponent<PrototypeCarcass>()) &&
                    ForestHabitat.CanStep(actor.transform.position, actor.transform.position + direction * 2.5f, motor) &&
                    Vector2.Distance(new Vector2(guestSpot.x, guestSpot.z),
                        new Vector2(guest.transform.position.x, guest.transform.position.z)) < .1f, "Invalid route");
            }
            else recorder = new GuestCoverRecorder(listener);
            Require(actor.AudioEpoch == 0 && actor.AudioSendCount == 0 && !actor.TreeHiding &&
                Vector3.Distance(host.transform.position, guest.transform.position) < 2 &&
                Vector3.Distance(host.transform.position, guest.transform.position) > 1 &&
                Vector3.Distance(actor.transform.position, guest.transform.position) < 30, "Wrong initial staging");
            baseline = DinosaurSteps.PlaybackStarts;
            int steps = local.StepAudio.Played;
            var listenerStart = listener.transform.position;
            var forward = listener.transform.forward;
            var feet = guest.transform.position;
            if (!Hosting)
                Require(Vector3.Distance(listenerStart, guest.ViewPosition) < .05f &&
                    Vector3.Angle(forward, actor.transform.position + Vector3.up * 2 - listenerStart) < 2,
                    "Guest camera does not face actor");
            Observer = this;
            report.started = NetworkTime.time;
            report.phase = "lead";
            double began = Now, trigger = -1, released = -1;
            bool ready = false;
            frames.Add("frame\tactor\trealtime\tnetwork\tdsp\tcursor\tepoch\tsends\treceipts\tplays\tactive\tmode\tgoal\thiding\thideStart\tgroundedGuest\tsteps\tguestX\tguestY\tguestZ\tearX\tearY\tearZ\tforwardX\tforwardY\tforwardZ\tx\ty\tz\twhite\tphase");
            while (true)
            {
                yield return rendered;
                if (!Hosting) recorder.Sample();
                double now = Now, net = NetworkTime.time;
                Require(now - began < 25 && NetworkClient.ready && local && local.isOwned &&
                    local.PodRoster.Count == 2 && host && guest && host.IsAlive && guest.IsAlive &&
                    manager.Run && manager.Run.IsNightActive && !guest.BeamActive &&
                    actor && actor.netId == report.actor && !actor.IsDead &&
                    NetworkClient.spawned.TryGetValue(report.actor, out var owner) && owner == actor.netIdentity &&
                    listener && listener.isActiveAndEnabled && !AudioListener.pause, "Capture lost identity or session");
                int active = DinosaurSteps.ActiveCount(report.actor);
                report.plays = DinosaurSteps.PlaybackStarts - baseline;
                report.received = report.receipts.Count;
                report.sends = report.events.Count;
                bool expired = report.hideStart > 0 && net >= report.hideStart + 4;
                var pos = actor.transform.position;
                var ear = listener.transform.position;
                var aim = listener.transform.forward;
                var g = guest.transform.position;
                string mode = actor.SampleMovementMode;
                int cursor = Hosting ? 0 : recorder.Cursor;
                int grounded = Hosting ? (guest.TreeStanding ? 1 : 0) : -1;
                frames.Add(FormattableString.Invariant($"{Time.frameCount}\t{report.actor}\t{now:R}\t{net:R}\t{AudioSettings.dspTime:R}\t{cursor}\t{actor.AudioEpoch}\t{report.sends}\t{report.received}\t{report.plays}\t{active}\t{mode}\t{actor.TreeGoal.HasValue}\t{actor.TreeHiding}\t{actor.AudioHideStart:R}\t{grounded}\t{local.StepAudio.Played-steps}\t{g.x:R}\t{g.y:R}\t{g.z:R}\t{ear.x:R}\t{ear.y:R}\t{ear.z:R}\t{aim.x:R}\t{aim.y:R}\t{aim.z:R}\t{pos.x:R}\t{pos.y:R}\t{pos.z:R}\t{host.TreeWhiteReady}\t{report.phase}"));
                Require(fault == null, fault);
                Require(Vector3.Distance(feet, g) < .05f && local.StepAudio.Played == steps &&
                    (Hosting ? guest.TreeStanding && host.TreeStanding && !host.RearThreat && !guest.RearThreat :
                    Vector3.Distance(ear, listenerStart) < .05f && Vector3.Angle(aim, forward) < 2 &&
                    Vector3.Distance(ear, guest.ViewPosition) < .05f), "Listener moved, stepped or left ground");
                Require(report.received <= 1 && report.plays == report.received && report.sends <= 1 &&
                    (!Hosting || actor.AudioSendCount == report.sends), "Unexpected receipt, playback or send");
                if (report.received == 1)
                {
                    var r = report.receipts[0];
                    Require(r.active && r.plays == 1 && r.decision == "accepted" && r.localEpoch == 1 &&
                        r.distance > 0 && r.distance < 30 && r.contact >= 1 && r.contact <= 2 &&
                        r.clip == "Iguanodon_walk_" + r.contact, "No live walk voice");
                }

                if (!Hosting && !ready && recorder.Ready && cursor >= 1.25 * recorder.Rate)
                {
                    Mark("lead");
                    ready = true;
                    report.phase = "listen";
                }
                if (Hosting && released < 0 && now - began >= 1.25 && Marked("lead"))
                {
                    actor.Animal.StageRoam(goal, 1, true);
                    actor.enabled = true;
                    released = now;
                    report.phase = "roam";
                }
                if (Hosting && trigger < 0)
                {
                    Require(!Seen(host) && !Seen(guest) && !host.BeamActive && !actor.TreeGoal.HasValue &&
                        (released < 0 || now - released < 6), "Early sight, goal or missing walk");
                    if (report.received == 1 && now - report.receipts[0].realtime >= .09)
                    {
                        Require(active == 1 && actor.AudioEpoch == 1 && report.sends == 1 &&
                            actor.Animal.State == Wildlife.Activity.Roam && motor.isGrounded &&
                            host.SetDevelopmentFlashlight(true, true) && host.TreeWhiteReady && Seen(host),
                            "No live grounded walk into actual sight");
                        trigger = now;
                        report.phase = "white";
                    }
                }
                if (Hosting && actor.TreeGoal.HasValue && !report.goal)
                {
                    Require(trigger >= 0 && actor.CoverTrunk == trunk && mode == "TreeApproach", "Wrong cover");
                    report.goal = true;
                    report.mode = mode;
                    report.approach = net;
                }
                var mute = report.mute;
                if (mute == null)
                {
                    Require(!actor.TreeHiding && (trigger < 0 || now - trigger < .5), "Missing live mute");
                    continue;
                }
                report.quietFrames++;
                Require(mute.before == 1 && mute.after == 0 && mute.starts == 1 && report.received == 1 &&
                    mute.realtime > report.receipts[0].realtime && mute.realtime - report.receipts[0].realtime < .5,
                    "Epoch failed to stop live voice");
                if (!Hosting)
                {
                    mute.cursorBefore = recorder.CursorBefore;
                    mute.cursorAfter = recorder.CursorAfter;
                    report.dspBefore = recorder.DspBefore;
                    report.dspAfter = recorder.DspAfter;
                }
                bool clearedGuest = !Hosting && report.hideStart > 0 && net >= report.hideStart + 3.9 &&
                    !actor.TreeHiding && actor.AudioEpoch == 3;
                if (active != 0 || report.plays != 1 || (!expired && actor.AudioEpoch != 2 && !clearedGuest) ||
                    (Hosting && !expired && (!report.goal || !actor.TreeGoal.HasValue ||
                        actor.CoverTrunk != trunk || (mode != "TreeApproach" && mode != "TreeHide"))))
                {
                    report.quietViolations++;
                    throw new InvalidOperationException("Broken approach or resumed activity");
                }
                if (actor.TreeHiding)
                {
                    Require(report.flagLost == 0, "Hide restarted");
                    if (report.hideStart == 0)
                    {
                        report.hideStart = actor.AudioHideStart;
                        report.observedHide = net;
                        report.hideRealtime = now;
                        report.hideCursor = cursor;
                        report.hideMode = mode;
                        report.groundedHide = Hosting && motor.isGrounded;
                        Require(actor.AudioHideDuration == 4 && actor.Concealing &&
                            (!Hosting || (report.groundedHide && mode == "TreeHide")), "Invalid planted hide");
                    }
                    Require(report.hideStart == actor.AudioHideStart, "Changed hide identity");
                }
                else if (report.hideStart > 0 && report.flagLost == 0)
                {
                    report.flagLost = net;
                    report.flagLostRealtime = now;
                    Require(net >= report.hideStart + (Hosting ? 4 : 3.9), "Premature hide loss");
                }
                report.phase = report.hideStart > 0 ? "hold" : "approach";
                if (!expired) continue;
                report.ended = net;
                report.endRealtime = now;
                report.endCursor = cursor;
                break;
            }
            Observer = null;
            report.phase = "export";
            if (!Hosting)
            {
                report.rate = recorder.Rate;
                report.pcmSha256 = recorder.Export(folder);
            }
            Require(loop.VerifyEndpoint(Hosting) == report.endpoint, "Endpoint changed");
            Mark(report.role + ".captured");
            while (!Marked((Hosting ? "client" : "host") + ".captured")) yield return null;
            report.phase = "complete";
        }
    }

    public sealed partial class PrototypePlayer
    {
        internal void CoverLampOff() { if (isLocalPlayer && BeamActive) CmdLamp(false); }
        internal void CoverAim(Vector3 point)
        {
            if (!isLocalPlayer || isServer) throw new InvalidOperationException("Guest view only");
            var angles = Quaternion.LookRotation(point - ViewPosition).eulerAngles;
            _yaw = angles.y;
            _pitch = Mathf.DeltaAngle(0, angles.x);
        }
    }
}
#endif
