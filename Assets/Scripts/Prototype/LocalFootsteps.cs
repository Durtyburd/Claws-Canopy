using System;
using System.Collections.Generic;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Local field audio. Supply a dedicated source on the local listening view,
    /// a name-to-clip map and player-root positions after movement. No resource path
    /// or network changes required. The caller owns the source and its lifetime.
    /// </summary>
    internal sealed class LocalFootsteps
    {
        private readonly AudioSource _source;
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
        internal string LastStep { get; private set; }
        internal int Played { get; private set; }
        internal bool Playing => _source && _source.isPlaying;
#endif
        private readonly IReadOnlyDictionary<string, AudioClip> _clips;
        private readonly FootstepCadence _cadence;

        internal LocalFootsteps(AudioSource source, IReadOnlyDictionary<string, AudioClip> clips, int seed)
        {
            _source = source;
            _clips = clips;
            _cadence = new FootstepCadence(seed);
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 0f;
            source.panStereo = 0f;
            source.ignoreListenerVolume = false;
            source.ignoreListenerPause = false;
        }

        /// <summary>Call on explicit teleport, respawn, view replacement or loss of local ownership.</summary>
        internal void Reset()
        {
            _cadence.Reset();
            if (_source) _source.Stop();
        }

        /// <summary>Use the current, non-trigger support under the feet. For guest
        /// clients supply separate ground evidence, never a disabled controller flag.</summary>
        internal void Tick(bool localOnFoot, Vector3 root, float seconds, StepGait gait,
                           bool grounded, Collider support)
        {
            if (!localOnFoot || !_source || !_source.isActiveAndEnabled || AudioListener.pause ||
                !grounded || !support || !support.enabled || support.isTrigger)
            {
                _cadence.Reset();
                return;
            }
            var surface = FootstepCadence.Surface(support.name, root.x - support.bounds.center.x);
            var key = _cadence.Sample(root.x, root.z, seconds, grounded, gait, surface);
            if (key != null && _clips.TryGetValue(key, out var clip) && clip)
            {
                _source.PlayOneShot(clip);
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
                LastStep=key;
                Played++;
#endif
            }
        }
    }
}
