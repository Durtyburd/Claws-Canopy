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
    /// <summary>Native player camera comparisons. Separate temporary contrast panels
    /// from the unobstructed forest captures. Never changes scene lighting or display mode.</summary>
    public sealed class FogCheck : MonoBehaviour
    {
        private Camera eye;
        private PrototypePlayer player;
        private Vector3 centre, origin, direction;
        private Quaternion rotation;
        private float radius, farDistance, nearTransmission, farTransmission;
        private int width, height;
        private GameObject panels;
        private Material black, white;
        private bool passed = true;
        private readonly WaitForEndOfFrame frame = new WaitForEndOfFrame();
        private readonly List<string> evidence = new List<string>();
        private string result, folder, stage = "start";
        private float deadline;
        private bool finished;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartRequested()
        {
            var args = Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || !args.Contains("-csdev") || !args.Contains("-cs-fog-check")) return;
            if (Application.isBatchMode) { Debug.LogError("Fog requires graphics"); Application.Quit(2); return; }
            var check = new GameObject("Fog check").AddComponent<FogCheck>();
            string root = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "FogChecks");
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
                    if (!work.MoveNext()) { Finish(passed, passed ? "Far contrast declined more than near in both views" : "Contrast check failed, see measurements"); yield break; }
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
            Debug.Log("Fog " + line);
        }

        private void Finish(bool pass, string detail)
        {
            if (finished) return;
            finished = true;
            ResetVisuals();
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

        private void ResetVisuals()
        {
            ForestFog.VisualsEnabled = true;
            if (panels) { panels.SetActive(false); Destroy(panels); }
            if (black) Destroy(black);
            if (white) Destroy(white);
        }

        private void OnDestroy() => ResetVisuals();

        private IEnumerator Run()
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(result, "RUNNING " + folder);
            Note("Native frames at fixed poses. Clear disables only local fog visuals. " +
                "Natural contrast uses mean absolute horizontal luma differences on matched physics-depth pairs. " +
                "Foliage and mesh edges may differ from colliders. Panel contrast uses adjacent black/white patches. " +
                "All reported contrasts are 8-bit screen luma, not physical transmittance.");
            yield return null;
            Require(ForestFog.VisualsEnabled, "Expected visuals initially enabled");
            var manager = FindAnyObjectByType<PrototypeSessionManager>();
            Require(manager && manager.mode == NetworkManagerMode.Offline && !NetworkServer.active &&
                !NetworkClient.active, "Offline scene required");
            NetworkServer.listen = false;
            manager.StartHost();
            while (!NetworkClient.ready || !NetworkClient.localPlayer || !manager.Run) yield return null;
            player = NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            Require(player && player.isLocalPlayer && player.isServer && player.InShip && !NetworkServer.listen &&
                NetworkServer.connections.Count == 1, "Expected single local host");
            manager.BeginOrEndNight(player);
            Require(manager.Run.IsNightActive, "Deployment failed");
            foreach (var animal in FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None))
                animal.enabled = false;
            yield return new WaitForSeconds(.5f);
            Require(player.ApplyDevelopmentAction(0) && player.SetDevelopmentFlashlight(true), "Cannot stage flight and white lamp");
            eye = Camera.main;
            Require(eye && eye.transform.IsChildOf(player.transform), "Expected local player camera");
            width = Screen.width;
            height = Screen.height;
            Vector4 bank = ForestFog.Banks[0];
            centre = new Vector3(bank.x, bank.y, bank.z);
            radius = bank.w;
            Require(radius > 0, "Missing first fog bank");
            Note($"centre={centre:F3} radius={radius:F3} resolution={width}x{height} live light, wildlife decisions suspended");
            foreach (bool inside in new[] { false, true })
            {
                stage = inside ? "inside" : "near";
                ChooseView(inside);
                Require(player.StageDevelopmentView(origin - Vector3.up * player.EyeHeight,
                    origin + direction * 20 - Vector3.up * 6), "Camera placement failed");
                yield return new WaitForSeconds(.4f);
                yield return frame;
                rotation = eye.transform.rotation;
                Require(Vector3.Distance(eye.transform.position, origin) < .01f &&
                    Vector3.Angle(eye.transform.forward, (direction * 20 - Vector3.up * 6).normalized) < .1f &&
                    player.Weather.Immersion == 0, "Incorrect eye pose or underwater");
                origin = eye.transform.position;
                Vector3 nearPoint = NearPoint();
                Vector3 farPoint = farCard = FarPoint();
                nearTransmission = ForestFog.Transmission(origin, nearPoint);
                farTransmission = ForestFog.Transmission(origin, farPoint);
                Note($"{stage} eye={origin:F3} direction={direction:F3} near={nearPoint:F3} far={farPoint:F3} " +
                    $"Tnear={nearTransmission:F5} Tfar={farTransmission:F5}");
                Require(nearTransmission > farTransmission && nearTransmission <= 1 && farTransmission >= 0,
                    "Expected greater attenuation through bank");

                var near = new List<int>();
                var far = new List<int>();
                DepthSamples(near, far);
                ForestFog.VisualsEnabled = false;
                yield return frame;
                yield return frame;
                var clear = Capture("forest-clear");
                ForestFog.VisualsEnabled = true;
                yield return frame;
                yield return frame;
                var fog = Capture("forest-fog");
                float nc = Contrast(clear, near), fc = Contrast(clear, far);
                Compare("forest", nc, fc, Contrast(fog, near), Contrast(fog, far));

                // Known opaque patches are present only for this second, labelled pair.
                panels = new GameObject("Temporary contrast panels");
                Vector3 n = Card(nearPoint), f = Card(farPoint);
                ForestFog.VisualsEnabled = false;
                yield return frame;
                yield return frame;
                var control = Capture("panels-clear");
                ForestFog.VisualsEnabled = true;
                yield return frame;
                yield return frame;
                var muted = Capture("panels-fog");
                Compare("panels", CardContrast(control,n), CardContrast(control,f),
                    CardContrast(muted,n), CardContrast(muted,f));

                panels.SetActive(false);
                Destroy(panels);
                yield return frame;
                yield return frame;
                var restored = Capture("forest-restored");
                Compare("restored forest", nc, fc, Contrast(restored, near), Contrast(restored, far));
                Require(ForestFog.VisualsEnabled && !panels && NetworkServer.connections.Count == 1 && !NetworkServer.listen, "Reset failed");
            }
            Note("Restored VisualsEnabled=true. No targets in natural frames. No ship or remote-peer test.");
        }

        // Fixed HUD survey line. Only the measurement card may shift laterally
        // or vertically if a foreground collider blocks the straight-ahead chord.
        private Vector3 farCard;

        private void ChooseView(bool inside)
        {
            // Clear the tall noncolliding ferns while keeping foreground ground within 5 m.
            origin = centre + Vector3.up * 1.05f - Vector3.forward * (inside ? 0 : radius);
            direction = Vector3.forward;
            farDistance = centre.z + radius + 2 - origin.z;
            Require(farDistance > 0 && !Physics.CheckSphere(origin, .1f, ~0, QueryTriggerInteraction.Ignore),
                "Blocked survey eye");
        }

        private Vector3 FarPoint()
        {
            for (int up = 0; up <= 4; up++)
                for (int shift = 0; shift <= 10; shift++)
                {
                    int lateral = (shift+1)/2 * (shift%2 == 0 ? -1 : 1);
                    Vector3 to = direction * farDistance + Vector3.right * lateral + Vector3.up * up;
                    if (Physics.CheckSphere(origin, .05f, ~0, QueryTriggerInteraction.Ignore) ||
                        Physics.Raycast(origin, to.normalized, to.magnitude, ~0, QueryTriggerInteraction.Ignore)) continue;
                    var v = eye.WorldToViewportPoint(origin + to);
                    if (v.x < .25f || v.x > .75f || v.y < .55f || v.y > .8f) continue;
                    if (!Physics.Raycast(origin, (to + eye.transform.right * farDistance * .025f).normalized,
                            to.magnitude, ~0, QueryTriggerInteraction.Ignore) &&
                        !Physics.Raycast(origin, (to - eye.transform.right * farDistance * .025f).normalized,
                            to.magnitude, ~0, QueryTriggerInteraction.Ignore)) return origin + to;
                }
            throw new InvalidOperationException("No clear panel ray beyond first bank");
        }

        private Vector3 NearPoint() => eye.ViewportToWorldPoint(new Vector3(.67f,.76f,2.3f));

        private Color32[] Capture(string label)
        {
            Require(Camera.main == eye && Vector3.Distance(eye.transform.position, origin) < .001f &&
                Quaternion.Angle(rotation,eye.transform.rotation) < .05f && player.IsAlive &&
                player.Weather.Immersion == 0, "View changed " + label);
            Require(Mathf.Approximately(ForestFog.Transmission(origin,NearPoint()),nearTransmission) &&
                Mathf.Approximately(ForestFog.Transmission(origin,farCard),farTransmission),
                "Visual toggle affected simulation");
            var mist = eye.GetComponentInChildren<ForestFogView>();
            Require(mist && mist.GetComponent<MeshRenderer>().enabled == ForestFog.VisualsEnabled,
                "Fog surface did not follow toggle");
            var image = ScreenCapture.CaptureScreenshotAsTexture();
            Require(image, "Missing rendered frame");
            try
            {
                Require(image.width == width && image.height == height, "Resolution changed");
                File.WriteAllBytes(Path.Combine(folder,stage+"-"+label+".png"), image.EncodeToPNG());
                Note($"{stage}-{label} frame={Time.frameCount}");
                return image.GetPixels32();
            }
            finally { Destroy(image); }
        }

        // Select pairs only by screen position and world collision geometry.
        // Stay clear of the corner HUD, centre reticle and lower-right torch.
        private void DepthSamples(List<int> near, List<int> far)
        {
            int step = Mathf.Max(2, height / 140);
            double nearT = 0, farT = 0;
            for (int y = height / 6; y < height * .8f; y += step)
                for (int x = width / 4; x + step < width * .75f; x += step)
                {
                    if ((x > width * .54f && y < height * .48f) ||
                        (Mathf.Abs(x - width/2) < step + 16 && Mathf.Abs(y - height/2) < 16)) continue;
                    int a = Zone(x, y, out float ta);
                    if (a == 0 || Zone(x+step, y, out float tb) != a) continue;
                    var list = a == 1 ? near : far;
                    list.Add(y*width + x);
                    list.Add(y*width + x + step);
                    if (a == 1) nearT += ta + tb; else farT += ta + tb;
                }
            Note($"{stage} horizontal step={step}px foreground <=5m pairs={near.Count/2} " +
                $"meanT={nearT/near.Count:F4} beyond-bank pairs={far.Count/2} meanT={farT/far.Count:F4}");
        }

        private int Zone(int x, int y, out float transmission)
        {
            transmission = 0;
            var ray = eye.ScreenPointToRay(new Vector3(x+.5f,y+.5f,0));
            if (!Physics.Raycast(ray,out var hit,eye.farClipPlane,Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore) || hit.collider.transform.IsChildOf(player.transform)) return 0;
            transmission = ForestFog.Transmission(origin,hit.point);
            if (Vector3.Distance(origin,hit.point) <= 5) return 1;
            Vector3 offset = hit.point-centre;
            offset.y = 0;
            // Only beyond the far half of the bank on a ray that actually crosses
            // dense fog. .35 is the current PrototypeSight cutoff.
            return offset.z > 0 && offset.magnitude > radius && transmission <= .35f ? 2 : 0;
        }

        private static float Luma(Color32 pixel) => .2126f*pixel.r + .7152f*pixel.g + .0722f*pixel.b;

        private static float Contrast(Color32[] pixels, List<int> mask)
        {
            double sum = 0;
            for (int i = 0; i < mask.Count; i += 2)
                sum += Mathf.Abs(Luma(pixels[mask[i]]) - Luma(pixels[mask[i+1]]));
            return mask.Count == 0 ? float.NaN : (float)(sum * 2 / mask.Count);
        }

        // Use an opaque surface with a URP depth pass. Its emissive
        // tint avoids using an extra light, even for the card beyond lamp range.
        private Vector3 Card(Vector3 position)
        {
            if (!white)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                Require(shader && shader.isSupported, "Missing opaque card shader");
                black = new Material(shader);
                black.SetColor("_BaseColor", Color.black);
                black.SetFloat("_Smoothness",0);
                white = new Material(black);
                white.SetColor("_BaseColor",Color.white);
                white.EnableKeyword("_EMISSION");
                white.SetColor("_EmissionColor",Color.white * .7f);
            }
            Vector3 screen = eye.WorldToScreenPoint(position);
            float half = screen.z * Mathf.Tan(eye.fieldOfView * .5f * Mathf.Deg2Rad) * .028f;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                var patch = GameObject.CreatePrimitive(PrimitiveType.Cube);
                patch.GetComponent<Collider>().enabled = false;
                patch.transform.SetParent(panels.transform, false);
                patch.transform.SetPositionAndRotation(position + eye.transform.right * (sign * half), rotation);
                patch.transform.localScale = new Vector3(2*half, 2*half, .005f);
                var renderer = patch.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = sign > 0 ? white : black;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            Note($"{stage} card centre screen={screen:F2} patch half-width={height*.014f:F2}px");
            return screen;
        }

        private float CardContrast(Color32[] pixels, Vector3 centrePixel)
        {
            int x = Mathf.RoundToInt(centrePixel.x), y = Mathf.RoundToInt(centrePixel.y);
            int d = Mathf.RoundToInt(.014f * height);
            int r = Mathf.Max(1, d/3);
            double sum = 0;
            for (int j = -r; j <= r; j++)
                for (int i = -r; i <= r; i++)
                {
                    int k = (y+j)*width+x+i;
                    sum += Luma(pixels[k+d])-Luma(pixels[k-d]);
                }
            return (float)(sum/((2*r+1)*(2*r+1)));
        }

        private void Compare(string label, float nearClear, float farClear, float nearFog, float farFog)
        {
            float nearRatio = nearFog/nearClear, farRatio = farFog/farClear;
            bool ok = nearClear > 0 && farClear > 0 && nearFog > 0 && farFog >= 0 &&
                float.IsFinite(nearRatio) && float.IsFinite(farRatio) && farRatio < 1 && farRatio < nearRatio;
            passed &= ok;
            Note($"{stage} {label} {(ok ? "PASS" : "FAIL")} near={nearClear:F4}->{nearFog:F4} retained={nearRatio:P2} " +
                $"far={farClear:F4}->{farFog:F4} retained={farRatio:P2}");
        }
    }
}
#endif
