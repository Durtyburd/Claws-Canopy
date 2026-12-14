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
        private string _eyeFile;
        private float _deadline, _previousDelta;
        private int _passed, _screens;
        private bool _finished;
        private Camera _camera;
        private RenderTexture _image;
        private bool _legs;
        private Camera _front;
        private RenderTexture _frontImage;
        private Texture2D _legPixels;
        private Transform _follow;
        private int _legFrames;
        private long _legBytes;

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
            var args = Environment.GetCommandLineArgs();
            _legs = Array.IndexOf(args, "-cs-leg-check") >= 0;
            bool sweep = Array.IndexOf(args, "-cs-foot-sweep") >= 0;
            Require(!_legs || !sweep, "Leg check and foot sweep are separate modes");
            sweep |= _legs;
            if (Array.IndexOf(args, "-cs-eye-sample") >= 0)
            {
                Require(!sweep && Array.IndexOf(args, "-cs-step-audio") < 0 && Array.IndexOf(args, "-cs-field-motion") < 0,
                    "Eye samples require the regular gait matrix");
                _eyeFile = Path.Combine(_folder, "eyes.csv");
                File.WriteAllText(_eyeFile, "species,phase,frame,normalized,clip,kind,path,under_head,active,x_m,y_m,z_m\n");
            }
            Require(!sweep || (Array.IndexOf(args, "-cs-step-audio") < 0 && Array.IndexOf(args, "-cs-field-motion") < 0),
                "Foot sweep requires a separate gait check");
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
            if (Array.IndexOf(Environment.GetCommandLineArgs(),"-cs-step-audio")>=0)
            {
                foreach(var animal in FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None)) animal.enabled=false;
                foreach(var surface in new[]{"timber","leaves","dirt"})
                foreach(var gait in new[]{"walk","sprint","crouch"})
                {
                    var origin=surface=="timber" ? new Vector3(65,.45f,64) :
                        surface=="leaves" ? new Vector3(-105,1f,96) : new Vector3(0,.6f,30);
                    player.RescuePlace(origin);
                    player.StepInput(Vector2.zero,gait);
                    yield return new WaitForSeconds(.55f);
                    var foot=player.StepAudio;
                    int before=foot.Played;
                    bool audible=false;
                    for(float until=Time.time+3;Time.time<until && !audible;)
                    {
                        player.StepInput(Vector2.up,gait);
                        yield return _rendered;
                        audible=foot.Played>before && foot.Playing && foot.LastStep.StartsWith(surface+"_"+gait+"_");
                    }
                    player.StepInput(Vector2.zero,gait);
                    string row=$"surface={surface} gait={gait} played={foot.Played-before} clip={foot.LastStep} active={audible} end={player.transform.position:F3}";
                    File.AppendAllText(_trace,row+"\n");
                    Require(audible,row);
                    yield return new WaitForSeconds(.25f);
                    before=foot.Played;
                    yield return new WaitForSeconds(.25f);
                    Require(before==foot.Played,"Steps while still");
                }
                Finish(true,"Nine local footstep playback cases");
                yield break;
            }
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
            if (sweep)
            {
                if (_legs) SetupLegViews();
                File.WriteAllText(Path.Combine(_folder, "sweep.csv"),
                    "species,phase,file,frame,seconds,normalized,leap,grounded,support_y,root_y,root_above_m,controller_min_y,m00,m01,m02,m03,m10,m11,m12,m13,m20,m21,m22,m23\n");
                var walkPad = GameObject.CreatePrimitive(PrimitiveType.Cube);
                walkPad.transform.position = new Vector3(60, 149.5f, 15);
                walkPad.transform.localScale = new Vector3(20, 1, 50);
                walkPad.GetComponent<Renderer>().enabled = false;
                foreach (var test in Cases)
                {
                    if (test.species != "Raptor" && test.species != "Compsognathus") continue;
                    foreach (string phase in new[] { "Walk", "Run" })
                    {
                        var work = GroundCycle(test.species, test.state, phase,
                            phase == "Walk" ? test.walk : test.run, walkPad.GetComponent<Collider>());
                        while (work.MoveNext()) yield return work.Current;
                        _passed++;
                    }
                }
                Destroy(walkPad);
            }
            else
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
            // Keep the staged target from obscuring the animal in the head-on camera.
            if (_legs)
                foreach (var renderer in player.GetComponentsInChildren<Renderer>(true))
                    renderer.forceRenderingOff = true;
            foreach (string key in new[]{"Raptor","Compsognathus"})
            {
                var actor=_actors[key];
                var motor=actor.GetComponent<CharacterController>();
                var start=new Vector3(0,150.06f,0);
                if (_legs) _follow = actor.transform;
                actor.transform.SetPositionAndRotation(start,Quaternion.identity);
                motor.enabled=true;
                Physics.SyncTransforms();
                motor.Move(Vector3.down*.2f);
                Require(motor.isGrounded && player.StageDevelopmentView(start+Vector3.forward*3.5f,start),
                    "Cannot stage ground or target for "+key);
                yield return _rendered;
                var feet=actor.transform.position;
                if (_legs) SweepFrame(key, "Ready", actor, pad.GetComponent<Collider>());
                _camera.orthographicSize=1.7f;
                _camera.transform.position=feet+new Vector3(15,1.1f,1.5f);
                actor.ReceiveShot(1,player);
                actor.enabled=true;
                bool captured=false;
                float peak=0;
                for(int frame=0;frame<100;frame++)
                {
                    yield return _rendered;
                    if (!actor.Leaping && captured && motor.isGrounded)
                    {
                        if (sweep) SweepFrame(key, "Landing", actor, pad.GetComponent<Collider>());
                        break;
                    }
                    if (!actor.Leaping)
                    {
                        if (_legs) SweepFrame(key, captured ? "Descent" : "Approach", actor, pad.GetComponent<Collider>());
                        continue;
                    }
                    if (sweep) SweepFrame(key, "Leap", actor, pad.GetComponent<Collider>());
                    peak=Mathf.Max(peak,actor.transform.position.y-feet.y);
                    if(!captured && actor.LeapPhase>=.45f)
                    {
                        Require(actor.GetComponent<PrototypeDinosaurVisual>().LeapPoseActive,"Missing airborne pose");
                        Capture(key+"-Leap");
                        ExportFootPose(key, "Leap", actor, actor.LeapPhase);
                        captured=true;
                    }
                }
                var displacement=actor.transform.position-feet;
                File.AppendAllText(_trace,$"{key} leap captured={captured} peak={peak:F3} delta={displacement:F3} grounded={motor.isGrounded}\n");
                Require(captured && peak>.30f && !actor.Leaping && motor.isGrounded && displacement.z>1 &&
                    displacement.z < (key=="Raptor"?2.1f:2.55f),"Leap failed "+key+" "+displacement);
                if (_legs)
                {
                    // Landing was recorded above with server AI still active.
                    actor.enabled=false;
                    Require(player.StageDevelopmentView(start + Vector3.left * 7, start), "Cannot clear recovery lane");
                    var recovery = StagedRecovery(key, actor, pad.GetComponent<Collider>());
                    while (recovery.MoveNext()) yield return recovery.Current;
                    _passed++;
                }
                else if (sweep)
                {
                    for (int i = 0; i < 10; i++)
                    {
                        yield return _rendered;
                        Require(!actor.Leaping && motor.isGrounded, "Lost landing support " + key);
                        SweepFrame(key, "Recovery", actor, pad.GetComponent<Collider>());
                    }
                    _passed++;
                }
                actor.enabled=false;
                motor.enabled=false;
                actor.transform.position=new Vector3(0,300,0);
            }
            if (_legs) Finish(_passed == 6 && _screens == 2, "Two cycles per gait. Natural leaps through landing, staged hold and walk.");
            else if (sweep) Finish(_passed == 6 && _screens == 2, "Four grounded cycles and two landings. Evaluate sweep.csv offline.");
        }

        private IEnumerator GroundCycle(string key, string prefix, string phase, float speed, Collider pad)
        {
            var actor = _actors[key];
            var motor = actor.GetComponent<CharacterController>();
            var animator = actor.GetComponentInChildren<Animator>();
            int expected = Animator.StringToHash("Base Layer." + prefix + "_" + phase);
            if (_legs) _follow = actor.transform;
            actor.transform.SetPositionAndRotation(new Vector3(60, 150.06f, 0), Quaternion.identity);
            motor.enabled = true;
            Physics.SyncTransforms();
            motor.Move(Vector3.down * .2f);
            _camera.orthographicSize = 1.7f;
            float first = -1, last = -1, warm = -1;
            int cycles = _legs ? 2 : 1;
            for (int tick = 0; tick < 250; tick++)
            {
                yield return null;
                var before = actor.transform.position;
                motor.Move(new Vector3(0, -9, speed) * Time.deltaTime);
                _camera.transform.position = actor.transform.position + new Vector3(15, .8f, 0);
                yield return _rendered;
                Require(motor.isGrounded && Mathf.Abs(actor.transform.position.z - before.z - speed * Time.deltaTime) < .002f,
                    "Lost grounded travel " + key + phase);
                var info = animator.GetCurrentAnimatorStateInfo(0);
                if (tick < 45 || animator.IsInTransition(0) || info.fullPathHash != expected)
                {
                    Require(first < 0, "Interrupted " + key + phase);
                    continue;
                }
                Require(info.normalizedTime > last, "Frozen " + key + phase);
                if (first < 0) first = info.normalizedTime;
                last = info.normalizedTime;
                if (_legs)
                {
                    if (warm < 0) warm = last;
                    if (last-warm < 1) { first = -1; continue; }
                }
                SweepFrame(key, phase, actor, pad);
                if (last - first >= cycles) break;
            }
            Require(first >= 0 && last - first >= cycles, "Incomplete " + key + phase);
            motor.enabled = false;
            actor.transform.position = new Vector3(0, 300, 0);
        }

        private void SweepFrame(string key, string phase, PrototypeHuntTarget actor, Collider pad)
        {
            var motor = actor.GetComponent<CharacterController>();
            var root = actor.transform.position;
            Require(pad.Raycast(new Ray(root + Vector3.up * 3, Vector3.down), out var hit, 8), "Missing support plane");
            var state = actor.GetComponentInChildren<Animator>().GetCurrentAnimatorStateInfo(0);
            float leap = actor.Leaping ? actor.LeapPhase : -1;
            string id = phase + "-" + Time.frameCount;
            ExportFootPose(key, id, actor, leap);
            string row = FormattableString.Invariant(
                $"{key},{phase},{key}-{id}.foot,{Time.frameCount},{Time.time:R},{state.normalizedTime:R},{leap:R},{(motor.isGrounded ? 1 : 0)},{hit.point.y:R},{root.y:R},{root.y-hit.point.y:R},{motor.bounds.min.y:R}");
            var world = actor.transform.localToWorldMatrix;
            for (int i = 0; i < 12; i++) row += FormattableString.Invariant($",{world[i/4,i%4]:R}");
            File.AppendAllText(Path.Combine(_folder, "sweep.csv"), row + "\n");
            if (_legs) LegEvidence(key, phase, actor, pad);
        }

        private IEnumerator StagedRecovery(string key, PrototypeHuntTarget actor, Collider pad)
        {
            var motor = actor.GetComponent<CharacterController>();
            var animator = actor.GetComponentInChildren<Animator>();
            var test = Array.Find(Cases, t => t.species == key);
            int walk = Animator.StringToHash("Base Layer." + test.state + "_Walk");
            float first = -1, last = -1;
            for (int tick = 0; tick < 170; tick++)
            {
                yield return null;
                bool hold = tick < 15;
                var before = actor.transform.position;
                float travel = hold ? 0 : test.walk * Time.deltaTime;
                motor.Move(Vector3.forward * travel + Vector3.down * (9 * Time.deltaTime));
                yield return _rendered;
                Require(!actor.Leaping && motor.isGrounded &&
                    Mathf.Abs(actor.transform.position.z-before.z-travel) < .002f, "Staged recovery lost travel " + key);
                var state = animator.GetCurrentAnimatorStateInfo(0);
                bool settled = !hold && !animator.IsInTransition(0) && state.fullPathHash == walk;
                SweepFrame(key, hold ? "StagedHold" : settled ? "StagedWalk" : "StagedTransition", actor, pad);
                if (!settled)
                {
                    Require(first < 0, "Interrupted recovery walk " + key);
                    continue;
                }
                if (first < 0) first = state.normalizedTime;
                Require(state.normalizedTime > last, "Frozen recovery walk " + key);
                last = state.normalizedTime;
                if (last-first >= 1) yield break;
            }
            throw new InvalidOperationException("Incomplete recovery walk " + key);
        }

        private void SetupLegViews()
        {
            _frontImage = new RenderTexture(_image);
            Require(_frontImage.Create(), "Cannot allocate leg front view");
            _front = new GameObject("Leg front view").AddComponent<Camera>();
            _front.CopyFrom(_camera);
            _front.targetTexture = _frontImage;
            _legPixels = new Texture2D(_image.width, _image.height, TextureFormat.RGB24, false);
            File.WriteAllText(Path.Combine(_folder, "pivots.csv"),
                "frame,bone,x,y,z,pad_x,pad_y,pad_z,nx,ny,nz\n");
            File.WriteAllText(Path.Combine(_folder, "views.csv"),
                "frame,side,front,state,transition,ai_enabled,ortho_size\n");
        }

        private void LateUpdate()
        {
            if (!_legs || !_follow || _finished) return;
            bool small = _follow.GetComponent<PrototypeCarcass>().SpeciesKey == "Compsognathus";
            Vector3 aim = _follow.position + Vector3.up * (small ? .19f : .55f);
            _camera.orthographicSize = _front.orthographicSize = small ? .49f : 1.35f;
            _camera.transform.SetPositionAndRotation(aim + Vector3.right * 15, Quaternion.LookRotation(Vector3.left));
            _front.transform.SetPositionAndRotation(aim + Vector3.forward * 15, Quaternion.LookRotation(Vector3.back));
        }

        private static readonly string[] LegBones = { "Hip", "Knee", "Ankle", "Toes", "ToesEnd", "Toe2", "Toe6" };

        private void LegEvidence(string key, string phase, PrototypeHuntTarget actor, Collider pad)
        {
            Require(++_legFrames <= 720, "Leg capture frame limit");
            int frame = Time.frameCount;
            var skin = Array.Find(actor.GetComponentsInChildren<SkinnedMeshRenderer>(), s => s.enabled);
            var animator = actor.GetComponentInChildren<Animator>();
            var bones = skin.bones;
            var rows = new System.Text.StringBuilder();
            foreach (var side in new[] { "_L", "_R" })
            foreach (var joint in LegBones)
            {
                string name = joint + side;
                var bone = Array.Find(bones, t => t && t.name == name);
                Require(bone, "Missing leg pivot " + name);
                Vector3 p = actor.transform.InverseTransformPoint(bone.position);
                Require(pad.Raycast(new Ray(bone.position + Vector3.up * 3, Vector3.down), out var hit, 8),
                    "Missing pad beneath " + name);
                var h = hit.point;
                var n = hit.normal;
                rows.Append(FormattableString.Invariant(
                    $"{frame},{name},{p.x:R},{p.y:R},{p.z:R},{h.x:R},{h.y:R},{h.z:R},{n.x:R},{n.y:R},{n.z:R}\n"));
            }
            string id = key + "-" + phase + "-" + frame;
            string sideView = id + "-side.jpg", frontView = id + "-front.jpg";
            SaveLegView(_image, sideView);
            SaveLegView(_frontImage, frontView);
            File.AppendAllText(Path.Combine(_folder, "pivots.csv"), rows.ToString());
            File.AppendAllText(Path.Combine(_folder, "views.csv"), FormattableString.Invariant(
                $"{frame},{sideView},{frontView},{animator.GetCurrentAnimatorStateInfo(0).fullPathHash},{(animator.IsInTransition(0)?1:0)},{(actor.enabled?1:0)},{_camera.orthographicSize:R}\n"));
        }

        private void SaveLegView(RenderTexture source, string filename)
        {
            var previous = RenderTexture.active;
            try
            {
                RenderTexture.active = source;
                _legPixels.ReadPixels(new Rect(0,0,source.width,source.height),0,0,false);
                _legPixels.Apply(false);
                var pixels = _legPixels.GetRawTextureData<byte>();
                int low = 255, high = 0;
                for (int i = 1; i < pixels.Length; i += 213)
                {
                    low = Math.Min(low, pixels[i]);
                    high = Math.Max(high, pixels[i]);
                }
                Require(high-low >= 8, "Blank leg frame " + filename);
                var jpg = _legPixels.EncodeToJPG(85);
                _legBytes += jpg.Length;
                Require(_legBytes <= 96L*1024*1024, "Leg image budget exceeded");
                File.WriteAllBytes(Path.Combine(_folder,filename),jpg);
            }
            finally { RenderTexture.active = previous; }
        }

        // Diagnostic pivots only. A rig can have no eye joints, or unused eye
        // helpers after skin remapping. Keep all named candidates distinguishable.
        private static Transform[] EyeMarkers(Animator animator, SkinnedMeshRenderer skin)
        {
            var rig = animator.GetComponentsInChildren<Transform>(true);
            var head = Array.Find(skin.bones, b => b && b.name == "Head_M");
            if (!head) head = Array.Find(rig, b => b.name == "Head_M");
            Require(head, "Missing Head_M for eye sample");
            var markers = new List<Transform> { head };
            foreach (var t in rig)
                if (t.name.IndexOf("eye", StringComparison.OrdinalIgnoreCase) >= 0) markers.Add(t);
            return markers.ToArray();
        }

        private static string CsvField(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";

        private static void SampleEyes(System.Text.StringBuilder rows, Transform root, Transform[] markers,
            string species, string phase, float normalized, string clip)
        {
            // Rotate the world displacement into the actor's axes without
            // dividing by root scale. Distances remain world metres.
            Quaternion inverse = Quaternion.Inverse(root.rotation);
            foreach (var marker in markers)
            {
                Vector3 p = inverse * (marker.position - root.position);
                Require(float.IsFinite(p.sqrMagnitude), "Nonfinite eye sample");
                string path = "";
                for (var t = marker; t && t != root; t = t.parent)
                    path = "/" + t.name + "[" + t.GetSiblingIndex() + "]" + path;
                string kind = marker == markers[0] ? "head" : "eye_candidate";
                rows.Append(FormattableString.Invariant(
                    $"{species},{phase},{Time.frameCount},{normalized:R},{CsvField(clip)},{kind},{CsvField(path)},{(marker.IsChildOf(markers[0]) ? 1 : 0)},{(marker.gameObject.activeInHierarchy ? 1 : 0)},{p.x:R},{p.y:R},{p.z:R}\n"));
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
            var markers = _eyeFile == null ? null : EyeMarkers(animator, skin);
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
                var eyeRows = markers != null && phase != "Attack" ? new System.Text.StringBuilder() : null;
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
                        eyeRows?.Clear();
                        first = info.normalizedTime;
                        firstTime = elapsed;
                        skin.BakeMesh(baked);
                        baseline = baked.vertices;
                    }
                    if (eyeRows != null && elapsed-firstTime >= .1f && info.normalizedTime > first && skin.isVisible)
                        SampleEyes(eyeRows, root, markers, species, phase, info.normalizedTime, clip);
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
                    if (eyeRows != null)
                    {
                        Require(eyeRows.Length > 0, "Missing settled eye samples " + sample);
                        File.AppendAllText(_eyeFile, eyeRows.ToString());
                    }
                    Capture(species + "-" + phase);
                    if (species == "Raptor" || species == "Compsognathus")
                        ExportFootPose(species, phase, actor, -1f);
                    File.AppendAllText(_trace, $"PASS firstNormalized={first:F4} {sample}\n");
                    passed = true;
                    break;
                }
                Require(passed, "No advancing settled state " + sample);
            }
            Destroy(baked);
        }

        // Same-frame snapshots for Tools/Art/FootTrial. Use the
        // rendered joints including additive leap, never advance the Animator.
        private void ExportFootPose(string species, string phase, PrototypeHuntTarget actor, float leap)
        {
            var skin = Array.Find(actor.GetComponentsInChildren<SkinnedMeshRenderer>(), s => s.enabled);
            var animator = actor.GetComponentInChildren<Animator>();
            var mesh = new Mesh();
            try
            {
                skin.BakeMesh(mesh, false);
                var points = mesh.vertices;
                var bones = skin.bones;
                var bind = skin.sharedMesh.bindposes;
                Require(bones.Length == bind.Length && points.Length > 0, "Invalid foot sample");
                using var file = new BinaryWriter(File.Create(Path.Combine(_folder, species + "-" + phase + ".foot")));
                void Matrix(Matrix4x4 m)
                {
                    for (int row = 0; row < 3; row++)
                        for (int col = 0; col < 4; col++) file.Write(m[row, col]);
                }
                file.Write(0x31544643); // CFT1, little-endian
                file.Write(Time.frameCount);
                file.Write(animator.GetCurrentAnimatorStateInfo(0).normalizedTime);
                file.Write(leap);
                file.Write(bones.Length);
                file.Write(points.Length);
                Matrix(actor.transform.worldToLocalMatrix * skin.transform.localToWorldMatrix);
                for (int i = 0; i < bones.Length; i++)
                {
                    file.Write(bones[i].name);
                    Matrix(skin.transform.worldToLocalMatrix * bones[i].localToWorldMatrix * bind[i]);
                }
                foreach (var p in points) { file.Write(p.x); file.Write(p.y); file.Write(p.z); }
            }
            finally { Destroy(mesh); }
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
            _image = new RenderTexture(_legs ? 640 : 960, _legs ? 360 : 540, 24, RenderTextureFormat.ARGB32);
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
            if (_front) _front.targetTexture = null;
            if (_frontImage) _frontImage.Release();
            if (_legPixels) Destroy(_legPixels);
            var args = Environment.GetCommandLineArgs();
            string scope = Array.IndexOf(args, "-cs-step-audio") >= 0 ? "local footsteps" :
                _legs ? $"{_passed}/6 leg cases {_legFrames} view pairs {_legBytes} JPG bytes" :
                Array.IndexOf(args, "-cs-foot-sweep") >= 0 ? $"{_passed}/6 foot cases {_screens}/2 leap frames" :
                Array.IndexOf(args, "-cs-field-motion") >= 0 ? $"{_passed}/6 species in field" :
                $"{_passed}/6 species {_screens}/26 frames";
            string summary = $"{(passed ? "PASS" : "FAIL")} {scope} {_folder} {detail}";
            try { File.WriteAllText(_result, summary); }
            catch (Exception e) { Debug.LogError(e); passed = false; }
            if (!passed) Debug.LogError(summary);
            Application.Quit(passed ? 0 : 1);
        }
    }
}
namespace ClawCanopy.Prototype
{
    public sealed partial class PrototypePlayer
    {
        internal LocalFootsteps StepAudio => _steps;
        internal void StepInput(Vector2 direction,string gait)
        {
            _sendTimer=.15f;
            CmdInput(direction,0,0,gait=="sprint",gait=="crouch",false,false,false,false);
        }
    }
}
#endif
