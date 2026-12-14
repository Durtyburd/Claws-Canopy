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
    /// <summary>Isolated graphical player. Only starting poses and needs are staged.
    /// No hide decision, selected cover, movement, animation or peek is injected.</summary>
    public sealed class TreeHideCheck : MonoBehaviour
    {
        private const string Tree = "Approved playable redwood 078";
        private PrototypePlayer player;
        private PrototypeHuntTarget actor;
        private PrototypeCarcass cargo;
        private CharacterController motor;
        private Camera eye, side;
        private CapsuleCollider tree;
        private SkinnedMeshRenderer skin;
        private Transform chest, head, neck;
        private readonly WaitForEndOfFrame rendered = new WaitForEndOfFrame();
        private readonly List<string> evidence = new List<string>();
        private string result, folder, stage = "startup";
        private float deadline, radius;
        private bool finished;
        private Vector3 forward, initial;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartRequested()
        {
            var args = Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || !args.Contains("-csdev") || !args.Contains("-cs-tree-hide-check")) return;
            if (Application.isBatchMode) { Debug.LogError("Tree hiding requires graphics"); Application.Quit(2); return; }
            var check = new GameObject("Tree hide check").AddComponent<TreeHideCheck>();
            string root = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "TreeHideChecks");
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
                    if (!work.MoveNext()) { Finish(true, "Cover, peek and side capture"); yield break; }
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
            Debug.Log("TreeHide " + line);
        }

        private void Finish(bool pass, string detail)
        {
            if (finished) return;
            finished = true;
            if (side) side.enabled = false;
            if (eye) eye.enabled = true;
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

        private static bool Ground(Vector3 position, out Vector3 feet)
        {
            bool found = Physics.Raycast(position + Vector3.up * 4, Vector3.down, out var hit, 9,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            feet = hit.point;
            return found && hit.normal.y >= .8f && !hit.rigidbody && !(hit.collider is CharacterController);
        }

        private bool SeesPlayer() => PrototypeSight.CanSee(actor.transform,
            actor.transform.position + Vector3.up * actor.SightHeight, player, 22, 80);

        // Screen the initial poses only. The brain must find its own route and trunk.
        private bool StagePair(int angle, int flank)
        {
            Vector3 centre = tree.bounds.center;
            centre.y = tree.bounds.min.y;
            forward = Quaternion.Euler(0, angle, 0) * Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward) * flank;
            if (!Ground(centre - forward * 9, out var observer) ||
                !Ground(centre + forward * 9 + right * 9, out var start)) return false;
            if (Physics.CheckCapsule(observer + Vector3.up * .4f, observer + Vector3.up * 1.5f,
                .32f, ~0, QueryTriggerInteraction.Ignore)) return false;
            if (Physics.CheckCapsule(start + Vector3.up * (motor.radius + .12f),
                start + Vector3.up * (motor.height - motor.radius + .12f), motor.radius,
                ~0, QueryTriggerInteraction.Ignore)) return false;
            if (!ForestHabitat.CanStep(start, start - right * 2, motor)) return false;

            player.TreeStage(observer + Vector3.up * .12f, start + Vector3.up * 2);
            actor.transform.SetPositionAndRotation(start + Vector3.up * .1f,
                Quaternion.LookRotation(Vector3.ProjectOnPlane(observer - start, Vector3.up)));
            Physics.SyncTransforms();
            if (!SeesPlayer() || PrototypeGrass.CanAmbush(cargo)) return false;
            initial = actor.transform.position;
            Note($"Layout yaw={angle} flank={flank} standing={observer:F3} animal={initial:F3}");
            return true;
        }

        private IEnumerator Run()
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(result, "RUNNING " + folder);
            Note("Live lighting and white lens. Player eye and main-camera side inspection. " +
                "Signed capsule margins in metres, positive clears. Bone rays do not establish visible skin pixels. " +
                "Review bark shape, foliage, lighting and HUD in native PNGs.");
            yield return null;
            var manager = FindAnyObjectByType<PrototypeSessionManager>();
            Require(manager && manager.mode == NetworkManagerMode.Offline && !NetworkServer.active &&
                !NetworkClient.active, "Offline prototype session required");
            NetworkServer.listen = false;
            manager.StartHost();
            while (!NetworkClient.ready || !NetworkClient.localPlayer || !manager.Run) yield return null;
            player = NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            Require(player && player.isServer && player.isLocalPlayer && player.InShip &&
                !NetworkServer.listen && NetworkServer.connections.Count == 1, "Expected solo host");
            manager.BeginOrEndNight(player);
            Require(manager.Run.IsNightActive, "Deployment failed");
            foreach (var candidate in FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None))
            {
                candidate.enabled = false;
                if (!actor && candidate.GetComponent<PrototypeCarcass>().SpeciesKey == "Iguanodon") actor = candidate;
                else NetworkServer.Destroy(candidate.gameObject);
            }
            Require(actor && actor.Animal != null && !actor.IsDead, "Missing living Iguanodon");
            motor = actor.GetComponent<CharacterController>();
            motor.enabled = false;
            cargo = actor.GetComponent<PrototypeCarcass>();
            player.TreeWhiteLens();
            stage = "white lamp";
            while (!player.TreeWhiteReady) yield return null;
            yield return rendered;
            eye = Camera.main;
            Require(eye && eye.transform.IsChildOf(player.transform), "Missing local eye");
            var trunk = GameObject.Find(Tree);
            Require(trunk, "Missing " + Tree);
            tree = trunk.GetComponent<CapsuleCollider>();
            Require(tree && tree.enabled && !tree.isTrigger && tree.direction == 1 &&
                Vector3.Dot(tree.transform.up, Vector3.up) > .99f, "Expected upright physical redwood");
            radius = Mathf.Max(tree.bounds.extents.x, tree.bounds.extents.z);
            Note($"{Tree} collider={tree.GetInstanceID()} centre={tree.bounds.center:F3} radius={radius:F4} actor={actor.netId}");
            stage = "initial geometry";
            bool placed = false;
            for (int angle = 0; angle < 360 && !placed; angle += 45)
                placed = StagePair(angle, 1) || StagePair(angle, -1);
            Require(placed, "No clear pair layout");
            motor.enabled = true;
            Physics.SyncTransforms();
            actor.Animal.ProbeNeeds(.2f, .2f);
            yield return new WaitForSeconds(.45f);
            yield return rendered;
            skin = actor.GetComponentsInChildren<SkinnedMeshRenderer>().Single(s =>
                s.enabled && s.name == "SuppliedIguanodonSkin");
            var bones = skin.bones;
            chest = bones.FirstOrDefault(t => t && t.name == "Spine2_M");
            head = bones.FirstOrDefault(t => t && t.name == "Head_M");
            neck = bones.FirstOrDefault(t => t && t.name == "Neck1_M");
            Require(chest && head && neck && skin.sharedMesh, "Missing bound chest, neck or head");
            Require(player.TreeStanding && player.TreeWhiteReady && !actor.Animal.NeedsAttention &&
                !actor.TreeHiding && !player.RearThreat && SeesPlayer() &&
                Vector3.Dot(player.LookDirection, (initial - player.ViewPosition).normalized) > .9f,
                "Standing white-light acquisition precondition failed");
            Note($"Acquisition sight=true visibility={player.Visibility:F2} eye={eye.transform.position:F3} " +
                $"distance={Vector3.Distance(initial, player.transform.position):F3} screen={Screen.width}x{Screen.height}");
            Capture("acquisition");

            stage = "autonomous approach";
            actor.enabled = true;
            double end = NetworkTime.time + 14;
            bool approaching = false;
            string last = "";
            while (!actor.TreeHiding)
            {
                yield return rendered;
                string mode = actor.SampleMovementMode;
                if (mode != last)
                {
                    Note($"t={NetworkTime.time:F3} mode={mode} position={actor.transform.position:F3} " +
                        $"goal={actor.TreeGoal} trunk={actor.CoverTrunk?.name} seesPlayer={SeesPlayer()}");
                    last = mode;
                }
                if (mode == "TreeApproach" && actor.CoverTrunk == tree) approaching = true;
                Require(NetworkTime.time < end && player.IsAlive && !actor.IsDead, "No autonomous tree hide");
            }
            Require(approaching && actor.CoverTrunk == tree && actor.TreeGoal.HasValue &&
                actor.transform.position != initial, "Wrong cover or no observed approach");
            stage = "post-animation sampling";
            double planted = NetworkTime.time;
            Vector3 root = actor.transform.position;
            bool stable = false, hidden = false, peak = false, revealed = false;
            float maxPeek = 0, bestHead = float.NegativeInfinity, worstChest = float.NegativeInfinity;
            bool chestCovered = true;
            int samples = 0;
            // Wait for the real rise, then sample every rendered frame through the pulse.
            while (actor.TreeHiding && NetworkTime.time - planted < 2.7)
            {
                yield return rendered;
                double elapsed = NetworkTime.time - planted;
                if (!actor.TreeHiding || elapsed < .8) continue;
                Require(actor.CoverTrunk == tree && player.TreeStanding && actor.SampleMovementMode == "TreeHide" &&
                    !SeesPlayer() && eye == Camera.main && (eye.transform.position-player.ViewPosition).sqrMagnitude < .0001f,
                    "Lost planted cover or normal player camera");
                float pulse = Mathf.Abs(actor.TreePeek);
                var body = Probe(chest.position);
                var face = Probe(head.position);
                var throat = Probe(neck.position);
                samples++;
                worstChest = Mathf.Max(worstChest, body.margin);
                chestCovered &= body.screen && body.trunk;
                maxPeek = Mathf.Max(maxPeek, pulse);
                if (pulse > .9f) bestHead = Mathf.Max(bestHead, face.margin);
                bool show = body.screen && body.trunk && face.screen && face.clear;
                if (samples == 1 || pulse > .9f || !body.trunk)
                    evidence.Add($"f={Time.frameCount} hide={elapsed:F3} peek={actor.TreePeek:F3} " +
                        $"chest={body} head={face} neck={throat}");
                if (!stable && elapsed < 1.4 && pulse < .001f)
                {
                    stable = true;
                    hidden = body.screen && body.trunk && face.screen && face.trunk;
                    Capture("stable");
                    SkinSample("stable");
                }
                if (pulse > .9f && (!peak || (!revealed && show)))
                {
                    peak = true;
                    revealed = show;
                    Capture("peek");
                    SkinSample("peek");
                }
            }
            Note($"hideSamples={samples} root={root:F3} drift={Vector3.Distance(root,actor.transform.position):F4} " +
                $"stableBlocked={hidden} chestBlocked={chestCovered} peak={maxPeek:F4} " +
                $"peakHeadClear={revealed} bestPeakHeadMargin={bestHead:F4} worstChestMargin={worstChest:F4}");

            stage = "side inspection";
            // Render through the main tag for one frame. ForestInstances submits its
            // redwood meshes only to Camera.main. The player and real lamp stay put.
            side = new GameObject("Tree inspection side").AddComponent<Camera>();
            side.CopyFrom(eye);
            Vector3 centre = tree.bounds.center;
            centre.y = tree.bounds.min.y;
            Vector3 sideEye = centre + Vector3.Cross(Vector3.up, forward) * 12 - forward + Vector3.up * 1.6f;
            var aim = Vector3.Lerp(centre, actor.transform.position, .64f) + Vector3.up * 2;
            side.transform.SetPositionAndRotation(sideEye, Quaternion.LookRotation(aim-sideEye));
            eye.enabled = false;
            side.tag = "MainCamera";
            yield return rendered;
            Require(Camera.main == side, "Side camera was not main");
            Capture("side");
            Note($"Side frame={Time.frameCount} eye={sideEye:F3} hiding={actor.TreeHiding} signedPeek={actor.TreePeek:F3}");
            side.enabled = false;
            eye.enabled = true;
            Require(actor.TreeHiding, "Cover ended before side inspection");
            Require(stable && hidden && chestCovered && peak && revealed,
                "Expected stable chest/head behind trunk, screened chest throughout and visible head at peak");
        }

        private struct Sample
        {
            public bool screen, trunk, clear;
            public float margin;
            public string blocker;
            public Vector3 viewport;
            public override string ToString() =>
                $"[uv={viewport:F3} inFrame={screen} first={blocker} margin={margin:F4}]";
        }

        // Signed distance from the camera-to-joint segment to the upright capsule.
        // Minimize over the finite axis, including the rounded base near ground.
        private float Margin(Vector3 start, Vector3 end)
        {
            var centre = tree.bounds.center;
            float axis = Mathf.Max(0, tree.bounds.extents.y-radius);
            var line = end-start;
            float Distance(float y)
            {
                Vector3 diff = centre + Vector3.up*y - start;
                return (diff-line*Mathf.Clamp01(Vector3.Dot(diff,line)/line.sqrMagnitude)).magnitude;
            }
            float a = -axis, b = axis;
            for (int i = 0; i < 28; i++)
            {
                float l = Mathf.Lerp(a,b,1f/3), r = Mathf.Lerp(a,b,2f/3);
                if (Distance(l) < Distance(r)) b = r; else a = l;
            }
            return Distance((a+b)*.5f)-radius;
        }

        private Sample Probe(Vector3 point)
        {
            Vector3 origin = eye.transform.position;
            Vector3 offset = point-origin;
            Vector3 v = eye.WorldToViewportPoint(point);
            float limit = offset.magnitude;
            Collider first = null;
            foreach (var hit in Physics.RaycastAll(origin, offset.normalized, limit, ~0, QueryTriggerInteraction.Ignore))
            {
                var t = hit.collider.transform;
                if (t.IsChildOf(player.transform) || t.IsChildOf(actor.transform) || hit.distance >= limit) continue;
                first = hit.collider;
                limit = hit.distance;
            }
            return new Sample
            {
                viewport = v, margin = Margin(origin, point),
                screen = v.z > eye.nearClipPlane && v.z < eye.farClipPlane && v.x >= 0 && v.x <= 1 && v.y >= 0 && v.y <= 1,
                trunk = first == tree, clear = !first, blocker = first ? first.name : "clear"
            };
        }

        // A nearest surface sample is reported separately from the required skeleton
        // ray. It cannot prove how many head pixels survived the render pipeline.
        private void SkinSample(string label)
        {
            Require(skin.enabled && !skin.forceRenderingOff && skin.gameObject.activeInHierarchy &&
                skin.isVisible && (eye.cullingMask & (1 << skin.gameObject.layer)) != 0, "Skin not rendered");
            var baked = new Mesh();
            try
            {
                skin.BakeMesh(baked);
                Require(baked.vertexCount > 0, "Empty rendered skin");
                Vector3 nearest = default;
                float distance = float.PositiveInfinity;
                foreach (var local in baked.vertices)
                {
                    Vector3 world = skin.transform.TransformPoint(local);
                    float d = (world-head.position).sqrMagnitude;
                    if (d < distance) { distance = d; nearest = world; }
                }
                Note($"{label} frame={Time.frameCount} chest={chest.position:F3} head={head.position:F3} " +
                    $"neck={neck.position:F3} nearestSkin={nearest:F3} ray={Probe(nearest)}");
            }
            finally { Destroy(baked); }
        }

        private void Capture(string name)
        {
            var image = ScreenCapture.CaptureScreenshotAsTexture();
            Require(image, "No native frame " + name);
            try
            {
                Require(image.width == Screen.width && image.height == Screen.height, "Scaled capture");
                File.WriteAllBytes(Path.Combine(folder, name+".png"), image.EncodeToPNG());
                Note($"{name}.png frame={Time.frameCount} time={NetworkTime.time:F4} peek={actor.TreePeek:F4}");
            }
            finally { Destroy(image); }
        }
    }

    public sealed partial class PrototypePlayer
    {
        internal bool TreeStanding => ExposedOnFoot && _controller.isGrounded && !low && grassZones == 0;
        internal bool TreeWhiteReady => BeamActive && whiteLight;
        internal void TreeWhiteLens() { if (!whiteLight) CmdLamp(true); }

        internal void TreeStage(Vector3 feet, Vector3 look)
        {
            if (!isServer || !isLocalPlayer) throw new InvalidOperationException("Expected local host");
            MoveCrew(feet);
            Vector3 angles = Quaternion.LookRotation(look-ViewPosition).eulerAngles;
            _yaw = angles.y;
            _pitch = Mathf.DeltaAngle(0, angles.x);
            _sendTimer = 0;
        }
    }
}
#endif
