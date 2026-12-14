#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>Terminal, rendered Windows fixture. Launch with -csdev -cs-gait-check.
    /// Uses the local host roster and production visual driver. Staged root travel
    /// isolates animation from pathfinding, collisions and replication.</summary>
    public sealed class GaitCheck : MonoBehaviour
    {
        private static readonly (string species, string state, float walk, float run)[] Cases =
        {
            ("Raptor", "Velociraptor", 1.2f, 6.1f),
            ("Compsognathus", "Velociraptor", .65f, 5.6f), // Stalk below the 1 m/s run threshold.
            ("Pachycephalosaurus", "Pachycephalosaurus", 1.2f, 5.6f),
            ("Iguanodon", "Iguanodon", 1.2f, 4.5f),
            ("Parasaurolophus", "T-Rex", 1.2f, 4.5f),
            ("TRex", "T-Rex", 1.2f, 6.8f)
        };

        private readonly Dictionary<string, PrototypeHuntTarget> _actors = new();
        private readonly WaitForEndOfFrame _rendered = new();
        private string _folder, _result, _trace;
        private float _deadline, _previousDelta;
        private int _passed, _screens;
        private bool _finished;
        private Camera _camera;
        private RenderTexture _image;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartRequested()
        {
            var args = Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || Application.isBatchMode || Array.IndexOf(args, "-csdev") < 0 ||
                Array.IndexOf(args, "-cs-gait-check") < 0) return;
            var check = new GameObject("Gait check").AddComponent<GaitCheck>();
            check._previousDelta = Time.captureDeltaTime;
            check._deadline = Time.realtimeSinceStartup + 180;
            Application.runInBackground = true;
            check.StartCoroutine(check.Guard());
        }

        private void Update()
        {
            if (!_finished && Time.realtimeSinceStartup > _deadline) Finish(false, "180 second timeout");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private IEnumerator Guard()
        {
            var work = Run();
            while (!_finished)
            {
                try { if (!work.MoveNext()) break; }
                catch (Exception e) { Finish(false, e.ToString()); yield break; }
                yield return work.Current;
            }
            Finish(_passed == Cases.Length && _screens == Cases.Length * 4 + 2, "Review frames for foot contact.");
        }

        private IEnumerator Run()
        {
            var root = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "GaitChecks");
            _result = Path.Combine(root, "result.txt");
            _folder = Path.Combine(root, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-UTC");
            Directory.CreateDirectory(_folder);
            _trace = Path.Combine(_folder, "states.txt");
            File.WriteAllText(_result, "RUNNING " + _folder);
            yield return null;
            var manager = FindAnyObjectByType<PrototypeSessionManager>();
            Require(manager && manager.mode == NetworkManagerMode.Offline, "Expected offline prototype scene");
            NetworkServer.listen = false;
            manager.StartHost();
            float deadline = Time.realtimeSinceStartup + 15;
            while (!NetworkClient.ready || !NetworkClient.localPlayer)
            {
                Require(Time.realtimeSinceStartup < deadline, "Host initialization timeout");
                yield return null;
            }
            var player = NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            yield return new WaitForSecondsRealtime(.5f);
            Require(player && player.isServer && player.InShip && !NetworkServer.listen &&
                PrototypePlayer.Active.Count == 1, "Expected isolated host aboard ship");
            player.DeployForCheck();
            while (!manager.Run || !manager.Run.IsNightActive)
            {
                Require(Time.realtimeSinceStartup < deadline, "Deployment timeout");
                yield return null;
            }
            foreach(var animal in FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None))
                File.AppendAllText(_trace,$"spawn {animal.GetComponent<PrototypeCarcass>().SpeciesKey} {animal.transform.position:F3}\n");
            if (Array.IndexOf(Environment.GetCommandLineArgs(),"-cs-field-motion")>=0)
            {
                var roster=FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None);
                var seen=new HashSet<string>();
                var previous=new Dictionary<PrototypeHuntTarget,(Vector3 feet,Vector3[] points)>();
                var mesh=new Mesh();
                for(int tick=0;tick<60 && seen.Count<6;tick++)
                {
                    yield return new WaitForSeconds(.35f);
                    yield return _rendered;
                    foreach(var animal in roster)
                    {
                        if(!animal || animal.IsDead) continue;
                        string species=animal.GetComponent<PrototypeCarcass>().SpeciesKey;
                        if(seen.Contains(species)) continue;
                        var skin=Array.Find(animal.GetComponentsInChildren<SkinnedMeshRenderer>(),s=>s.enabled);
                        skin.BakeMesh(mesh);
                        var points=mesh.vertices;
                        var feet=animal.transform.position;
                        if(previous.TryGetValue(animal,out var last))
                        {
                            var delta=feet-last.feet;
                            delta.y=0;
                            if(delta.magnitude>.12f)
                            {
                                var clips=animal.GetComponentInChildren<Animator>().GetCurrentAnimatorClipInfo(0);
                                string clip=clips.Length>0 ? clips[0].clip.name : "";
                                float peak=0;
                                for(int n=0;n<points.Length;n++)
                                    peak=Mathf.Max(peak,skin.transform.TransformVector(points[n]-last.points[n]).magnitude);
                                if ((clip.Contains("Walk")||clip.Contains("Run")) && peak>.005f)
                                {
                                    File.AppendAllText(_trace,$"field {species} mode={animal.SampleMovementMode} travel={delta.magnitude:F3} clip={clip} peak={peak:F4}\n");
                                    seen.Add(species);
                                }
                            }
                        }
                        previous[animal]=(feet,points);
                    }
                }
                Destroy(mesh);
                _passed=seen.Count;
                Finish(_passed==6,"Autonomous travel and skin motion, no staged poses or screenshots");
                yield break;
            }
            foreach (var actor in FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None))
            {
                actor.enabled = false;
                actor.GetComponent<CharacterController>().enabled = false;
                var body = actor.GetComponent<PrototypeCarcass>();
                if (!actor.isServer || actor.IsDead || !body) continue;
                if (!_actors.TryGetValue(body.SpeciesKey, out var other) || actor.netId < other.netId)
                    _actors[body.SpeciesKey] = actor;
            }
            SetupCamera();
            Time.captureDeltaTime = .02f;
            foreach (var test in Cases)
            {
                var work = Exercise(test.species, test.state, test.walk, test.run);
                while (true)
                {
                    try
                    {
                        if (!work.MoveNext()) { _passed++; break; }
                    }
                    catch (Exception e)
                    {
                        File.AppendAllText(_trace, $"FAIL {test.species} {e}\n");
                        break;
                    }
                    yield return work.Current;
                }
                if (_actors.TryGetValue(test.species, out var previous))
                    previous.transform.position = new Vector3(0, 300, 0);
            }
            // Use a real support collider, server perception, pursuit and controller
            // for the two leapers after the isolated clip matrix has finished.
            var pad=GameObject.CreatePrimitive(PrimitiveType.Cube);
            pad.transform.position=new Vector3(0,149.5f,0);
            pad.transform.localScale=new Vector3(20,1,20);
            pad.GetComponent<Renderer>().enabled=false;
            Require(player.ApplyDevelopmentAction(0),"Cannot stage leap target");
            foreach (string key in new[]{"Raptor","Compsognathus"})
            {
                var actor=_actors[key];
                var motor=actor.GetComponent<CharacterController>();
                var start=new Vector3(0,150.06f,0);
                actor.transform.SetPositionAndRotation(start,Quaternion.identity);
                motor.enabled=true;
                Physics.SyncTransforms();
                motor.Move(Vector3.down*.2f);
                Require(motor.isGrounded && player.StageDevelopmentView(start+Vector3.forward*3.5f,start),
                    "Cannot stage ground or target for "+key);
                yield return _rendered;
                var feet=actor.transform.position;
                _camera.orthographicSize=1.7f;
                _camera.transform.position=feet+new Vector3(15,1.1f,1.5f);
                actor.ReceiveShot(1,player);
                actor.enabled=true;
                bool captured=false;
                float peak=0;
                for(int frame=0;frame<100;frame++)
                {
                    yield return _rendered;
                    if (!actor.Leaping && captured && motor.isGrounded) break;
                    if (!actor.Leaping) continue;
                    peak=Mathf.Max(peak,actor.transform.position.y-feet.y);
                    if(!captured && actor.LeapPhase>=.45f)
                    {
                        Require(actor.GetComponent<PrototypeDinosaurVisual>().LeapPoseActive,"Missing airborne pose");
                        Capture(key+"-Leap");
                        captured=true;
                    }
                }
                var displacement=actor.transform.position-feet;
                File.AppendAllText(_trace,$"{key} leap captured={captured} peak={peak:F3} delta={displacement:F3} grounded={motor.isGrounded}\n");
                Require(captured && peak>.30f && !actor.Leaping && motor.isGrounded && displacement.z>1 &&
                    displacement.z < (key=="Raptor"?2.1f:2.55f),"Leap failed "+key+" "+displacement);
                actor.enabled=false;
                motor.enabled=false;
                actor.transform.position=new Vector3(0,300,0);
            }
        }

        private IEnumerator Exercise(string species, string prefix, float walk, float run)
        {
            Require(_actors.TryGetValue(species, out var actor), "Missing living host actor");
            var visual = actor.GetComponent<PrototypeDinosaurVisual>();
            var animator = actor.GetComponentInChildren<Animator>();
            var body = actor.GetComponent<PrototypeCarcass>();
            Require(visual && visual.isActiveAndEnabled && animator && animator.enabled &&
                body.Body.isKinematic && !animator.applyRootMotion, "Expected active in-place visual");
            // Keep production culling. Measure deformation independently of actor translation.
            var skin = Array.Find(actor.GetComponentsInChildren<SkinnedMeshRenderer>(), s => s.enabled);
            Require(skin && skin.enabled, "Missing rendered skin");
            var baked = new Mesh();
            File.AppendAllText(_trace, $"{species} culling={animator.cullingMode} skin={skin.name}\n");
            var root = actor.transform;
            root.SetPositionAndRotation(new Vector3(0, 150, 0), Quaternion.identity);
            var size = body.FittedDimensionsMetres;
            _camera.orthographicSize = Mathf.Max(size.y, size.z / _camera.aspect) * .78f;
            Vector3 offset = Vector3.up * (size.y * .5f) + Vector3.right * 15;
            _camera.transform.position = root.position + offset;
            yield return null;
            yield return _rendered;
            Require(animator.isInitialized, "Uninitialized animator");
            foreach (string phase in new[] { "Walk", "Run", "Attack", "Idle" })
            {
                string state = (prefix == "T-Rex" && phase == "Attack" ? "TRex" : prefix) + "_" + phase;
                int expected = Animator.StringToHash("Base Layer." + state);
                Require(animator.HasState(0, expected), "Missing " + state);
                float speed = phase == "Walk" ? walk : phase == "Run" ? run : 0;
                // The previous sample is the settled Run at this same end of frame.
                if (phase == "Attack") visual.PlayAttack();
                Vector3 start = root.position;
                float elapsed = 0, first = -1;
                string sample = "", previousSample = "";
                bool passed = false;
                int lastHash = 0;
                Vector3[] baseline = null;
                float maxMotion = 0, firstTime = 0;
                while (elapsed < 5)
                {
                    // Apply input before LateUpdate, then read the rendered Animator, never its next state.
                    yield return null;
                    elapsed += Time.deltaTime;
                    root.position += Vector3.forward * (speed * Time.deltaTime);
                    _camera.transform.position = root.position + offset;
                    yield return _rendered;
                    var info = animator.GetCurrentAnimatorStateInfo(0);
                    var clips = animator.GetCurrentAnimatorClipInfo(0);
                    bool transition = animator.IsInTransition(0);
                    string clip = clips.Length > 0 && clips[0].clip ? clips[0].clip.name : "<none>";
                    Vector3 travel = root.position - start;
                    sample = FormattableString.Invariant(
                        $"{species} expected={state} t={elapsed:F3} current={info.fullPathHash} clip={clip} normalized={info.normalizedTime:F4} length={info.length:F3} transition={transition} playback={animator.speed:F3} requested={speed:F2} displacement={travel:F4}");
                    if (info.fullPathHash != lastHash)
                    {
                        if (lastHash != 0) File.AppendAllText(_trace, "leaving " + previousSample + "\n");
                        File.AppendAllText(_trace, sample + "\n");
                        lastHash = info.fullPathHash;
                    }
                    previousSample = sample;
                    if (transition || info.fullPathHash != expected || clip == "<none>") { first = -1; continue; }
                    if (first < 0)
                    {
                        first = info.normalizedTime;
                        firstTime = elapsed;
                        skin.BakeMesh(baked);
                        baseline = baked.vertices;
                    }
                    if (elapsed-firstTime < .22f) continue;
                    if (info.normalizedTime <= first || (phase == "Attack" ? info.normalizedTime < .35f :
                        elapsed < (phase == "Run" ? .85f : .45f))) continue;
                    Require((travel - Vector3.forward * (speed * elapsed)).magnitude < .002f,
                        "Unexpected root movement " + sample);
                    skin.BakeMesh(baked);
                    var current = baked.vertices;
                    double squareSum = 0;
                    for (int i=0; i<current.Length; i++)
                    {
                        float amount = skin.transform.TransformVector(current[i]-baseline[i]).magnitude;
                        maxMotion = Mathf.Max(maxMotion,amount);
                        squareSum += amount*amount;
                    }
                    double rms = Math.Sqrt(squareSum/current.Length);
                    File.AppendAllText(_trace,$"{species} {phase} visible={skin.isVisible} rms={rms:F6} peak={maxMotion:F6}\n");
                    Require(rms > .0001 && skin.isVisible, "Frozen or hidden " + sample);
                    Capture(species + "-" + phase);
                    File.AppendAllText(_trace, $"PASS firstNormalized={first:F4} {sample}\n");
                    passed = true;
                    break;
                }
                Require(passed, "No advancing settled state " + sample);
            }
            Destroy(baked);
        }

        private void SetupCamera()
        {
            _camera = gameObject.AddComponent<Camera>();
            _camera.orthographic = true;
            _camera.useOcclusionCulling = false;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(.26f, .32f, .39f);
            _camera.farClipPlane = 30;
            _camera.transform.rotation = Quaternion.LookRotation(Vector3.left);
            _image = new RenderTexture(960, 540, 24, RenderTextureFormat.ARGB32);
            Require(_image.Create(), "No gait camera target");
            _camera.targetTexture = _image;
            _camera.aspect = 960f / 540;
            RenderSettings.fog = false;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = Color.gray;
            var light = new GameObject("Gait key").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.LookRotation(new Vector3(-1, -.7f, -.4f));
        }

        private void Capture(string name)
        {
            var previous = RenderTexture.active;
            var frame = new Texture2D(_image.width, _image.height, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = _image;
                frame.ReadPixels(new Rect(0, 0, frame.width, frame.height), 0, 0);
                frame.Apply();
                File.WriteAllBytes(Path.Combine(_folder, name + ".png"), frame.EncodeToPNG());
                // Sample one consistent channel so a solid coloured clear cannot pass.
                var pixels = frame.GetRawTextureData<byte>();
                int low = 255, high = 0;
                for (int i = 1; i < pixels.Length; i += 213)
                {
                    low = Math.Min(low, pixels[i]);
                    high = Math.Max(high, pixels[i]);
                }
                Require(high - low >= 8, "Blank frame " + name);
                _screens++;
            }
            finally { RenderTexture.active = previous; Destroy(frame); }
        }

        private void Finish(bool passed, string detail)
        {
            if (_finished) return;
            _finished = true;
            Time.captureDeltaTime = _previousDelta;
            if (_camera) _camera.targetTexture = null;
            if (_image) _image.Release();
            string summary = $"{(passed ? "PASS" : "FAIL")} {_passed}/6 species {_screens}/26 frames {_folder} {detail}";
            try { File.WriteAllText(_result, summary); }
            catch (Exception e) { Debug.LogError(e); passed = false; }
            if (!passed) Debug.LogError(summary);
            Application.Quit(passed ? 0 : 1);
        }
    }
}
#endif
