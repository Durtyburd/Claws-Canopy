// Offline characterization of seat entry. No Mirror dispatch, raycast, replication or physics.
// test_controls.py extracts the production command guards into this separate simulated host.
using System;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ClawCanopy.Prototype
{
    partial class SeatServer : DragHost
    {
        public int Stands, Flights;
        public bool CoolingDown => Time.time < _actionTime;
        float _actionTime;
        bool MayUseDevelopmentTools => true;
        void StandUp() { Seated = false; Stands++; }

        // Replay only observed requests in order, assuming an eligible local host.
        // The first flight request has no prior developer cooldown.
        public void Deliver(string command)
        {
            switch (command)
            {
                case "action0": CmdAction(0); break;
                case "action8": CmdAction(8); break;
                case "action9": CmdAction(9); break;
                case "development0": if (ApplyDevelopmentAction(0)) Flights++; break;
                default: throw new Exception("Unexpected seat command " + command);
            }
        }
    }

    partial class PrototypePlayer
    {
        void CheckRapidStand(string scenario)
        {
            var server = new SeatServer();
            int previousMs = -1;
            Key previousKey = Key.None;
            DevelopmentCheatsEnabled = scenario.StartsWith("dev-") || scenario == "F5";
            Key stand = scenario.StartsWith("remap") ? Key.X : Key.Space;
            if (stand != Key.Space) Check(FieldKeys.Assign(FieldAction.Brake,stand), "stand remap");

            // A repeated key is held without generating another press. Client Seated
            // changes only on explicit acknowledgement, never as a side effect of delivery.
            void Tick(int ms, Key key = Key.None, string expected = "", Key overlay = Key.None)
            {
                Check(ms > previousMs, "non-monotonic seat clock");
                Time.deltaTime = (ms - previousMs) / 1000f;
                Time.unscaledTime = 1f + ms / 1000f;
                previousMs = ms;
                var keyboard = overlay == Key.None ? new Keyboard() : new Keyboard(overlay);
                if (key != Key.None)
                    keyboard.allKeys = keyboard.allKeys.Append(new Button(key,true,key != previousKey)).ToArray();
                previousKey = key;
                Keyboard.current = keyboard;
                Mouse.current = null;
                events.Clear();
                Update();
                // Brake in a periodic movement packet is distinct from the stand command.
                var sent = events.Where(e => e != "neutral" && e != "input").ToArray();
                bool optionalJump = scenario == "dev-double" && ms == 55 &&
                                    sent.SequenceEqual(new[]{"development0","action9"});
                Check(string.Join(",",sent) == expected || optionalJump,
                    $"{scenario} +{ms}ms expected [{expected}], got [{string.Join(",",sent)}]");
                foreach (string command in sent)
                {
                    server.Deliver(command);
                    Check(!server.Seated || !server._jumpRequested,"jump queued while host seated");
                }
                if (sent.Length > 0)
                    Console.WriteLine($"{scenario} +{ms}ms client sent {string.Join(",",sent)}, simulated host seated={server.Seated}");
            }

            Tick(0,Key.E,"action0");
            Check(server.Seated && !Seated && server.CoolingDown, "expected unacknowledged seat");
            if (scenario == "ack-first")
            {
                Seated = server.Seated;
                Tick(20,stand,"action8");
            }
            else
            {
                // The host already seated us, but the client still sees an on-foot press.
                Tick(20,stand,"action9");
                switch (scenario)
                {
                    case "tap":
                        // Characterize current behavior only. No buffering policy is implied.
                        Tick(40);
                        Seated = server.Seated;
                        Tick(80);
                        Check(server.Seated && server.Stands == 0, "released tap replayed");
                        Console.WriteLine("tap +80ms no stand sent after release before acknowledgement");
                        Tick(95,stand,"action8");
                        break;
                    case "F5":
                    case "Escape":
                        var toggle = Enum.Parse<Key>(scenario);
                        Tick(35,stand,"",toggle);
                        Check(_debugMenu || _menu.Open, "menu did not open");
                        Seated = server.Seated;
                        Tick(55,stand);
                        Tick(75,stand,"",toggle);
                        Check(!_menu.Open && !_debugMenu && server.Seated, "close leaked stand");
                        Tick(90,stand,"action8");
                        break;
                    case "remap":
                        Tick(40,Key.Space);
                        Seated = server.Seated;
                        Tick(65,Key.Space);
                        Tick(85,stand,"action8");
                        break;
                    case "dev-double":
                    case "normal-double":
                        Tick(35);
                        Tick(55,stand,DevelopmentCheatsEnabled ? "development0" : "action9");
                        Check(server.Seated && server.Flights == 0, "flight accepted in simulated seat");
                        Seated = server.Seated;
                        Tick(80,stand,"action8");
                        break;
                    case "dev-ack-between":
                        Tick(35);
                        Seated = server.Seated;
                        Tick(55,stand,"action8");
                        Seated = server.Seated;
                        Tick(70);
                        Tick(95,stand,"action9"); // fresh Space after standing must not complete a double tap
                        break;
                    case "held":
                    case "remap-held":
                    case "retry":
                        Seated = server.Seated;
                        Tick(80,stand,"action8");
                        break;
                    default: throw new ArgumentException(scenario);
                }
            }
            Check(!server.Seated && server.Stands == 1 && server.CoolingDown && server.Flights == 0,
                "stand must bypass the 120ms action cooldown exactly once in the simulated host");
            if (scenario == "retry")
            {
                // Deliberately withhold the exit acknowledgement beyond the 200ms retry interval.
                Tick(100,stand);
                Tick(279,stand);
                Tick(281,stand,"action8");
                Check(server.Stands == 1, "duplicate stand applied");
                Seated = server.Seated;
                Tick(490,stand);
            }
        }
    }
}
