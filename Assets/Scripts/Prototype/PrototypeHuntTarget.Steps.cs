#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    public sealed partial class PrototypeHuntTarget
    {
        private static readonly bool PreviewSteps = HasStepFlags();
        private static bool HasStepFlags()
        {
            var args = System.Environment.GetCommandLineArgs();
            return System.Array.IndexOf(args, "-csdev") >= 0 &&
                System.Array.IndexOf(args, "-cs-dino-steps") >= 0;
        }

        private DinosaurSteps _stepTrack;
        private Animator _stepAnimator;
        private int _ordinaryFrame = -1;
        private uint _stepSequence, _lastStepSequence;

        // Even epochs are silent. A delayed unreliable step from before cover
        // stays invalid after travel resumes, even if sync skipped the quiet frame.
        [SyncVar(hook = nameof(StepEpochChanged))] private uint _stepEpoch;

        private void StepEpochChanged(uint previous, uint current)
        {
            if (PreviewSteps && netId != 0) DinosaurSteps.Stop(netId);
        }

        private void SetStepTravel(bool audible)
        {
            if (((_stepEpoch & 1u) != 0) != audible) ++_stepEpoch;
        }

        public override void OnStopClient()
        {
            if (PreviewSteps && netId != 0) DinosaurSteps.Stop(netId);
            base.OnStopClient();
        }

        // Read-only evidence for the isolated development pair.
        internal uint AudioSendCount => _stepSequence;
        internal double AudioHideStart => _hideStart;
        internal double AudioHideDuration => HideSeconds;

        private void SampleTravelSteps()
        {
            if (!PreviewSteps || !isServer || netId == 0) return;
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
            Debug.Log($"DinoStep send {netId} {_cargo.SpeciesKey} {sequence} {stamp:R} {contact}");
            PairedStepAudioCheck.Observer?.Sent(this, sequence, stamp, contact, ordinary,
                _controller.isGrounded, Concealing || TreeGoal.HasValue || WaitingInCover,
                _raptorAction != RaptorAction.None || Watching, AmbushActive, _strikeVictim != null,
                _meal != Wildlife.Activity.Rest, Leaping, dead);
            RpcTravelStep(sequence, stamp, contact, _stepEpoch);
        }

        [ClientRpc(channel = Channels.Unreliable)]
        private void RpcTravelStep(uint sequence, double stamp, byte contact, uint epoch)
        {
            if (!PreviewSteps) return;
            var observer = PairedStepAudioCheck.Observer;
            if (unchecked((int)(sequence - _lastStepSequence)) <= 0)
            {
                observer?.Received(this, sequence, stamp, contact, NetworkTime.time, "repeat", 0);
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
                return;
            }
            int before = observer ? DinosaurSteps.PlaybackStarts : 0;
            DinosaurSteps.Play(netId, _cargo.SpeciesKey, transform.position, contact);
            observer?.Received(this, sequence, stamp, contact, received, "accepted",
                DinosaurSteps.PlaybackStarts - before);
        }
    }
}
#endif
