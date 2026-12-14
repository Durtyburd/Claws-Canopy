// Scripted packet and physics boundaries for the existing pod logic. The Python
// runner injects TickChair, RequestDeparture, TickDeparture and the crew wipe gate.
// No real raycast, Mirror delivery, night ledger, cargo or actor reset runs here.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ClawCanopy.Prototype
{
    static class NetworkTime { internal static double time; }

    partial class PrototypeSessionManager
    {
        public double DepartureTime;
        bool _transitioning;
        public int Departures, Wipes;
        void SubscribeToRun() {}
        void ClearExpeditionCargo() {}
        uint _sessionGeneration => 1;
        bool ResetCrewAfterSettlement(uint generation, bool showFall=false, bool returning=false) => showFall;
        void StartCoroutine(bool showFall) {}
        void EndNightEarly() { Departures++; DepartureTime=0; IsNightActive=false; }
        void CrewWipe() { Wipes++; DepartureTime=0; IsNightActive=false; }
    }

    partial class PrototypePlayer
    {
        internal static readonly List<PrototypePlayer> Active = new();
        public static implicit operator bool(PrototypePlayer player) => player != null;
        bool podTest, _holdingScreen, aimedAtScreen=true;
        bool? pendingHold;
        float _lastInput, _boarding;
        int losses;
        internal void LostOnExpedition() { losses++; dead=true; Seated=false; }

        // The test clock advances per physics step. Packet delivery is explicit so
        // the same neutral packet can arrive before or after the final hold tick.
        void PhysicsStep()
        {
            Time.unscaledTime += Time.fixedDeltaTime;
            NetworkTime.time += Time.fixedDeltaTime;
            if (IsAlive && Seated) TickChair(InputFresh);
        }

        void DeliverHold(bool held)
        {
            Check(pendingHold == held,"expected sampled interact=" + held);
            SampleHold(pendingHold.Value);
            _lastInput = Time.time;
            pendingHold = null;
        }

        void HoldTicks(int count)
        {
            for (int i=0; i<count; i++)
            {
                // Approximate 50 ms sends with one input every third 20 ms frame.
                if (i%3==0)
                {
                    Frame(new Keyboard(Key.E),null,"input");
                    DeliverHold(true);
                }
                PhysicsStep();
            }
        }

        void CheckDeparture(string mode)
        {
            NetworkServer.active = true;
            NetworkTime.time = 100;
            podTest = Seated = true;
            Active.Add(this);
            var outside = new PrototypePlayer();
            var observer = new PrototypePlayer { IsSpectator=true };
            Active.Add(outside);
            Active.Add(observer);
            Check(Time.fixedDeltaTime == .02f,"review hold boundary for new timestep");

            if (mode == "wipe")
            {
                Active.Remove(outside);
                Active.Remove(this);
                Session.Poll();
                Check(Session.Wipes==0,"observer alone counted as accepted crew");
                dead = true;
                Active.Add(this);
                Session.Poll();
                Session.Poll();
                Check(Session.Wipes==1 && Session.Departures==0,"observer prevented wipe");
                return;
            }
            if (mode == "spectator")
            {
                observer.Seated = true; // adversarial stale chair state
                Session.RequestDeparture(observer);
                Check(Session.DepartureTime==0,"observer started countdown");
                observer.Seated = false;
                Active.Remove(outside);
                Session.RequestDeparture(this);
                Session.Poll();
                Check(Session.Departures==1 && observer.losses==0,"observer held up departure");
                return;
            }

            if (mode == "two-holds")
            {
                var copilot = new PrototypePlayer { Seated=true, Session=Session };
                Active.Add(copilot);
                HoldTicks(100);
                copilot._boarding = _boarding;
                copilot.SampleHold(true);
                copilot._lastInput = Time.time;
                PhysicsStep();
                double first = Session.DepartureTime;
                copilot.TickChair(copilot.InputFresh);
                Check(first > 0 && copilot._boarding == 0 && Session.DepartureTime == first,
                    "second simultaneous hold did not clear");
                Seated = false;
                Session.Poll();
                Check(Session.DepartureTime==first && Session.IsNightActive,
                    "pilot standing cancelled warning with another living occupant");
                return;
            }

            if (mode == "cancel-restart" || mode == "accepted-boards")
            {
                Session.RequestDeparture(this);
                NetworkTime.time += 3;
                if (mode == "accepted-boards")
                {
                    outside.Seated = true;
                    Session.Poll();
                    Check(Session.Departures==1 && observer.losses==0 && outside.losses==0,
                        "late observer blocked early settlement");
                    return;
                }
                Seated = false;
                Session.Poll();
                Check(Session.DepartureTime==0 && Session.IsNightActive,"empty pod still pending");
                Seated=true;
                HoldTicks(1);
                Check(_boarding>0 && _boarding<.02f && Session.DepartureTime==0,"stale countdown");
                HoldTicks(100);
                Check(Session.DepartureTime==NetworkTime.time+30,"new hold reused old deadline");
                return;
            }

            if (mode == "hold" || mode == "late-neutral" || mode == "missing-keyboard")
            {
                HoldTicks(100);
                Check(_boarding > .99f && Session.DepartureTime==0,"hold threshold moved");
                if (mode == "late-neutral")
                {
                    Frame(new Keyboard(Key.Escape),null,"neutral");
                    Check(pendingHold==false,"menu failed to send neutral");
                }
                if (mode == "missing-keyboard")
                {
                    Frame(null,null,"neutral");
                    DeliverHold(false);
                    PhysicsStep();
                    Check(_boarding==0 && Session.DepartureTime==0,"keyboard loss did not cancel pod hold");
                    return;
                }
                PhysicsStep();
                double deadline = Session.DepartureTime;
                Check(deadline==NetworkTime.time+30,"expected first request on tick 101");
                if (mode == "late-neutral") DeliverHold(false);
                PhysicsStep();
                Session.Poll();
                Check(_boarding==0 && Session.DepartureTime==deadline,
                    "input interruption changed scheduled warning");
                Console.WriteLine(mode + ": request on tick 101, warning remains while seated");
                return;
            }

            if (mode == "aim" || mode == "stale" || mode == "release" || mode == "unsampled")
            {
                HoldTicks(60);
                float progress = _boarding;
                if (mode == "stale")
                {
                    _lastInput = Time.time-.27f;
                    PhysicsStep();
                    Check(_boarding>progress,"fresh hold dropped");
                    PhysicsStep();
                }
                else if (mode == "aim")
                {
                    aimedAtScreen = false;
                    PhysicsStep();
                    aimedAtScreen = true;
                }
                else if (mode == "unsampled")
                {
                    Time.deltaTime=.016f;
                    Frame(new Keyboard(),null);
                    PhysicsStep();
                    Frame(new Keyboard(Key.E),null);
                    Check(pendingHold==null && _boarding>progress,"unexpected sample between sends");
                    return;
                }
                else
                {
                    Frame(new Keyboard(),null,"input");
                    DeliverHold(false);
                    PhysicsStep();
                }
                Check(_boarding==0 && Session.DepartureTime==0,"interruption retained progress");
                HoldTicks(1);
                Check(_boarding>0 && _boarding<.02f,"hold did not restart from zero");
                return;
            }

            if (mode=="F5" || mode=="Escape")
            {
                DevelopmentCheatsEnabled = mode=="F5";
                HoldTicks(100);
                _sendTimer = 1;
                var toggle = new Keyboard(Enum.Parse<Key>(mode),Key.E);
                Frame(toggle,null,"neutral");
                DeliverHold(false);
                PhysicsStep();
                Check(_boarding==0 && Session.DepartureTime==0,"menu did not cancel hold");
                Frame(toggle,null);
                Check(pendingHold==null && _cursorLocked,"close frame leaked hold");
                HoldTicks(1);
                Check(_boarding<.02f && _boarding>0,"resumed with stale progress");
                return;
            }

            // Simulate roster changes at known points relative to the manager poll.
            // No attempt to predict the actual order of Unity callbacks or network traffic.
            Session.RequestDeparture(this);
            double expiry = Session.DepartureTime;
            Check(expiry==130,"expected thirty second warning");
            NetworkTime.time = expiry-.001;
            Session.Poll();
            Check(Session.Departures==0 && outside.losses==0,"early loss");
            NetworkTime.time = expiry;
            switch (mode)
            {
                case "second-pilot":
                    outside.Seated = true;
                    Session.RequestDeparture(outside);
                    Check(Session.DepartureTime==expiry,"second request extended deadline");
                    Seated = false;
                    Session.Poll();
                    Check(Session.Departures==1 && losses==1 && outside.losses==0,
                        "remaining occupant did not preserve countdown");
                    break;
                case "last-seat":
                    dead = true;
                    Session.Poll();
                    Check(Session.DepartureTime==0 && Session.IsNightActive && outside.losses==0,
                        "dead pilot kept warning alive");
                    break;
                case "last-board":
                    outside.Seated = true;
                    Session.Poll();
                    Check(Session.Departures==1 && outside.losses==0,"seated survivor marked lost");
                    break;
                case "stand-first":
                    Seated = false;
                    Session.Poll();
                    Check(Session.DepartureTime==0 && Session.IsNightActive && outside.losses==0,
                        "vacant pod settled");
                    break;
                case "poll-first":
                    Session.Poll();
                    Seated = false;
                    Session.Poll();
                    Check(Session.Departures==1 && outside.losses==1,"late stand reversed settlement");
                    break;
                default: throw new ArgumentException(mode);
            }
            Check(observer.losses==0 && Session.Wipes==0,"incorrect observer loss or wipe");
        }
    }
}
