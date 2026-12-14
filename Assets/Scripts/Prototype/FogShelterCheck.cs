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
    /// <summary>Isolated graphical player. A solo host stages the sighting.
    /// The live animal chooses its own cover and walks without fixture input.</summary>
    public sealed class FogShelterCheck : MonoBehaviour
    {
        private PrototypePlayer player;
        private PrototypeHuntTarget actor;
        private CharacterController motor;
        private Camera eye;
        private readonly WaitForEndOfFrame rendered = new WaitForEndOfFrame();
        private readonly List<string> evidence = new List<string>();
        private string result, folder, stage = "startup";
        private float deadline;
        private bool finished;
        private Vector3 initial, observer;
        private Vector4 bank;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartRequested()
        {
            var args = Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || !args.Contains("-csdev") || !args.Contains("-cs-fog-shelter-check")) return;
            if (Application.isBatchMode) { Debug.LogError("Fog shelter requires graphics"); Application.Quit(2); return; }
            var check = new GameObject("Fog shelter check").AddComponent<FogShelterCheck>();
            string root = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "FogShelterChecks");
            check.folder = Path.Combine(root, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff"));
            check.result = Path.Combine(root, "result.txt");
            check.deadline = Time.realtimeSinceStartup + 75;
            Application.runInBackground = true;
            check.StartCoroutine(check.Guard());
        }

        private void Update()
        {
            if (!finished && Time.realtimeSinceStartup > deadline) Finish(false, "75 second deadline");
        }

        private IEnumerator Guard()
        {
            var work = Run();
            while (!finished)
            {
                object wait;
                try
                {
                    if (!work.MoveNext()) { Finish(true, "Visible sighting, autonomous walk and grounded fog shelter"); yield break; }
                    wait = work.Current;
                }
                catch (Exception error) { Finish(false, error.ToString()); yield break; }
                yield return wait;
            }
        }

        private static void Require(bool condition, string reason)
        {
            if (!condition) throw new InvalidOperationException(reason);
        }

        private void Note(string line)
        {
            evidence.Add(line);
            Debug.Log("FogShelter " + line);
        }

        private void Finish(bool pass, string detail)
        {
            if (finished) return;
            finished = true;
            string summary = $"{(pass ? "PASS" : "FAIL")} {stage} {detail}\n{folder}\n" +
                string.Join("\n", evidence);
            try
            {
                File.WriteAllText(result, summary);
                File.WriteAllText(Path.Combine(folder, "result.txt"), summary);
            }
            catch (Exception e) { Debug.LogError(e); pass = false; }
            if (!pass) Debug.LogError(summary);
            Application.Quit(pass ? 0 : 1);
        }

        private static float Flat(Vector3 delta) => new Vector2(delta.x, delta.z).magnitude;
        private Vector3 Sensor => actor.transform.position + Vector3.up * actor.SightHeight;
        private Vector3 PlayerChest => player.transform.position + Vector3.up * (.55f * player.EyeHeight);
        private float Transmission => ForestFog.Transmission(player.ViewPosition, Sensor);
        private bool Sight => PrototypeSight.CanSee(actor.transform, Sensor, player, 22, 80);

        // Keep ordinary physical occlusion separate from the fog-aware perception call.
        private string Blocker(Vector3 from, Vector3 to)
        {
            Vector3 delta = to-from;
            foreach (var hit in Physics.RaycastAll(from, delta.normalized, delta.magnitude,
                         Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
            {
                Transform t = hit.collider.transform;
                if (!t.IsChildOf(actor.transform) && !t.IsChildOf(player.transform)) return t.name;
            }
            return null;
        }

        private Vector3 Terrain(Vector3 site)
        {
            var hit = Physics.RaycastAll(new Vector3(site.x, bank.y+5, site.z), Vector3.down, 14,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .Where(h => !h.collider.transform.IsChildOf(actor.transform) &&
                            !h.collider.transform.IsChildOf(player.transform))
                .OrderBy(h => h.distance).FirstOrDefault();
            Require(hit.collider && hit.collider.name == "North shaped forest terrain" && hit.collider is MeshCollider,
                $"Expected real northern terrain at {site:F3}, found {hit.collider?.name}");
            return hit.point;
        }

        private void Describe(string label)
        {
            Vector3 feet = actor.transform.position;
            Note($"{label} frame={Time.frameCount} time={NetworkTime.time:F4} feet={feet:F4} " +
                $"mode={actor.SampleMovementMode} goal={actor.TreeGoal} trunk={actor.CoverTrunk?.name} " +
                $"travel={Flat(feet-initial):F4} grounded={motor.isGrounded} fogHiding={actor.FogHiding} " +
                $"sight={Sight} Teye={Transmission:F5} Tchest={ForestFog.Transmission(Sensor,PlayerChest):F5} " +
                $"eyeBlock={Blocker(Sensor,player.ViewPosition) ?? "clear"} chestBlock={Blocker(Sensor,PlayerChest) ?? "clear"}");
        }

        private void Capture(string label)
        {
            var image = ScreenCapture.CaptureScreenshotAsTexture();
            Require(image, "Missing player frame");
            try
            {
                Require(image.width == Screen.width && image.height == Screen.height, "Scaled capture");
                File.WriteAllBytes(Path.Combine(folder, label+".png"), image.EncodeToPNG());
                Note($"{label}.png {image.width}x{image.height} frame={Time.frameCount}");
            }
            finally { Destroy(image); }
        }

        private void ValidateField()
        {
            Require(NetworkServer.active && !NetworkServer.listen && NetworkServer.connections.Count == 1 &&
                player && player.TreeStanding && player.TreeWhiteReady && !player.RearThreat &&
                Vector3.Distance(observer,player.ViewPosition) < .01f && eye == Camera.main &&
                Vector3.Distance(eye.transform.position,observer) < .01f, "Observer moved or host state changed");
            Require(actor && actor.isActiveAndEnabled && !actor.IsDead && motor.enabled &&
                !actor.TreeHiding && !actor.CoverTrunk && !actor.Animal.NeedsAttention,
                "Actor unavailable or competing cover/need");
        }

        private void RequireFog()
        {
            ValidateField();
            Vector3 feet = actor.transform.position;
            Vector3 ground = Terrain(feet);
            Require(actor.FogHiding && actor.SampleMovementMode == "FogHide" && actor.TreeGoal.HasValue &&
                Flat(actor.TreeGoal.Value-feet) < .1f && Flat(feet-(Vector3)bank) < bank.w &&
                motor.isGrounded && Mathf.Abs(feet.y-ground.y) < motor.stepOffset + motor.skinWidth,
                "Not planted in the first fog bank on real terrain");
            Require(Transmission <= .35f && ForestFog.Transmission(Sensor,PlayerChest) <= .35f &&
                Blocker(Sensor,player.ViewPosition) == null && Blocker(Sensor,PlayerChest) == null &&
                Vector3.Angle(actor.transform.forward,player.ViewPosition-Sensor) < 80 &&
                Vector3.Distance(Sensor,player.ViewPosition) < 22*player.Visibility && !Sight,
                "Fog concealment not isolated from solid cover, range or view cone");
        }

        private IEnumerator Run()
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(result, "RUNNING " + folder);
            Note("Staged solo host, white lamp, initial grounded poses, neutral needs and no other wildlife. " +
                "Only the production AI selects a goal and moves after release. " +
                "Sight tests target the player from the animal sensor, not the full rendered silhouette.");
            yield return null;
            var manager = FindAnyObjectByType<PrototypeSessionManager>();
            Require(manager && manager.mode == NetworkManagerMode.Offline &&
                !NetworkServer.active && !NetworkClient.active, "Expected offline scene");
            NetworkServer.listen = false;
            manager.StartHost();
            while (!NetworkClient.ready || !NetworkClient.localPlayer || !manager.Run) yield return null;
            player = NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            Require(player && player.isServer && player.isLocalPlayer && player.InShip &&
                !NetworkServer.listen && NetworkServer.connections.Count == 1, "Expected isolated host");
            manager.BeginOrEndNight(player);
            Require(manager.Run.IsNightActive, "Night did not start");
            foreach (var other in FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None))
            {
                other.enabled = false;
                if (!actor && other.GetComponent<PrototypeCarcass>().SpeciesKey == "Iguanodon") actor = other;
                else NetworkServer.Destroy(other.gameObject);
            }
            Require(actor && actor.isServer && actor.netId != 0 && !actor.IsDead && actor.Animal != null,
                "Missing fresh Iguanodon");
            stage = "real terrain placement";
            motor = actor.GetComponent<CharacterController>();
            motor.enabled = false;
            bank = ForestFog.Banks[0];
            Require(bank.x < 0 && bank.z > 0 && bank.w > 0 && ForestFog.VisualsEnabled, "Expected northwest fog");
            player.TreeWhiteLens();
            while (!player.TreeWhiteReady) yield return null;
            yield return rendered;
            Require(FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None).Length == 1,
                "Other wildlife still present");
            Vector3 centre = bank;
            // At x=-109 the bank rim (z=92) is inside Tall grass 7.
            // Stage at z=94 in the gap before Tall grass 8, on the same sight line.
            Vector3 stand = Terrain(centre - Vector3.forward * (bank.w - 2f));
            var body = player.GetComponent<CharacterController>();
            Vector3 midpoint = stand + body.center;
            Vector3 axis = Vector3.up * Mathf.Max(0, body.height * .5f - body.radius);
            var grass = Physics.OverlapCapsule(midpoint - axis, midpoint + axis + Vector3.up * .12f,
                body.radius + body.skinWidth, ~0, QueryTriggerInteraction.Collide)
                .FirstOrDefault(c => c.GetComponent<PrototypeGrass>());
            Require(!grass, $"Observer capsule at {stand:F4} intersects grass {grass?.name}");
            Vector3 start = Terrain(centre - Vector3.forward * 6.5f);
            player.TreeStage(stand + Vector3.up * .12f, start + Vector3.up * 1.6f);
            actor.transform.SetPositionAndRotation(start + Vector3.up * .15f, Quaternion.LookRotation(Vector3.back));
            Physics.SyncTransforms();
            motor.enabled = true;
            Physics.SyncTransforms();
            // One vertical grounding move during placement. All measured travel is
            // horizontal and begins after the actor's Update is enabled below.
            motor.Move(Vector3.down * .35f);
            actor.Animal.ProbeNeeds(.2f, .2f);
            yield return new WaitForSeconds(.5f);
            yield return rendered;
            eye = Camera.main;
            Require(eye && eye.transform.IsChildOf(player.transform) && eye.GetComponentInChildren<ForestFogView>(),
                "Expected real player fog camera");
            initial = actor.transform.position;
            observer = player.ViewPosition;
            stage = "initial sighting";
            float facing = Vector3.Dot(player.LookDirection, (Sensor-observer).normalized);
            Note($"bank={bank:F3} actor={actor.netId} player={player.netId} eye={observer:F4} " +
                $"playerGround={stand:F4} actorGround={start:F4} visibility={player.Visibility:F3} " +
                $"standing={player.TreeStanding} grounded={body.isGrounded} white={player.TreeWhiteReady} " +
                $"facingDot={facing:F5} needsAttention={actor.Animal.NeedsAttention}");
            Describe("before-release");
            Capture("visible");
            Require(player.TreeStanding && player.TreeWhiteReady, "Expected standing observer outside grass with white lamp");
            Require(facing > .9f, "Observer not facing animal");
            Require(motor.isGrounded && !actor.Animal.NeedsAttention && !actor.TreeGoal.HasValue &&
                !actor.FogHiding, "Expected grounded neutral animal without cover");
            Require(Sight && Transmission > .35f && Blocker(Sensor,observer) == null &&
                Blocker(Sensor,PlayerChest) == null, "Initial sight not established");

            stage = "autonomous fog approach";
            int moving = 0;
            float travel = 0, largest = 0;
            bool walkingFrame = false;
            Vector3 previous = initial;
            Vector3? goal = null;
            double started = NetworkTime.time, next = started;
            string mode = null;
            actor.enabled = true;
            while (!actor.FogHiding)
            {
                yield return rendered;
                if (mode != actor.SampleMovementMode || NetworkTime.time >= next)
                {
                    mode = actor.SampleMovementMode;
                    Describe("approach");
                    next = NetworkTime.time + .5;
                }
                ValidateField();
                Require(NetworkTime.time - started < 12, "Autonomous approach expired");
                if (actor.SampleMovementMode == "FogApproach")
                {
                    Require(actor.TreeGoal.HasValue, "Missing AI-selected fog goal");
                    goal ??= actor.TreeGoal.Value;
                    Require(Flat(actor.TreeGoal.Value - goal.Value) < .001f, "Fog goal changed");
                    float delta = Flat(actor.transform.position-previous);
                    if (delta > 0)
                    {
                        moving++;
                        travel += delta;
                        largest = Mathf.Max(largest, delta);
                    }
                    if (!walkingFrame && travel > Flat(goal.Value-initial)*.5f)
                    {
                        Describe("walking");
                        Capture("walking");
                        walkingFrame = true;
                    }
                }
                else Require(!goal.HasValue || actor.FogHiding, "Lost shelter before planting");
                previous = actor.transform.position;
            }

            stage = "grounded fog hide";
            Describe("planted");
            Note($"movingFrames={moving} pathXZ={travel:F4}m largestStep={largest:F4}m " +
                $"netXZ={Flat(actor.transform.position-initial):F4}m elapsed={NetworkTime.time-started:F3}s");
            Require(goal.HasValue && moving > 1 && walkingFrame && travel > largest &&
                Flat(actor.transform.position - goal.Value) < .1f && Flat(initial-goal.Value) > .1f,
                "Missing continuous approach to the selected goal");
            double planted = NetworkTime.time;
            int frames = 0;
            do
            {
                RequireFog();
                frames++;
                yield return rendered;
            } while (NetworkTime.time-planted < 1);
            RequireFog();
            Describe("holding");
            Capture("sheltered");
            Note($"FogHiding observed for {NetworkTime.time-planted:F3}s over {frames+1} rendered frames. " +
                "No remote replication or independent free-roaming encounter tested.");
        }
    }
}
#endif
