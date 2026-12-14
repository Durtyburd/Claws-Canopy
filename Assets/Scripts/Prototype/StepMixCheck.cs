#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Terminal Windows development fixture, -csdev -cs-step-mix-check only.
    /// Default is the east crossing. Add either -cs-step-mix-dirt or -cs-step-mix-leaves
    /// for an isolated road walk or crouched forest pass. Capture success is separate
    /// from identity verification by Tools/Audio/Footsteps/verify_step_mix.py.
    /// </summary>
    public sealed class StepMixCheck : MonoBehaviour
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
                Array.IndexOf(args,"-cs-step-mix-check") < 0) return;
            var fixture = new GameObject("Step mix check").AddComponent<StepMixCheck>();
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
            Finish(true, "Run verify_step_mix.py for PCM evidence.");
        }

        private IEnumerator Capture(string[] args)
        {
            var root = Path.Combine(Directory.GetParent(Application.dataPath).FullName,"StepMixChecks");
            _folder = Path.Combine(root,DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")+"-UTC");
            Directory.CreateDirectory(_folder);
            _result = Path.Combine(root,"result.txt");
            File.WriteAllText(_result,"RUNNING "+_folder);
            Require(!Application.isBatchMode && Array.IndexOf(args,"-noaudio") < 0,
                "Listener output unavailable in batch or -noaudio mode. Use an audio-enabled player.");
            bool dirt = Array.IndexOf(args,"-cs-step-mix-dirt")>=0;
            bool leaves = Array.IndexOf(args,"-cs-step-mix-leaves")>=0;
            Require(!(dirt && leaves),"Run dirt walking and leaf crouching separately.");
            foreach (var arg in args)
                Require(!arg.StartsWith("-cs-",StringComparison.OrdinalIgnoreCase) || arg=="-cs-step-mix-check" ||
                    arg=="-cs-step-mix-dirt" || arg=="-cs-step-mix-leaves",
                    "Run the mix check separately from other fixtures.");
            string gait = leaves ? "crouch" : "walk";
            string trial = leaves ? "leaves_crouch" : dirt ? "dirt_walk" : "timber_walk";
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
            _mix = new float[2*_rate*6];
            player.DeployForCheck();
            while (!manager.Run || !manager.Run.IsNightActive)
            {
                Require(Time.realtimeSinceStartup<deadline,"Night deployment timed out.");
                yield return null;
            }
            foreach (var animal in FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None))
                animal.enabled = false;
            // Same supported starting points as the production gait fixture.
            player.RescuePlace(leaves ? new Vector3(-105,1f,96) :
                dirt ? new Vector3(0,.6f,30) : new Vector3(65,.45f,64));
            var steps = player.StepAudio;
            Require(steps!=null,"Local step presenter missing.");
            var bed = Array.Find(listener.GetComponents<AudioSource>(),
                s=>s.clip && s.clip.name=="ancient_canopy_loop" && s.loop);
            Require(bed,"Canopy loop not attached to local view.");
            float master = AudioListener.volume;
            float start = Time.realtimeSinceStartup;
            float progress = start;
            int seen = steps.Played;
            Vector3 origin = player.transform.position;
            while (_frames < _mix.Length/2)
            {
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
                    player.StepInput(Vector2.zero,gait);
                    seen = steps.Played;
                    origin = player.transform.position;
                    yield return null;
                    continue;
                }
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
                if (steps.Played!=seen)
                {
                    Require(steps.Played==seen+1 && seconds>=1f && seconds<5.5f,
                        "Lost step identity or unexpected playback while stationary.");
                    _events.Add(_frames.ToString(CultureInfo.InvariantCulture)+"\t"+steps.LastStep);
                    seen = steps.Played;
                }
                player.StepInput(seconds>=1.25f && seconds<4.35f ? Vector2.up : Vector2.zero,gait);
                yield return null;
            }
            Require(steps.Played==seen && _events.Count>=3 && player.transform.position.z-origin.z>(leaves ? 4f : 6f),
                $"Expected forward movement and at least three actual footstep requests for {trial}.");
            if (dirt || leaves) File.WriteAllText(Path.Combine(_folder,"trial.txt"),trial);
            WriteWave();
            File.WriteAllLines(Path.Combine(_folder,"steps.tsv"),_events);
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
