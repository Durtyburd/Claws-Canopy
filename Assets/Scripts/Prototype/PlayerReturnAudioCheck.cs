#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    // Solo live delivery only. BeginExposure starts an independent observer after
    // deployment. EndPlayerCapture closes it before host teardown, even on loss.
    // Sampling after LateUpdate avoids adding a wait to any mapped input phase.
    internal sealed partial class ReturnHaulCheck
    {
        private StreamWriter _audioTrace;
        private AudioListener _returnEar;
        private Camera _returnView;
        private readonly List<AudioSource> _returnSources = new List<AudioSource>(4);

        private void BeginReturnAudio()
        {
            if (!_liveWildlife || _audioTrace != null) return;
            try
            {
                _audioTrace = new StreamWriter(Path.Combine(_folder, "audio.csv"));
                _audioTrace.WriteLine("event,frame,tick,phase,real,dsp,sim,actor,local,driver,alive,exposed,ship,jump,night,x,z,floor,surface,played,clip,playing,ear,view,paused,master,bed,running,cursor,samples,hz,block,buffers,outputHz");
                AudioSettings.GetDSPBufferSize(out int block, out int buffers);
                StartCoroutine(ObserveReturnAudio(block, buffers));
            }
            catch (Exception e) { CloseAudioTrace("error", e); }
        }

        private IEnumerator ObserveReturnAudio(int block, int buffers)
        {
            var rendered = new WaitForEndOfFrame();
            while (!_done && _audioTrace != null)
            {
                yield return rendered;
                if (_done || _audioTrace == null) yield break;
                try { TraceReturnAudio(block, buffers); }
                catch (Exception e) { CloseAudioTrace("error", e); }
            }
        }

        private void TraceReturnAudio(int block, int buffers)
        {
            var p = _operator;
            if (!p) throw new InvalidOperationException("Operator missing");
            if (!_returnEar || !_returnEar.isActiveAndEnabled || !_returnEar.transform.IsChildOf(p.transform))
            {
                _returnEar = p.GetComponentInChildren<AudioListener>();
                _returnView = _returnEar ? _returnEar.GetComponent<Camera>() : null;
            }
            bool view = _returnEar && _returnEar.isActiveAndEnabled && _returnView &&
                _returnView.isActiveAndEnabled && _returnView == Camera.main;
            AudioSource bed = null;
            if (_returnEar)
            {
                _returnEar.GetComponents(_returnSources);
                foreach (var source in _returnSources)
                {
                    if (!source || !source.loop || !source.clip || source.clip.name != "ancient_canopy_loop") continue;
                    if (bed) throw new InvalidOperationException("Ambiguous canopy loop");
                    bed = source;
                }
            }

            // Same support geometry as SampleSteps. This is a later observation,
            // not access to the cadence accumulator or the original hit.
            var root = p.transform.position;
            string floor = "";
            var surface = StepSurface.Unknown;
            if (p.ExposedOnFoot && !p.InShip && !p.Jumping &&
                p.InteractionRay(root + Vector3.up * .32f, Vector3.down, out var hit, .56f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && hit.normal.y > .55f)
            {
                floor = hit.collider.name;
                surface = FootstepCadence.Surface(floor, root.x - hit.collider.bounds.center.x);
            }
            var steps = p.StepAudio;
            var clip = bed ? bed.clip : null;
            _audioTrace.WriteLine(
                F($"sample,{Time.frameCount},{_wildTick},{_wildPhase},{Time.realtimeSinceStartupAsDouble:R},{AudioSettings.dspTime:R},{Time.timeAsDouble:R},") +
                F($"{p.netId},{p.isLocalPlayer && p.isOwned},{p.ReturnDriver},{p.IsAlive},{p.ExposedOnFoot},{p.InShip},{p.Jumping},{_run && _run.IsNightActive},") +
                F($"{root.x:R},{root.z:R},{Clean(floor)},{surface},{steps?.Played ?? -1},{steps?.LastStep},{steps?.Playing ?? false},") +
                F($"{(_returnEar ? _returnEar.GetInstanceID() : 0)},{view},{AudioListener.pause},{AudioListener.volume:R},") +
                F($"{(bed ? bed.GetInstanceID() : 0)},{bed && bed.isPlaying},{(bed ? bed.timeSamples : -1)},{(clip ? clip.samples : 0)},{(clip ? clip.frequency : 0)},") +
                F($"{block},{buffers},{AudioSettings.outputSampleRate}"));
        }

        private void EndReturnAudio() => CloseAudioTrace("end", null);

        // A short terminal row marks the lifecycle boundary, never an invented
        // rendered sample. Evidence failures must leave the objective untouched.
        private void CloseAudioTrace(string marker, Exception failure)
        {
            var trace = _audioTrace;
            _audioTrace = null;
            if (failure != null) Debug.LogWarning("Return audio observation: " + failure.Message);
            if (trace == null) return;
            try
            {
                using (trace)
                    trace.WriteLine(F($"{marker},{Time.frameCount},{_wildTick},{_wildPhase},{Time.realtimeSinceStartupAsDouble:R}"));
            }
            catch (Exception e) { Debug.LogWarning("Return audio close: " + e.Message); }
        }
    }
}
#endif
