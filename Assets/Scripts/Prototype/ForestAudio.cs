using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Local presentation only. PrototypePlayer attaches this to its listening camera.
    /// The replicated run gates both sources and FieldMenu owns AudioListener.volume.
    /// No encounter state, AI noise or shared gameplay random stream is involved.
    /// </summary>
    [DisallowMultipleComponent]
    internal sealed class ForestAudio : MonoBehaviour
    {
        private readonly System.Random _random = new System.Random();
        private Camera _view;
        private AudioListener _listener;
        private AudioSource _bed, _call;
        private AudioClip[] _calls;
        private bool _active, _checkBed, _checkCall;
        private int _last = -1, _previous = -1, _third = -1;
        private float _wait, _previousInterval, _pan;

        /// <summary>Install once after the local camera has received its AudioListener.</summary>
        internal static void Attach(Camera camera)
        {
            if (!camera || camera.GetComponent<ForestAudio>()) return;
            camera.gameObject.AddComponent<ForestAudio>();
        }

        private void Awake()
        {
            _view = GetComponent<Camera>();
            _listener = GetComponent<AudioListener>();
            _calls = new[] { Load("timber_groan"), Load("far_answer"), Load("hollow_clicks") };
            AudioClip loop = Load("ancient_canopy_loop");
            if (!_view || !_listener || !loop || !_calls[0] || !_calls[1] || !_calls[2])
            {
                Debug.LogError("ForestAudio requires the local camera, listener and four ForestNight clips.", this);
                enabled = false;
                return;
            }
            _bed = CreateSource(true);
            _bed.clip = loop;
            _call = CreateSource(false);
        }

        private static AudioClip Load(string name) => Resources.Load<AudioClip>("ForestNight/" + name);

        private AudioSource CreateSource(bool loop)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0f;
            return source;
        }

        private void Update()
        {
            var session = NetworkManager.singleton as PrototypeSessionManager;
            var run = session ? session.Run : null;
            if (!_view || !_view.isActiveAndEnabled || !_listener || !_listener.isActiveAndEnabled ||
                !run || !run.IsNightActive)
            {
                if (_active) StopNight();
                return;
            }
            if (AudioListener.pause) return;
            if (!_active)
            {
                _active = true;
                _bed.Play();
                _checkBed = PrototypePlayer.DevelopmentCheatsEnabled;
                _wait = GapSeconds();
            }
            if (_checkBed) CheckPlayback(_bed, ref _checkBed);
            if (_checkCall) CheckPlayback(_call, ref _checkCall);
            _wait -= Time.unscaledDeltaTime;
            if (_wait <= 0 && !_call.isPlaying) PlayCall();
        }

        // Moderate offline study. Measure the quiet gap from the end of the entire tail.
        private float GapSeconds() => _random.NextDouble() < .23
            ? 72f + 43f * (float)_random.NextDouble()
            : 24f + 40f * (float)_random.NextDouble();

        private void PlayCall()
        {
            // Three clips allow two choices after each call. Break an ABA pattern
            // with the unused third clip before it becomes a predictable ABAB.
            int next = _last < 0 ? _random.Next(3) : (_last + 1 + _random.Next(2)) % 3;
            if (_third >= 0 && _third == _last && next == _previous)
                next = 3 - _last - _previous;
            _third = _previous;
            _previous = _last;
            _last = next;
            float pan = (float)_random.NextDouble() * 1.6f - .8f;
            if (Mathf.Abs(pan - _pan) < .35f) pan = _pan > 0 ? -.55f : .55f;
            _call.panStereo = _pan = pan;
            _call.clip = _calls[next];
            _call.Play();
            _checkCall = PrototypePlayer.DevelopmentCheatsEnabled;
            float gap = GapSeconds();
            if (Mathf.Abs(_call.clip.length + gap - _previousInterval) < 6f)
                gap += gap < 44f || (gap >= 72f && gap < 94f) ? 12f : -12f;
            _wait = _call.clip.length + gap;
            _previousInterval = _wait;
        }

        // One log per start after the playback cursor advances, including muted sessions.
        private void CheckPlayback(AudioSource source, ref bool pending)
        {
            if (!source.isPlaying || source.timeSamples <= 0) return;
            pending = false;
            Debug.Log($"ForestAudio playing {source.clip.name} sample={source.timeSamples} master={AudioListener.volume:F2}", this);
        }

        private void OnDisable()
        {
            if (_active) StopNight();
        }

        private void StopNight()
        {
            if (_bed) _bed.Stop();
            if (_call) _call.Stop();
            _active = _checkBed = _checkCall = false;
            _last = _previous = _third = -1;
            _previousInterval = _pan = 0;
        }
    }
}
