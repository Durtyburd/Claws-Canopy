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
        internal float ReturnImpact => _impact.magnitude;
        internal bool ReturnInvulnerable => DevelopmentCheatsEnabled && debugInvulnerable;
    }

    // -csdev -cs-player-return-check. No scripted movement ownership. Aim and all
    // controls after the initial placement go through Unity's regular input update.
    internal sealed partial class ReturnHaulCheck
    {
        private bool _playerRoute, _lostFocus;
        private bool _liveWildlife;
        private StreamWriter _wildLog;
        private PrototypeHuntTarget[] _wildRoster;
        private uint[] _wildIds;
        private string[] _wildSpecies;
        private string _wildPhase="setup";
        private int _wildSeed, _wildTick;
        private float _wildHealth;
        private StreamWriter _exposure;
        private bool _closeEncounter;
        private PrototypeHuntTarget _visitor;
        private uint _visitorId;
        private Vector3 _visitorStart;
        private StreamWriter _encounterLog;

        private void StageCloseRaptor()
        {
            Require(_encounterLog==null && !_operator.ReturnInvulnerable && _operator.ExposedOnFoot,
                "Expected one unprotected encounter staging");
            // The live roster is sorted by network ID and excludes the pickup body.
            _visitor=_wildRoster.FirstOrDefault(a=>a && a.isActiveAndEnabled && !a.IsDead &&
                a.GetComponent<PrototypeCarcass>().SpeciesKey=="Raptor" && a.GetComponent<CharacterController>().enabled);
            Require(_visitor && _visitor!=_target && _visitor.netId!=_report.netId && _visitor.isServer,
                "No distinct live Raptor");
            _visitorId=_visitor.netId;
            var motor=_visitor.GetComponent<CharacterController>();
            var site=_report.observer+Vector3.right*6;
            Require(Physics.Raycast(site+Vector3.up*2,Vector3.down,out var ground,4,~0,Ignore) &&
                !ground.rigidbody && !(ground.collider is CharacterController) && ground.normal.y>=.788f &&
                Mathf.Abs(ground.point.y-site.y)<.5f,"Invalid east support");
            var scale=motor.transform.lossyScale;
            float radius=motor.radius*Mathf.Max(Mathf.Abs(scale.x),Mathf.Abs(scale.z));
            float half=Mathf.Max(radius,motor.height*Mathf.Abs(scale.y)*.5f);
            var facing=Quaternion.LookRotation(Vector3.left);
            var offset=facing*Vector3.Scale(motor.center,scale);
            _visitorStart=ground.point+Vector3.up*(half-offset.y+motor.skinWidth);
            var axis=Vector3.up*(half-radius);
            var center=_visitorStart+offset;
            Require(!Physics.CheckCapsule(center-axis,center+axis,radius,~0,Ignore),"Blocked east staging capsule");
            _encounterLog=new StreamWriter(Path.Combine(_folder,"encounter.csv"));
            _encounterLog.WriteLine("sample,tick,time,phase,visitor,alive,active,mode,x,y,z,px,py,pz,animalDelta,playerDelta,range,exposed,health,impact,cargo,net,target,owned,secured,revision");
            RecordEncounter("original");
            motor.enabled=false;
            try { _visitor.transform.SetPositionAndRotation(_visitorStart,facing); }
            finally { motor.enabled=true; }
            Physics.SyncTransforms();
            Require(Vector3.Distance(_visitor.transform.position,_visitorStart)<.001f && _visitor.isActiveAndEnabled &&
                !_visitor.IsDead && motor.enabled,"Raptor staging failed");
            RecordEncounter("placed");
        }

        private void RecordEncounter(string sample)
        {
            Require(!_operator.ReturnInvulnerable && (!_visitor || _visitor.netId==_visitorId),
                "Invulnerability or Raptor identity changed");
            var p=_operator.transform.position;
            string actor=_visitor
                ? F($"{!_visitor.IsDead},{_visitor.isActiveAndEnabled},{_visitor.SampleMovementMode},{V(_visitor.transform.position)}")
                : "False,False,Missing,,,";
            string delta=_visitor && sample!="original" ? F($"{Vector3.Distance(_visitorStart,_visitor.transform.position):R}") : "";
            string range=_visitor ? F($"{Vector3.Distance(p,_visitor.transform.position):R}") : "";
            _encounterLog.WriteLine(F($"{sample},{_wildTick},{Time.fixedTime:R},{_wildPhase},{_visitorId},{actor},{V(p)},")+
                F($"{delta},{Vector3.Distance(p,_report.observer):R},{range},{_operator.ExposedOnFoot && !_operator.InShip},")+
                F($"{_operator.RescueHp:R},{_operator.ReturnImpact:R},{_report.cargoId},{_report.netId},")+
                F($"{(_winch.Target ? _winch.Target.netId : 0u)},{_cargo && _cargo.IsClaimedBy(_truckId)},{_cargo && _cargo.IsSecured},{_winch.OperationRevision}"));
        }

        private void BeginExposure()
        {
            _report.scope="Mapped solo Raptor delivery and empty retry. Staged pickup, live wildlife.";
            if (_closeEncounter) _report.scope+=" Single close encounter staging.";
            _wildSeed=Wildlife.NightSeed;
            _exposure=new StreamWriter(Path.Combine(_folder,"exposure.csv"));
            _exposure.WriteLine("tick,time,phase,sample,seed,operator,truck,health,impact,invulnerable,truckHealth,exposed,driver,inShip");
            SampleExposure("initial");
            BeginReturnAudio();
        }

        private void SampleExposure(string sample)
        {
            _wildHealth=_operator.RescueHp;
            if (_encounterLog!=null) RecordEncounter(sample);
            _exposure.WriteLine(F($"{_wildTick},{Time.fixedTime:R},{_wildPhase},{sample},{_wildSeed},{_operator.netId},{_truck.netId},{_wildHealth:R},")+
                F($"{_operator.ReturnImpact:R},{_operator.ReturnInvulnerable},{_truck.HealthFraction:R},{_operator.ExposedOnFoot},{_operator.ReturnDriver},{_operator.InShip}"));
        }

        private void BeginWildCapture(PrototypeHuntTarget[] roster)
        {
            _wildRoster=roster.Where(a=>a!=_target).OrderBy(a=>a.netId).ToArray();
            _wildIds=_wildRoster.Select(a=>a.netId).ToArray();
            _wildSpecies=_wildRoster.Select(a=>a.GetComponent<PrototypeCarcass>().SpeciesKey).ToArray();
            Require(_wildRoster.Any(a=>!a.IsDead && a.isActiveAndEnabled),"No live wildlife at staging");
            _wildLog=new StreamWriter(Path.Combine(_folder,"wildlife.csv"));
            _wildLog.WriteLine("tick,time,phase,seed,operator,health,net,species,alive,active,mode,x,y,z,playerRange,truckRange");
            SampleWildlife(0,"setup");
        }

        // Fixed initial roster. Retain missing entries without attributing disappearance to a kill.
        private void SampleWildlife(int tick,string phase)
        {
            _wildTick=tick;
            _wildPhase=phase;
            Require(_operator && _truck && Wildlife.NightSeed==_wildSeed,"Live observation lost host or seed");
            SampleExposure("roster");
            string prefix=F($"{tick},{Time.fixedTime:R},{phase},{_wildSeed},{_operator.netId},{_operator.RescueHp:R},");
            for (int i=0;i<_wildRoster.Length;i++)
            {
                var a=_wildRoster[i];
                string key=prefix+F($"{_wildIds[i]},{_wildSpecies[i]},");
                if (!a) { _wildLog.WriteLine(key+"False,False,Missing,,,,,"); continue; }
                Require(a.netId==_wildIds[i],"Wildlife identity changed");
                Vector3 p=a.transform.position;
                _wildLog.WriteLine(key+F($"{!a.IsDead},{a.isActiveAndEnabled},{a.SampleMovementMode},{V(p)},")+
                    F($"{Vector3.Distance(p,_operator.transform.position):R},{Vector3.Distance(p,_truck.Body.position):R}"));
            }
        }

        private void WriteWildResult()
        {
            File.WriteAllText(Path.Combine(_folder,"wildlife.txt"),
                F($"seed={_wildSeed}\nactors={_wildIds?.Length ?? 0}\ntick={_wildTick}\nphase={_wildPhase}\nhealth={_wildHealth:R}\n")+
                $"cargo={_report.cargoId}\nnet={_report.netId}\noutcome={_report.outcome}\ndetail={Clean(_report.detail)}\nerror={Clean(_report.error)}\n");
        }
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
            _report.scope=_liveWildlife ? _report.scope : _playerDelivery ? "Mapped solo Raptor delivery and empty retry. Staged pickup, paused wildlife." : _playerDock ?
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
            EndReturnAudio();
            NetworkDiagnostics.InMessageEvent-=PlayerCommand;
            if (_keyboard!=null && _keyboard.added) InputSystem.RemoveDevice(_keyboard);
            if (_pointer!=null && _pointer.added) InputSystem.RemoveDevice(_pointer);
            _inputs?.Dispose();
            _deliveryLog?.Dispose();
            _wildLog?.Dispose();
            _exposure?.Dispose();
            _encounterLog?.Dispose();
        }

        private void PlayerCommand(NetworkDiagnostics.MessageInfo info)
        {
            if (!_operator || !(info.message is CommandMessage cmd) || cmd.netId!=_personId ||
                cmd.componentIndex!=_operator.ComponentIndex) return;
            string name=Mirror.RemoteCalls.RemoteProcedureCalls.GetDelegate(cmd.functionHash)?.Method.Name;
            if (name==null) return;
            if (name.StartsWith("InvokeUserCode_CmdBodyUse__",StringComparison.Ordinal)) _bodyUses++;
            if (name.StartsWith("InvokeUserCode_CmdWinchAction__",StringComparison.Ordinal)) _winchActions++;
            if (name.StartsWith("InvokeUserCode_CmdAction__",StringComparison.Ordinal))
            {
                _actions++;
                if (_playerDelivery && _deliveryLog!=null) ObserveDeliveryUse(info,cmd);
            }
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
            else if (_playerDelivery)
            {
                var finish=PlayerDelivery();
                while (finish.MoveNext()) yield return finish.Current;
            }
            else Outcome("docked-unloaded","Loose root on pad, truck parked, launch excluded");
        }
    }

    // -csdev -cs-player-delivery-check. Continue the verified dock trace without
    // changing ownership of movement. Only the mapped Use command can launch.
    internal sealed partial class ReturnHaulCheck
    {
        [Serializable] private sealed class DeliveryTrace
        {
            public int samples;
            public Vector3 landing, exitQuery, button;
            public System.Collections.Generic.List<DeliveryUse> receipts=new System.Collections.Generic.List<DeliveryUse>();
        }

        [Serializable] private sealed class DeliveryUse
        {
            public int action, frame;
            public double network, real;
            public string hit, notice;
            public float distance;
            public bool ready, grounded, clear, offPad, sameLoose, absent, correctTarget;
            public Vector3 eye, direction, point;
        }

        private const string EmptyNotice="Place a loose carcass or fallen crewmate on the pad";
        private bool _playerDelivery;
        private readonly DeliveryTrace _delivery=new DeliveryTrace();
        private StreamWriter _deliveryLog;
        private Collider _button;
        private string _dispatchFailure;

        private bool CargoGone() => !_cargo && !NetworkServer.spawned.ContainsKey(_report.netId) &&
            !NetworkClient.spawned.ContainsKey(_report.netId);

        private bool SameLoose() => _cargo && _cargo.CargoId==_report.cargoId && _cargo.netId==_report.netId &&
            NetworkServer.spawned.TryGetValue(_report.netId,out var id) && id==_cargo.netIdentity &&
            NetworkClient.spawned.TryGetValue(_report.netId,out var local) && local==id &&
            _target.IsDead && !_cargo.IsDelivered && Loose() && OnPad(_cargo.transform.position);

        private bool OtherCargo() => FindObjectsByType<PrototypeCarcass>(FindObjectsSortMode.None).Any(c=>
            c!=_cargo && !c.IsAttached && !c.IsSecured && OnPad(c.transform.position) &&
            c.TryGetComponent<PrototypeHuntTarget>(out var target) && target.IsDead);

        private Collider DeliveryHit(out RaycastHit hit)
        {
            return _operator.InteractionRay(_operator.ViewPosition,_operator.LookDirection,out hit,4,~0,Ignore)
                ? hit.collider : null;
        }

        // Mirror diagnostics precede the command delegate. Repeat the server's
        // non-self first-hit query without dispatching, substituting or aiming.
        private void ObserveDeliveryUse(NetworkDiagnostics.MessageInfo info,CommandMessage cmd)
        {
            try
            {
                var reader=new NetworkReader(cmd.payload);
                Require(info.channel==Channels.Reliable && reader.ReadVarInt()==0 && reader.Remaining==0,
                    "Unexpected action payload");
                var collider=DeliveryHit(out var hit);
                bool truck=collider && collider.GetComponentInParent<PrototypeTruck>()==_truck;
                var entry=new DeliveryUse {
                    action=_actions, frame=Time.frameCount, network=NetworkTime.time, real=Time.realtimeSinceStartupAsDouble,
                    hit=collider ? collider.name : "", distance=hit.distance, eye=_operator.ViewPosition,
                    direction=_operator.LookDirection, point=hit.point, ready=_operator.DeliveryReady,
                    notice=_operator.DeliveryNotice, grounded=_operator.GripFoot && _operator.GripGrounded,
                    offPad=!OnPad(_operator.transform.position), clear=ClearPad(), sameLoose=SameLoose(),
                    absent=CargoGone(), correctTarget=_actions==3 ? truck : _actions==4 ?
                        _operator.ReturnDriver==_truckId : collider==_button
                };
                _delivery.receipts.Add(entry);
                if (!entry.ready || !entry.correctTarget || (_actions!=4 && !entry.grounded) ||
                    (_actions<6 ? !entry.sameLoose : !entry.absent) || _actions>6 ||
                    (_actions>=5 && (!entry.clear || !entry.offPad || entry.notice!="" || OtherCargo())))
                    _dispatchFailure="Unexpected Use state or first hit at action "+_actions;
            }
            catch (Exception e) { _dispatchFailure=e.ToString(); }
        }

        private void RecordDelivery(string phase)
        {
            if (_liveWildlife) SampleWildlife(_report.ticks+_delivery.samples+1,phase);
            CheckNight();
            Require(!_lostFocus && Application.isFocused && _operator.ReturnInputReady && _operator.isOwned &&
                _operator.netId==_personId && _truck.netId==_truckId && _winch.netId==_truckId &&
                Keyboard.current==_keyboard && _keyboard.enabled,"Delivery input or identity lost");
            Require(Mathf.Abs(Time.fixedTime-_lastTime-Step)<.0001f,"Delivery physics gap");
            _lastTime=Time.fixedTime;
            string key="None", turn="None";
            if (_requested!="Neutral")
            {
                var mapped=FieldKeys.For((FieldAction)Enum.Parse(typeof(FieldAction),_requested));
                Require(_keyboard[mapped].isPressed,"Delivery control lost");
                key=mapped.ToString();
            }
            if (_turn.HasValue)
            {
                var mapped=FieldKeys.For(_turn.Value);
                Require(_keyboard[mapped].isPressed,"Clearance steering lost");
                turn=mapped.ToString();
            }
            if (phase=="leave")
            {
                Require(_keyboard[FieldKeys.For(FieldAction.Brake)].isPressed,"Brake lost before landing");
                if (_requested=="Use") key+="+"+FieldKeys.For(FieldAction.Brake);
            }
            var p=_operator.transform.position;
            bool support=_operator.GripFoot && _operator.GripGrounded &&
                Physics.Raycast(p+Vector3.up*.2f,Vector3.down,out var floor,.45f,~0,Ignore) &&
                !floor.rigidbody && !(floor.collider is CharacterController) && floor.normal.y>=.707107f;
            var ray=DeliveryHit(out var hit);
            var root=_cargo ? _cargo.transform.position : Vector3.zero;
            int tick=_report.ticks+(++_delivery.samples);
            _deliveryLog.WriteLine(F($"{tick},{Time.fixedTime:R},{NetworkTime.time:R},{Time.realtimeSinceStartupAsDouble:R},{phase},{_requested},{key},{turn},{_personId},{_truckId},{_operator.ReturnDriver},{V(p)},{support},{V(_truck.Body.position)},")+
                F($"{_truck.transform.eulerAngles.y:R},{_truck.SpeedMetresPerSecond:R},{_operator.ReturnMove.x:R},{_operator.ReturnMove.y:R},{_operator.ReturnBrake},{ClearPad()},{!OnPad(p)},{_actions},{_bodyUses},{_winchActions},")+
                F($"{(_cargo ? _cargo.netId : 0u)},{(_cargo ? _cargo.CargoId : "")},{V(root)},{SameLoose()},{CargoGone()},{Clean(ray ? ray.name : "")},{hit.distance:R},")+
                F($"{_run.Cash},{_run.QuotaCredit},{_run.LaunchTime:R},{Clean(_operator.DeliveryNotice)}"));
            if (phase=="landing")
                _stable=support && Flat(p-_delivery.exitQuery).magnitude<.25f &&
                    Mathf.Abs(p.y-_delivery.exitQuery.y)<.25f ? _stable+1 : 0;
        }

        private bool ButtonReady()
        {
            return _operator.GripFoot && _operator.GripGrounded && _operator.DeliveryReady &&
                _operator.ReturnMove.sqrMagnitude==0 && !OnPad(_operator.transform.position) && ClearPad() &&
                DeliveryHit(out _)==_button && string.IsNullOrEmpty(_operator.DeliveryNotice);
        }

        private IEnumerator PlayerDelivery()
        {
            var r=_report;
            _button=GameObject.Find("OrbitalButton")?.GetComponent<Collider>();
            Require(_button && _button.enabled && _button.GetComponentInParent<PrototypeDeliveryBay>()==_bay,
                "Missing launch switch");
            _delivery.button=_button.bounds.center;
            _deliveryLog=new StreamWriter(Path.Combine(_folder,"delivery.csv"));
            _deliveryLog.WriteLine("tick,time,network,real,phase,request,key,turnKey,operator,truck,driver,px,py,pz,support,x,y,z,yaw,speed,steer,move,brake,clear,offPad,actions,bodyUses,winchActions,net,id,rootX,rootY,rootZ,sameLoose,absent,hit,range,cash,quota,lock,notice");
            var waypoints=new[]{new Vector3(4,0,7),new Vector3(4,0,-6),new Vector3(5.3f,0,-6)};
            int leg=0, age=0;
            string phase="recab";
            double waitUntil=0;
            bool released=false;
            _stable=0;
            for (int step=0;step<12000;step++)
            {
                if (age>=(phase=="depart" ? 750 : phase=="walk" ? 400 :
                    phase=="wait" ? 8000 : 180) || (phase=="wait" && Time.realtimeSinceStartupAsDouble>waitUntil))
                { Outcome(phase+"-timeout","Delivery leg "+leg); yield break; }
                FieldAction? key=null;
                Vector3? aim=null;
                _turn=null;
                switch (phase)
                {
                    case "recab":
                        aim=_truck.transform.TransformPoint(new Vector3(0,1.3f,0))-_operator.ViewPosition;
                        break;
                    case "reenter": if (age==0) key=FieldAction.Use; break;
                    case "depart":
                        var p=Flat(_truck.Body.position);
                        var target=RouteAim(Route,12,p,ref _segment,out _routeError);
                        if (_routeError>3) { Outcome("clear-departure","Left exit lane"); yield break; }
                        _aimError=Vector3.SignedAngle(Flat(_truck.transform.forward),target-p,Vector3.up);
                        key=DockPedal();
                        break;
                    case "stop": key=FieldAction.Brake; break;
                    case "leave": key=age==0 ? FieldAction.Use : FieldAction.Brake; break;
                    case "face": case "walk":
                        aim=waypoints[leg]-Flat(_operator.transform.position);
                        if (aim.Value.sqrMagnitude<.001f) aim=null;
                        if (phase=="walk") key=FieldAction.Forward;
                        break;
                    case "aim": case "launch": case "wait": case "retry":
                        aim=_button.bounds.center-_operator.ViewPosition;
                        if ((phase=="launch" || phase=="retry") && age==0) key=FieldAction.Use;
                        break;
                }
                QueueControls(key,aim,phase=="leave" && age==0);
                yield return _end;
                RecordDelivery(phase);
                age++;
                if (_dispatchFailure!=null) { Outcome("dispatch",_dispatchFailure); yield break; }
                if (_bodyUses!=1 || _winchActions!=2 || _truck.SpeedMetresPerSecond>5)
                { Outcome("unexpected-control",phase); yield break; }
                if (_actions<5 && (!SameLoose() || _run.Cash!=r.cash || _run.QuotaCredit!=r.quota ||
                    _run.LaunchTime!=0))
                { Outcome("prelaunch-state","Cargo, pad or balance changed during "+phase); yield break; }
                if ((phase=="depart" || phase=="stop") &&
                    (_operator.ReturnDriver!=_truckId || !_truck.IsDriven || Mathf.Abs(_truck.Body.position.z-3.5f)>3))
                { Outcome("clear-drive","Lost driver or lane"); yield break; }
                if (phase!="recab" && phase!="reenter" && phase!="depart" && phase!="stop" &&
                    (!ClearPad() || OnPad(_operator.transform.position) || _truck.SpeedMetresPerSecond>=.15f))
                { Outcome("pad-incursion",phase); yield break; }
                if (released && (!CargoGone() || _run.Cash!=r.firstCash || _run.QuotaCredit!=r.firstQuota ||
                    _run.LaunchTime!=r.firstLock))
                { Outcome("repeat-credit","Post-launch state changed"); yield break; }

                string next=phase;
                switch (phase)
                {
                    case "recab":
                        if (age>=10 && _operator.GripFoot && _operator.GripGrounded &&
                            _operator.DeliveryReady && RayTarget()==_truckId) next="reenter";
                        break;
                    case "reenter":
                        if (_actions==3 && _truck.IsDriven && _operator.ReturnDriver==_truckId) next="depart";
                        break;
                    case "depart":
                        float speed=_truck.SpeedMetresPerSecond;
                        if (21-_truck.Body.position.x<=.20f+speed*.06f+speed*speed/32.4f) next="stop";
                        break;
                    case "stop":
                        _stable=_operator.ReturnBrake && _operator.ReturnMove.sqrMagnitude==0 &&
                            _truck.SpeedMetresPerSecond<.15f ? _stable+1 : 0;
                        if (_stable<15) break;
                        r.clearPosition=_truck.Body.position;
                        r.clear=ClearPad();
                        if (!r.clear || Flat(r.clearPosition-Route[12]).magnitude>1 ||
                            Mathf.Abs(Mathf.DeltaAngle(_truck.transform.eulerAngles.y,90))>15)
                        { Outcome("clear-stop","Truck clearance or stop pose"); yield break; }
                        if (!_truck.TryDriverExit(out _delivery.exitQuery))
                        { Outcome("clear-exit","No supported exit"); yield break; }
                        next="leave";
                        break;
                    case "leave":
                        if (_actions==4 && _operator.GripFoot && !_truck.IsDriven)
                        { _stable=0; next="landing"; }
                        break;
                    case "landing":
                        if (_stable>=10)
                        {
                            _delivery.landing=_operator.transform.position;
                            next="face";
                        }
                        break;
                    case "face":
                        if (age>=5 && aim.HasValue && Vector3.Dot(_operator.LookDirection,aim.Value.normalized)>.999f)
                            next="walk";
                        break;
                    case "walk":
                        if ((Flat(_operator.transform.position)-waypoints[leg]).magnitude<.32f) next="pause";
                        break;
                    case "pause":
                        if (age>=8 && _operator.GripFoot && _operator.GripGrounded &&
                            _operator.ReturnMove.sqrMagnitude==0)
                        {
                            if ((Flat(_operator.transform.position)-waypoints[leg]).magnitude>.45f)
                            { Outcome("walk-miss","Waypoint "+leg); yield break; }
                            next=++leg==waypoints.Length ? "aim" : "face";
                        }
                        break;
                    case "aim":
                        if (age<10 || !ButtonReady()) break;
                        if (OtherCargo()) { Outcome("occupied","Additional loose cargo on pad"); yield break; }
                        r.value=_cargo.Value;
                        r.contract=_run.MatchesContract(_cargo.SpeciesKey);
                        r.bonusPercent=_run.BonusPercent;
                        r.expected=checked(r.value+(r.contract ? r.value*r.bonusPercent/100 : 0));
                        next="launch";
                        break;
                    case "launch":
                        if (_actions!=5 || string.IsNullOrEmpty(_operator.DeliveryNotice)) break;
                        r.firstTime=_delivery.receipts[2].network;
                        r.first=_operator.DeliveryNotice;
                        r.firstLock=_run.LaunchTime;
                        r.firstCash=_run.Cash;
                        r.firstQuota=_run.QuotaCredit;
                        r.credited=r.firstCash-r.cash==r.expected && r.firstQuota-r.quota==r.expected;
                        if (r.first!="Launched 1 specimen" || r.firstLock<=0 || !r.credited)
                        { Outcome("first-launch",r.first); yield break; }
                        r.destroyed=CargoGone();
                        if (!r.destroyed) break;
                        released=true;
                        waitUntil=Time.realtimeSinceStartupAsDouble+12;
                        next="wait";
                        break;
                    case "wait":
                        if (NetworkTime.time-r.firstLock>=4.05 &&
                            Time.realtimeSinceStartupAsDouble-_delivery.receipts[2].real>=4.05 &&
                            ButtonReady() && !OtherCargo()) next="retry";
                        break;
                    case "retry":
                        if (_actions!=6 || string.IsNullOrEmpty(_operator.DeliveryNotice)) break;
                        r.secondTime=_delivery.receipts[3].network;
                        r.realDelay=_delivery.receipts[3].real-_delivery.receipts[2].real;
                        r.second=_operator.DeliveryNotice;
                        r.secondLock=_run.LaunchTime;
                        r.secondCash=_run.Cash;
                        r.secondQuota=_run.QuotaCredit;
                        r.secondClean=r.second==EmptyNotice && r.realDelay>=4 && r.secondTime-r.firstLock>=4 &&
                            r.secondLock==r.firstLock && r.secondCash==r.firstCash && r.secondQuota==r.firstQuota;
                        if (!r.secondClean) { Outcome("empty-retry",r.second); yield break; }
                        next="confirm";
                        break;
                    case "confirm":
                        if (age<10) break;
                        r.finalCash=_run.Cash;
                        r.finalQuota=_run.QuotaCredit;
                        if (_actions!=6 || _delivery.receipts.Count!=4)
                        { Outcome("action-count","Unexpected command count"); yield break; }
                        Outcome("player-delivered","Mapped switch paid once and empty retry gave no credit");
                        yield break;
                }
                if (next!=phase) { phase=next; age=0; }
            }
            Outcome("delivery-timeout",phase);
        }
    }
}
#endif
