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
            if (!eligible || !animator || !animator.isActiveAndEnabled || !animator.isInitialized ||
                animator.layerCount == 0 || !(animator.speed > 0f) || Time.deltaTime <= 0f ||
                AudioListener.pause || !Finite(root) || animator.IsInTransition(0))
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

        /// <summary>Play one validated contact at a fixed world position. Linear falloff
        /// spans 1–30 metres. The source expires independently of the animal.</summary>
        internal static void Play(string species, Vector3 position, byte contact)
        {
            if (contact < 1 || contact > 4 || !Finite(position) || AudioListener.pause ||
                Time.timeScale <= 0f) return;
            switch (species)
            {
                case "Compsognathus": case "Raptor": case "Pachycephalosaurus":
                case "Iguanodon": case "Parasaurolophus": case "TRex": break;
                default: return;
            }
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

            var point = new GameObject("Dinosaur contact");
            point.transform.position = position;
            var source = point.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.clip = clip;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 1f;
            source.maxDistance = 30f;
            source.Play();
            UnityEngine.Object.Destroy(point, clip.length * Math.Max(1f, Time.timeScale) + .05f);
            if (!source.isPlaying) return;
            LastClip = clip.name;
            if (++PlaybackStarts == 1)
                Debug.Log($"DinosaurSteps playing {LastClip} at {position} spatial={source.spatialBlend}");
        }
    }
}
#endif
