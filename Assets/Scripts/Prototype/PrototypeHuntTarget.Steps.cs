#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    public sealed partial class PrototypeHuntTarget
    {
        // Both prototype shortcuts share playback. Only detailed diagnostics need a flag.
        private static readonly bool TraceSteps = System.Array.IndexOf(
            System.Environment.GetCommandLineArgs(), "-cs-dino-steps") >= 0;

        private DinosaurSteps _stepTrack;
        private Animator _stepAnimator;
        private int _ordinaryFrame = -1;
        private uint _stepSequence, _lastStepSequence;

        // Even epochs are silent. A delayed unreliable step from before cover
        // stays invalid after travel resumes, even if sync skipped the quiet frame.
        [SyncVar(hook = nameof(StepEpochChanged))] private uint _stepEpoch;

        internal uint AudioEpoch => _stepEpoch;

        private void StepEpochChanged(uint previous, uint current)
        {
            if (netId == 0) return;
            var observer = PairedStepAudioCheck.Observer;
            var cover = GuestCoverPairCheck.Observer;
            int before = (observer || cover) ? DinosaurSteps.ActiveCount(netId) : 0;
            DinosaurSteps.Stop(netId);
            if (!observer && !cover) return;
            int after = DinosaurSteps.ActiveCount(netId);
            cover?.EpochChanged(this, previous, current, before, after);
            observer?.EpochChanged(this, previous, current, before, after);
        }

        private void SetStepTravel(bool audible)
        {
            if (((_stepEpoch & 1u) != 0) != audible) ++_stepEpoch;
        }

        public override void OnStopClient()
        {
            if (netId != 0) DinosaurSteps.Stop(netId);
            base.OnStopClient();
        }

        // Read-only evidence for the isolated development pair.
        internal uint AudioSendCount => _stepSequence;
        internal double AudioHideStart => _hideStart;
        internal double AudioHideDuration => HideSeconds;

        private void SampleTravelSteps()
        {
            if (!isServer || netId == 0) return;
            if (dead) { SetStepTravel(false); return; }
            if (!_stepAnimator) _stepAnimator = GetComponentInChildren<Animator>();
            if (!_stepAnimator) { SetStepTravel(false); return; }
            _stepTrack ??= new DinosaurSteps();
            bool ordinary = _ordinaryFrame == Time.frameCount && _controller.enabled &&
                _controller.isGrounded && !Concealing && !TreeGoal.HasValue && !WaitingInCover &&
                !AmbushActive && !_strikeVictim && !Watching && !Leaping && !_provoked &&
                _raptorAction == RaptorAction.None && !HerdFleeing && !Stampeding &&
                _meal == Wildlife.Activity.Rest && Animal != null &&
                (Animal.State is Wildlife.Activity.Roam or Wildlife.Activity.Follow or Wildlife.Activity.Flee);
            SetStepTravel(ordinary);
            byte contact = _stepTrack.Sample(_stepAnimator, transform.position, ordinary);
            if (contact == 0 || !ordinary) return;
            double stamp = NetworkTime.time;
            uint sequence = ++_stepSequence;
            if (TraceSteps) Debug.Log($"DinoStep send {netId} {_cargo.SpeciesKey} {sequence} {stamp:R} {contact}");
            PairedStepAudioCheck.Observer?.Sent(this, sequence, stamp, contact, ordinary,
                _controller.isGrounded, Concealing || TreeGoal.HasValue || WaitingInCover,
                _raptorAction != RaptorAction.None || Watching, AmbushActive, _strikeVictim != null,
                _meal != Wildlife.Activity.Rest, Leaping, dead);
            GuestCoverPairCheck.Observer?.Sent(this, sequence, stamp, contact, ordinary,
                _controller.isGrounded, Concealing || TreeGoal.HasValue || WaitingInCover,
                _raptorAction != RaptorAction.None || Watching, AmbushActive, _strikeVictim != null,
                _meal != Wildlife.Activity.Rest, Leaping, dead);
            RpcTravelStep(sequence, stamp, contact, _stepEpoch);
        }

        [ClientRpc(channel = Channels.Unreliable)]
        private void RpcTravelStep(uint sequence, double stamp, byte contact, uint epoch)
        {
            var observer = PairedStepAudioCheck.Observer;
            var cover = GuestCoverPairCheck.Observer;
            if (unchecked((int)(sequence - _lastStepSequence)) <= 0)
            {
                observer?.Received(this, sequence, stamp, contact, NetworkTime.time, "repeat", 0);
                cover?.Received(this, sequence, stamp, contact, NetworkTime.time, "repeat", 0);
                return;
            }
            _lastStepSequence = sequence;
            double received = NetworkTime.time;
            double age = received - stamp;
            if (epoch != _stepEpoch || (epoch & 1u) == 0 || double.IsNaN(age) ||
                age < -.1 || age > .25 || dead || Concealing || Leaping || Watching ||
                _meal != Wildlife.Activity.Rest || contact < 1 || contact > 4)
            {
                observer?.Received(this, sequence, stamp, contact, received,
                    age < -.1 ? "future" : age > .25 ? "stale" : "blocked", 0);
                cover?.Received(this, sequence, stamp, contact, received,
                    age < -.1 ? "future" : age > .25 ? "stale" : "blocked", 0);
                return;
            }
            int before = (observer || cover) ? DinosaurSteps.PlaybackStarts : 0;
            DinosaurSteps.Play(netId, _cargo.SpeciesKey, transform.position, contact);
            observer?.Received(this, sequence, stamp, contact, received, "accepted",
                DinosaurSteps.PlaybackStarts - before);
            cover?.Received(this, sequence, stamp, contact, received, "accepted",
                DinosaurSteps.PlaybackStarts - before);
        }
    }
}
#endif
