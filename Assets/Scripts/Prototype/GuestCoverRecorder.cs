#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Passive game-listener PCM for one isolated GuestCoverPairCheck guest.
    /// Construct on the main thread with the active local night listener. Sample
    /// continuously at end of frame, including during network waits. The caller
    /// records actor identity, receipt/epoch clocks and the matching JSON sidecar.
    /// </summary>
    internal sealed class GuestCoverRecorder
    {
        private const int Window = 8192;
        private const int MinOverlap = 64;
        private readonly AudioListener _listener;
        private readonly AudioSource _bed;
        private readonly float _master;
        private readonly float[] _left = new float[Window], _right = new float[Window],
            _check = new float[Window], _samples;
        private double _progress, _lastDsp;
        private bool _exported;

        // All cursors are exclusive stereo frame counts from the start of the WAV.
        internal int Rate { get; }
        internal int Cursor { get; private set; }
        internal bool Ready => Cursor >= Rate;
        internal int CursorBefore { get; private set; } = -1;
        internal int CursorAfter { get; private set; } = -1;
        internal double DspBefore { get; private set; } = -1;
        internal double DspAfter { get; private set; } = -1;

        internal GuestCoverRecorder(AudioListener listener)
        {
            Require(listener && listener.isActiveAndEnabled && !Application.isBatchMode,
                "Active guest listener and audio-enabled player required.");
            _listener = listener;
            _master = AudioListener.volume;
            Rate = AudioSettings.outputSampleRate;
            Require(Rate == 24000 || Rate == 44100 || Rate == 48000, "Unsupported listener sample rate.");
            _bed = Array.Find(listener.GetComponents<AudioSource>(),
                s => s && s.loop && s.clip && s.clip.name == "ancient_canopy_loop");
            CheckOutput();
            _samples = new float[2 * Rate * 30];
            _progress = Time.realtimeSinceStartupAsDouble;
        }

        private static void Require(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException("Guest cover PCM: " + reason);
        }

        private void CheckOutput()
        {
            Require(!_exported, "Recording already exported.");
            Require(_listener && _listener.isActiveAndEnabled && !AudioListener.pause &&
                _master > 0 && AudioListener.volume == _master, "Listener missing, paused or master changed.");
            Require(_bed && _bed.isPlaying && !_bed.mute && _bed.volume > 0, "Night canopy unavailable.");
            Require(AudioSettings.outputSampleRate == Rate &&
                AudioSettings.GetConfiguration().speakerMode == AudioSpeakerMode.Stereo,
                "Guest output must remain stereo at the initial rate.");
        }

        /// <summary>Call once in the guest's live-to-quiet epoch callback.
        /// No sample read here. Only a continuous accepted window closes the bracket.</summary>
        internal void MarkMute()
        {
            Require(!_exported && Ready && CursorBefore < 0, "Premature or duplicate mute.");
            CursorBefore = Cursor;
            DspBefore = _lastDsp;
        }

        /// <summary>Returns lead-in readiness, including on repeated DSP blocks.</summary>
        internal bool Sample()
        {
            CheckOutput();
            double now = Time.realtimeSinceStartupAsDouble;
            Require(now - _progress < .5, "Silent, stalled or discontinuous listener history.");
            AudioListener.GetOutputData(_left, 0);
            AudioListener.GetOutputData(_right, 1);
            AudioListener.GetOutputData(_check, 0);
            bool leftSignal = false, rightSignal = false;
            for (int i = 0; i < Window; i++)
            {
                // A DSP boundary between channel reads invalidates the whole pair.
                if (_check[i] != _left[i]) return Ready;
                leftSignal |= Math.Abs(_left[i]) > .00001f;
                rightSignal |= Math.Abs(_right[i]) > .00001f;
            }
            if (!leftSignal || !rightSignal) return Ready;
            int overlap = Cursor == 0 ? 0 : Overlap();
            if (overlap < 0) return Ready;
            Require(Cursor + Window - overlap <= _samples.Length / 2, "Exceeded 30 seconds.");
            if (overlap != Window) _progress = now;
            for (int i = overlap; i < Window; i++)
            {
                Require(Math.Abs(_left[i]) < 1f && Math.Abs(_right[i]) < 1f,
                    "Clipped or nonfinite sample.");
                _samples[2 * Cursor] = _left[i];
                _samples[2 * Cursor + 1] = _right[i];
                Cursor++;
            }
            _lastDsp = AudioSettings.dspTime;
            if (CursorBefore >= 0 && CursorAfter < 0)
            {
                CursorAfter = Cursor;
                DspAfter = _lastDsp;
            }
            return Ready;
        }

        // GetOutputData is rolling history. Append only the suffix after a
        // sample-exact match in both channels. Never invent samples across gaps.
        private int Overlap()
        {
            for (int n = Window; n >= MinOverlap; n--)
            {
                int p = 2 * (Cursor - n);
                if (_samples[p] != _left[0] || _samples[p+1] != _right[0]) continue;
                int i = 1;
                while (i < n && _samples[p+2*i] == _left[i] && _samples[p+2*i+1] == _right[i]) i++;
                if (i == n) return n;
            }
            return -1;
        }

        /// <summary>Finalize once in the run's existing evidence directory.
        /// Return lowercase SHA-256 of the complete interleaved PCM16 WAV.</summary>
        internal string Export(string folder)
        {
            Require(!_exported && Ready && CursorAfter >= CursorBefore && CursorBefore >= 0,
                "Missing completed mute bracket or duplicate export.");
            string path = Path.Combine(folder, "client.listener.wav");
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            using var writer = new BinaryWriter(stream);
            writer.Write(0x46464952); writer.Write(36 + Cursor*4); writer.Write(0x45564157);
            writer.Write(0x20746d66); writer.Write(16); writer.Write((short)1); writer.Write((short)2);
            writer.Write(Rate); writer.Write(Rate*4); writer.Write((short)4); writer.Write((short)16);
            writer.Write(0x61746164); writer.Write(Cursor*4);
            for (int i = 0; i < 2*Cursor; i++) writer.Write((short)Math.Round(_samples[i]*32767));
            writer.Flush();
            stream.Position = 0;
            using var sha = SHA256.Create();
            string hash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
            _exported = true;
            return hash;
        }
    }
}
#endif
