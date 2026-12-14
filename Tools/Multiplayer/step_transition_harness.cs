// Offline only. Appended to the current Steps partial in memory by test_step_transitions.py.
// No real assets, device, transport, or frame scheduler are involved.
namespace Mirror
{
    public class NetworkBehaviour : UnityEngine.Object
    {
        public bool stopped;
        public virtual void OnStopClient() => stopped = true;
    }
    public static class NetworkTime { public static double time; }
    public static class Channels { public const int Unreliable = 1; }
    public class ClientRpcAttribute : System.Attribute { public int channel; }
    public class SyncVarAttribute : System.Attribute { public string hook; }
}

namespace UnityEngine
{
    public class Object
    {
        public static implicit operator bool(Object value) => value != null;
    }
    public struct Vector3 { public float x, y, z; }
    public class Transform { public Vector3 position; }
    public class Animator : Object { }
    public static class Time { public static int frameCount; }
    public static class Debug { public static void Log(string text) { } }
}

namespace ClawCanopy.Prototype
{
    using System;
    using System.Collections.Generic;

    public class Wildlife
    {
        public enum Activity { Rest, Roam, Follow, Flee, Feed }
        public Activity State = Activity.Roam;
    }

    public class PairedStepAudioCheck : UnityEngine.Object
    {
        public static PairedStepAudioCheck Observer;
        public void Sent(params object[] fields) { }
        public void Received(params object[] fields) { }
        public void EpochChanged(PrototypeHuntTarget target, uint previous, uint current, int before, int after) { }
    }

    public class GuestCoverPairCheck : UnityEngine.Object
    {
        public static GuestCoverPairCheck Observer;
        public int beforeStop, afterStop, count, starts;
        public string decision;
        public void Sent(params object[] fields) { }
        public void Received(PrototypeHuntTarget target, uint sequence, double stamp, byte contact,
            double received, string verdict, int plays)
        { count++; decision = verdict; starts = plays; }
        public void EpochChanged(PrototypeHuntTarget target, uint previous, uint current, int before, int after)
        { beforeStop = before; afterStop = after; }
    }

    public class DinosaurSteps
    {
        public static int PlaybackStarts;
        public byte Sample(Animator rig, Vector3 position, bool ordinary) => 0;
        private static readonly Dictionary<uint, int> voices = new Dictionary<uint, int>();
        public static int Count(uint owner) => voices.TryGetValue(owner, out int count) ? count : 0;
        public static int ActiveCount(uint owner) => Count(owner);
        public static void Play(uint owner, string species, Vector3 position, byte contact)
        {
            PlaybackStarts++;
            voices[owner] = Count(owner) + 1;
        }
        public static void Stop(uint owner) => voices.Remove(owner);
    }

    public sealed partial class PrototypeHuntTarget : NetworkBehaviour
    {
        public class Cargo { public string SpeciesKey = "Iguanodon"; }
        public class Motor { public bool enabled = true, isGrounded = true; }
        public enum RaptorAction { None, Stalk, Freeze, Pursue, Retreat }
        public RaptorAction _raptorAction;
        public bool dead, Concealing, Watching, Leaping, _provoked, AmbushActive,
                    WaitingInCover, HerdFleeing, Stampeding, isServer;
        public UnityEngine.Object _strikeVictim;
        public Wildlife.Activity _meal;
        public Vector3? TreeGoal;
        public double _hideStart;
        public const float HideSeconds = 4;
        public uint netId = 1;
        public Motor _controller = new Motor();
        public Cargo _cargo = new Cargo();
        public Wildlife Animal = new Wildlife();
        public Transform transform = new Transform();
        public T GetComponentInChildren<T>() where T : new() => new T();

        private static int assertions;
        private static readonly List<string> failures = new List<string>();

        private static void Expect(bool ok, string condition)
        {
            assertions++;
            if (!ok) failures.Add(condition);
        }

        // Stand in for the replicated field assignment and hook dispatch only.
        // The unweaved setter on the server does not invoke the Mirror hook.
        private void Sync(uint epoch)
        {
            uint previous = _stepEpoch;
            _stepEpoch = epoch;
            StepEpochChanged(previous, epoch);
        }

        private static PrototypeHuntTarget Active()
        {
            var target = new PrototypeHuntTarget();
            target.Sync(1);
            return target;
        }

        private void Deliver(string name, uint seq, bool play, double stamp = 10, byte contact = 1, uint epoch = 1)
        {
            int before = DinosaurSteps.PlaybackStarts;
            RpcTravelStep(seq, stamp, contact, epoch);
            Expect(DinosaurSteps.PlaybackStarts - before == (play ? 1 : 0), name);
        }

        private static void ClockAndOrdering()
        {
            NetworkTime.time = 10;
            var a = Active();
            a.Deliver("fresh delayed", 1, true, 9.75);
            a.Deliver("duplicate", 1, false);
            a.Deliver("gap", 4, true, 9.9, 4);
            a.Deliver("late reorder", 3, false);
            a.Deliver("stale", 5, false, 9.74999);
            a.Deliver("stale replay", 5, false);
            a.Deliver("future", 6, false, 10.10001);
            a.Deliver("future replay", 6, false);
            a.Deliver("invalid contact zero", 7, false, 10, 0);
            a.Deliver("invalid contact high", 8, false, 10, 5);
            a.Deliver("recover after rejection", 9, true);
            a.Deliver("future within tolerance", 10, true, 10.099);
            a.OnStopClient();
            foreach (double value in new[] {double.NaN, double.NegativeInfinity, double.PositiveInfinity})
            {
                NetworkTime.time = 10;
                var b = Active();
                b.Deliver("invalid stamp " + value, 1, false, value);
                NetworkTime.time = value;
                b.Deliver("invalid receiver clock " + value, 2, false, 10);
            }
            NetworkTime.time = 10;
        }

        private static void Transitions()
        {
            var a = new PrototypeHuntTarget { netId = 81 };
            var b = new PrototypeHuntTarget { netId = 82 };
            a.Deliver("join default silent", 1, false, epoch: 0);
            a.Deliver("active packet before initial sync", 2, false);
            a.Sync(1);
            a.Deliver("no deferred retry", 2, false);
            b.Sync(1);
            a.Deliver("first active", 3, true);
            b.Deliver("other actor same sequence", 3, true);
            a.Deliver("same owner second voice", 4, true);
            Expect(DinosaurSteps.Count(81) == 2 && DinosaurSteps.Count(82) == 1, "two independent owners");

            // There is no instantaneous veto before the quiet state arrives.
            a.Deliver("pre-replication exposure", 5, true);
            a.Sync(2);
            Expect(DinosaurSteps.Count(81) == 0 && DinosaurSteps.Count(82) == 1, "mute cancels only owner");
            a.Deliver("delayed prior epoch", 6, false);
            a.Deliver("matching silent epoch", 7, false, epoch: 2);
            a.Deliver("future epoch before sync", 8, false, epoch: 3);
            a.Sync(3);
            a.Deliver("no catch-up on resume", 8, false, epoch: 3);
            a.Deliver("old active after resume", 9, false);
            a.Deliver("fresh after resume", 10, true, epoch: 3);
            a.Sync(5); // Mirror can coalesce a silent interval between snapshots.
            Expect(DinosaurSteps.Count(81) == 0, "odd-to-odd transition stops old audio");
            a.Deliver("coalesced old epoch", 11, false, epoch: 3);
            a.Deliver("new active epoch", 12, true, epoch: 5);
            a.OnStopClient();
            Expect(a.stopped && DinosaurSteps.Count(81) == 0 && DinosaurSteps.Count(82) == 1,
                "client teardown isolated");
            b.Deliver("other actor unaffected", 4, true);
            b.OnStopClient();
            Expect(DinosaurSteps.Count(82) == 0, "all voices released");
        }

        private static void LocalVeto()
        {
            var vetoes = new Dictionary<string, Action<PrototypeHuntTarget, bool>>
            {
                ["death"] = (a,v) => a.dead = v,
                ["concealment"] = (a,v) => a.Concealing = v,
                ["leap"] = (a,v) => a.Leaping = v,
                ["watch"] = (a,v) => a.Watching = v,
                ["meal"] = (a,v) => a._meal = v ? Wildlife.Activity.Feed : Wildlife.Activity.Rest
            };
            foreach (var pair in vetoes)
            {
                var a = Active();
                pair.Value(a, true);
                a.Deliver(pair.Key + " veto before replicated mute", 1, false);
                pair.Value(a, false);
                a.Deliver(pair.Key + " vetoed sequence consumed", 1, false);
                a.Deliver(pair.Key + " resumed", 2, true);
                a.OnStopClient();
            }
        }

        private static void ServerTransitions()
        {
            // The sampler stub always returns zero. Exercise the real host's
            // mode eligibility and parity writes independently of clip phase.
            var a = new PrototypeHuntTarget { netId = 50, isServer = true };
            void Tick(uint expected, string label)
            {
                a._ordinaryFrame = ++Time.frameCount;
                a.SampleTravelSteps();
                Expect(a._stepEpoch == expected, label);
            }
            Tick(1, "ordinary enables");
            Tick(1, "steady ordinary does not advance");
            a.AmbushActive = true;
            Tick(2, "Iguanodon ambush and recovery mute");
            Tick(2, "steady quiet does not advance");
            a.AmbushActive = false;
            Tick(3, "release after ambush");
            a.TreeGoal = new Vector3();
            Tick(4, "approach veto");
            a.TreeGoal = null;
            Tick(5, "resume after approach");
            a._cargo.SpeciesKey = "Raptor";
            foreach (RaptorAction action in new[] {RaptorAction.Stalk, RaptorAction.Freeze,
                                                   RaptorAction.Pursue, RaptorAction.Retreat})
            {
                uint initial = a._stepEpoch;
                a._raptorAction = action;
                Tick(initial + 1, action + " veto");
                a._raptorAction = RaptorAction.None;
                Tick(initial + 2, action + " release");
            }
            uint last = a._stepEpoch;
            ++Time.frameCount;
            a.SampleTravelSteps();
            Expect(a._stepEpoch == last + 1, "no retained permission from prior frame");
            Tick(last + 2, "new permission");
            a.dead = true;
            Tick(last + 3, "death silences");
        }

        private static void Wrap()
        {
            var a = Active();
            a._lastStepSequence = uint.MaxValue - 1;
            a.Deliver("last before wrap", uint.MaxValue, true);
            a.Deliver("wrap to zero", 0, true);
            a.Deliver("old after wrap", uint.MaxValue, false);
            a.Deliver("half-range ambiguous", 0x80000000u, false);
            a.Deliver("fresh after wrap", 1, true);
            a.OnStopClient();
        }

        public static string Replay()
        {
            ClockAndOrdering();
            var cover = GuestCoverPairCheck.Observer = new GuestCoverPairCheck();
            var guest = Active();
            DinosaurSteps.Stop(guest.netId);
            guest.Deliver("guest start", 1, true);
            Expect(cover.count == 1 && cover.starts == 1 && cover.decision == "accepted", "guest playback delta");
            guest.Sync(2);
            Expect(cover.beforeStop == 1 && cover.afterStop == 0, "guest stop bracket");
            guest.Deliver("guest duplicate", 1, false);
            Expect(cover.count == 2 && cover.starts == 0 && cover.decision == "repeat", "guest duplicate receipt");
            guest.Deliver("guest quiet", 2, false);
            Expect(cover.count == 3 && cover.starts == 0 && cover.decision == "blocked", "guest quiet receipt");
            GuestCoverPairCheck.Observer = null;
            Wrap();
            Transitions();
            LocalVeto();
            ServerTransitions();
            if (failures.Count > 0) throw new Exception(string.Join(", ", failures));
            return $"PASS {assertions} offline receipt checks";
        }
    }
}
