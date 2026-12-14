#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Windows development check: -csdev -cs-dino-mix-check.
    /// Stage one grounded T. rex, or use -cs-compy-mix for a closer ordinary Compy pass.
    /// Only the game listener is sampled. Verify identities separately with verify_dino_mix.py.
    /// </summary>
    public sealed class DinosaurMixCheck : MonoBehaviour
    {
        private const int Window = 8192;
        private readonly float[] _left = new float[Window], _right = new float[Window], _verify = new float[Window];
        private readonly List<string> _events = new List<string>();
        private readonly List<string> _poses = new List<string>();
        private int _side; // -1 source on listener left, +1 on right
        private float[] _mix;
        private string _folder, _result;
        private int _frames, _rate;
        private bool _finished, _compy;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartRequested()
        {
            var args = Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || Array.IndexOf(args,"-csdev") < 0 ||
                Array.IndexOf(args,"-cs-dino-mix-check") < 0) return;
            var fixture = new GameObject("Dinosaur mix check").AddComponent<DinosaurMixCheck>();
            fixture.StartCoroutine(fixture.Guard(args));
        }

        private static void Require(bool ok, string error)
        {
            if (!ok) throw new InvalidOperationException(error);
        }

        private IEnumerator Guard(string[] args)
        {
            var work = Capture(args);
            while (!_finished)
            {
                try { if (!work.MoveNext()) break; }
                catch (Exception e) { Finish(false, e.ToString()); yield break; }
                yield return work.Current;
            }
            Finish(true, _side!=0 ? "Run verify_rex_direction.py with both captures." :
                _compy ? "Run verify_dino_mix.py --compy for PCM evidence." :
                "Run verify_dino_mix.py for PCM evidence.");
        }

        private static Vector3 Ground(float z)
        {
            Require(Physics.Raycast(new Vector3(-109,7,z),Vector3.down,out var hit,12,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                hit.collider.name=="North shaped forest terrain","Missing NW terrain at "+z);
            return hit.point;
        }

        private static string Motion(PrototypeHuntTarget actor, CharacterController motor, Animator animator)
        {
            var patch = PrototypeGrass.FindAmbushPatch(actor.GetComponent<PrototypeCarcass>());
            string animation = animator && animator.isInitialized && animator.layerCount>0
                ? $"{animator.GetCurrentAnimatorStateInfo(0).fullPathHash}/{animator.GetCurrentAnimatorStateInfo(0).normalizedTime:F3} transition={animator.IsInTransition(0)}"
                : "unavailable";
            return $"actor={actor.netId} position={actor.transform.position:F3} grounded={motor.isGrounded} " +
                $"mode={actor.SampleMovementMode} state={actor.Animal.State} goal={actor.Animal.SampleGoal} " +
                $"heading={actor.Animal.SampleHeading} patch={(patch ? patch.name : "none")} " +
                $"waiting={actor.WaitingInCover} concealed={actor.Concealing} epoch={actor.AudioEpoch} " +
                $"animation={animation} sends={actor.AudioSendCount}";
        }

        private void CheckHeading(Transform ear)
        {
            Require(Vector3.Angle(ear.forward,Vector3.left*_side)<=5f &&
                Vector3.Angle(ear.right,Vector3.forward*_side)<=5f,
                $"Unexpected listener axes side={_side} forward={ear.forward:F4} right={ear.right:F4}");
        }

        private void RecordPose(int sequence, Transform ear, Vector3 source)
        {
            Vector3 p=ear.position, f=ear.forward, r=ear.right;
            float projection=Vector3.Dot(r,(source-p).normalized);
            Require(_side*projection>=.9f,$"Insufficient lateral separation side={_side} projection={projection}");
            _poses.Add(FormattableString.Invariant($"{sequence}\t{_side}\t{p.x:R}\t{p.y:R}\t{p.z:R}\t{source.x:R}\t{source.y:R}\t{source.z:R}\t{f.x:R}\t{f.y:R}\t{f.z:R}\t{r.x:R}\t{r.y:R}\t{r.z:R}\t{projection:R}"));
            Debug.Log($"DinosaurMix sequence={sequence} right={r:F4} projection={projection:F4}");
        }

        private IEnumerator Capture(string[] args)
        {
            _compy = Array.IndexOf(args,"-cs-compy-mix") >= 0;
            bool left=Array.IndexOf(args,"-cs-dino-mix-left")>=0;
            bool right=Array.IndexOf(args,"-cs-dino-mix-right")>=0;
            _side=left ? -1 : right ? 1 : 0;
            string species = _compy ? "Compsognathus" : "TRex";
            // Tall grass 8 fits a Compy at the Rex start. Stage beyond its north
            // edge (Z 103.158) without overriding cover decisions or locomotion.
            float listenerZ = _compy ? 101.5f : 94f;
            var root = Path.Combine(Directory.GetParent(Application.dataPath).FullName,
                left ? "DinosaurMixLeft" : right ? "DinosaurMixRight" :
                _compy ? "CompyMixChecks" : "DinosaurMixChecks");
            _folder = Path.Combine(root,DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")+"-UTC");
            Directory.CreateDirectory(_folder);
            _result = Path.Combine(root,"result.txt");
            File.WriteAllText(_result,"RUNNING "+_folder);
            Require(!(left && right) && !(_compy && _side!=0),"Select only one dinosaur mix variant.");
            Require(!Application.isBatchMode && Array.IndexOf(args,"-noaudio") < 0,
                "Listener output unavailable in batch or -noaudio mode. Use an audio-enabled player.");
            foreach (var arg in args)
                Require(!arg.StartsWith("-cs-",StringComparison.OrdinalIgnoreCase) ||
                    arg=="-cs-dino-steps" || arg=="-cs-dino-mix-check" || arg=="-cs-compy-mix" ||
                    arg=="-cs-dino-mix-left" || arg=="-cs-dino-mix-right",
                    "Run the dinosaur mix check separately.");
            yield return null;
            var manager = FindAnyObjectByType<PrototypeSessionManager>();
            Require(manager && manager.mode==NetworkManagerMode.Offline,"Expected offline forest session.");
            NetworkServer.listen = false;
            manager.StartHost();
            float deadline = Time.realtimeSinceStartup+18;
            while (!NetworkClient.ready || !NetworkClient.localPlayer)
            {
                Require(Time.realtimeSinceStartup<deadline,"Solo host initialization timed out.");
                yield return null;
            }
            var player = NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            yield return new WaitForSecondsRealtime(.5f);
            Require(player && player.isServer && player.isLocalPlayer && player.InShip &&
                !NetworkServer.listen && PrototypePlayer.Active.Count==1,"Expected isolated local host.");
            var listener = player.GetComponentInChildren<AudioListener>();
            Require(listener && listener.isActiveAndEnabled,"Local listener unavailable.");
            Require(AudioListener.volume>0 && !AudioListener.pause,"Master muted or listener paused.");
            _rate = AudioSettings.outputSampleRate;
            Require(_rate==24000 || _rate==44100 || _rate==48000,"Unsupported or unavailable output rate: "+_rate);
            Require(AudioSettings.GetConfiguration().speakerMode==AudioSpeakerMode.Stereo,"Stereo listener output required.");
            _mix = new float[2*_rate*8];
            Require(manager.Run && !manager.Run.IsNightActive,"Expected pre-deployment ship.");
            manager.BeginOrEndNight(player);
            foreach (var animal in FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None))
                NetworkServer.Destroy(animal.gameObject);
            // Mirror can clear its registry before Unity finishes removing the old colliders.
            yield return null;
            while (!manager.Run.IsNightActive || player.InShip ||
                NetworkClient.spawned.Values.Any(id=>id && id.GetComponent<PrototypeHuntTarget>()))
            {
                Require(Time.realtimeSinceStartup<deadline,"Night deployment or isolation timed out.");
                yield return null;
            }
            var spawn = Ground(_compy ? 104.5f : 100.5f);
            var goal = Ground(110);
            var feet = Ground(listenerZ)+Vector3.up*.12f;
            player.TreeStage(feet,_side==0 ? spawn+Vector3.up*(_compy ? .35f : 1.6f) :
                feet+Vector3.up*player.EyeHeight+Vector3.left*(_side*10f));
            var prefab = manager.spawnPrefabs.Single(p=>p && p.TryGetComponent<PrototypeCarcass>(out var c)
                && c.SpeciesKey==species);
            var instance = Instantiate(prefab,spawn+Vector3.up*.15f,Quaternion.identity);
            var actor = instance.GetComponent<PrototypeHuntTarget>();
            actor.enabled = false;
            NetworkServer.Spawn(instance);
            var motor = actor.GetComponent<CharacterController>();
            Physics.SyncTransforms();
            motor.Move(Vector3.down*.35f);
            actor.Animal.ProbeNeeds(.2f,.2f);
            var steps = player.StepAudio;
            Require(steps!=null && actor.isServer && actor.netId!=0 && motor.enabled && motor.isGrounded &&
                !actor.Animal.NeedsAttention && actor.AudioSendCount==0 &&
                FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None).Length==1,
                "Missing local steps or isolated grounded "+species);
            var gaitAnimator = _compy ? actor.GetComponentInChildren<Animator>() : null;
            if (_compy)
            {
                Require(!PrototypeGrass.CanAmbush(actor.GetComponent<PrototypeCarcass>()),
                    "Compy spawn inside hiding patch. "+Motion(actor,motor,gaitAnimator));
                bool clear = ForestHabitat.CanStep(actor.transform.position,goal,motor);
                Debug.Log($"CompyMix direct path clear={clear} listenerZ={listenerZ} goal={goal:F3} "+
                    Motion(actor,motor,gaitAnimator));
            }
            var bed = Array.Find(listener.GetComponents<AudioSource>(),
                s=>s.clip && s.clip.name=="ancient_canopy_loop" && s.loop);
            Require(bed,"Canopy loop not attached to local view.");
            float master = AudioListener.volume;
            float start = Time.realtimeSinceStartup;
            float progress = start;
            int seen = steps.Played;
            int baseline = DinosaurSteps.PlaybackStarts;
            float lastZ = actor.transform.position.z;
            bool moving = false;
            float nextObservation = 0;
            var rendered = new WaitForEndOfFrame();
            while (_frames < _mix.Length/2)
            {
                player.StepInput(Vector2.zero,"walk");
                yield return rendered;
                float elapsed = Time.realtimeSinceStartup-start;
                Require(listener && listener.isActiveAndEnabled && AudioListener.volume>0 && !AudioListener.pause,
                    "Listener disabled, muted or paused during capture.");
                Require(AudioListener.volume==master && AudioSettings.outputSampleRate==_rate,
                    "Master volume or output rate changed during capture.");
                Require(manager.Run && manager.Run.IsNightActive && player.ExposedOnFoot && !player.InShip &&
                    !NetworkServer.listen && PrototypePlayer.Active.Count==1,"Lost isolated on-foot night session.");
                Require(elapsed<13,"Listener output silent, stalled or unavailable. Check game focus and audio output.");
                AudioListener.GetOutputData(_left,0);
                AudioListener.GetOutputData(_right,1);
                if (elapsed<.8f)
                {
                    seen = steps.Played;
                    continue;
                }
                Require(actor && !actor.IsDead && player.StepAudio.Played==seen &&
                    Mathf.Abs(player.transform.position.z-listenerZ)<.2f &&
                    (!_compy || Mathf.Abs(listener.transform.position.x+109)<.2f), "Lost actor or stationary listener.");
                Require(bed && bed.isPlaying && !bed.mute,"Night loop missing, muted or stopped.");
                if (_side!=0) CheckHeading(listener.transform);
                if (_frames==0 && (!HasSignal(_left) || !HasSignal(_right)))
                {
                    Require(elapsed<3,"No stereo listener samples. Output muted or unavailable.");
                    yield return null;
                    continue;
                }
                if (_frames==0)
                {
                    // Do not seed the history with a split snapshot at a DSP boundary.
                    AudioListener.GetOutputData(_verify,0);
                    if (!SameWindow(_verify,_left))
                    {
                        yield return null;
                        continue;
                    }
                    progress = Time.realtimeSinceStartup;
                }
                int previous = _frames;
                AppendWindow();
                if (_frames!=previous) progress = Time.realtimeSinceStartup;
                Require(Time.realtimeSinceStartup-progress<.5f,
                    "No continuous stereo overlap for 500 ms. Listener output stalled or history overran.");
                float seconds = (float)_frames/_rate;
                if (!moving && seconds>=1.25f)
                {
                    Require(!PrototypeSight.CanSee(actor.transform,actor.transform.position+Vector3.up*actor.SightHeight,
                        player,22,80),species+" unexpectedly sees the listener.");
                    actor.Animal.StageRoam(goal,1,true);
                    Require(actor.Animal.State==Wildlife.Activity.Roam,"StageRoam rejected.");
                    actor.enabled = true;
                    moving = true;
                }
                int starts = DinosaurSteps.PlaybackStarts-baseline;
                if (_compy && moving && seconds>=nextObservation && actor.enabled)
                {
                    Debug.Log($"CompyMix observed={seconds:F3}s starts={starts} "+Motion(actor,motor,gaitAnimator));
                    nextObservation=seconds+.5f;
                }
                if (starts!=_events.Count)
                {
                    float z = actor.transform.position.z;
                    float distance = Vector3.Distance(listener.transform.position,actor.transform.position);
                    string clip = DinosaurSteps.LastClip;
                    string gait = "walk";
                    if (_compy)
                    {
                        Require(gaitAnimator && gaitAnimator.isInitialized && !gaitAnimator.IsInTransition(0),
                            "No stable Compy animation at contact.");
                        int state = gaitAnimator.GetCurrentAnimatorStateInfo(0).fullPathHash;
                        if (state==Animator.StringToHash("Base Layer.Velociraptor_Run")) gait="run";
                        else Require(state==Animator.StringToHash("Base Layer.Velociraptor_Walk"),
                            "Compy contact outside walk or run.");
                    }
                    string prefix = species+"_"+gait+"_";
                    Require(moving && starts==_events.Count+1 && actor.AudioSendCount==starts &&
                        motor.isGrounded && actor.SampleMovementMode=="Ecology" &&
                        actor.Animal.State==Wildlife.Activity.Roam && !actor.Concealing && !actor.Leaping &&
                        z>lastZ && distance>0 && distance<30 && seconds<7.4f &&
                        (clip==prefix+"1" || clip==prefix+"2"),
                        $"Unattributed contact {starts} sends={actor.AudioSendCount} clip={clip} mode={actor.SampleMovementMode} z={z}");
                    // Contact code follows the production gait mapping. The frame is
                    // the observation cursor. The verifier measures the actual PCM onset.
                    int contact = (gait=="run" ? 2 : 0) + (clip==prefix+"1" ? 1 : 2);
                    if (_side!=0) RecordPose(starts,listener.transform,actor.transform.position);
                    _events.Add(FormattableString.Invariant($"{_frames}\t{clip}\t{actor.netId}\t{actor.AudioSendCount}\t{z:R}\t{distance:R}\t{contact}") +
                        (_compy ? "\t"+gait : ""));
                    Debug.Log($"DinosaurMix actor={actor.netId} sequence={starts} contact={contact} clip={clip} distance={distance:F3}m observed={seconds:F5}s");
                    lastZ = z;
                    // Preserve the playing spatial source and full decay after the final step.
                    if (starts==3) actor.enabled=false;
                }
            }
            WriteWave();
            File.WriteAllLines(Path.Combine(_folder,"steps.tsv"),_events);
            if (_side!=0) File.WriteAllLines(Path.Combine(_folder,"poses.tsv"),_poses);
            if (_events.Count!=3 || actor.AudioSendCount!=3 || lastZ<=spawn.z+1f)
                throw new InvalidOperationException(
                    $"Insufficient gait: expected three ordinary starts. sends={actor.AudioSendCount} starts={_events.Count} " +
                    $"lastContactOrSpawnZ={lastZ} actualZ={actor.transform.position.z:R} " +
                    (_compy ? Motion(actor,motor,gaitAnimator) : ""));
        }

        private static bool HasSignal(float[] samples)
        {
            foreach (float v in samples) if (Math.Abs(v)>.00001f) return true;
            return false;
        }

        private static bool SameWindow(float[] a,float[] b)
        {
            for (int i=0;i<a.Length;i++) if (a[i]!=b[i]) return false;
            return true;
        }

        // GetOutputData returns rolling history, not one new buffer per frame.
        // Accept only an exact two-channel overlap. Never fill gaps with invented data.
        private void AppendWindow()
        {
            int overlap = 0;
            if (_frames>0)
            {
                for (int n=Window;n>=64;n--)
                {
                    int p = 2*(_frames-n);
                    if (_mix[p]!=_left[0] || _mix[p+1]!=_right[0]) continue;
                    int i=1;
                    while (i<n && _mix[p+2*i]==_left[i] && _mix[p+2*i+1]==_right[i]) i++;
                    if (i==n) { overlap=n; break; }
                }
                // A DSP boundary between L/R reads can misalign one snapshot.
                // Retry on the next frame. A sustained gap will trip the timeout.
                if (overlap==0) return;
            }
            for (int i=overlap;i<Window && _frames<_mix.Length/2;i++)
            {
                _mix[2*_frames]=_left[i];
                _mix[2*_frames+1]=_right[i];
                _frames++;
            }
        }

        private void WriteWave()
        {
            using var writer = new BinaryWriter(File.Create(Path.Combine(_folder,"listener.wav")));
            writer.Write(0x46464952); writer.Write(36+_mix.Length*2); writer.Write(0x45564157);
            writer.Write(0x20746d66); writer.Write(16); writer.Write((short)1); writer.Write((short)2);
            writer.Write(_rate); writer.Write(_rate*4); writer.Write((short)4); writer.Write((short)16);
            writer.Write(0x61746164); writer.Write(_mix.Length*2);
            foreach (float sample in _mix)
            {
                Require(Math.Abs(sample)<1f,"Listener PCM clipped or nonfinite.");
                writer.Write((short)Math.Round(sample*32767));
            }
        }

        private void Finish(bool ok,string detail)
        {
            if (_finished) return;
            _finished=true;
            string summary=$"{(ok ? "CAPTURED" : "FAIL")} {_folder} frames={_frames} rate={_rate} events={_events.Count} {detail}";
            try { if (_result!=null) File.WriteAllText(_result,summary); }
            catch(Exception e) { Debug.LogError(e); ok=false; }
            if (ok) Debug.Log(summary); else Debug.LogError(summary);
            Application.Quit(ok ? 0 : 1);
        }
    }
}
#endif
