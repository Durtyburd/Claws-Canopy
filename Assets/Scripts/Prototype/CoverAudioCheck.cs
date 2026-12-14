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
    // Solo development fixture. The light changes visibility. The brain chooses all cover.
    public sealed class CoverAudioCheck : MonoBehaviour
    {
        private const int Window = 8192;
        private readonly float[] _left = new float[Window], _right = new float[Window], _verify = new float[Window];
        private float[] _mix;
        private int _rate, _frames;
        private string _folder, result;
        private bool control;
        private readonly List<string> rows = new List<string> {
            "frame\tcursor\trealtime\tnetwork\tdsp\tactor\tx\ty\tz\tdistance\tgrounded\tstate\tmode\tgoal\thiding\tconcealed\tepoch\tsends\tstarts\tactive\tclip\twhite\tsight\thideStart\tmark"
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Begin()
        {
            var args=Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || !args.Contains("-csdev") || !args.Contains("-cs-cover-audio-check")) return;
            var fixture=new GameObject("Solo tree cover audio check").AddComponent<CoverAudioCheck>();
            fixture.StartCoroutine(fixture.Guard(args));
        }

        private static void Require(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        private IEnumerator Guard(string[] args)
        {
            var job=Run(args);
            string failure=null;
            while (true)
            {
                try { if (!job.MoveNext()) break; }
                catch (Exception e) { failure=e.ToString(); break; }
                yield return job.Current;
            }
            try
            {
                if (_folder!=null) File.WriteAllLines(Path.Combine(_folder,"trace.tsv"),rows);
                if (_frames>0) WriteWave();
                File.WriteAllText(result,(failure==null ? "CAPTURED " : "FAIL ")+_folder+" "+failure);
            }
            catch (Exception e) { failure+=" "+e; }
            if (failure!=null) Debug.LogError("CoverAudio "+failure);
            else Debug.Log("CoverAudio captured "+_folder+" verify both runs offline");
            Application.Quit(failure==null ? 0 : 1);
        }

        private static Vector3 Ground(Vector3 at)
        {
            Require(Physics.Raycast(at+Vector3.up*4,Vector3.down,out var hit,9,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && hit.normal.y>=.8f &&
                !hit.rigidbody && !(hit.collider is CharacterController),"Unsupported staging point "+at);
            return hit.point;
        }

        private IEnumerator Run(string[] args)
        {
            control=args.Contains("-cs-cover-audio-control");
            string root=Path.Combine(Directory.GetParent(Application.dataPath).FullName,
                control ? "CoverAudioControl" : "CoverAudioChecks");
            _folder=Path.Combine(root,DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")+"-UTC");
            Directory.CreateDirectory(_folder);
            result=Path.Combine(root,"result.txt");
            File.WriteAllText(result,"RUNNING "+_folder);
            Require(!Application.isBatchMode && !args.Contains("-noaudio") &&
                args.All(a=>!a.StartsWith("-cs-",StringComparison.OrdinalIgnoreCase) ||
                    a=="-cs-cover-audio-check" || a=="-cs-cover-audio-control" || a=="-cs-dino-steps"),
                "Use an isolated audio-enabled cover run.");
            yield return null;
            var manager=FindAnyObjectByType<PrototypeSessionManager>();
            Require(manager && manager.SaveCheckClosed && manager.mode==NetworkManagerMode.Offline &&
                !NetworkServer.active && !NetworkClient.active,"Expected offline, slotless session.");
            NetworkServer.listen=false;
            manager.StartHost();
            float deadline=Time.realtimeSinceStartup+20;
            while (!NetworkClient.ready || !NetworkClient.localPlayer || !manager.Run)
            {
                Require(Time.realtimeSinceStartup<deadline,"Solo startup timed out.");
                yield return null;
            }
            var player=NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            yield return new WaitForSecondsRealtime(.5f);
            Require(player && player.isLocalPlayer && player.isServer && player.InShip &&
                manager.SaveCheckClosed && !NetworkServer.listen && NetworkServer.connections.Count==1,
                "Expected isolated local host.");
            manager.BeginOrEndNight(player);
            var animals=FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None);
            var actor=animals.Single(a=>a.GetComponent<PrototypeCarcass>().SpeciesKey=="Iguanodon");
            actor.enabled=false;
            var motor=actor.GetComponent<CharacterController>();
            motor.enabled=false;
            foreach (var other in animals) if (other!=actor) NetworkServer.Destroy(other.gameObject);
            yield return null;
            var trunk=GameObject.Find("Approved playable redwood 078").GetComponent<CapsuleCollider>();
            var center=trunk.bounds.center;
            center.y=trunk.bounds.min.y;
            Vector3 observer=Ground(center-Vector3.forward*9);
            Vector3 waypoint=center+new Vector3(9,0,9);
            Vector3 direction=new Vector3(-1,0,-2).normalized;
            var start=Ground(waypoint-direction*1.7f);
            var goal=Ground(waypoint+direction*4);
            player.TreeStage(observer+Vector3.up*.12f,start+Vector3.up*2);
            Require(player.SetDevelopmentFlashlight(true,false),"Cannot set initial lamp off.");
            actor.transform.SetPositionAndRotation(start+Vector3.up*.1f,Quaternion.LookRotation(direction));
            motor.enabled=true;
            Physics.SyncTransforms();
            motor.Move(Vector3.down*.35f);
            actor.Animal.ProbeNeeds(.2f,.2f);
            var listener=player.GetComponentInChildren<AudioListener>();
            Require(listener && listener.isActiveAndEnabled && AudioListener.volume>0 && !AudioListener.pause,
                "Muted, paused or missing listener.");
            var bed=listener.GetComponents<AudioSource>().Single(s=>s.loop && s.clip && s.clip.name=="ancient_canopy_loop");
            float volume=AudioListener.volume;
            _rate=AudioSettings.outputSampleRate;
            Require((_rate==24000 || _rate==44100 || _rate==48000) &&
                AudioSettings.GetConfiguration().speakerMode==AudioSpeakerMode.Stereo,"Expected stereo PCM.");
            _mix=new float[2*_rate*22];
            AudioSettings.GetDSPBufferSize(out int block,out int buffers);
            Debug.Log($"CoverAudio control={control} rate={_rate} master={volume} block={block} buffers={buffers} start={start:F3} goal={goal:F3}");
            var rendered=new WaitForEndOfFrame();
            yield return new WaitForSecondsRealtime(.85f);
            Require(actor.isServer && actor.netId!=0 && actor.AudioEpoch==0 && actor.AudioSendCount==0 &&
                FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None).Length==1 &&
                motor.isGrounded && !actor.Animal.NeedsAttention &&
                !PrototypeGrass.CanAmbush(actor.GetComponent<PrototypeCarcass>()) &&
                ForestHabitat.CanStep(actor.transform.position,actor.transform.position+direction*2.5f,motor),
                "Invalid neutral spawn, cover or stride.");
            int baseline=DinosaurSteps.PlaybackStarts, prior=0, priorActive=0, playerSteps=player.StepAudio.Played;
            double first=-1, second=-1, trigger=-1, mute=-1, hide=-1;
            uint previousEpoch=0;
            bool released=false;
            float progress=Time.realtimeSinceStartup;
            deadline=progress+24;
            while (true)
            {
                player.StepInput(Vector2.zero,"walk");
                yield return rendered;
                Require(Time.realtimeSinceStartup<deadline && _frames<_mix.Length/2,"Cover trial timed out.");
                Require(manager.SaveCheckClosed && !NetworkServer.listen && NetworkServer.connections.Count==1 &&
                    manager.Run.IsNightActive && player.TreeStanding && !player.RearThreat && actor && !actor.IsDead &&
                    player.StepAudio.Played==playerSteps && listener && listener.isActiveAndEnabled &&
                    AudioListener.volume==volume && !AudioListener.pause && AudioSettings.outputSampleRate==_rate &&
                    bed && bed.isPlaying && !bed.mute,"Lost solo session, stationary listener or canopy.");
                int before=_frames;
                AudioListener.GetOutputData(_left,0);
                AudioListener.GetOutputData(_right,1);
                AudioListener.GetOutputData(_verify,0);
                if (SameWindow(_left,_verify) && (_frames>0 || (HasSignal(_left) && HasSignal(_right)))) AppendWindow();
                if (_frames>before) progress=Time.realtimeSinceStartup;
                Require(Time.realtimeSinceStartup-progress<.5f,"Silent, split or stalled listener history.");
                double now=Time.realtimeSinceStartupAsDouble;
                int starts=DinosaurSteps.PlaybackStarts-baseline;
                int active=DinosaurSteps.ActiveCount(actor.netId);
                uint epoch=actor.AudioEpoch;
                Vector3 p=actor.transform.position;
                float distance=Vector3.Distance(listener.transform.position,p);
                string mode=actor.SampleMovementMode;
                string mark="-";
                if (!released && _frames>=1.25*_rate)
                {
                    actor.Animal.StageRoam(goal,1,true);
                    actor.enabled=true;
                    released=true;
                    mark="release";
                }
                if (starts!=prior) mark="start";
                if (first>=0 && trigger<0 && now-first>=.09)
                {
                    Require(active>0 && epoch==1 && !player.BeamActive,"Lost voice before lamp decision.");
                    if (!control) Require(player.SetDevelopmentFlashlight(true,true),"White lamp unavailable.");
                    trigger=now;
                    mark=control ? "off" : "white";
                }
                if (epoch!=previousEpoch && epoch==2) mark="mute";
                if (actor.TreeHiding && hide<0) mark="hide";
                bool sight=PrototypeSight.CanSee(actor.transform,p+Vector3.up*actor.SightHeight,player,22,80);
                string clip=starts!=prior ? DinosaurSteps.LastClip : "-";
                rows.Add(FormattableString.Invariant($"{Time.frameCount}\t{_frames}\t{now:R}\t{NetworkTime.time:R}\t{AudioSettings.dspTime:R}\t{actor.netId}\t{p.x:R}\t{p.y:R}\t{p.z:R}\t{distance:R}\t{motor.isGrounded}\t{actor.Animal.State}\t{mode}\t{actor.TreeGoal.HasValue}\t{actor.TreeHiding}\t{actor.Concealing}\t{epoch}\t{actor.AudioSendCount}\t{starts}\t{active}\t{clip}\t{player.TreeWhiteReady}\t{sight}\t{actor.AudioHideStart:R}\t{mark}"));
                if (mark!="-") Debug.Log("CoverAudio "+rows[rows.Count-1]);
                Require(actor.AudioSendCount==starts && starts<=(control ? 2 : 1),"Unexpected send or playback.");
                if (starts!=prior)
                {
                    Require(starts==prior+1 && mode=="Ecology" && epoch==1 && motor.isGrounded && active==1 &&
                        actor.Animal.State==Wildlife.Activity.Roam && !sight && !actor.Concealing &&
                        (clip=="Iguanodon_walk_1" || clip=="Iguanodon_walk_2") && distance<30,
                        "No attributable grounded ordinary contact.");
                    if (starts==1) first=now; else second=now;
                }
                if (trigger<0 || control) Require(!sight && !player.BeamActive && !actor.TreeGoal.HasValue,
                    "Unexpected early sight or cover.");
                else if (mark=="white") Require(sight && player.TreeWhiteReady,"White did not expose host.");
                if (mark=="mute")
                {
                    Require(!control && trigger>=0 && previousEpoch==1 && priorActive==1 && active==0 &&
                        now-first<.5 && mode=="TreeApproach" && actor.CoverTrunk==trunk,
                        "No live interruption on the expected approach.");
                    mute=now;
                }
                if (mute>=0)
                {
                    bool ended=hide>=0 && NetworkTime.time-hide>=actor.AudioHideDuration;
                    Require(active==0 && starts==1 && (ended || (epoch==2 && actor.TreeGoal.HasValue &&
                        actor.CoverTrunk==trunk && (mode=="TreeApproach" || mode=="TreeHide"))),
                        "Unexpected restart or aborted cover.");
                    if (ended) break;
                    if (actor.TreeHiding && hide<0)
                    {
                        Require(mode=="TreeHide" && motor.isGrounded && actor.Concealing,"No grounded hide.");
                        hide=actor.AudioHideStart;
                    }
                }
                else if (control && second>=0 && now-second>.65 && active==0) break;
                Require(first>=0 || _frames<6*_rate,"Missing ordinary contact.");
                Require(control || trigger<0 || mute>=0 || now-trigger<.5,"No prompt tree acquisition.");
                Require(!control || first<0 || second>=0 || now-first<3,"Missing second control contact.");
                prior=starts;
                previousEpoch=epoch;
                priorActive=active;
            }
            Require(control ? second>first && trigger>first : hide>0 && mute>trigger,
                "Incomplete control or transition.");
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
            Array.Resize(ref _mix,2*_frames);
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


    }
}
#endif
