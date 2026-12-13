using System;
using System.Collections;
using System.IO;
using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>Optional Windows wildlife pair evidence. See Tools/Multiplayer/WildlifeEvidence.md.
    /// Files identify the staged pair and synchronize observations. Only the server has an AI
    /// target. The observer independently reads the replicated identities, meal and salvage.</summary>
    internal sealed class WildlifePairEvidence
    {
        internal static WildlifePairEvidence Current { get; private set; }
        private static readonly string[] Phases =
            { "live", "death", "feed", "release", "refeed", "interrupted", "finalfeed", "fatal" };
        private readonly string root, run;
        private readonly bool remote;
        private int index;
        private Sample first, pending;

        [Serializable]
        private sealed class Sample
        {
            public string run, role, phase, cargo, meal;
            public uint predator, prey, target;
            public int value;
            public bool preyDead, predatorDead;
            public float health;
        }

        private WildlifePairEvidence(string folder, string token, bool observer)
        {
            root = folder;
            run = token;
            remote = observer;
        }

        // Run directories are created exclusively by the launcher. A role can join once.
        internal static string Route(string fallback)
        {
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
            var args = Environment.GetCommandLineArgs();
            int flag = Array.IndexOf(args, "-cs-wildlife-evidence");
            if (flag < 0) return fallback;
            bool observer = Array.IndexOf(args, "-cs-observe") >= 0;
            Require(Debug.isDebugBuild && PrototypePlayer.DevelopmentCheatsEnabled &&
                Array.IndexOf(args, "-cs-wildlife-check") >= 0 &&
                observer != (Array.IndexOf(args, "-cs-paired") >= 0) &&
                Array.IndexOf(args, "-cs-stride-check") < 0 && Array.IndexOf(args, "-cs-wildlife-night") < 0,
                "Expected short paired wildlife check");
            Require(flag + 1 < args.Length && Guid.TryParseExact(args[flag + 1], "N", out _), "Invalid run token");
            string token = args[flag + 1];
            string folder = Path.Combine(Path.GetTempPath(), "wildlife-pair-" + token);
            Require(File.ReadAllText(Path.Combine(folder, "run.txt")) == token, "Wrong run ticket");
            string role = observer ? "observer" : "host";
            using (File.Open(Path.Combine(folder, role + ".joined"), FileMode.CreateNew, FileAccess.Write)) { }
            Current = new WildlifePairEvidence(folder, token, observer);
            return Path.Combine(folder, observer ? "ObserverChecks" : "WildlifeChecks");
#else
            return fallback;
#endif
        }

        private static void Require(bool condition, string reason)
        {
            if (!condition) throw new InvalidOperationException("Wildlife pair: " + reason);
        }

        private string FileFor(string role) => Path.Combine(root, role + "-" + Phases[index] + ".json");

        private void Publish(Sample sample)
        {
            string path = FileFor(sample.role);
            string data = JsonUtility.ToJson(sample);
            File.WriteAllText(path + ".tmp", data);
            File.Move(path + ".tmp", path);
            Debug.Log("Wildlife evidence " + data);
        }

        private Sample Read(string role)
        {
            var sample = JsonUtility.FromJson<Sample>(File.ReadAllText(FileFor(role)));
            Require(sample != null && sample.run == run && sample.role == role && sample.phase == Phases[index],
                "Stale or out-of-order " + role + " " + Phases[index]);
            return sample;
        }

        private Sample Capture(PrototypeHuntTarget rex, PrototypeHuntTarget compy)
        {
            var remains = compy.GetComponent<PrototypeCarcass>();
            Require(rex.netId != 0 && compy.netId != 0 && rex.netId != compy.netId &&
                rex.GetComponent<PrototypeCarcass>().SpeciesKey == "TRex" && remains.SpeciesKey == "Compsognathus" &&
                !string.IsNullOrEmpty(remains.CargoId), "Invalid predator, prey or cargo");
            Require(remote ? rex.Animal == null && compy.Animal == null : rex.Animal != null,
                "Unexpected brain authority");
            Require(!compy.IsDead || compy.Meal == Wildlife.Activity.Rest, "Dead prey still feeding");
            var sample = new Sample
            {
                run = run, phase = Phases[index], role = remote ? "observer" : "host",
                predator = rex.netId, prey = compy.netId, cargo = remains.CargoId,
                value = remains.Value, preyDead = compy.IsDead, predatorDead = rex.IsDead,
                meal = rex.Meal.ToString(), health = rex.CurrentHealth,
                target = remote || rex.Meal != Wildlife.Activity.Feed ? 0 : rex.Animal.SampleTargetId ?? 0
            };
            if (first == null) first = sample;
            Require(SamePair(first, sample), "Actor or cargo changed during " + sample.phase);
            return sample;
        }

        private static bool SamePair(Sample a, Sample b) =>
            a.predator == b.predator && a.prey == b.prey && a.cargo == b.cargo;

        private static bool Matches(Sample a, Sample b) =>
            SamePair(a, b) && a.value == b.value && a.preyDead == b.preyDead &&
            a.predatorDead == b.predatorDead && a.health == b.health &&
            (a.phase == "death" || a.meal == b.meal);

        // The first dead snapshot can already include Feed. It must still be worth
        // 68, and the separate feed acknowledgment must match the server's victim.
        internal bool Poll()
        {
            Require(remote, "Poll called by host");
            if (index == Phases.Length) return true;
            if (pending == null)
            {
                if (!File.Exists(FileFor("host"))) return false;
                pending = Read("host");
            }
            if (!NetworkClient.spawned.TryGetValue(pending.predator, out var predator) ||
                !NetworkClient.spawned.TryGetValue(pending.prey, out var prey))
            {
                Require(index == 0, "Bound actor despawned");
                return false;
            }
            var sample = Capture(predator.GetComponent<PrototypeHuntTarget>(), prey.GetComponent<PrototypeHuntTarget>());
            Require(SamePair(sample, pending), "Unexpected replicated identity");
            if (!Matches(pending, sample)) return false;
            Publish(sample);
            pending = null;
            return ++index == Phases.Length;
        }

        // Enumerate directly inside the existing guarded coroutine so failures propagate.
        internal IEnumerable Sync(string phase, PrototypeHuntTarget rex, PrototypeHuntTarget compy)
        {
            Require(!remote && NetworkServer.active && index < Phases.Length && Phases[index] == phase,
                "Unexpected phase " + phase);
            bool suspend = phase == "interrupted";
            bool enabled = rex.enabled;
            try
            {
                if (suspend) rex.enabled = false;
                Sample sample = Capture(rex, compy);
                bool feed = phase == "feed" || phase == "refeed" || phase == "finalfeed";
                Require(sample.value == (index == 0 ? 90 : index <= 2 ? 68 : 54) &&
                    sample.preyDead == (index > 0) && sample.predatorDead == (phase == "fatal") &&
                    sample.health == (phase == "fatal" ? 0 : first.health - (index >= 5 ? 1 : 0)),
                    "Unexpected salvage or health at " + phase);
                Require(phase == "death" || sample.meal == (feed ? "Feed" : "Rest"), "Wrong meal at " + phase);
                if (sample.meal == "Feed") Require(sample.target == sample.prey, "Wrong feeding target");
                Require(!File.Exists(FileFor("observer")), "Premature acknowledgment " + phase);
                Publish(sample);
                float timeout = Time.realtimeSinceStartup + 5;
                while (!File.Exists(FileFor("observer")))
                {
                    Require(PrototypePlayer.Active.Count == 2 && Time.realtimeSinceStartup < timeout,
                        "Observer left or timed out at " + phase);
                    yield return null;
                }
                var ack = Read("observer");
                Require(ack.target == 0 && Matches(sample, ack), "Observer mismatch at " + phase);
                if (feed) Require(rex.Meal == Wildlife.Activity.Feed && rex.Animal.SampleTargetId == compy.netId &&
                    compy.GetComponent<PrototypeCarcass>().Value == sample.value, "Feed elapsed before acknowledgment");
                index++;
            }
            finally
            {
                if (suspend && rex) rex.enabled = enabled;
            }
        }
    }
}
