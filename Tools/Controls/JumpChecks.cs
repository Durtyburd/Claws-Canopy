// Verify local Update routing separately from the server's grounded decision.
// "neutral" here is a stationary movement packet with the brake bit set.
using System;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ClawCanopy.Prototype
{
    class JumpTruck
    {
        public void TakeDamage(float damage) => throw new Exception("expected on-foot hit");
        public static implicit operator bool(JumpTruck value) => value != null;
    }

    // Both host fixtures include the same CmdAction prefix. The controller's
    // contact state is supplied by the test, never inferred from simulated physics.
    class JumpState
    {
        // Model an existing carry only. No crew lookup, replication or positioning.
        public bool CarryingCrew;
        protected bool TryCrewUse()
        {
            if (!CarryingCrew) return false;
            ClearCrewCarry();
            return true;
        }
        protected void TickCrewCarry() {}
        protected void ClearCrewCarry() => CarryingCrew = false;
        public JumpTruck _truck;
        public bool debugFlight, _jumping, _jumpRequested;
        public float _vertical;
        public (bool enabled, bool isGrounded) _controller = (true,true);
    }

    partial class PrototypePlayer
    {
        SeatServer flightHost;
        SeatServer jumpGrip;
        bool ackFlight;

        void CheckJumpGrip(bool remap)
        {
            Key drag = remap ? Key.Z : Key.V, jump = remap ? Key.X : Key.Space;
            if (remap) Check(FieldKeys.Assign(FieldAction.Brake,jump) &&
                             FieldKeys.Assign(FieldAction.Drag,drag),"jump grip remap");
            jumpGrip = new SeatServer();
            jumpGrip.AimAtCargo();
            Frame(new Keyboard(drag),null,"input");
            jumpGrip.FootStep();
            Check(jumpGrip.HasGrip,"initial hand claim missing");

            var held = new Button(drag,true,false);
            Frame(new Keyboard { allKeys = new[]{ held, new Button(jump,true,true) } },
                  null,"input","action9");
            Check(jumpGrip.HasGrip && jumpGrip._jumpRequested,"jump input dropped hand claim");
            jumpGrip.FootStep();
            Check(jumpGrip.HasGrip && jumpGrip._jumping && jumpGrip._vertical > 0,"lost grip on takeoff");
            jumpGrip._controller.isGrounded = false;
            Frame(new Keyboard { allKeys = new[]{held} },null,"input");
            jumpGrip.FootStep();
            Check(jumpGrip.HasGrip && jumpGrip._jumping,"lost grip in air");
            _sendTimer = 1;
            Frame(new Keyboard(),null,"input");
            Check(jumpGrip.GripReleased && jumpGrip._jumping,"airborne drag release failed");
        }

        // Simulate immediate vs delayed visibility of the host's flight toggle.
        // A clear flight exit and a grounded controller are fixture inputs.
        void CheckJumpFlight(string mode)
        {
            DevelopmentCheatsEnabled = true;
            ackFlight = mode != "dev-delay";
            bool remap = mode == "dev-remap";
            if (remap) Check(FieldKeys.Assign(FieldAction.Brake,Key.X),"flight remap");
            var space = new Keyboard(Key.Space);
            var idle = new Keyboard();
            foreach (bool flying in new[]{false,true})
            {
                flightHost = new SeatServer { debugFlight = flying };
                debugFlight = flying;
                Time.unscaledTime += 1;
                if (flying) Frame(space,null,remap ? "input" : "neutral","lift");
                else if (remap) Frame(space,null,"input");
                else Frame(space,null,"neutral","action9");
                Frame(idle,null,flying ? new[]{"input","zero-lift"} : new[]{"input"});
                Time.unscaledTime += .15f;
                Keyboard.current = space;
                events.Clear();
                Update();
                Check(events.FirstOrDefault() == "development0" && flightHost.Flights == 1 &&
                      flightHost.debugFlight != flying,"double Space failed to toggle flight");
                int requests = events.Count(e => e == "action9");
                Check(!flying || requests == 0,"flight exit sent a jump request");
                Check(requests <= 1 && (!(remap || debugFlight) || requests == 0),"flight jump leak");
                if (requests == 1) flightHost.Deliver("action9");
                Check(!flightHost.debugFlight || !flightHost._jumpRequested,"host queued jump in flight");
                Console.WriteLine($"{mode} enteringFlight={!flying} events={string.Join(",",events)} queued={flightHost._jumpRequested}");
                debugFlight = flightHost.debugFlight;
                if (remap)
                {
                    Frame(new Keyboard(Key.X),null,debugFlight ?
                          new[]{"neutral","zero-lift"} : new[]{"neutral","action9"});
                }
            }
        }

        void CheckJumpServer()
        {
            foreach (var blocked in new[]{
                new SeatServer { IsAlive = false }, new SeatServer { Seated = true },
                new SeatServer { _truck = new JumpTruck() }, new SeatServer { debugFlight = true },
                new SeatServer { _controller = (false,true) }, new SeatServer { _jumping = true },
                new SeatServer { _controller = (true,false) } })
            {
                blocked.Deliver("action9");
                Check(!blocked._jumpRequested,"ineligible host accepted jump");
            }
            var host = new SeatServer();
            host.Deliver("action9");
            Check(host._jumpRequested,"grounded jump missing");
            host._controller.isGrounded = false;
            host.FootStep();
            Check(!host._jumping && !host._jumpRequested,"left ground before launch");
            host.Deliver("action9");
            host._controller.isGrounded = true;
            host.FootStep();
            Check(!host._jumping && host._vertical <= 0,"airborne request replayed on landing");
            host.Deliver("action9");
            host.FootStep();
            Check(host._jumping && host._vertical > 0 && !host._jumpRequested,"jump not consumed");
            host.Deliver("action9");
            Check(!host._jumpRequested,"repeat request during takeoff");
        }

        void CheckJump(string mode)
        {
            var key = Key.Space;
            if (mode == "remap")
            {
                key = Key.X;
                Check(FieldKeys.Assign(FieldAction.Brake,key),"jump remap");
                Frame(new Keyboard(Key.Space),null,"input");
            }
            var press = new Keyboard(key);
            var held = new Keyboard { allKeys = new[]{new Button(key,true,false)} };
            var idle = new Keyboard();
            switch (mode)
            {
                case "drag":
                case "drag-remap":
                    CheckJumpGrip(mode == "drag-remap");
                    break;
                case "dev-sync":
                case "dev-delay":
                case "dev-remap":
                    CheckJumpFlight(mode);
                    break;
                case "server":
                    CheckJumpServer();
                    break;
                case "foot":
                case "remap":
                    // A press between movement samples must still reach the host once.
                    _sendTimer = 1;
                    Frame(press,null,"action9");
                    _sendTimer = 0;
                    Frame(held,null,"neutral");
                    Frame(idle,null,"input");
                    Frame(new Keyboard(Key.W,key),null,"forward","action9");
                    Frame(new Keyboard(Key.E,key),null,"input","action0");
                    Frame(idle,null,"input");
                    truckId = 1;
                    Frame(press,null,"neutral");
                    Frame(held,null,"neutral");
                    Frame(idle,null,"input");
                    truckId = 0;
                    Seated = true;
                    Frame(press,null,"neutral","action8");
                    Frame(held,null,"neutral");
                    break;
                case "menu":
                case "debug":
                    DevelopmentCheatsEnabled = mode == "debug";
                    var toggle = new Keyboard(DevelopmentCheatsEnabled ? Key.F5 : Key.Escape,key);
                    Frame(toggle,null,"neutral");
                    Check(_debugMenu || _menu.Open,"jump test menu did not open");
                    Frame(press,null,"neutral");
                    Frame(toggle,null);
                    Check(!_debugMenu && !_menu.Open && _cursorLocked,"jump test menu did not close");
                    Frame(held,null,"neutral");
                    Frame(idle,null,"input");
                    Frame(press,null,"neutral","action9");
                    break;
                case "flight":
                    DevelopmentCheatsEnabled = debugFlight = true;
                    Frame(press,null,"neutral","lift");
                    Frame(held,null,"neutral","lift");
                    Frame(idle,null,"input","zero-lift");
                    break;
                case "blocked":
                    Frame(null,null,"neutral");
                    isLocalPlayer = false;
                    Frame(press,null);
                    isLocalPlayer = true;
                    dead = true;
                    Frame(press,null);
                    dead = false;
                    IsSpectator = true;
                    Frame(press,null);
                    IsSpectator = false;
                    _cursorLocked = false;
                    Frame(press,null,"neutral");
                    break;
                default: throw new ArgumentException(mode);
            }
        }
    }
}
