#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    // Terminal local host only. Each arm uses a fresh roster. We stage the death,
    // settled pose and initial needs, never the brain's decision or its target.
    internal static class WildlifeMealCheck
    {
        // Archive 1843264534, first flagged Feed at 454.18 s. Root positions,
        // not ground points. The archived intended direction is not a root yaw.
        private static readonly Vector3 Shore = new Vector3(-13.992f, -.531f, 75.131f);
        private static readonly Vector3 Submerged = new Vector3(-13.484f, -2.690f, 70.172f);
        private static readonly Vector3 Runway = new Vector3(-44, 150, 32);
        private const float InitialThirst = .313f;

        internal static IEnumerator<object> Run(PrototypeHuntTarget[] animals, string arm)
        {
            if (!Debug.isDebugBuild || !PrototypePlayer.DevelopmentCheatsEnabled ||
                !NetworkServer.active || NetworkServer.listen || PrototypePlayer.Active.Count != 1)
                throw new InvalidOperationException("Meal check requires an isolated development host");
            if (arm != "submerged" && arm != "relocated" && arm != "reachable" && arm != "sated")
                throw new ArgumentException("Unknown meal case", nameof(arm));

            PrototypeHuntTarget hunter = null, prey = null;
            foreach (var actor in animals)
            {
                if (!actor || !actor.isServer || actor.netId == 0 || actor.IsDead || actor.Animal == null)
                    throw new InvalidOperationException("Expected a fresh living server roster");
                // Stable selection regardless of FindObjectsSortMode.None.
                string species = actor.GetComponent<PrototypeCarcass>().SpeciesKey;
                if (species == "Raptor" && (!hunter || actor.netId < hunter.netId)) hunter = actor;
                if (species == "Compsognathus" && (!prey || actor.netId < prey.netId)) prey = actor;
            }
            if (!hunter || !prey) throw new InvalidOperationException("Missing Raptor or Compsognathus");
            foreach (var actor in animals)
            {
                if (actor == hunter || actor == prey) continue;
                actor.enabled = false;
                actor.Animal.Remove();
                actor.GetComponent<CharacterController>().enabled = false;
            }

            var trial = new Trial(hunter, prey, arm);
            try
            {
                foreach (var tick in trial.Observe()) yield return tick;
            }
            finally { trial.Cleanup(); }
        }

        private sealed class Trial
        {
            private readonly PrototypeHuntTarget hunter, prey;
            private readonly PrototypeCarcass cargo;
            private readonly PrototypeCreatureRagdoll rig;
            private readonly CharacterController motor;
            private readonly string arm, identity;
            private readonly int original;
            private readonly float stop, wallDeadline;
            private readonly List<Rigidbody> held = new List<Rigidbody>();
            private GameObject runway;
            private Vector3 site;
            private Wildlife Brain => hunter.Animal;
            private bool Deferred => Brain.IsMealDeferred(prey.Animal);
            private float Gap => Vector3.Distance(hunter.transform.position, prey.transform.position);
            private bool Selected => Brain.State == Wildlife.Activity.Feed && Brain.SampleTargetId == prey.netId;
            private bool Eating => Brain.Meal == Wildlife.Activity.Feed;
            private int Value(int servings) => Mathf.Max(1, Mathf.RoundToInt(original * (.75f - servings * .15f)));

            internal Trial(PrototypeHuntTarget hunter, PrototypeHuntTarget prey, string arm)
            {
                this.hunter = hunter;
                this.prey = prey;
                this.arm = arm;
                motor = hunter.GetComponent<CharacterController>();
                cargo = prey.GetComponent<PrototypeCarcass>();
                rig = prey.GetComponent<PrototypeCreatureRagdoll>();
                identity = cargo.CargoId;
                original = cargo.Value;
                float length = hunter.GetComponent<PrototypeCarcass>().BodyLengthMetres;
                stop = Mathf.Clamp(length * .24f, .55f, 2.65f) +
                    prey.GetComponent<CharacterController>().radius + .35f;
                wallDeadline = Time.realtimeSinceStartup + 60;
            }

            private string Snapshot() => FormattableString.Invariant(
                $"meal-check {arm} t={Time.time:F3} actor={hunter.netId} siteId={prey.netId} pos={hunter.transform.position:F3} site={prey.transform.position:F3} gap={Gap:F4} stop={stop:F3} hunger={Brain.Hunger:F4} thirst={Brain.Thirst:F4} needs={Brain.NeedsAttention} mode={hunter.SampleMovementMode} state={Brain.State} target={Brain.SampleTargetId} walking={Brain.Walking} meal={Brain.Meal} deferred={Deferred} value={cargo.Value} edible={cargo.Edible}");

            private void Require(bool condition, string message)
            {
                if (!condition) throw new InvalidOperationException(message + " " + Snapshot());
            }

            private void Evidence(string message) => Debug.Log(message + " " + Snapshot());

            private void Stage(bool dry, bool first)
            {
                var start = dry ? Runway + Vector3.up * .08f : Shore;
                site = dry ? start + Vector3.right * 4.985f : Submerged;
                if (dry)
                {
                    runway = new GameObject("Isolated meal control runway");
                    runway.transform.position = Runway + Vector3.down * .5f;
                    runway.AddComponent<BoxCollider>().size = new Vector3(40, 1, 20);
                }
                Vector3 forward = site - start;
                forward.y = 0;
                var rotation = Quaternion.LookRotation(forward);
                motor.enabled = false;
                hunter.transform.SetPositionAndRotation(start, rotation);
                motor.enabled = true;
                if (first)
                {
                    Require(rig && !string.IsNullOrEmpty(identity) && Value(0) > Value(1), "Invalid fresh cargo");
                    var otherMotor = prey.GetComponent<CharacterController>();
                    otherMotor.enabled = false;
                    prey.transform.SetPositionAndRotation(site, rotation);
                    Physics.SyncTransforms();
                    prey.WildBite(prey.MaxHealth);
                    Require(prey.IsDead && rig.IsActive, "Staged wildlife death failed");
                    foreach (var body in prey.GetComponentsInChildren<Rigidbody>(true))
                    {
                        if (body.isKinematic) continue;
                        body.linearVelocity = Vector3.zero;
                        body.angularVelocity = Vector3.zero;
                        body.isKinematic = true;
                        held.Add(body);
                    }
                    rig.Relocate(site, rotation);
                }
                else
                {
                    // This fixture holds the entire corpse kinematic. Move its hierarchy
                    // together from the Transform side so Wildlife.Feet sees the new
                    // site in this very frame. Rigidbody writes alone left the old
                    // Transform visible at the same-frame geometry check.
                    foreach (var body in prey.GetComponentsInChildren<Rigidbody>(true))
                        Require(body.isKinematic, "Cannot stage a moving articulation");
                    prey.transform.SetPositionAndRotation(site, rotation);
                }
                Physics.SyncTransforms();
                if (!first)
                {
                    Evidence($"Pinned relocation expected={site:F3} physics={cargo.Body.position:F3}");
                    Require(Vector3.Distance(cargo.Body.position, site) < .02f &&
                        Vector3.Distance(prey.transform.position, site) < .02f, "Relocation pose mismatch");
                }
                Require(Vector3.Distance(hunter.transform.position, start) < .02f &&
                    Gap > stop + .15f && Gap < 6 && cargo.Body.isKinematic, "Invalid approach geometry");
                CheckCargo(0);
                var eye = hunter.transform.position + Vector3.up * Mathf.Min(motor.height * .64f, 2);
                var aim = prey.transform.position + Vector3.up * .36f;
                if (Physics.Linecast(eye, aim, out var hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    && !hit.transform.IsChildOf(prey.transform))
                    throw new InvalidOperationException("Ineligible setup, sight blocked by " + hit.transform.name + " " + Snapshot());
            }

            private void CheckCargo(int servings)
            {
                Require(Time.realtimeSinceStartup < wallDeadline, "Wall timeout");
                Require(prey.IsDead && cargo.Body.isKinematic && cargo.Edible &&
                    cargo.CargoId == identity && cargo.Value == Value(servings)
                    && !cargo.IsAttached && !cargo.IsDelivered && !cargo.IsSecured
                    && Vector3.Distance(prey.transform.position, site) < .02f, "Unexpected remains change");
            }

            private void CheckTick()
            {
                Require(hunter.isActiveAndEnabled && !hunter.IsDead && motor.enabled &&
                    hunter.SampleMovementMode == "Ecology" && !hunter.WaitingInCover,
                    "No active Ecology decision");
                Require(hunter.Meal == Brain.Meal, "Host meal pose mismatch");
                Require(Brain.Thirst < .72f, "Competing thirst");
            }

            private IEnumerable<object> AwaitDeferral(string phase)
            {
                float start = Time.time, initialThirst = Brain.Thirst;
                bool selected = false, walked = false;
                Require(!Deferred, "Already deferred before " + phase);
                while (!Deferred)
                {
                    yield return null;
                    CheckTick();
                    CheckCargo(0);
                    Require(Brain.Hunger == 1f && Brain.NeedsAttention && !Eating, "Submerged meal or lost hunger");
                    if (Selected && !selected)
                    {
                        selected = true;
                        Evidence(phase + " eligible Feed decision");
                    }
                    if (Selected && Brain.Walking && !walked)
                    {
                        walked = true;
                        Evidence(phase + " walking without consumption");
                    }
                    Require(selected || Time.time - start < 2, phase + " never selected eligible remains");
                    Require(Time.time - start < 15, phase + " no deferral");
                }
                Require(selected && walked && !Selected && Brain.State == Wildlife.Activity.Rest &&
                    Brain.Thirst > initialThirst && Time.time - start >= 4.99f, phase + " invalid deferral");
                Evidence(phase + " deferred, remains unchanged");
            }

            private IEnumerable<object> HoldUntilExpiry()
            {
                Require(Deferred, "Missing cooldown before hold");
                float start = Time.time;
                float thirst = Brain.Thirst;
                Vector3 position = hunter.transform.position;
                bool previous = hunter.enabled;
                try
                {
                    Evidence("Staged Update suspension for expiry only, no autonomous movement or aging during hold");
                    hunter.enabled = false;
                    while (Deferred)
                    {
                        yield return null;
                        CheckCargo(0);
                        Require(Brain.Thirst == thirst && Brain.Hunger == 1f && !Eating &&
                            Vector3.Distance(position, hunter.transform.position) < .02f, "Expiry hold drifted");
                        Require(Time.time - start < 13, "Deferral failed to expire");
                    }
                    Require(Time.time - start >= 11.99f && Time.time - start <= 12.01f + Time.deltaTime,
                        "Unexpected cooldown duration");
                }
                finally { hunter.enabled = previous; }
                Evidence("Cooldown expired at unchanged site, Update restored");
            }

            private IEnumerable<object> Reachable(bool sated)
            {
                float start = Time.time, initialGap = Gap, initialThirst = Brain.Thirst;
                bool selected = false, walked = false, eating = false;
                float mealSeconds = 0;
                while (true)
                {
                    yield return null;
                    CheckTick();
                    Require(!Deferred, "Dry site incorrectly deferred");
                    if (sated)
                    {
                        CheckCargo(0);
                        Require(Brain.State != Wildlife.Activity.Feed && !Eating && !Brain.NeedsAttention &&
                            Brain.Hunger < .67f, "Sated predator attempted a meal");
                        if (Time.time - start < 3) continue;
                        Require(Brain.Hunger > .1f && Brain.Thirst > initialThirst, "Inactive sated control");
                        Evidence("Sated control aged without selecting or eating");
                        yield break;
                    }

                    if (Brain.Hunger < .2f)
                    {
                        CheckCargo(1);
                        Require(selected && walked && eating && !Eating && !Brain.NeedsAttention &&
                            Brain.State == Wildlife.Activity.Rest && Brain.Meal == Wildlife.Activity.Rest &&
                            Mathf.Abs(Brain.Hunger - .12f) < .001f && Brain.Thirst > initialThirst &&
                            mealSeconds + Time.deltaTime >= 2.399f, "No complete serving and release");
                        Evidence("Consumed exactly one serving and released");
                        yield break;
                    }
                    CheckCargo(0);
                    Require(Brain.Hunger == 1f && Brain.NeedsAttention, "Lost active hunger before serving");
                    if (Selected && !selected)
                    {
                        selected = true;
                        Evidence("Reachable eligible Feed decision");
                    }
                    if (Selected && Brain.Walking && !Eating && !walked)
                    {
                        walked = true;
                        Evidence("Reachable walking before meal");
                    }
                    if (Eating)
                    {
                        Require(Selected && walked && !Brain.Walking && Gap <= stop + .15f &&
                            initialGap - Gap >= .5f, "No real approach to stationary meal");
                        if (!eating) Evidence("Stationary meal observed after range reduction");
                        eating = true;
                        mealSeconds += Time.deltaTime;
                    }
                    else Require(!eating, "Meal ended without a serving");
                    Require(selected || Time.time - start < 2, "Dry control never eligible");
                    Require(Time.time - start < 12, "Dry control did not finish");
                }
            }

            internal IEnumerable<object> Observe()
            {
                bool wet = arm == "submerged" || arm == "relocated";
                bool sated = arm == "sated";
                Stage(!wet, true);
                Brain.ProbeNeeds(sated ? .1f : 1f, InitialThirst);
                Require(Brain.NeedsAttention == !sated && !Deferred && hunter.isActiveAndEnabled,
                    "Initial needs or host Update unavailable");
                Evidence($"Seed {Wildlife.NightSeed}, archive reference 1843264534, staged death and pinned unclaimed pose, isolated roster, live decisions");
                if (wet)
                {
                    foreach (var tick in AwaitDeferral("Initial")) yield return tick;
                    if (arm == "submerged")
                    {
                        foreach (var tick in HoldUntilExpiry()) yield return tick;
                        foreach (var tick in AwaitDeferral("Retry")) yield return tick;
                        yield break;
                    }

                    // Preserve the failed meal entry and real needs. A second ProbeNeeds
                    // would clear the very memory this arm is meant to exercise.
                    float failedAt = Time.time;
                    Require(Deferred, "Missing deferral before relocation");
                    Stage(true, false);
                    Require(!Deferred && Time.time == failedAt && Vector3.Distance(Submerged, site) > 1,
                        "Same corpse did not become available immediately at the new site");
                    Evidence("Same unclaimed cargo and predator moved to runway during cooldown");
                }
                foreach (var tick in Reachable(sated)) yield return tick;
            }

            internal void Cleanup()
            {
                foreach (var body in held)
                    if (body) body.isKinematic = false;
                if (runway) UnityEngine.Object.Destroy(runway);
            }
        }
    }
}
#endif
