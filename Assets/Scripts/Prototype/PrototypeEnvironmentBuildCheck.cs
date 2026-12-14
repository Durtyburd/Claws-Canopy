using System;
using System.Collections;
using System.IO;
using Mirror;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Explicit development-player environment review: -csdev -cs-environment-check. Starts a real
    /// host and captures the hero section using normal night lighting and the white flashlight.
    /// A separately labelled neutral-light inspection exposes geometry/color defects hidden by night.
    /// Never runs in the Editor or normal play; output is EnvironmentChecks beside the executable.
    /// Numerical PASS proves startup/capture/reference integrity, not visual or frame-rate acceptance.
    /// </summary>
    public sealed class PrototypeEnvironmentBuildCheck : MonoBehaviour
    {
        private string _output;
        private bool _neutral, _wildlife;

        // Only suppress the debug panel during explicit standalone art captures.
        public static bool ShowEquipment { get; private set; }
        public static bool HideInspectionHud { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartRequested()
        {
            bool wildlife=Array.Exists(Environment.GetCommandLineArgs(),a=>a=="-cs-wildlife-check");
            if (Application.isEditor || !Debug.isDebugBuild || !PrototypePlayer.DevelopmentCheatsEnabled ||
                !wildlife && !Array.Exists(Environment.GetCommandLineArgs(), arg => string.Equals(arg, "-cs-environment-check", StringComparison.OrdinalIgnoreCase))) return;
            var check = new GameObject("Explicit environment inspection").AddComponent<PrototypeEnvironmentBuildCheck>();
            check._wildlife=wildlife;
            bool observer=wildlife && Array.Exists(Environment.GetCommandLineArgs(),a=>a=="-cs-observe");
            if (wildlife) HideInspectionHud=true;
            check._output = Path.Combine(Directory.GetParent(Application.dataPath).FullName, observer ? "ObserverChecks" : wildlife && WildlifeCheck.StrideOnly && Array.IndexOf(Environment.GetCommandLineArgs(),"-cs-haul-check")>=0 ? "HaulChecks" : wildlife && WildlifeCheck.StrideOnly ? "StrideChecks" : wildlife ? "WildlifeChecks" : "EnvironmentChecks");
            if (wildlife && WildlifeCheck.MealCase!=null)
                check._output=Path.Combine(Directory.GetParent(Application.dataPath).FullName,"MealChecks",WildlifeCheck.MealCase);
            else if (wildlife) check._output = WildlifePairEvidence.Route(check._output);
            Directory.CreateDirectory(check._output);
            File.WriteAllText(Path.Combine(check._output, "result.txt"), "RUNNING " + DateTime.UtcNow.ToString("O"));
            Application.runInBackground = true;
            check.StartCoroutine(check.Guarded());
        }

        private IEnumerator Guarded()
        {
            var work = _wildlife ? WildlifeCheck.Run(_output) : Execute();
            while (true)
            {
                object next;
                try { if (!work.MoveNext()) break; next = work.Current; }
                catch (Exception error) { Finish(false, error.ToString()); yield break; }
                yield return next;
            }
            if (_wildlife && WildlifeCheck.MealCase!=null)
            {
                Finish(true,"Meal check " + WildlifeCheck.MealCase);
                yield break;
            }
            Finish(true, _output.EndsWith("HaulChecks") ? "Six species, hand and reel traction, joint gaps and forward travel" : _output.EndsWith("ObserverChecks") ? "Remote death, feeding, release and salvage 90 -> 68 -> 54" : _wildlife && WildlifeCheck.StrideOnly ? "Compy controller cleared both riverbanks and redwood 032 test poses" : _wildlife ? "Host wildlife movement, flyer, water, feeding, six death rigs, crew fall and reset" : "Real Windows host/night; persistent hero/border meshes; night trail/ferns/river captures and separately labelled neutral-light art inspection. Visual quality and FPS require review.");
        }

        private IEnumerator Execute()
        {
            var manager = FindAnyObjectByType<PrototypeSessionManager>(); Require(manager != null, "Session manager missing");
            manager.StartHost(); float timeout = Time.realtimeSinceStartup + 15;
            while ((PrototypePlayer.Active.Count == 0 || !NetworkClient.ready) && Time.realtimeSinceStartup < timeout) yield return null;
            Require(PrototypePlayer.Active.Count == 1, "Host player did not initialize");
            var player = PrototypePlayer.Active[0];
            yield return new WaitForSeconds(0.6f);
            HideInspectionHud = true;
            Require(player.InShip,"Crew did not spawn in orbit");
            ScreenCapture.CaptureScreenshot(Path.Combine(_output,"environment-shop.png"));
            yield return new WaitForSeconds(0.5f);
            manager.BeginOrEndNight(player);
            yield return new WaitForSeconds(0.5f);
            Require(manager.Run.IsNightActive, "Night did not start");
            Require(player.ApplyDevelopmentAction(0) && player.SetDevelopmentFlashlight(true), "Inspection flight/light unavailable");
            player.ApplyDevelopmentAction(1);
            var shuttle = PrototypeDeliveryBay.Pod;
            foreach (string site in new[]{"pod","pad","console"})
            {
                bool pod = site=="pod";
                if (site=="console")
                    Require(player.StageDevelopmentView(shuttle+new Vector3(0,-0.4f,-1),shuttle+new Vector3(0,2.24f,1.15f)),"Cannot frame console");
                else Require(player.StageDevelopmentView(pod ? shuttle+new Vector3(0,0.25f,6.5f) : new Vector3(3,3,6),
                    pod ? shuttle+new Vector3(0,1.45f,-1) : new Vector3(11,0,0)),"Cannot frame "+site);
                yield return new WaitForSeconds(0.6f);
                ScreenCapture.CaptureScreenshot(Path.Combine(_output,"environment-"+site+".png"));
                yield return new WaitForSeconds(0.45f);
            }
            Require(player.StageDevelopmentView(new Vector3(1,2,12),new Vector3(11,5,0)),"Cannot frame launch");
            Require(manager.DebugSpawnTarget(player,false,true,new Vector3(11,0,0)),"Cannot stage cargo");
            yield return new WaitForSeconds(0.45f);
            int balance = manager.Run.Cash;
            PrototypeDeliveryBay.Current.Launch(manager.Run);
            Require(manager.Run.Cash>balance,"Windows pad did not credit the carcass");
            yield return new WaitForSeconds(1.82f);
            ScreenCapture.CaptureScreenshot(Path.Combine(_output,"environment-launch.png"));
            yield return new WaitForSeconds(0.5f);
            HideInspectionHud = false;
            var hero = GameObject.Find("Approved redwood and fern forest");
            Require(hero != null && GameObject.Find("Distant redwoods") != null, "Hero section or perimeter missing from package");
            var batches = hero.GetComponent<ForestInstances>();
            Require(batches != null && batches.TreesDrawn > batches.SecondTreesDrawn && batches.SecondTreesDrawn > 0 && batches.FernsDrawn > 0, "Missing instanced redwoods or ferns");
            int geometry = 0;
            foreach (var filter in hero.GetComponentsInChildren<MeshFilter>())
            {
                Require(filter.sharedMesh != null && filter.sharedMesh.vertexCount > 0, "Hero mesh was lost in serialization"); geometry++;
            }
            Require(geometry >= 8, "Hero vegetation batching is unexpectedly empty");
            Require(GameObject.Find("Supplied camp compound") == null, "Rejected camp still present");
            var meadow = hero.GetComponent<ForestMeadow>();
            Require(meadow && meadow.VisibleSites > 0, "No meadow cells drawn");
            var grass = hero.GetComponentsInChildren<PrototypeGrass>();
            Require(grass.Length > 50, "Forest cover expansion missing");
            // Select a real large shelter with an unobstructed approach for the review.
            Vector3 shelterEye = default, shelterAim = default;
            float closest = float.MaxValue;
            foreach (var patch in grass)
            {
                var volume = patch.GetComponent<BoxCollider>();
                if (!volume || volume.size.x<5) continue;
                Vector3 site = patch.transform.position;
                var candidate = site - Vector3.forward*10 + Vector3.right*3;
                float distance = Vector3.Distance(candidate,new Vector3(15,0,105));
                if (distance>=closest || !Physics.Raycast(candidate+Vector3.up*12,Vector3.down,out var soil,
                    30,~0,QueryTriggerInteraction.Ignore) || !soil.collider.name.Contains("terrain")) continue;
                if (Physics.Linecast(soil.point+Vector3.up*1.6f,site+Vector3.up,~0,QueryTriggerInteraction.Ignore)) continue;
                closest=distance; shelterEye=soil.point+Vector3.up*0.15f; shelterAim=site+Vector3.up;
            }
            Require(closest<float.MaxValue,"No open sightline to a large grass bed");
            var testPatch = new Bounds(Vector3.up, new Vector3(6,2,6));
            Require(PrototypeGrass.Fits(testPatch, Vector3.zero, Vector3.forward, new Vector3(1,1.5f,3), "Raptor") &&
                !PrototypeGrass.Fits(testPatch, Vector3.right*2.8f, Vector3.forward, new Vector3(1,1.5f,3), "Raptor") &&
                !PrototypeGrass.Fits(testPatch, Vector3.zero, Vector3.forward, new Vector3(5,5.6f,12), "TRex") &&
                PrototypeGrass.Fits(new Bounds(Vector3.up,Vector3.one*2), Vector3.zero, Vector3.forward,
                    new Vector3(3,4.4f,10), "Iguanodon"), "Grass footprint rules failed");
            // Probe the highest solid contact. A hidden flat support would mask the basin.
            int pools = 0;
            foreach (var surface in FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                if (surface.name != "Collected rainwater") continue;
                var corners = surface.sharedMesh.vertices;
                for (int k = 0; k < corners.Length; k += 4)
                {
                    var water = surface.transform.TransformPoint((corners[k] + corners[k+3]) * 0.5f);
                    var center = new Vector3(water.x, 2, water.z);
                    var bank = center + (center.x > -5 ? Vector3.right : Vector3.back) * 1.75f;
                    Require(Physics.Raycast(center, Vector3.down, out var bed, 3, ~0, QueryTriggerInteraction.Ignore) &&
                        Physics.Raycast(bank, Vector3.down, out var rim, 3, ~0, QueryTriggerInteraction.Ignore) &&
                        bed.collider.name.StartsWith("Dirt route") && rim.point.y - bed.point.y > 0.06f &&
                        rim.point.y - bed.point.y < 0.10f && bed.point.y < water.y && water.y < rim.point.y,
                        "Road basin collision missing at " + center + " contact " + bed.collider + " " + bed.point);
                    pools++;
                }
            }
            Require(pools == 7, "Expected seven embedded pools");
            var positions = new[] { new Vector3(2.55f, 0.22f, 18), new Vector3(-8, 0.35f, 23), new Vector3(3, 0.35f, 48) };
            var aims = new[] { new Vector3(0, 0.2f, 25), new Vector3(-15, 1.4f, 29), new Vector3(0, 2.1f, 72) };
            var names = new[] { "environment-night-trail.png", "environment-night-ferns.png", "environment-night-river.png" };
            for (int i = 0; i < names.Length; i++)
            {
                HideInspectionHud = true;
                Require(player.StageDevelopmentView(positions[i], aims[i]), "Could not stage " + names[i]);
                yield return new WaitForSeconds(0.65f);
                ScreenCapture.CaptureScreenshot(Path.Combine(_output, names[i]));
                yield return new WaitForSeconds(0.4f);
                Require(File.Exists(Path.Combine(_output, names[i])), "Capture was not written: " + names[i]);
            }
            // Capture the understory and worn loop with the same beam and exposure as gameplay.
            var floorViews = new[] {
                (label: "ambush", feet: shelterEye, aim: shelterAim),
                (label: "grove", feet: new Vector3(6.1f,0.34f,16), aim: new Vector3(15,0.75f,19)),
                (label: "north-loop", feet: new Vector3(-0.25f,0.23f,87), aim: new Vector3(-5.8f,1.15f,105)),
                (label: "ridge-rise", feet: new Vector3(10,0.29f,140.5f), aim: new Vector3(29,3.6f,148)),
                (label: "ridge-fall", feet: new Vector3(34,3.4f,148.4f), aim: new Vector3(51,1,141.5f)),
                (label: "east-bend", feet: new Vector3(65,0.29f,87), aim: new Vector3(57,3.2f,108)),
                (label: "ridge-overview", feet: new Vector3(32,17,124), aim: new Vector3(34,1,147)),
                (label: "bank", feet: new Vector3(5.1f,0.2f,56), aim: new Vector3(9,0.7f,64)),
                (label: "trail-hud", feet: new Vector3(0,0.18f,17), aim: new Vector3(0,1,32))
            };
            foreach (var view in floorViews)
            {
                HideInspectionHud = view.label != "trail-hud";
                Require(player.StageDevelopmentView(view.feet,view.aim), "Cannot stage " + view.label);
                yield return new WaitForSeconds(0.7f);
                string file = Path.Combine(_output, "environment-" + view.label + ".png");
                ScreenCapture.CaptureScreenshot(file);
                yield return new WaitForSeconds(0.4f);
                Require(File.Exists(file), "Missing floor capture " + file);
            }
            HideInspectionHud = true;
            // Capture the new access tiers from the junction and the parked driver's side.
            foreach (int x in new[] { -12, -44 })
            {
                Require(player.StageDevelopmentView(new Vector3(x, 0.22f, 38), new Vector3(-65, 1.4f, 38)), "Cannot face west");
                yield return new WaitForSeconds(0.6f);
                string shot = Path.Combine(_output, x == -12 ? "environment-west-road.png" : "environment-west-gate.png");
                ScreenCapture.CaptureScreenshot(shot);
                yield return new WaitForSeconds(0.4f);
                Require(File.Exists(shot), "Missing west access view " + shot);
            }
            Require(player.StageDevelopmentView(new Vector3(16, 1.1f, 61), new Vector3(38, 1.0f, 71)), "Cannot stage river bend");
            yield return new WaitForSeconds(0.6f);
            ScreenCapture.CaptureScreenshot(Path.Combine(_output, "environment-bend.png"));
            yield return new WaitForSeconds(0.4f);
            var landmark = GameObject.Find("Split redwood - logging trail");
            Require(landmark != null && landmark.transform.childCount == 2, "Split redwood missing");
            Require(player.StageDevelopmentView(new Vector3(1, 0.15f, 14),
                landmark.transform.position + Vector3.up * 6), "Cannot frame split tree");
            foreach (bool powered in new[] { false, true })
            {
                Require(player.SetDevelopmentFlashlight(true, powered), "Cannot stage beam comparison");
                yield return new WaitForSeconds(0.6f);
                string file = Path.Combine(_output, powered ? "environment-split-lit.png" : "environment-split-dark.png");
                ScreenCapture.CaptureScreenshot(file);
                yield return new WaitForSeconds(0.4f);
                Require(File.Exists(file), "Missing comparison " + file);
            }
            // Follow the physical banks with independent raycasts before judging the light.
            foreach (string side in new[]{"South","North"})
            {
                var bank = GameObject.Find(side+" sloping riverbank");
                Require(bank && bank.TryGetComponent<MeshCollider>(out _),"Missing "+side+" shore");
                var surface = bank.GetComponent<MeshCollider>();
                float last = -0.05f;
                for (int sample=1; sample<=30; sample++)
                {
                    float z = side=="South" ? 62+sample*0.25f : 78-sample*0.25f;
                    Require(surface.Raycast(new Ray(new Vector3(-75,1,z),Vector3.down),out var hit,5) &&
                        hit.point.y<=last+0.001f && last-hit.point.y<0.18f,side+" bank discontinuity at "+z);
                    last=hit.point.y;
                }
                Require(last < -2.6f,"Bank does not reach bed");
            }
            ShowEquipment = true;
            foreach (string site in new[]{"shore","underwater-off","underwater-lit","dark-off","dark-lit"})
            {
                bool wet=site.StartsWith("underwater");
                player.Weather.PreviewDarkness=site.StartsWith("dark");
                var at = wet ? new Vector3(-75,-2.72f,70) :
                    site=="shore" ? new Vector3(-75,0.1f,61) : new Vector3(34,3.4f,148.4f);
                var aim = wet ? new Vector3(-75,-2.5f,68.4f) :
                    site=="shore" ? new Vector3(-70,-0.55f,65) : new Vector3(52,1.4f,141.8f);
                Require(player.StageDevelopmentView(at,aim) && player.SetDevelopmentFlashlight(true,!site.EndsWith("off")),"Cannot frame "+site);
                yield return new WaitForSeconds(0.6f);
                Require(wet ? player.Weather.Immersion>0.99f : player.Weather.Immersion==0,"Wrong water state at "+site);
                ScreenCapture.CaptureScreenshot(Path.Combine(_output,"environment-"+site+".png"));
                yield return new WaitForSeconds(0.45f);
            }
            ShowEquipment=false;
            player.Weather.PreviewDarkness=false;
            // Fixed roadside sightline at three actual gameplay power settings.
            Require(player.StageDevelopmentView(new Vector3(1.5f,0.2f,16),
                new Vector3(6.8f,1,25)), "Cannot frame beam test");
            foreach (string mode in new[] { "off","red","white" })
            {
                Require(player.SetDevelopmentFlashlight(mode=="white",mode!="off"),"Cannot set beam");
                yield return new WaitForSeconds(0.5f);
                string file=Path.Combine(_output,"environment-beam-"+mode+".png");
                ScreenCapture.CaptureScreenshot(file);
                yield return new WaitForSeconds(0.4f);
                Require(File.Exists(file),"Missing beam comparison "+mode);
            }
            // Same aim, exposure and lighting for a continuous zoom comparison.
            Require(player.StageDevelopmentView(new Vector3(34,3.4f,148.4f), new Vector3(52,1.4f,141.8f)),
                "Cannot frame adjustable beam");
            foreach (var setting in new[] {0f,0.5f,1f})
            {
                float previousFocus=player.DisplayedFocus;
                Require(player.StageBeamFocus(setting),"Cannot set lamp focus");
                float until = Time.realtimeSinceStartup+3;
                bool intermediate=false;
                while (!player.BeamFocusReached(setting) && Time.realtimeSinceStartup<until)
                {
                    yield return null;
                    float travelled=Mathf.InverseLerp(previousFocus,setting,player.DisplayedFocus);
                    if (travelled>0 && travelled<1) intermediate=true;
                }
                Require(intermediate,"Focus snapped without easing");
                Require(player.BeamFocusReached(setting),"Focus failed to settle at "+setting);
                string angle = setting==0 ? "wide" : setting==1 ? "narrow" : "medium";
                ScreenCapture.CaptureScreenshot(Path.Combine(_output,"environment-focus-"+angle+".png"));
                yield return new WaitForSeconds(0.45f);
            }
            // Check the actual local UI with live campaign totals over the ridge.
            Require(player.StageBeamFocus(0.5f),"Cannot reset the lens");
            player.Menu.Toggle();
            yield return new WaitForSeconds(0.65f);
            Require(player.Menu.Open && manager.Run.IsNightActive,"Field menu or live timer missing");
            ScreenCapture.CaptureScreenshot(Path.Combine(_output,"environment-field-menu.png"));
            yield return new WaitForSeconds(0.5f);
            player.Menu.Toggle();
            // Neutral inspection is explicitly labelled and is never saved into the playable scene.
            _neutral = true;
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.52f, 0.56f, 0.6f);
            RenderSettings.ambientIntensity = 1; RenderSettings.fogColor = new Color(0.3f, 0.39f, 0.46f); RenderSettings.fogDensity = 0.003f;
            foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (light.type == LightType.Directional) { light.color = new Color(1, 0.94f, 0.83f); light.intensity = 1.2f; }
            foreach (var camera in FindObjectsByType<Camera>(FindObjectsSortMode.None))
                if (camera.enabled) camera.backgroundColor = new Color(0.35f, 0.45f, 0.55f);
            player.SetDevelopmentFlashlight(false,false);
            foreach (int x in new[] { 0,65 })
            {
                var road = GameObject.Find("Dirt route - " + (x == 0 ? "West" : "East") + " bridge");
                var span = road.transform.Find("Timber trestle");
                Require(span && span.GetComponents<BoxCollider>().Length == 2 &&
                    span.GetComponent<MeshFilter>().sharedMesh.vertexCount > 1000,"Timber crossing missing");
                var at = x == 0 ? new Vector3(-2, .3f, 55) : new Vector3(50,3.2f,64);
                Require(player.StageDevelopmentView(at,new Vector3(x,.45f,69)), "Cannot frame bridge");
                yield return new WaitForSeconds(.55f);
                string image = Path.Combine(_output, "environment-bridge-" + x + ".png");
                ScreenCapture.CaptureScreenshot(image);
                yield return new WaitForSeconds(.45f);
                Require(File.Exists(image),"Missing bridge image");
            }
            Require(player.StageDevelopmentView(positions[0], aims[0]), "Could not stage neutral inspection");
            yield return new WaitForSeconds(0.8f);
            ScreenCapture.CaptureScreenshot(Path.Combine(_output, "environment-neutral-inspection.png"));
            yield return new WaitForSeconds(0.4f);
            Require(File.Exists(Path.Combine(_output, "environment-neutral-inspection.png")), "Neutral inspection capture was not written");
            Require(player.StageDevelopmentView(new Vector3(21,2.1f,144.1f),
                new Vector3(42,7,148)), "Cannot frame neutral ridge grove");
            yield return new WaitForSeconds(0.6f);
            ScreenCapture.CaptureScreenshot(Path.Combine(_output,"environment-ridge-neutral.png"));
            yield return new WaitForSeconds(0.4f);
            HideInspectionHud = false;
        }

        private void OnGUI()
        {
            if (_neutral) GUI.Label(new Rect(18, Screen.height - 48, 900, 32), "NEUTRAL ART INSPECTION — DEVELOPMENT CAPTURE, NOT NIGHT LIGHTING");
        }
        private void Finish(bool passed, string detail)
        {
            File.WriteAllText(Path.Combine(_output, "result.txt"), (passed ? "PASS " : "FAIL ") + DateTime.UtcNow.ToString("O") + "\n" + detail);
            if (!passed) Debug.LogError(detail);
            Application.Quit(passed ? 0 : 1);
        }
        private static void Require(bool condition, string detail) { if (!condition) throw new InvalidOperationException(detail); }
    }
}
