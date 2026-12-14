// Offline collaborators for the production methods extracted by test_controls.py.
// Commands are recorded before network dispatch. No Unity installation state is changed.
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace UnityEngine
{
    enum CursorLockMode { None, Locked }
    static class Cursor { public static CursorLockMode lockState; public static bool visible; }
    // Only Save writes, so forgetting to flush is observable in the next process.
    static class PlayerPrefs
    {
        static string path, pending;
        public static string GetString(string key, string fallback)
        {
            path = key;
            return pending = File.Exists(key) ? File.ReadAllText(key) : fallback;
        }
        public static void SetString(string key, string value) { path = key; pending = value; }
        public static void DeleteKey(string key) { path = key; pending = null; }
        public static void Save()
        {
            if (pending == null) File.Delete(path);
            else File.WriteAllText(path, pending);
        }
    }

    record struct Vector2(float x, float y)
    {
        public float sqrMagnitude => x*x+y*y;
        public static Vector2 zero => default;
        public static Vector2 ClampMagnitude(Vector2 v, float limit)
        {
            float length = MathF.Sqrt(v.x*v.x + v.y*v.y);
            return length > limit ? v * (limit / length) : v;
        }
        public Vector2 ReadValue() => this;
        public static Vector2 operator *(Vector2 v, float f) => new(v.x*f, v.y*f);
    }
    static partial class Time
    {
        public static float deltaTime = .06f, unscaledTime = 1, unscaledDeltaTime;
        public static float time => unscaledTime;
    }
    static partial class Mathf
    {
        public static float Min(float a,float b) => Math.Min(a,b);
        public static float Max(float a,float b) => Math.Max(a,b);
        public static float Clamp(float v, float min, float max) => Math.Clamp(v,min,max);
        public static float Clamp01(float v) => Clamp(v,0,1);
        public static float Abs(float v) => Math.Abs(v);
    }
}

namespace UnityEngine.InputSystem
{
    record Button(Key keyCode = Key.None, bool isPressed = false, bool wasPressedThisFrame = false)
    {
        public string displayName => keyCode switch
        {
            Key.NumpadMultiply => "Numpad Multiply",
            Key.NumpadDivide => "Numpad Divide",
            Key.NumpadMinus => "Numpad Minus",
            _ => keyCode.ToString()
        };
    }
    class Keyboard
    {
        public bool enabled=true;
        public static Keyboard current;
        public Button[] allKeys;
        public Keyboard(params Key[] keys) => allKeys = keys.Select(k => new Button(k,true,true)).ToArray();
        public Button this[Key key] => allKeys.FirstOrDefault(b => b.keyCode == key) ?? new Button(key);
        public Button escapeKey => this[Key.Escape];
        public Button f5Key => this[Key.F5];
        public Button spaceKey => this[Key.Space];
        public Button leftCtrlKey => this[Key.LeftCtrl];
        public Button upArrowKey => this[Key.UpArrow];
        public Button downArrowKey => this[Key.DownArrow];
        public Button wKey => this[Key.W];
        public Button sKey => this[Key.S];
        public Button enterKey => this[Key.Enter];
        public Button numpadEnterKey => this[Key.NumpadEnter];
    }
    class Mouse
    {
        public static Mouse current;
        public Button leftButton = new(), middleButton = new(), rightButton = new();
        public Vector2 delta, scroll;
    }
}

namespace ClawCanopy.Prototype
{
    static class NetworkServer { public static bool active; }
    partial class PrototypeSessionManager
    {
        public PrototypeSessionManager Run => this;
        public bool IsNightActive = true;
        public static bool operator !(PrototypeSessionManager session) => session == null;
        public void StopHost() => throw new Exception("Unexpected disconnect");
        public void StopClient() => StopHost();
    }
    partial class FieldMenu
    {
        public bool Open, _confirmLeave;
        public int _page, _row;
        public float Sensitivity = 1;
        public void Toggle() => Open = !Open;
        public void Capture(FieldAction action) { _showKeys = true; _page = 3; _capture = (int)action; }
        public bool Capturing => _capture >= 0;
        void Select(int row) => throw new Exception("Unexpected menu selection");
        void RefreshCrew() {}
    }

    partial class PrototypePlayer
    {
        readonly FieldMenu _menu = new();
        PrototypeSessionManager Session = new();
        bool _cursorLocked = true, isLocalPlayer = true, dead;
        bool _debugMenu = false, debugFlight = false;
        internal bool Seated, IsSpectator;
        internal bool IsAlive => !IsSpectator && !dead;
        // The default input fixture has no carried teammate.
        bool CarryingCrew => false;
        bool DevelopmentCheatsEnabled, _debugPreviousCursor, inspecting;
        int truckId = 0;
        float _lastSpaceTap = -10;
        float _sendTimer, _yaw, _pitch, _nextStandRequest, _localFocus = .5f;
        bool _sentDrag, _sentReel;
        void SetWildlifeInspection(bool open) => inspecting = open;
        void CmdDevelopmentAction(int action)
        {
            events.Add("development" + action);
            if (flightHost != null)
            {
                flightHost.Deliver("development" + action);
                if (ackFlight) debugFlight = flightHost.debugFlight;
            }
        }
        void SetFieldCursor() => _cursorLocked = !_menu.Open;

        readonly List<string> events = new();
        // Existing scenarios aim away from bodies. Body targeting gets its own fixture.
        uint _pendingBody { set {
            if (bodyUse != null) bodyUse.Pending = value;
            if (priorityActor != null) priorityActor.Pending = value;
        } }
        bool HandleBodyUse(bool pressed, bool held) =>
            priorityActor?.Gesture(pressed,held,_yaw,_pitch) ?? bodyUse?.Use(pressed,held,_yaw,_pitch) ?? false;
        void CmdAction(int n)
        {
            events.Add("action" + n);
            mappedDriver?.Action(n);
            priorityActor?.Deliver(n);
            jumpGrip?.Deliver("action" + n);
            recovery?.Deliver(n);
        }
        void CmdLamp(bool lens) { events.Add("lamp"); lamp.Toggle(lens); }
        void CmdDebugLift(float lift) => events.Add(lift == 0 ? "zero-lift" : "lift");
        void CmdFocus(byte setting) { events.Add("focus"); lamp.Focus(setting); }
        void CycleCrew(int step) => events.Add("cycle" + step);
        void CmdFieldInput(Vector2 move, float yaw, float pitch, bool sprint, bool low,
                           bool reel, bool drag, bool brake, bool interact, uint generation)
        {
            priorityActor?.MovementPose(yaw,pitch);
            recovery?.Receive(reel,drag);
            if (delayFieldPacket)
                delayed.Enqueue(() => turnHost.LookPacket(move,yaw,pitch,sprint,low,reel,drag,brake,interact,generation));
            else turnHost?.LookPacket(move,yaw,pitch,sprint,low,reel,drag,brake,interact,generation);
            jumpGrip?.SampleGrip(drag);
            drive?.Receive(move);
            mappedDriver?.Packet(move,yaw,pitch,sprint,low,reel,drag,brake,interact,generation);
            if (podTest) pendingHold = interact;
            if (move == Vector2.zero && !sprint && !low && !reel && !drag && brake && !interact)
                events.Add("neutral");
            else events.Add(move.y > 0 ? "forward" : "input");
        }

        static void Check(bool ok, string detail)
        {
            if (!ok) throw new Exception(detail);
        }

        // Each call supplies fresh edges. Exact event sequences also catch extra commands.
        void Frame(Keyboard keyboard, Mouse mouse, params string[] expected)
        {
            Keyboard.current = keyboard;
            Mouse.current = mouse;
            events.Clear();
            Update();
            Check(events.SequenceEqual(expected),
                $"expected [{string.Join(",",expected)}], got [{string.Join(",",events)}]");
        }

        void CheckOverlay(Key close, string mode, Mouse mouse)
        {
            DevelopmentCheatsEnabled = true;
            debugFlight = mode == "flight";
            Seated = mode == "seated";
            IsSpectator = mode.StartsWith("spectator");
            if (mode == "spectator-right")
            {
                mouse.rightButton = mouse.leftButton;
                mouse.leftButton = new Button();
            }

            // Open between scheduled sends. A neutral packet must still go out immediately.
            _sendTimer = 1;
            Frame(new Keyboard(Key.F5,Key.W,Key.Space,Key.E),mouse,
                IsSpectator ? Array.Empty<string>() : debugFlight ?
                new[]{"neutral","zero-lift"} : new[]{"neutral"});
            Check(_debugMenu && inspecting && !_cursorLocked && Cursor.visible, "overlay did not open");
            Frame(new Keyboard(close,Key.Space,Key.W,Key.E),mouse);
            Check(!_debugMenu && !inspecting && !_menu.Open && _cursorLocked && !Cursor.visible,
                "overlay did not return directly to play");
            Check(_yaw == 0 && _pitch == 0, "overlay leaked look input");

            // A new edge on the next frame must still reach the normal input path.
            if (IsSpectator) Frame(new Keyboard(),mouse,mode == "spectator-left" ? "cycle1" : "cycle-1");
            else if (Seated) Frame(new Keyboard(Key.Space),null,"neutral","action8");
            else if (debugFlight) Frame(new Keyboard(Key.Space),null,"neutral","lift");
            else Frame(new Keyboard(Key.W),mouse,"forward","lamp","focus","action6");
        }

        void Run(string test)
        {
            if (test.StartsWith("revive-reel/"))
            {
                CheckReviveReel(test.Substring("revive-reel/".Length));
                return;
            }
            if (test.StartsWith("use-turn/"))
            {
                CheckUseTurn(test.Substring("use-turn/".Length));
                return;
            }
            if (test.StartsWith("priority/"))
            {
                CheckPriority(test.Substring("priority/".Length));
                return;
            }
            if (test.StartsWith("field-focus/"))
            {
                CheckFieldFocus(test.Substring("field-focus/".Length));
                return;
            }
            if (test.StartsWith("slots/"))
            {
                SlotFixture.PrototypeSessionManager.CheckSlots(test.Substring(6));
                return;
            }
            if (test.StartsWith("quota/"))
            {
                QuotaChecks.Run(test.Substring(6));
                return;
            }
            if (test.StartsWith("local-steps/"))
            {
                FootstepChecks.CheckLocal(test.Substring("local-steps/".Length));
                return;
            }
            if (test == "footsteps")
            {
                FootstepChecks.Run();
                return;
            }
            if (test.StartsWith("turn/"))
            {
                CheckTurn(test.Substring(5));
                return;
            }
            if (test.StartsWith("crew/"))
            {
                CrewFixture.PrototypePlayer.CheckCarry(test.Substring(5));
                return;
            }
            if (test.StartsWith("body/"))
            {
                CheckBody(test.Substring(5));
                return;
            }
            if (test.StartsWith("jump/"))
            {
                CheckJump(test.Substring(5));
                return;
            }
            if (test == "cab-view")
            {
                CheckCabView();
                return;
            }
            if (test == "drive-axes")
            {
                CheckDriveAxes();
                return;
            }
            if (test.StartsWith("mapped-drive/"))
            {
                CheckMappedDrive(test.Substring("mapped-drive/".Length));
                return;
            }
            if (test.StartsWith("pod/"))
            {
                CheckDeparture(test.Substring(4));
                return;
            }
            if (test.StartsWith("recovery/"))
            {
                CheckRecovery(test.Substring(9));
                return;
            }
            if (test.StartsWith("light/"))
            {
                CheckLight(test.Substring(6));
                return;
            }
            if (test.StartsWith("seat/"))
            {
                CheckRapidStand(test.Substring(5));
                return;
            }
            var click = new Button(Key.None,true,true);
            var busy = new Mouse { leftButton=click, middleButton=click,
                                   delta=new(3,4), scroll=new(0,120) };
            var keys = new Keyboard(Key.W, Key.E);
            var esc = new Keyboard(Key.Escape);
            if (test.StartsWith("overlay/"))
            {
                var parts = test.Split('/');
                CheckOverlay(Enum.Parse<Key>(parts[1]),parts[2],busy);
                return;
            }
            switch (test)
            {
                case "labels":
                case "long-labels":
                    CheckLabels(test == "long-labels");
                    break;
                case "save":
                    Check(FieldKeys.Assign(FieldAction.Use, Key.Space), "swap");
                    Check(FieldKeys.Assign(FieldAction.Light, Key.L), "unused key");
                    Check(!FieldKeys.Assign(FieldAction.Light, Key.Escape), "reserved key");
                    break;
                case "reload-reset":
                    Check(FieldKeys.For(FieldAction.Brake)==Key.E, "swapped binding lost");
                    Frame(new Keyboard(Key.Space,Key.L), null, "input","action0","lamp");
                    Frame(new Keyboard(Key.E,Key.F), null, "neutral","action9");
                    FieldKeys.Reset();
                    break;
                case "defaults":
                    Check(FieldKeys.For(FieldAction.Brake)==Key.Space, "reset brake");
                    Frame(new Keyboard(Key.E,Key.F), null, "input","action0","lamp");
                    Frame(new Keyboard(Key.Space), null, "neutral","action9");
                    break;
                case "invalid":
                    var defaults = FieldKeys.Load("");
                    foreach (string value in new[]{"bad", "1,2", "999", ((int)Key.Escape).ToString()})
                    {
                        string saved = string.Join(",",defaults.Select((k,i) =>
                            i==1 ? value : i==0 ? ((int)Key.L).ToString() : ((int)k).ToString()));
                        Check(FieldKeys.Load(saved).SequenceEqual(defaults), "partial fallback " + value);
                    }
                    Check(FieldKeys.Load(string.Join(",",defaults.Select(k=>"1"))).SequenceEqual(defaults),
                          "duplicate layout");
                    break;
                case "devices":
                    Frame(keys,null,"forward","action0");
                    Frame(null,busy,"neutral");
                    Check(FieldKeys.Label(FieldAction.Use)=="E", "missing keyboard label");
                    Frame(keys,null,"forward");
                    Frame(new Keyboard(),null,"input");
                    isLocalPlayer = false;
                    Frame(keys,busy);
                    isLocalPlayer = true;
                    Frame(keys,busy,"forward","action0","lamp","focus","action6");
                    break;
                case "capture":
                    Frame(esc,busy,"neutral");
                    _menu.Capture(FieldAction.Light);
                    Frame(new Keyboard(Key.F5),busy,"neutral");
                    Check(_menu.Capturing, "reserved key ended capture");
                    Frame(esc,busy,"neutral");
                    Check(!_menu.Capturing && _menu.Open, "escape leaked");
                    _menu.Capture(FieldAction.Light);
                    Frame(new Keyboard(Key.E),busy,"neutral");
                    Check(!_menu.Capturing && FieldKeys.For(FieldAction.Light)==Key.E, "capture swap");
                    Frame(esc,busy,"neutral"); // bindings to settings
                    Frame(esc,busy,"neutral"); // settings to main
                    Frame(esc,busy);           // resume consumes the closing frame
                    Check(_yaw==0 && _pitch==0, "menu leaked look");
                    Frame(keys,null,"forward","lamp");
                    break;
                case "mouse-only":
                    Frame(null,busy,"neutral");
                    IsSpectator = true;
                    Frame(null,busy,"cycle1");
                    Frame(null,new Mouse {rightButton=click},"cycle-1");
                    Frame(null,null);
                    isLocalPlayer = false;
                    Frame(null,busy);
                    isLocalPlayer = true;
                    _menu.Open = true;
                    Frame(null,busy);
                    _menu.Open = false;
                    _debugMenu = true;
                    Frame(null,busy);
                    _debugMenu = false;
                    _cursorLocked = false;
                    Frame(null,busy);
                    _cursorLocked = true;
                    Session.IsNightActive = false;
                    Frame(null,busy);
                    Session.IsNightActive = true;
                    IsSpectator = false;
                    dead = true;
                    Frame(null,busy,"cycle1");
                    dead = false;
                    Frame(null,busy);
                    Check(_yaw==0 && _pitch==0, "mouse-only input leaked look");
                    break;
                case "spectator":
                    Frame(keys,null,"forward","action0");
                    IsSpectator = true;
                    Frame(keys,busy,"cycle1");
                    Frame(keys,new Mouse {rightButton=click},"cycle-1");
                    Frame(keys,null);
                    Session.IsNightActive = false;
                    Frame(keys,busy);
                    Session.IsNightActive = true;
                    Frame(esc,busy);
                    Frame(keys,busy);
                    Frame(esc,busy);
                    Check(_yaw==0 && _pitch==0, "spectator leaked look");
                    IsSpectator = false;
                    dead = true;
                    Frame(keys,busy,"cycle1");
                    dead = false;
                    Frame(keys,null,"forward","action0");
                    break;
                case "rescue-gesture":
                    bodyUse=turnHost=new SeatServer();
                    bodyUse.AimAtCargo();
                    Frame(new Keyboard(Key.E),null,"input");
                    dead=true;
                    Frame(new Keyboard(),busy,"cycle1");
                    Time.unscaledTime+=.6f;
                    FaceHatch();
                    dead=false;
                    Frame(new Keyboard(),null,"input");
                    Check(bodyUse.HookCalls==0 && bodyUse.Clear,"old body gesture completed after revival");
                    Frame(new Keyboard(Key.E),null,"input");
                    Frame(new Keyboard(),null,"input");
                    Check(bodyUse.Latched,"fresh tap after revival failed");
                    break;
                case "rescue-menu":
                    dead=true;
                    Frame(esc,busy);
                    FaceHatch();
                    dead=false;
                    Frame(keys,busy,"neutral");
                    Frame(esc,busy);
                    Frame(new Keyboard(),null,"input");
                    Check(_yaw==0 && _pitch==0,"menu leaked look after revival");
                    break;
                case "rescue-holds":
                    turnHost=new SeatServer();
                    turnHost.AimAtCargo();
                    dead=true;
                    _sendTimer=1;
                    var all=new Keyboard(Key.E,Key.W,Key.V,Key.R,Key.G,Key.T,Key.Space,Key.F);
                    Frame(all,busy,"cycle1");
                    Check(!turnHost.HoldingForFocus && !turnHost.RecoveryHeld,"dead controls reached server");
                    // ReviveAtPod calls LeaveTruck(true), which cancels held drag.
                    turnHost.CancelForRescue();
                    FaceHatch();
                    dead=false;
                    Time.deltaTime=.01f;
                    var held=new Keyboard { allKeys=all.allKeys.Select(b=>new Button(b.keyCode,true,false)).ToArray() };
                    Frame(held,new Mouse {leftButton=new Button(Key.None,true,false)},"forward");
                    Check(turnHost.HoldingForFocus && !turnHost.ReelForRescue && !turnHost.DragForRescue,
                          "first alive sample dropped Use or resumed held Reel/drag");
                    Time.deltaTime=.06f;
                    Frame(new Keyboard(),null,"input");
                    Check(!turnHost.HoldingForFocus && !turnHost.RecoveryHeld,"neutral did not clear holds");
                    Frame(new Keyboard(Key.V),null,"input");
                    Check(turnHost.DragForRescue,"fresh V remained suppressed");
                    Frame(keys,null,"forward","action0");
                    break;
                default: throw new ArgumentException(test);
            }
        }
        static int Main(string[] args)
        {
            try { new PrototypePlayer().Run(args.Single()); return 0; }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        }
    }
}
