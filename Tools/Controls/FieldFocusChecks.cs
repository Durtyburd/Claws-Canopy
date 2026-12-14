// Actual focus callback and Update, with scripted device histories. Packets
// arrive immediately or through an explicit FIFO. No OS or Mirror scheduling.
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace UnityEngine
{
    static class Application { public static bool isFocused=true; }
}

namespace ClawCanopy.Prototype
{
    static class NetworkClient { internal static bool isConnected=true, ready=true; }

    partial class DragHost
    {
        bool _runningSteps, _sprintExhausted;
        float stamina=100;
        internal bool RunningForFocus => _runningSteps;
        internal bool HoldingForFocus => _holdingScreen;
        internal bool ClaimedForFocus => IsDragging;
        internal bool RecoveryHeld => _dragHeld || _reel;
        internal bool ReelForRescue => _reel;
        internal bool DragForRescue => _dragHeld;
        internal void CancelForRescue() => CancelDragging("Left vehicle");
    }

    partial class PrototypePlayer
    {
        bool delayFieldPacket;
        readonly Queue<Action> delayed=new();
        bool GripLatched => bodyUse?.Latched==true;

        void CheckFieldFocus(string mode)
        {
            Keyboard Held(params Key[] keys) => new Keyboard {
                allKeys=keys.Select(k => new Button(k,true,false)).ToArray()
            };
            void Focus(bool value, params string[] expected)
            {
                Application.isFocused=value;
                Cursor.lockState=value ? CursorLockMode.Locked : CursorLockMode.None;
                events.Clear();
                OnApplicationFocus(value);
                Check(events.SequenceEqual(expected),"focus callback: "+string.Join(",",events));
            }
            Focus(true);
            Time.unscaledTime=0;
            Time.deltaTime=.06f;
            var idle=new Keyboard();
            var busy=new Keyboard(Key.E,Key.V,Key.R,Key.F,Key.Escape,Key.F5,Key.Space);
            if (mode=="nonlocal" || mode=="spectator")
            {
                isLocalPlayer=mode!="nonlocal";
                IsSpectator=mode=="spectator";
                var mouse=new Mouse { leftButton=new Button(Key.None,true,true) };
                Focus(false);
                Frame(busy,mouse);
                Focus(true);
                if (IsSpectator) Frame(null,mouse,"cycle1");
                return;
            }
            if (mode=="flight")
            {
                DevelopmentCheatsEnabled=debugFlight=true;
                Frame(new Keyboard(Key.Space),null,"neutral","lift");
                Focus(false,"neutral","zero-lift");
                Frame(busy,null);
                return;
            }
            if (mode.StartsWith("pod-"))
            {
                NetworkServer.active=true;
                NetworkTime.time=100;
                podTest=Seated=true;
                Active.Add(this);
                Active.Add(new PrototypePlayer());
                HoldTicks(mode=="pod-late" ? 100 : mode=="pod-near" || mode=="pod-delay" ? 96 : 60);
                Focus(false,"neutral");
                Frame(mode=="pod-reset" ? idle : busy,null);
                if (mode=="pod-delay" || mode=="pod-late") PhysicsStep();
                DeliverHold(false);
                int ticks=mode=="pod-long" ? 18 : 6;
                for (int i=0;i<ticks;i++) PhysicsStep();
                if (mode=="pod-late")
                {
                    Check(Session.DepartureTime>0,"late packet should not undo accepted departure");
                    return;
                }
                Check(_boarding==0 && Session.DepartureTime==0,"neutral did not cancel before commitment");
                Focus(true);
                Frame(Held(Key.E),null,"input");
                DeliverHold(false);
                PhysicsStep();
                Check(_boarding==0,"held E restarted pod");
                Frame(idle,null,"input");
                DeliverHold(false);
                HoldTicks(1);
                Check(_boarding>0 && _boarding<.02f,"fresh E did not restart pod");
                return;
            }
            turnHost=new SeatServer();
            if (mode=="latched" || mode=="paused" || mode=="disconnect" || mode=="guest-grip" ||
                mode=="device-grip" || mode=="not-ready")
            {
                bodyUse=turnHost;
                bodyUse.AimAtCargo();
                Frame(new Keyboard(Key.E),null,"input");
                Time.unscaledTime=.06f;
                Frame(idle,null,"input");
                Check(bodyUse.Latched,"missing initial E grip");
                delayFieldPacket=mode=="guest-grip";
                if (mode=="device-grip") Frame(null,null,"neutral");
                else Focus(false,"neutral");
                if (mode=="disconnect") NetworkClient.isConnected=false;
                if (mode=="not-ready") NetworkClient.ready=false;
                for (int i=1;i<=60;i++)
                {
                    Time.unscaledTime=.06f+i*.02f;
                    if (mode=="guest-grip" && i%3==0) delayed.Dequeue()();
                    if (mode!="paused")
                    {
                        if (i%3==0 && mode!="disconnect" && mode!="not-ready")
                            Frame(mode=="device-grip" ? null : busy,null,"neutral");
                        else Frame(null,null);
                    }
                    turnHost.TurnStep();
                }
                if (mode=="paused" || mode=="disconnect" || mode=="not-ready")
                    Check(turnHost.GripReleased,"stopped client kept stale claim");
                else Check(turnHost.Latched && turnHost.HookCalls==0,"neutral changed latched grip");
                return;
            }
            if (mode.StartsWith("body-"))
            {
                bodyUse=new SeatServer();
                bodyUse.AimAtCargo();
                if (mode=="body-drop")
                {
                    Frame(new Keyboard(Key.E),null,"input");
                    Time.unscaledTime=.06f;
                    Frame(idle,null,"input");
                    Check(bodyUse.Latched,"initial grip");
                    Time.unscaledTime=.12f;
                }
                Frame(new Keyboard(Key.E),null,"input");
                Check(bodyUse.Latched==(mode=="body-drop") && bodyUse.HookCalls==0,"press prematurely committed");
                if (mode!="body-null") Focus(false,"neutral");
                Time.unscaledTime+=.06f;
                if (mode=="body-null") Frame(null,null,"neutral");
                if (mode=="body-reset") Frame(idle,null);
                if (mode=="body-drop") Frame(idle,null,"neutral");
                // No Update while away in the gap case. The first frame back
                // has no E edge or hold, but unscaled time advanced past .45 s.
                Time.unscaledTime=.6f;
                Focus(true);
                Frame(idle,null,"input");
                Check(bodyUse.HookCalls==0 && (mode=="body-drop" ? bodyUse.Latched : bodyUse.Clear),
                      "pending gesture acquired, dropped or hooked a body");
                return;
            }

            if (mode=="drag" || mode=="guest-drag")
            {
                turnHost.AimAtCargo();
                Frame(new Keyboard(Key.V),null,"input");
                turnHost.TurnStep();
                Check(turnHost.HasGrip,"initial claim missing");
                delayFieldPacket=mode=="guest-drag";
                Focus(false,"neutral");
                Frame(null,null);
                if (delayFieldPacket)
                {
                    Time.unscaledTime=.08f;
                    turnHost.TurnStep();
                    Check(turnHost.HasGrip,"claim changed before neutral arrived");
                    delayed.Dequeue()();
                    delayFieldPacket=false;
                }
                Check(turnHost.GripReleased,"legacy drag survived neutral");
                Focus(true);
                Frame(Held(Key.V),null,"input");
                turnHost.TurnStep();
                Check(turnHost.GripReleased,"held V reclaimed after blur");
                Frame(idle,null,"input");
                Time.unscaledTime=.6f;
                Frame(new Keyboard(Key.V),null,"input");
                turnHost.TurnStep();
                Check(turnHost.ClaimedForFocus,"fresh V failed after release");
                return;
            }
            if (mode=="reel")
            {
                recovery=new RecoveryHost();
                var winch=recovery.nearby;
                Frame(new Keyboard(Key.R),null,"input");
                recovery.Tick(turnHost.FreshForFocus);
                Focus(false,"neutral");
                Frame(null,null);
                for (int tick=1;tick<=41;tick++)
                {
                    Time.unscaledTime=tick*Time.fixedDeltaTime;
                    recovery.Tick(turnHost.FreshForFocus);
                    if (tick==24) Check(winch.Requested,"changed existing reel timeout");
                    if (tick==26) Check(!winch.Requested,"reel request refreshed after neutral");
                }
                Check(!winch.Requested,"reel did not expire");
                Focus(true);
                Frame(Held(Key.R),null,"input");
                recovery.Tick(turnHost.FreshForFocus);
                Check(!winch.Requested,"held R resumed");
                Frame(idle,null,"input");
                Frame(new Keyboard(Key.R),null,"input");
                recovery.Tick(turnHost.FreshForFocus);
                Check(winch.Requested,"fresh R did not resume");
                return;
            }
            if (mode=="independent")
            {
                Check(FieldKeys.Assign(FieldAction.Use,Key.Q) && FieldKeys.Assign(FieldAction.Drag,Key.X)
                      && FieldKeys.Assign(FieldAction.Reel,Key.Z),"remap");
                recovery=new RecoveryHost();
                Focus(false,"neutral");
                Focus(true);
                Frame(idle,null,"input"); // first frame can be transiently empty
                Frame(new Keyboard(Key.Q,Key.X,Key.Z),null,"input");
                Check(!turnHost.HoldingForFocus && !turnHost.RecoveryHeld,"reset rearmed held keys");
                Frame(Held(Key.Q,Key.Z),null,"input");
                Frame(Held(Key.Q,Key.X,Key.Z),null,"input");
                Check(recovery._dragHeld && !recovery._reel && !turnHost.HoldingForFocus,"V rearm");
                Frame(Held(Key.Q,Key.X),null,"input");
                Frame(Held(Key.Q,Key.X,Key.Z),null,"input");
                Check(recovery._dragHeld && recovery._reel && !turnHost.HoldingForFocus,"R rearm");
                Frame(idle,null,"input");
                Frame(new Keyboard(Key.Q),null,"input","action0");
                Check(turnHost.HoldingForFocus,"E rearm");
                return;
            }
            void Moving(bool moving)
            {
                Check(turnHost.FocusMotion()==(moving ? 1 : 0) && turnHost.RunningForFocus==moving,
                      "movement or sprint mismatch");
            }
            var held=Held(Key.W,Key.LeftShift,Key.E);
            Frame(new Keyboard(Key.W,Key.LeftShift,Key.E),null,"forward","action0");
            Moving(true);
            delayFieldPacket=mode=="guest";
            Time.unscaledTime=.01f;
            Time.deltaTime=.01f;
            if (mode=="missing") Frame(null,null,"neutral");
            else if (mode=="disabled") Frame(new Keyboard(Key.E) { enabled=false },null,"neutral");
            else Focus(false,"neutral");
            if (delayFieldPacket)
            {
                Moving(true);
                Time.unscaledTime=.05f;
                delayed.Dequeue()();
                delayFieldPacket=false;
            }
            Moving(false);
            Time.unscaledTime=.07f;
            Time.deltaTime=.06f;
            if (mode=="missing" || mode=="disabled") Frame(null,null);
            else Frame(mode=="idle" ? idle : held,null);
            Time.unscaledTime=.32f;
            Frame(null,null);
            Moving(false);
            Check(!turnHost.HoldingForFocus,"stale interaction sample");
            Focus(true);
            Frame(held,null,"forward");
            Moving(true); // no new Use command unless the keyboard reports an edge
            Frame(idle,null,"input");
            Moving(false);
            Frame(new Keyboard(Key.E),null,"input","action0");
        }
    }
}
