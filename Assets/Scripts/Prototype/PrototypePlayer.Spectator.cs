using System.Collections.Generic;
using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ClawCanopy.Prototype
{
    // Client presentation only. Keep the local camera and listener, and use the
    // living player's replicated pose and light. Never transfer input authority.
    public sealed partial class PrototypePlayer
    {
        private static readonly List<PrototypePlayer> ViewRoster = new List<PrototypePlayer>(4);
        private PrototypePlayer _following;
        private Renderer[] _hiddenCrew;
        private bool[] _previousHidden;
        public bool SpectatingCrew => _following && _following.IsAlive && !IsAlive;

        public override void OnStopClient()
        {
            ViewRoster.Remove(this);
            SetFollowing(null);
            base.OnStopClient();
        }

        private void SetFollowing(PrototypePlayer next)
        {
            if (ReferenceEquals(_following,next)) return;
            if (_hiddenCrew!=null)
                for (int i=0;i<_hiddenCrew.Length;i++)
                    if (_hiddenCrew[i]) _hiddenCrew[i].forceRenderingOff=_previousHidden[i];
            _hiddenCrew=null;
            _previousHidden=null;
            _following=next;
            if (!next) { if(_camera && _footFov>0) _camera.fieldOfView=_footFov; return; }
            var rig=next.transform.Find("SuppliedCrewVisual");
            if (!rig) return;
            // Hide the observed head from this client only. Preserve renderer
            // state so a target change or death cannot hide the next ragdoll.
            _hiddenCrew=rig.GetComponentsInChildren<Renderer>(true);
            _previousHidden=new bool[_hiddenCrew.Length];
            for(int i=0;i<_hiddenCrew.Length;i++)
            {
                _previousHidden[i]=_hiddenCrew[i].forceRenderingOff;
                _hiddenCrew[i].forceRenderingOff=true;
            }
        }

        private void CycleCrew(int direction)
        {
            int count=ViewRoster.Count;
            int index=ViewRoster.IndexOf(_following);
            if (index<0) index=direction>0 ? -1 : 0;
            for(int i=0;i<count;i++)
            {
                index=(index+direction+count)%count;
                var candidate=ViewRoster[index];
                if (candidate && candidate!=this && candidate.IsAlive)
                {
                    SetFollowing(candidate);
                    return;
                }
            }
            SetFollowing(null);
        }

        private void SpectatorInput(Mouse mouse)
        {
            if (!_cursorLocked || _menu.Open || _debugMenu || mouse==null ||
                !Session || !Session.Run || !Session.Run.IsNightActive) return;
            if (mouse.leftButton.wasPressedThisFrame) CycleCrew(1);
            else if (mouse.rightButton.wasPressedThisFrame) CycleCrew(-1);
        }

        private bool FollowCrewView()
        {
            if (IsAlive || !Session || !Session.Run || !Session.Run.IsNightActive)
            {
                SetFollowing(null);
                return false;
            }
            if (!SpectatingCrew || !ViewRoster.Contains(_following)) CycleCrew(1);
            if (!SpectatingCrew) return false;
            var subject=_following;
            _camera.fieldOfView=subject.truckId!=0 ? DriverFov : _footFov;
            _camera.transform.SetPositionAndRotation(subject.ViewPosition,
                Quaternion.Euler(subject.viewPitch,subject.transform.eulerAngles.y,0));
            _light.enabled=false;
            _torch.Show(!subject.InShip && !subject.Seated && subject.truckId==0,
                subject.BeamActive,subject.whiteLight,subject._focus);
            _weather.Tick(Session.Run);
            return true;
        }
    }
}
