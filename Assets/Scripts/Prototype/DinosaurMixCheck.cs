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
    /// Windows development check: -csdev -cs-dino-steps -cs-dino-mix-check.
    /// Stage one grounded T. rex behind the same sight boundary as PairedStepAudioCheck.
    /// Only the game listener is sampled. Verify identities separately with verify_dino_mix.py.
    /// </summary>
    public sealed class DinosaurMixCheck : MonoBehaviour
    {
        private const int Window = 8192;
        private readonly float[] _left = new float[Window], _right = new float[Window], _verify = new float[Window];
        private readonly List<string> _events = new List<string>();
        private float[] _mix;
        private string _folder, _result;
        private int _frames, _rate;
        private bool _finished;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartRequested()
        {
            var args = Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || Array.IndexOf(args,"-csdev") < 0 ||
                Array.IndexOf(args,"-cs-dino-steps") < 0 || Array.IndexOf(args,"-cs-dino-mix-check") < 0) return;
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
            Finish(true, "Run verify_dino_mix.py for PCM evidence.");
        }

        private static Vector3 Ground(float z)
        {
            Require(Physics.Raycast(new Vector3(-109,7,z),Vector3.down,out var hit,12,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                hit.collider.name=="North shaped forest terrain","Missing NW terrain at "+z);
            return hit.point;
        }

        private IEnumerator Capture(string[] args)
        {
            var root = Path.Combine(Directory.GetParent(Application.dataPath).FullName,"DinosaurMixChecks");
            _folder = Path.Combine(root,DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")+"-UTC");
            Directory.CreateDirectory(_folder);
            _result = Path.Combine(root,"result.txt");
            File.WriteAllText(_result,"RUNNING "+_folder);
            Require(!Application.isBatchMode && Array.IndexOf(args,"-noaudio") < 0,
                "Listener output unavailable in batch or -noaudio mode. Use an audio-enabled player.");
            foreach (var arg in args)
                Require(!arg.StartsWith("-cs-",StringComparison.OrdinalIgnoreCase) ||
                    arg=="-cs-dino-steps" || arg=="-cs-dino-mix-check","Run the dinosaur mix check separately.");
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
            var spawn = Ground(100.5f);
            var goal = Ground(110);
            player.TreeStage(Ground(94)+Vector3.up*.12f,spawn+Vector3.up*1.6f);
            var prefab = manager.spawnPrefabs.Single(p=>p && p.TryGetComponent<PrototypeCarcass>(out var c)
                && c.SpeciesKey=="TRex");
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
                "Missing local steps or isolated grounded T. rex.");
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
                    Mathf.Abs(player.transform.position.z-94)<.2f, "Lost actor or stationary listener.");
                Require(bed && bed.isPlaying && !bed.mute,"Night loop missing, muted or stopped.");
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
                        player,22,80),"Rex unexpectedly sees the listener.");
                    actor.Animal.StageRoam(goal,1,true);
                    Require(actor.Animal.State==Wildlife.Activity.Roam,"StageRoam rejected.");
                    actor.enabled = true;
                    moving = true;
                }
                int starts = DinosaurSteps.PlaybackStarts-baseline;
                if (starts!=_events.Count)
                {
                    float z = actor.transform.position.z;
                    float distance = Vector3.Distance(listener.transform.position,actor.transform.position);
                    string clip = DinosaurSteps.LastClip;
                    Require(moving && starts==_events.Count+1 && actor.AudioSendCount==starts &&
                        motor.isGrounded && actor.SampleMovementMode=="Ecology" &&
                        actor.Animal.State==Wildlife.Activity.Roam && !actor.Concealing && !actor.Leaping &&
                        z>lastZ && distance>0 && distance<30 && seconds<7.4f &&
                        (clip=="TRex_walk_1" || clip=="TRex_walk_2"),
                        $"Unattributed contact {starts} sends={actor.AudioSendCount} clip={clip} mode={actor.SampleMovementMode} z={z}");
                    // Contact code follows the production walk mapping. The frame is
                    // the observation cursor. The verifier measures the actual PCM onset.
                    int contact = clip=="TRex_walk_1" ? 1 : 2;
                    _events.Add(FormattableString.Invariant($"{_frames}\t{clip}\t{actor.netId}\t{actor.AudioSendCount}\t{z:R}\t{distance:R}\t{contact}"));
                    Debug.Log($"DinosaurMix actor={actor.netId} sequence={starts} contact={contact} clip={clip} distance={distance:F3}m observed={seconds:F5}s");
                    lastZ = z;
                    // Preserve the playing spatial source and full decay after the final step.
                    if (starts==3) actor.enabled=false;
                }
            }
            WriteWave();
            File.WriteAllLines(Path.Combine(_folder,"steps.tsv"),_events);
            Require(_events.Count==3 && actor.AudioSendCount==3 && lastZ>spawn.z+1f,
                $"Insufficient gait: expected three ordinary starts. sends={actor.AudioSendCount} starts={_events.Count} z={lastZ}");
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
