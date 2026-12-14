#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ClawCanopy.Prototype
{
    public sealed partial class PrototypePlayer
    {
        internal Vector2 ReturnLook => new Vector2(_yaw,_pitch);
        internal float ReturnSensitivity => _menu.Sensitivity;
        internal bool ReturnInputReady => !_fixtureOwnsMovement && !debugFlight && !_fieldUnfocused &&
            !_inputInterrupted && _cursorLocked && !_menu.Open && !_debugMenu && !Seated;
        internal uint ReturnDriver => _truck && truckId==_truck.netId ? truckId : 0;
        internal Vector2 ReturnMove => _move;
        internal bool ReturnBrake => _brake;
        internal bool ReturnReel => _reel;
    }

    // -csdev -cs-player-return-check. No scripted movement ownership. Aim and all
    // controls after the initial placement go through Unity's regular input update.
    internal sealed partial class ReturnHaulCheck
    {
        private bool _playerRoute, _lostFocus;
        private Keyboard _keyboard;
        private Mouse _pointer;
        private StreamWriter _inputs;
        private uint _personId, _truckId;
        private int _bodyUses, _actions, _winchActions, _fieldInputs;
        private string _requested="Neutral";
        private bool _exitClear;
        private Vector3 _exitPoint;

        private void OnApplicationFocus(bool focused)
        {
            if (_playerRoute && _keyboard!=null && !focused) _lostFocus=true;
        }

        private void BeginPlayerCapture(Vector3 center)
        {
            _report.scope=_playerDock ?
                "Mapped local Raptor pickup, return, exit and unload. Staged start, paused wildlife, no launch." :
                "Mapped local Raptor pickup, straight drive and voluntary exit. Staged start, paused wildlife, no delivery.";
            Require(Application.isFocused && _operator.isOwned && _operator.ReturnInputReady &&
                _operator.ReturnSensitivity>0 && _operator.netId!=0 && _truck.netId!=0 &&
                _winch.netId==_truck.netId,"Focused local operator and truck required");
            _personId=_operator.netId;
            _truckId=_truck.netId;
            _inputs=new StreamWriter(Path.Combine(_folder,"input.csv"));
            _inputs.WriteLine("tick,phase,request,key,operator,truck,driver,px,py,pz,foot,grounded,range,reach,ray,pending,target,revision,move,brake,reel,bodyUses,winchActions,actions,inputs,exitClear,exitX,exitY,exitZ,support"+
                (_playerDock ? DockColumns : ""));
            _operator.PlaceForGripCheck(new Vector3(center.x,.24f,Mathf.Max(42,center.z+2.4f)));
            _keyboard=InputSystem.AddDevice<Keyboard>();
            _pointer=InputSystem.AddDevice<Mouse>();
            _keyboard.MakeCurrent();
            _pointer.MakeCurrent();
            NetworkDiagnostics.InMessageEvent+=PlayerCommand;
            QueueControls();
        }

        private void EndPlayerCapture()
        {
            NetworkDiagnostics.InMessageEvent-=PlayerCommand;
            if (_keyboard!=null && _keyboard.added) InputSystem.RemoveDevice(_keyboard);
            if (_pointer!=null && _pointer.added) InputSystem.RemoveDevice(_pointer);
            _inputs?.Dispose();
        }

        private void PlayerCommand(NetworkDiagnostics.MessageInfo info)
        {
            if (!_operator || !(info.message is CommandMessage cmd) || cmd.netId!=_personId ||
                cmd.componentIndex!=_operator.ComponentIndex) return;
            string name=Mirror.RemoteCalls.RemoteProcedureCalls.GetDelegate(cmd.functionHash)?.Method.Name;
            if (name==null) return;
            if (name.StartsWith("InvokeUserCode_CmdBodyUse__",StringComparison.Ordinal)) _bodyUses++;
            if (name.StartsWith("InvokeUserCode_CmdWinchAction__",StringComparison.Ordinal)) _winchActions++;
            if (name.StartsWith("InvokeUserCode_CmdAction__",StringComparison.Ordinal)) _actions++;
            if (name.StartsWith("InvokeUserCode_CmdFieldInput__",StringComparison.Ordinal)) _fieldInputs++;
        }

        private void QueueControls(FieldAction? action=null,Vector3? direction=null,bool holdBrake=false)
        {
            Require(Application.isFocused && !_lostFocus && _operator.ReturnInputReady,"Input interrupted");
            _requested=action?.ToString() ?? "Neutral";
            InputSystem.QueueStateEvent(_keyboard,_turn.HasValue ? TurnKeys(action) : holdBrake ?
                new KeyboardState(FieldKeys.For(FieldAction.Brake),FieldKeys.For(FieldAction.Use)) : action.HasValue ?
                new KeyboardState(FieldKeys.For(action.Value)) : new KeyboardState());
            if (!direction.HasValue) return;
            var angles=Quaternion.LookRotation(direction.Value).eulerAngles;
            var look=_operator.ReturnLook;
            var turn=new Vector2(Mathf.DeltaAngle(look.x,angles.y),-Mathf.DeltaAngle(look.y,angles.x));
            InputSystem.QueueStateEvent(_pointer,new MouseState {
                delta=Vector2.ClampMagnitude(turn,15)/_operator.ReturnSensitivity });
        }

        private uint RayTarget()
        {
            if (_operator.ReturnDriver!=0 || !_operator.InteractionRay(_operator.ViewPosition,
                _operator.LookDirection,out var hit,4,~0,Ignore)) return 0;
            if (hit.collider.GetComponentInParent<PrototypeCarcass>()==_cargo) return _report.netId;
            return hit.collider.GetComponentInParent<PrototypeTruck>()==_truck ? _truckId : 0;
        }

        private float PlayerRange => Vector3.Distance(_operator.transform.position,_truck.transform.position);

        private void PlayerSample(string phase)
        {
            Require(!_lostFocus && Application.isFocused && _operator.ReturnInputReady &&
                _operator.netId==_personId && _operator.isOwned && _truck.netId==_truckId &&
                _winch.netId==_truckId && Keyboard.current==_keyboard && _keyboard.enabled,
                "Input, ownership or focus changed");
            var p=_operator.transform.position;
            bool driving=_operator.ReturnDriver!=0;
            if (_playerDock) TrackDock();
            Sample(phase,driving ? _segment : -1,driving ? _operator.ReturnMove.y : 0,
                driving ? _operator.ReturnMove.x : 0,driving && _operator.ReturnBrake);
            string key="None";
            if (_requested!="Neutral")
            {
                var mapped=FieldKeys.For((FieldAction)Enum.Parse(typeof(FieldAction),_requested));
                Require(_keyboard[mapped].isPressed,"Mapped key not held");
                key=mapped.ToString();
            }
            bool supported=!driving && Physics.Raycast(p+Vector3.up*.2f,Vector3.down,out var ground,.45f,~0,Ignore)
                && !ground.rigidbody && ground.normal.y>=.707107f && !(ground.collider is CharacterController);
            if (phase=="exit")
            {
                Require(_keyboard[FieldKeys.For(FieldAction.Brake)].isPressed,"Brake released during exit");
                if (_requested=="Use") key+="+"+FieldKeys.For(FieldAction.Brake);
            }
            _inputs.WriteLine(F($"{_report.ticks},{phase},{_requested},{key},{_personId},{_truckId},{_operator.ReturnDriver},{V(p)},{_operator.GripFoot},{_operator.GripGrounded},")+
                F($"{PlayerRange:R},{Vector3.Distance(p,_cargo.Body.worldCenterOfMass):R},{RayTarget()},{_operator.GripPendingBody},{(_winch.Target ? _winch.Target.netId : 0u)},{_winch.OperationRevision},")+
                F($"{_operator.ReturnMove.y:R},{_operator.ReturnBrake},{_operator.ReturnReel},{_bodyUses},{_winchActions},{_actions},{_fieldInputs},{_exitClear},{V(_exitPoint)},{supported}")+
                (_playerDock ? DockFields() : ""));
            if (phase=="land" && _operator.GripFoot && _operator.GripGrounded && supported &&
                Flat(p-_exitPoint).magnitude<.25f && Mathf.Abs(p.y-_exitPoint.y)<.25f) _stable++;
            else if (phase=="land") _stable=0;
        }

        private bool InBed() => _cargo.IsClaimedBy(_truckId) && _cargo.IsSecured && !_winch.Target &&
            _winch.SecuredCount==1 && _parts.All(b=>b.isKinematic);

        private IEnumerator PlayerGate()
        {
            PlayerSample("pickup");
            if (!_operator.GripFoot || !_operator.GripGrounded || !Loose() || _report.hookDistance>4 ||
                _report.initialCable<=3.5f || _report.initialCable>30 || !_report.hookClear || !_report.cableClear ||
                _report.hookSpeed>1 || PlayerRange<=5 || Flat(_truck.Body.position-Route[0]).magnitude>.25f)
            { Outcome("pickup-setup","Check standing pose, ranges and paths"); yield break; }
            _report.setup=true;
            string phase="aim";
            int age=0;
            bool pulled=false, pinned=false;
            for (int i=0;i<(_playerDock ? 5000 : 2000);i++)
            {
                if (age>=(phase=="reel" ? 700 : phase=="drive" ? (_playerDock ? 3000 : 400) : 180))
                { Outcome(phase+"-timeout",_winch.Status); yield break; }
                FieldAction? key=null;
                _turn=null;
                Vector3? aim=null;
                switch (phase)
                {
                    case "aim": case "hook":
                        aim=_cargo.Body.worldCenterOfMass-_operator.ViewPosition;
                        if (phase=="hook") key=FieldAction.Use;
                        break;
                    case "face": case "walk":
                        aim=Vector3.left;
                        if (phase=="walk") key=FieldAction.Forward;
                        break;
                    case "reel": key=FieldAction.Reel; break;
                    case "secure": if (age==0) key=FieldAction.Secure; break;
                    case "cab":
                        aim=_truck.transform.TransformPoint(new Vector3(0,1.3f,0))-_operator.ViewPosition;
                        break;
                    case "enter": if (age==0) key=FieldAction.Use; break;
                    case "exit": key=age==0 ? FieldAction.Use : FieldAction.Brake; break;
                    case "drive":
                        if (_playerDock) key=DockPedal();
                        else if (_truck.SpeedMetresPerSecond<2.4f) key=FieldAction.Forward;
                        break;
                    case "brake": key=FieldAction.Brake; break;
                }
                QueueControls(key,aim,phase=="exit" && age==0);
                yield return _end;
                PlayerSample(phase);
                age++;
                if (_report.secured && !InBed())
                { Outcome("cargo-lost",phase); yield break; }
                if (_truck.SpeedMetresPerSecond>5 || (_playerDock ? _routeError>3 :
                    Mathf.Abs(_truck.Body.position.z-40)>1 || _truck.Body.position.x<12) ||
                    _run.Cash!=_report.cash || _run.QuotaCredit!=_report.quota)
                { Outcome("route-bound",phase); yield break; }
                if (_report.hooked && !_report.secured && phase!="secure" &&
                    (_winch.Target!=_cargo || !_cargo.IsClaimedBy(_truckId)))
                { Outcome("hook-lost",phase); yield break; }
                if ((phase=="drive" || phase=="brake") &&
                    (_operator.ReturnDriver!=_truckId || !_truck.IsDriven))
                { Outcome("driver-lost",phase); yield break; }
                string next=phase;
                switch (phase)
                {
                    case "aim":
                        if (age>=5 && RayTarget()==_report.netId && _operator.GripGrounded) next="hook";
                        break;
                    case "hook":
                        pinned|=_operator.GripPendingBody==_report.netId;
                        if (_winch.Target==_cargo && _cargo.IsClaimedBy(_truckId))
                        {
                            if (!pinned || _bodyUses!=1 || _operator.IsDragging)
                            { Outcome("hook-evidence","Expected pinned body and one Use command"); yield break; }
                            _report.hooked=true;
                            next="face";
                        }
                        break;
                    case "face":
                        if (age>=5 && Vector3.Dot(_operator.LookDirection,Vector3.left)>.999f) next="walk";
                        break;
                    case "walk":
                        if (PlayerRange<3.5f) next="arrive";
                        break;
                    case "arrive":
                        if (age>=10 && _operator.ReturnMove.sqrMagnitude==0 && PlayerRange<5 &&
                            _operator.GripFoot && _operator.GripGrounded)
                        {
                            if (Cable()<=3.5f) { Outcome("unverified-pull","Already within range"); yield break; }
                            next="reel";
                        }
                        break;
                    case "reel":
                        _report.reelTicks++;
                        pulled|=_operator.ReturnReel && _winch.Status=="Reeling" && PlayerRange<5;
                        if (pulled && Cable()<=3.5f) next="secure";
                        break;
                    case "secure":
                        if (InBed() && _winchActions==1)
                        {
                            _report.secureCable=Cable();
                            _report.secured=true;
                            next="cab";
                        }
                        break;
                    case "cab":
                        if (age>=10 && RayTarget()==_truckId) next="enter";
                        break;
                    case "enter":
                        if (_operator.ReturnDriver==_truckId && _truck.IsDriven && _actions==1) next="drive";
                        break;
                    case "drive":
                        if (_playerDock ? DockBrakingPoint() : _truck.Body.position.x<=15) next="brake";
                        break;
                    case "brake":
                        _stable=_operator.ReturnBrake && _operator.ReturnMove.sqrMagnitude==0 &&
                            _truck.SpeedMetresPerSecond<.15f ? _stable+1 : 0;
                        if (_stable>=15)
                        {
                            if (_playerDock && !AtDock())
                            { Outcome("dock-miss","Stopped outside dock pose tolerance"); yield break; }
                            _exitClear=_truck.TryDriverExit(out _exitPoint);
                            if (!_exitClear) { Outcome("exit-blocked","No supported exit"); yield break; }
                            next="exit";
                        }
                        break;
                    case "exit":
                        if (_actions==2 && _operator.GripFoot && !_truck.IsDriven)
                        { _stable=0; next="land"; }
                        break;
                    case "land":
                        if (_stable>=10)
                        {
                            if (!_playerDock) Outcome("supported-exit","Mapped pickup and straight drive complete");
                            else
                            {
                                var unload=PlayerUnload();
                                while (unload.MoveNext()) yield return unload.Current;
                            }
                            yield break;
                        }
                        break;
                }
                if (next!=phase) { phase=next; age=0; }
            }
            Outcome("player-timeout",phase);
        }
    }

    public sealed partial class PrototypePlayer
    {
        internal bool DockReleaseReady(PrototypeWinch winch) =>
            GripFoot && GripGrounded && !IsDragging && Time.time>=_actionTime &&
            NearestHudWinch()==winch && NearestWinch(5)==winch;
    }

    // -csdev -cs-player-dock-check. Use the same polyline as the server fixture,
    // but request discrete mapped keys and measure what the server actually receives.
    internal sealed partial class ReturnHaulCheck
    {
        private const int DockEnd=11;
        private const string DockColumns=",turn,turnKey,routeError,aimError,xMargin,yMargin,zMargin";
        private bool _playerDock;
        private int _segment=1;
        private FieldAction? _turn;
        private float _routeError, _aimError;

        private void TrackDock()
        {
            var p=Flat(_truck.Body.position);
            var aim=RouteAim(Route,DockEnd,p,ref _segment,out _routeError);
            _aimError=Vector3.SignedAngle(Flat(_truck.transform.forward),aim-p,Vector3.up);
        }

        private KeyboardState TurnKeys(FieldAction? pedal)
        {
            var turn=FieldKeys.For(_turn.Value);
            return pedal.HasValue ? new KeyboardState(turn,FieldKeys.For(pedal.Value)) : new KeyboardState(turn);
        }

        private string DockFields()
        {
            string key="None";
            if (_turn.HasValue)
            {
                var mapped=FieldKeys.For(_turn.Value);
                Require(_keyboard[mapped].isPressed,"Steering key lost");
                key=mapped.ToString();
            }
            Vector3 d=_cargo.transform.position-_pad;
            float x=5-Mathf.Abs(d.x), z=5-Mathf.Abs(d.z);
            float y=Mathf.Min(d.y+.5f,5-d.y);
            int turn=_turn==FieldAction.Left ? -1 : _turn==FieldAction.Right ? 1 : 0;
            return F($",{turn},{key},{_routeError:R},{_aimError:R},{x:R},{y:R},{z:R}");
        }

        private FieldAction? DockPedal()
        {
            // Anticipate yaw already in progress during input transmission and wheel recentering.
            float error=_aimError-.16f*_truck.Body.angularVelocity.y*Mathf.Rad2Deg;
            if (Mathf.Abs(error)>1.5f) _turn=error>0 ? FieldAction.Right : FieldAction.Left;
            float speed=Flat(_truck.Body.linearVelocity).magnitude;
            float limit=(_segment==1 || _segment==6) ? 3 : 2.2f;
            if (_segment==DockEnd) limit=Mathf.Clamp((Route[DockEnd].x-_truck.Body.position.x)*1.1f,.9f,2.2f);
            if (speed>limit+.45f) return FieldAction.Brake;
            if (speed<limit-.28f) return FieldAction.Forward;
            return null;
        }

        private bool DockBrakingPoint()
        {
            float speed=Flat(_truck.Body.linearVelocity).magnitude;
            return _segment==DockEnd && Route[DockEnd].x-_truck.Body.position.x<=
                .20f+speed*.06f+speed*speed/(2*16.2f);
        }

        private bool AtDock()
        {
            _report.dock=_truck.Body.position;
            _report.dockYaw=_truck.transform.eulerAngles.y;
            _report.dockSpeed=_truck.SpeedMetresPerSecond;
            return _segment==DockEnd && Flat(_report.dock-Route[DockEnd]).magnitude<=1 &&
                Mathf.Abs(Mathf.DeltaAngle(_report.dockYaw,90))<=15;
        }

        private bool Parked()
        {
            return !_truck.IsDriven && _operator.ReturnDriver==0 && _operator.GripFoot &&
                _truck.SpeedMetresPerSecond<.15f && Flat(_truck.Body.position-Route[DockEnd]).magnitude<=1 &&
                Mathf.Abs(Mathf.DeltaAngle(_truck.transform.eulerAngles.y,90))<=15 &&
                _run.Cash==_report.cash && _run.QuotaCredit==_report.quota;
        }

        private IEnumerator PlayerUnload()
        {
            if (!Parked() || PlayerRange>=5 || OnPad(_operator.transform.position))
            { Outcome("operator-position","Check driver exit, pad and winch range"); yield break; }
            if (!InBed() || _winchActions!=1 || _winch.ObservedIntent(false)!=PrototypeWinch.Intent.Unload ||
                !_operator.DockReleaseReady(_winch))
            { Outcome("unload-unavailable","Check cooldown, observed winch and intent"); yield break; }

            ulong revision=_winch.OperationRevision;
            _report.releaseTarget=_truck.transform.TransformPoint(new Vector3(3.5f,.5f,-1));
            for (int i=0;i<50;i++)
            {
                if (i==0) QueueControls(FieldAction.Release);
                else QueueControls();
                yield return _end;
                PlayerSample("unload");
                if (!Parked() || PlayerRange>=5)
                { Outcome("operator-position","Moved during release"); yield break; }
                if (!Loose()) continue;
                if (_winchActions!=2 || _winch.OperationRevision<=revision)
                { Outcome("unload-evidence","Missing command or revision"); yield break; }
                _report.unloaded=true;
                _report.released=_cargo.transform.position;
                break;
            }
            if (!_report.unloaded) { Outcome("unload-refused",_winch.Status); yield break; }
            for (int i=0;i<100;i++)
            {
                QueueControls();
                yield return _end;
                PlayerSample("loose");
                if (!Parked() || !Loose() || _winchActions!=2 || _actions!=2 || _bodyUses!=1)
                { Outcome("post-release-state","Check loose cargo, driver, inputs or balance"); yield break; }
            }
            _report.loose=true;
            _report.settled=_cargo.transform.position;
            _report.onPad=OnPad(_report.settled);
            if (!_report.onPad) Outcome("placement-miss","Loose root outside pad after two seconds");
            else Outcome("docked-unloaded","Loose root on pad, truck parked, launch excluded");
        }
    }
}
#endif
