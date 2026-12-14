#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Opt-in Windows prototype. The caller gates both entry points with -csdev and
    /// -cs-dino-steps. Keep one sampler per animal and pass false on every excluded
    /// frame. Only the caller can establish grounded, ordinary travel eligibility.
    /// </summary>
    internal sealed class DinosaurSteps
    {
        private static readonly Dictionary<int, byte> Gaits = CreateGaits();
        private static readonly Dictionary<string, AudioClip> Clips = new Dictionary<string, AudioClip>();
        private const int MaxPerOwner = 3;
        private const float RangeMetres = 30f;
        private struct Voice
        {
            internal uint Owner;
            internal AudioSource Source;
        }
        private static readonly Voice[] Voices = new Voice[12];
        private static AudioListener _listener;
        private static float _retryListenerAt;
        private Animator _animator;
        private int _state;
        private double _time, _phase;
        private Vector3 _root;

        internal DinosaurSteps() { }

        // Local test evidence of accepted starts, independent of listener gain and audibility.
        internal static int PlaybackStarts { get; private set; }
        internal static string LastClip { get; private set; }

        private static Dictionary<int, byte> CreateGaits()
        {
            // Match the four controller state families used by PrototypeDinosaurVisual.
            var map = new Dictionary<int, byte>();
            foreach (string family in new[] { "Velociraptor", "Pachycephalosaurus", "Iguanodon", "T-Rex" })
            {
                map.Add(Animator.StringToHash("Base Layer." + family + "_Walk"), 1);
                map.Add(Animator.StringToHash("Base Layer." + family + "_Run"), 3);
            }
            return map;
        }

        /// <summary>
        /// Sample unwrapped animator cycles and world-space root travel in metres.
        /// Zero is silent. Walk contacts are 1/2 and run contacts 3/4. Phase zero
        /// and half-cycle are illustrative beats, not identified feet.
        /// </summary>
        internal byte Sample(Animator animator, Vector3 root, bool eligible)
        {
            // A host's local audio pause must not suppress remote gait events.
            if (!eligible || !animator || !animator.isActiveAndEnabled || !animator.isInitialized ||
                animator.layerCount == 0 || !(animator.speed > 0f) || Time.deltaTime <= 0f ||
                !Finite(root) || animator.IsInTransition(0))
            {
                _animator = null;
                return 0;
            }

            var current = animator.GetCurrentAnimatorStateInfo(0);
            double phase = current.normalizedTime;
            if (!Gaits.TryGetValue(current.fullPathHash, out byte first) ||
                !float.IsFinite(current.normalizedTime) || phase < 0)
            {
                _animator = null;
                return 0;
            }

            double now = Time.timeAsDouble;
            double dt = now - _time, advance = phase - _phase;
            double previousBeat = Math.Floor(2 * _phase);
            bool same = animator == _animator && current.fullPathHash == _state;
            Vector3 delta = root - _root;
            _animator = animator;
            _state = current.fullPathHash;
            _time = now;
            _phase = phase;
            _root = root;

            if (same && (dt <= 0 || advance < 0))
            {
                _animator = null;
                return 0;
            }
            // Re-anchor on a new state, sample gap, frozen clip or implausible jump.
            // Never catch up missed contacts after a discontinuity.
            if (!same || dt > .2 || advance <= 0 || advance >= .5 || advance > 4 * dt + .01)
                return 0;
            double travel = Math.Sqrt(delta.x * delta.x + delta.z * delta.z);
            if (travel < .12 * dt || travel > 8 * dt + .05 || Math.Abs(delta.y) > 1f) return 0;
            double beat = Math.Floor(2 * phase);
            if (beat != previousBeat + 1) return 0;
            return beat % 2 == 0 ? first : (byte)(first + 1);
        }

        private static bool Finite(Vector3 p) =>
            float.IsFinite(p.x) && float.IsFinite(p.y) && float.IsFinite(p.z);

        /// <summary>Compatibility for unowned test contacts. Actor calls require a nonzero ID.</summary>
        internal static void Play(string species, Vector3 position, byte contact) =>
            PlayLocal(0, species, position, contact);

        /// <summary>Request a local spatial contact. Never steal an active voice, even
        /// from the same animal. Call Stop before releasing or reusing the owner ID.</summary>
        internal static void Play(uint owner, string species, Vector3 position, byte contact)
        {
            if (owner != 0) PlayLocal(owner, species, position, contact);
        }

        /// <summary>Cancel every tail for this animal, including listener-paused sources.</summary>
        internal static void Stop(uint owner)
        {
            if (owner == 0) return;
            for (int i = 0; i < Voices.Length; i++)
            {
                if (Voices[i].Owner != owner) continue;
                var source = Voices[i].Source;
                if (source)
                {
                    source.Stop();
                    source.clip = null;
                }
                Voices[i].Owner = 0;
            }
        }

        /// <summary>Number of sources currently reporting playback for this actor.</summary>
        internal static int ActiveCount(uint owner) => owner == 0 ? 0 : Playing(owner);

        private static int Playing(uint owner)
        {
            int count = 0;
            foreach (var voice in Voices)
                if (voice.Owner == owner && voice.Source && voice.Source.isPlaying) count++;
            return count;
        }

        private static bool OutsideRange(Vector3 position)
        {
            // PrototypePlayer puts the listener on its persistent local camera. Follow
            // its actual position through spectating. A missing listener proves no distance.
            if ((!_listener || !_listener.isActiveAndEnabled) && Time.unscaledTime >= _retryListenerAt)
            {
                _retryListenerAt = Time.unscaledTime + 1f;
                var camera = Camera.main;
                _listener = camera ? camera.GetComponent<AudioListener>() : null;
            }
            return _listener && _listener.isActiveAndEnabled &&
                (_listener.transform.position - position).sqrMagnitude >= RangeMetres * RangeMetres;
        }

        private static void PlayLocal(uint owner, string species, Vector3 position, byte contact)
        {
            if (contact < 1 || contact > 4 || !Finite(position) || AudioListener.pause ||
                Time.timeScale <= 0f || OutsideRange(position) || Playing(owner) >= MaxPerOwner) return;
            switch (species)
            {
                case "Compsognathus": case "Raptor": case "Pachycephalosaurus":
                case "Iguanodon": case "Parasaurolophus": case "TRex": break;
                default: return;
            }
            // Scene unloading destroys the GameObjects. Unity's null check lets a
            // later scene repopulate the same slots without persistent audio objects.
            int slot = 0;
            while (slot < Voices.Length && Voices[slot].Source && Voices[slot].Source.isPlaying) slot++;
            if (slot == Voices.Length) return;
            string name = species + (contact <= 2 ? "_walk_" : "_run_") +
                          ((contact & 1) == 1 ? "1" : "2");
            if (!Clips.TryGetValue(name, out var clip) || !clip)
            {
                clip = Resources.Load<AudioClip>("DinosaurSteps/" + name);
                if (!clip)
                {
                    Debug.LogError("DinosaurSteps missing clip: " + name);
                    return;
                }
                Clips[name] = clip;
            }

            var source = Voices[slot].Source;
            if (!source)
            {
                source = new GameObject("Dinosaur contact").AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = false;
                source.ignoreListenerVolume = false;
                source.ignoreListenerPause = false;
                source.spatialBlend = 1f;
                source.dopplerLevel = 0f;
                source.rolloffMode = AudioRolloffMode.Linear;
                source.minDistance = 1f;
                source.maxDistance = RangeMetres;
                Voices[slot].Source = source;
            }
            Voices[slot].Owner = owner;
            source.transform.position = position;
            source.clip = clip;
            source.Play();
            if (!source.isPlaying) return;
            LastClip = clip.name;
            if (++PlaybackStarts == 1)
                Debug.Log($"DinosaurSteps playing {LastClip} at {position} spatial={source.spatialBlend}");
        }
    }
}
#endif
