using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;
using static ClawCanopy.Prototype.FieldMenu;

namespace ClawCanopy.Prototype
{
    /// <summary>Local repaint-only HUD. Reads Mirror state without issuing commands.
    /// PrototypePlayer.OnGUI handles capture and menu gates. No prefab setup required.</summary>
    public sealed partial class PrototypePlayer
    {
        private static readonly Color Panel=new Color32(8,19,21,224);

        private static void Meter(float x,float y,string name,float value,bool percent=false,bool exposure=false)
        {
            float fill=Mathf.Clamp01(value/100f);
            Color accent=(exposure ? fill>.8f : fill<=.2f) ? Coral : Amber;
            Label(new Rect(x,y,116,24),name,Paper);
            Label(new Rect(x+116,y,64,24),percent ? $"{value:0}%" : $"{value:0}",accent,15,true);
            Block(new Rect(x,y+26,180,4),new Color(1,1,1,.2f));
            Block(new Rect(x,y+26,180*fill,4),accent);
        }

        // Resolve on repaint so swaps, resets and local keyboard layouts appear immediately.
        private static string KeyName(FieldAction action) => FieldKeys.Label(action);

        private static void Prompt(float y,string text,bool warning=false)
        {
            Block(new Rect(338,y,604,33),Panel);
            Block(new Rect(338,y,3,33),warning ? Coral : Amber);
            // Leave room for longer modifier and numpad names at the 720p reference size.
            int size = text.Length <= 66 ? 15 : text.Length <= 77 ? 13 : 12;
            Label(new Rect(354,y,580,33),text,warning ? Coral : Paper,size);
        }

        // The manager distinguishes a queued retry from a failed snapshot.
        internal string HostSaveWarning => isServer && Session ? Session.SaveError : null;

        private void DrawSaveWarning()
        {
            string warning=HostSaveWarning;
            if (string.IsNullOrEmpty(warning)) return;
            // The shop has no winch row. In the field stay below BOARD NOW
            // and clear of the reversing camera, cargo alerts and seat prompts.
            int row=IsAlive && InShip && !Seated && truckId==0 ? 581 : _backup && _backup.enabled ? 204 : 138;
            Prompt(row,warning,true);
        }

        // Settlement closes the hunt before the crew is moved back to the shop.
        internal bool ReturningToShip(PrototypeRun run) => run && !run.IsNightActive && !IsSpectator && !InShip;

        private void DrawFieldHud(PrototypeRun run)
        {
            var matrix=GUI.matrix;
            var color=GUI.color;
            try
            {
                BeginView();
                ObserveDragFeedback(run && run.IsNightActive && IsAlive && !InShip && !Seated &&
                    truckId==0 && !debugFlight && !CarryingCrew);
                bool following=run && run.IsNightActive && SpectatingCrew;
                DrawSaveWarning();
                if (run)
                {
                    bool returning=ReturningToShip(run);
                    int seconds=Mathf.Max(0,Mathf.CeilToInt(run.SecondsRemaining));
                    Block(new Rect(24,22,356,56),Panel);
                    Label(new Rect(38,26,325,22),$"NIGHT {run.Day:00}    QUOTA  ${run.QuotaCredit} / ${run.QuotaTarget}",Paper,16);
                    Label(new Rect(38,49,325,23),$"CASH  ${run.Cash}    /    ESC  FIELD MENU",Amber);
                    Block(new Rect(1070,22,186,40),Panel);
                    Label(new Rect(1084,22,158,40),run.IsNightActive ? $"HUNT   {seconds/60:00}:{seconds%60:00}" :
                        returning ? "RETURNING" : IsSpectator ? "WAITING" : "ABOARD SHIP",
                        run.IsNightActive && seconds<=60 ? Coral : Amber,19,true);
                    if (returning)
                    {
                        Prompt(610,run.RunFailed ? "Quota failed   /   Returning to ship" : "Returning to ship",run.RunFailed);
                        return;
                    }
                    if (IsAlive && run.DepartureTime>0)
                        Prompt(_backup && _backup.enabled ? 162 : 96,$"BOARD NOW   {Mathf.Max(0,Mathf.CeilToInt((float)(run.DepartureTime-NetworkTime.time)))}s   /   Unseated crew will be lost",true);
                    else if (IsAlive && run.RunFailed) Prompt(96,$"Quota failed   /   {KeyName(FieldAction.Deploy)}  Restart from ship",true);
                }
                // A late joiner can watch the same camera but has no body to recover.
                if (run && run.IsNightActive && RecoverableBody)
                {
                    Prompt(610,following ? "DOWNED  /  Spectating  /  Left click Next   Right click Previous" : "DOWNED");
                    Prompt(649,IsCarriedByCrew ? "Being carried   /   Crew must put you on the pad before launch" :
                        "Crew can launch your body from the cargo pad to revive you");
                    return;
                }
                if (following) { Prompt(610,"SPECTATING   /   Left click  Next    Right click  Previous"); return; }
                if (IsSpectator) { Prompt(610,"SPECTATOR   /   Waiting for the next deployment"); return; }
                if (!IsAlive) { Prompt(610,"Crew member lost   /   Reset on next expedition",true); return; }
                if (truckId==0) Block(new Rect(638,358,4,4),Paper);
                else DrawBackupView();
                Block(new Rect(24,606,208,92),Panel);
                Meter(38,613,"HEALTH",health);
                // Store upgrades add up to 50 HP above the standard 100.
                if (health>100) Block(new Rect(38,640,180*Mathf.Clamp01((health-100)/50),2),Paper);
                Meter(38,654,"STAMINA",stamina);
                Block(new Rect(1048,606,208,92),Panel);
                if(ViewedTruck is PrototypeTruck cab) Label(new Rect(1062,613,185,24),cab.HeadlightsOn ? "HEADLIGHTS  ON" : "HEADLIGHTS  OFF",Paper);
                else Meter(1062,613,!BeamActive ? "LIGHT OFF" : whiteLight ? "WHITE" : "RED",charge,true);
                Meter(1062,654,"VISIBILITY",100*Mathf.Clamp01(Visibility/1.5f),true,true);
                if (truckId!=0 && NetworkClient.spawned.TryGetValue(truckId,out var vehicle) &&
                    vehicle.TryGetComponent<PrototypeTruck>(out var truck))
                {
                    Block(new Rect(1048,558,208,46),Panel);
                    Meter(1062,565,"TRUCK POWER",truck.BatteryFraction*100,true);
                }
                if (DevelopmentCheatsEnabled)
                {
                    // Keep the hint on a dark surface even when looking at the lit pod ceiling.
                    Rect hint=debugFlight ? new Rect(996,65,260,26) : new Rect(1070,65,186,26);
                    Block(hint,Panel);
                    hint.xMax-=14;
                    Label(hint,debugFlight ? "F5  CHEATS   /   FLIGHT ON" : "F5  CHEATS",Amber,14,true);
                }
                DrawFieldPrompts(run);
            }
            finally { GUI.matrix=matrix; GUI.color=color; }
        }

        private float _lightHintUntil;

        // DragStatus persists after a release. Only a witnessed loss can start a notice.
        private bool _sawGrip;
        private float _gripLostUntil;
        private int _dragHudFrame;
        private UnityEngine.InputSystem.Controls.KeyControl _dragControl;

        private void ObserveDragFeedback(bool eligible)
        {
            int frame=Time.frameCount;
            if (!eligible || frame-_dragHudFrame>1)
            {
                _sawGrip=false;
                _gripLostUntil=0;
                _dragControl=null;
            }
            _dragHudFrame=frame;
            if (!eligible) return;

            var key=Keyboard.current?[FieldKeys.For(FieldAction.Drag)];
            // Only the original continuous hold can need a release. Repressing
            // while the previous claim still replicates must not rearm this hint.
            if (key!=_dragControl || key==null || !key.isPressed || key.wasPressedThisFrame)
                _dragControl=null;
            if (IsDragging)
            {
                if (!_sawGrip && !GripLatched && key?.isPressed==true) _dragControl=key;
                _sawGrip=true;
                _gripLostUntil=0;
                return;
            }
            if (DragStatus!="Cargo too far away")
            {
                _dragControl=null;
                _gripLostUntil=0;
            }
            else if (key?.isPressed==true) _gripLostUntil=0;
            else if (_sawGrip) _gripLostUntil=Time.unscaledTime+2.5f;
            _sawGrip=false;
        }

        private string DragAttemptHint()
        {
            string key=KeyName(FieldAction.Drag);
            if (_dragControl!=null) return $"Grip lost   Release {key}, move closer and re-aim";
            string status=DragStatus=="Cargo too far away" ? "Aim at a close, downed body" : DragStatus;
            return $"{key} Drag  /  {status}";
        }

        // Mirror PrototypeDeliveryBay.OnPad for the local root only. The server
        // determines casualties at activation, including anyone who presses the switch.
        private bool OnCargoPad()
        {
            var bay=PrototypeDeliveryBay.Current;
            if (!bay) return false;
            var center=bay.transform.position;
            center.y=.16f;
            var delta=transform.position-center;
            return Mathf.Abs(delta.x)<=5 && Mathf.Abs(delta.z)<=5 && delta.y>=-.5f && delta.y<5;
        }

        private void DrawFieldPrompts(PrototypeRun run)
        {
            bool inField=run && run.IsNightActive && !InShip;
            if (Seated)
            {
                bool leaving=run && run.DepartureTime>0;
                if (inField) Prompt(585,"Pod departure forfeits all unpaid cargo",true);
                Prompt(624,leaving ? "Departure pending   /   Stay seated" : $"Look up + hold {KeyName(FieldAction.Use)} to launch  /  {KeyName(FieldAction.Brake)} to stand");
                if (!leaving)
                {
                    // The full rail remains visible before the hold starts and as it fills.
                    Block(new Rect(338,657,604,6),new Color32(67,83,85,255));
                    Block(new Rect(338,657,604*Mathf.Clamp01(_boarding),6),Amber);
                }
                return;
            }
            // Check aim even when a drag or flight hint takes priority over the Use hint.
            bool aimedSwitch=false;
            Collider aimed=null;
            Collider dragHit=null;
            if (truckId==0 && !InShip && _camera && InteractionRay(_camera.transform.position,
                _camera.transform.forward,out var hit,DragAcquireRange,~0,QueryTriggerInteraction.Ignore))
            {
                dragHit=hit.collider;
                if (hit.distance<=4f) aimed=hit.collider;
            }
            if (inField)
            {
                aimedSwitch=aimed && aimed.name=="OrbitalButton" && aimed.GetComponentInParent<PrototypeDeliveryBay>();
                if (OnCargoPad()) Prompt(503,"Leave the cargo pad now. Launch kills everyone on it.",true);
                else if (aimedSwitch)
                    Prompt(503,"Cargo launch kills everyone on the pad. Check it first.",true);
            }
            // Match Launch's server clock, including a guest whose clock trails the stamp.
            // A retry refreshes the notice lifetime but never extends the actual lockout.
            const string launching="Launch in progress";
            bool launchLocked=inField && run.LaunchTime>0 && NetworkTime.time-run.LaunchTime<4;
            bool cachedLaunch=_launchNotice==launching;
            // A teammate can launch before this operator's previous rejection expires.
            bool truckBlocked=_launchNotice=="Unload with G and move the truck clear";
            bool padRejected=truckBlocked || _launchNotice=="Place a loose carcass or fallen crewmate on the pad";
            if (!string.IsNullOrEmpty(_launchNotice) && (launchLocked ? !padRejected : !cachedLaunch))
                Prompt(542,truckBlocked
                    ? "Move the truck completely clear of the cargo pad" : _launchNotice);
            string switchHint=null;
            // UseStation accepts any bay parent and sends the request to Current.
            bool hasSwitchAction=aimedSwitch && PrototypeDeliveryBay.Current;
            if (hasSwitchAction)
            {
                if (!launchLocked) switchHint=$"{KeyName(FieldAction.Use)}  Launch cargo";
                else if (!cachedLaunch) switchHint=launching;
            }
            // The driver keeps the seat on a refusal. Only the server notice
            // distinguishes that case from an exit still in transit.
            if (inField && ExitBlockedNotice)
                Prompt(581,$"Exit blocked   Reposition truck, then retry {KeyName(FieldAction.Use)}",true);
            // Use drops a carried crewmate even over the launch switch. Keep pad
            // warnings above both rows and leave reach/occlusion to the input helper.
            if (inField && truckId==0)
            {
                if (CarryingCrew)
                {
                    Prompt(620,$"Tap {KeyName(FieldAction.Use)} to put down crewmate");
                    Prompt(659,"Place body on cargo pad   /   Clear pad before launch");
                    return;
                }
                if (AimedCrewBody())
                {
                    Prompt(620,$"Tap {KeyName(FieldAction.Use)} to recover crewmate");
                    return;
                }
            }
            var winch=InShip ? null : NearestHudWinch();
            bool dragging=!InShip && truckId==0 && (IsDragging || _dragHeld ||
                Keyboard.current?[FieldKeys.For(FieldAction.Drag)].isPressed==true);
            string recovery=RecoveryHint(winch,dragging);
            if (truckId!=0) Prompt(620,$"{KeyName(FieldAction.Brake)} Brake   {KeyName(FieldAction.Light)} Lights   {KeyName(FieldAction.Use)} Exit truck");
            else if (!InShip && !debugFlight && HookAimHint(dragHit) is string correction)
                Prompt(620,correction);
            // An empty drag attempt leaves Use available at the launch switch.
            else if (dragging && (IsDragging || !hasSwitchAction || debugFlight))
                Prompt(620,IsDragging ? BodyHint(aimed,true,winch) ?? DragStatus : DragAttemptHint());
            else if (InShip)
            {
                Prompt(510,$"ORBITAL SHOP    /    Press {KeyName(FieldAction.Deploy)} to land in the forest");
                string healthHint=health>=150 ? "Health full" :
                    run && run.Cash<40 ? "Need $40 for health" : $"{KeyName(FieldAction.Buy)}  Buy {Mathf.Min(25,150-health)} health ($40)";
                Prompt(620,$"{KeyName(FieldAction.Service)}  Recharge    {healthHint}");
            }
            else if (debugFlight) Prompt(620,$"Space  Rise    Left Ctrl  Descend    {KeyName(FieldAction.Sprint)}  Fast");
            else
            {
                string hint=switchHint ?? AimedPrompt(aimed,dragHit,winch);
                if (hint!=null) Prompt(620,hint);
                else if (Mathf.Abs(transform.position.x-PrototypeDeliveryBay.Pod.x)<3.3f &&
                    Mathf.Abs(transform.position.z-PrototypeDeliveryBay.Pod.z)<3.1f)
                    Prompt(620,$"{KeyName(FieldAction.Forward)}  Walk out through the open hatch");
                else if (IsAtBase && charge<=20 && run && run.IsNightActive)
                    Prompt(620,$"{KeyName(FieldAction.Service)}  Recharge");
                else if (Time.unscaledTime<_gripLostUntil)
                    Prompt(620,"Grip lost   Move closer and re-aim",true);
            }
            if (recovery!=null) Prompt(659,recovery);
            else if (!IsAtBase && truckId==0 && charge<=20) Prompt(659,$"Low flashlight power   /   {KeyName(FieldAction.Service)}  Recharge at base",true);
            else if (truckId==0 && !InShip && (Mouse.current!=null && Mouse.current.scroll.ReadValue().y!=0 ||
                Keyboard.current?[FieldKeys.For(FieldAction.Light)].wasPressedThisFrame==true || Mouse.current?.middleButton.wasPressedThisFrame==true))
                _lightHintUntil=Time.unscaledTime+3;
            if (Time.unscaledTime<_lightHintUntil && recovery==null && !InShip && truckId==0 && charge>20)
                Prompt(659,$"{KeyName(FieldAction.Light)}  Light    Middle click  Lens    Scroll  Focus {_focus:P0}");
        }

        // Mirror CmdAction and the current PrototypeWinch scene tuning. Server
        // validation still owns motion, path, load compatibility and claim races.
        private const float HudCableRange=30f, HudHookReach=4f, HudSecureRange=3.5f;

        private string RecoveryHint(PrototypeWinch winch,bool dragging)
        {
            if (dragging)
            {
                if (!IsDragging) return null;
                string pull=DragStatus=="Blocked; move around the obstruction" ? "Move closer" : "Walk away to pull";
                return GripLatched ? $"{pull}   Tap {KeyName(FieldAction.Use)} to drop" :
                    $"{pull}   Let go of {KeyName(FieldAction.Drag)} to drop";
            }
            if (!winch) return null;
            var target=winch.Target;
            // An unresolved hook is still occupied. Release cannot unload the bed yet.
            if (!target && (winch.HasHookTargetId || winch.SecuredCount==0)) return null;
            if (Vector3.Distance(transform.position,winch.transform.position)>=5f)
                return target ? "Hook attached   Move within 5 m of truck to operate" :
                    "Cargo secured   Move within 5 m of truck to unload";

            string release=KeyName(FieldAction.Release);
            if (!target) return $"{winch.SecuredCount} secured   {release} Unload one";

            // An active hook takes priority over unloading, including for a driver.
            var truck=winch.GetComponent<PrototypeTruck>();
            string unhook=$"{release} Release hook";
            if (!truck || !target.Body) return unhook;
            float gap=Vector3.Distance(truck.WinchPoint.position,target.RecoveryCenter);
            if (isServer ? truck.Body.linearVelocity.sqrMagnitude>1f : winch.MotionBlocked)
                return $"Stop truck to operate winch   {unhook}";
            if (!ExitBlockedNotice && (!isServer || !winch.MotionBlocked))
                Prompt(581,"WINCH   /   "+winch.Status);
            if (gap<=HudSecureRange)
                return $"{KeyName(FieldAction.Secure)} Secure when stopped   {unhook}";
            if (truckId!=0) return $"Exit truck to reel   {unhook}";
            return $"Hold {KeyName(FieldAction.Reel)} Reel when stopped   {unhook}";
        }

        // HandleBodyUse pins the network identity on press. A different limb of
        // the same body is still valid, but another body cannot inherit the hold.
        private string HookAimHint(Collider part)
        {
            if (_pendingBody==0) return null;
            if (_dropOnTap)
            {
                var held=DraggedCarcass;
                if (!IsDragging || !held || held.netId!=_pendingBody)
                    return $"Release {KeyName(FieldAction.Use)}, then re-aim and hold again";
            }
            var body=part ? part.GetComponentInParent<PrototypeCarcass>() : null;
            if (body && body.netId==_pendingBody) return null;
            string use=KeyName(FieldAction.Use);
            return _dropOnTap ? $"Re-aim at held body to hook   /   Release {use} early to drop" :
                $"Release {use}, then re-aim and hold again";
        }

        private string BodyHint(Collider part,bool useInReach,PrototypeWinch winch)
        {
            if (!part) return null;
            var body=part.GetComponentInParent<PrototypeCarcass>();
            if (!body || !body.Body || body.IsDelivered || body.IsSecured) return null;
            // A hand claim also sets IsAttached. Only the held body can transfer to the hook.
            if (IsDragging ? body!=DraggedCarcass : body.IsAttached) return null;
            var animal=part.GetComponentInParent<PrototypeHuntTarget>();
            if (animal && !animal.IsDead) return null;
            var center=body.RecoveryCenter;
            float distance=Vector3.Distance(transform.position,center);
            if (distance>DragMaximumLag) return "Move closer to the center of the body";
            // Remote rigidbodies are kinematic proxies. Only the host knows the physical state.
            if (isServer && body.Body.isKinematic) return null;
            string blocked=HookBlockReason(body,useInReach,distance,winch);
            // The eye and lower hook ray can have different paths to the center.
            // Skip the eye query when no new grip would be offered.
            float progress=HookHoldProgress;
            bool offerGrip=!IsDragging && (blocked!=null || progress<=0) &&
                HasClearDragPath(transform.position+Vector3.up*EyeHeight,center,body);
            if (blocked!=null)
            {
                if (IsDragging) return null;
                if (!offerGrip) return "Grip blocked   /   "+blocked;
                return $"Tap {KeyName(FieldAction.Use)} Grip   Hold {KeyName(FieldAction.Drag)} Drag   {blocked}";
            }
            string use=KeyName(FieldAction.Use);
            if (offerGrip)
                return $"{use}  Tap grip / Hold {HookHoldSeconds:0.00}s hook   Hold {KeyName(FieldAction.Drag)} Drag";
            string hook=progress>0 ? $"Hold {use} to hook   {progress*100:0}%" :
                $"Hold {use} {HookHoldSeconds:0.00}s to hook";
            return IsDragging ? $"{DragStatus}   {hook}" : hook;
        }

        private string HookBlockReason(PrototypeCarcass body,bool useInReach,float distance,PrototypeWinch winch)
        {
            if (!winch) return "Bring truck within 30 m";
            if (winch.HasHookTargetId || winch.Target) return "Hook in use";
            if (!useInReach || distance>HudHookReach) return "Within 4 m to hook";
            var truck=winch.GetComponent<PrototypeTruck>();
            if (!truck) return "Hook unavailable";
            if (Vector3.Distance(truck.WinchPoint.position,body.RecoveryCenter)>HudCableRange)
                return "Beyond 30 m cable";
            if (!winch.CanFit(body.IsLarge))
                return "Unload truck to hook";
            if (isServer ? truck.Body.linearVelocity.sqrMagnitude>1f : winch.MotionBlocked) return "Stop truck to hook";
            if (!winch.HasClearHookPath(body,transform)) return "Hook path blocked";
            return null;
        }

        // Match NearestWinch without allocating a scene search on each repaint.
        // A teammate can operate the truck without ever having acquired winchId.
        private PrototypeWinch NearestHudWinch()
        {
            PrototypeWinch closest=null;
            float range=HudCableRange;
            var feet=transform.position;
            foreach (var identity in NetworkClient.spawned.Values)
            {
                if (!identity || !identity.TryGetComponent<PrototypeWinch>(out var candidate)) continue;
                float distance=Vector3.Distance(feet,candidate.transform.position);
                if (distance>=range) continue;
                closest=candidate;
                range=distance;
            }
            return closest;
        }

        // Reflect the server interaction ray. The server still resolves range and ownership.
        private string AimedPrompt(Collider part,Collider dragHit,PrototypeWinch winch)
        {
            if (!part) return BodyHint(dragHit,false,winch);
            if (part.name.StartsWith("OrbitalSeat",System.StringComparison.Ordinal)) return $"{KeyName(FieldAction.Use)}  Sit in pod";
            var vehicle=part.GetComponentInParent<PrototypeTruck>();
            if (vehicle) return vehicle.IsDriven ? "Truck occupied" : $"{KeyName(FieldAction.Use)}  Drive truck";
            return BodyHint(part,true,winch);
        }
    }
}
