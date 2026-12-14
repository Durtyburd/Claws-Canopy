// Synchronous commands except for explicitly queued field samples. No
// Rigidbody integration, automatic network scheduling or exit geometry here.
using System;
using UnityEngine;
using UnityEngine.InputSystem;
using Vector3 = ClawCanopy.Prototype.MappedDriver.Vector3;

namespace ClawCanopy.Prototype
{
    partial class MappedTruck
    {
        bool CanSimulate => true;
        internal int netId => 1;
        internal bool IsDriven => _isDriven;
        internal MappedTruck transform => this;
        internal Vector3 eulerAngles => new(0,90,0);
        bool _isDriven, _headlights, _reverse, _brake;
        float _throttle, _wheel, _steer, _lastInputTime;
        internal bool Matches(bool driven, float throttle, bool brake, float steer=0) =>
            _isDriven==driven && _throttle==throttle && _steer==steer && _brake==brake && !_reverse;
        internal MappedTruck ExitPoint => this;
        internal Vector3 position => new(1,0,0);
        internal bool TryDriverExit(out Vector3 exit) { exit=position; return true; }
    }

    partial class MappedDriver
    {
        internal record struct Vector3(float x,float y,float z)
        {
            internal static float Distance(Vector3 player,float winch) => MathF.Abs(player.x-winch);
        }
        // Only station dispatch is in scope. PadInterlockChecks covers actual payouts.
        internal class PrototypeDeliveryBay
        {
            internal static readonly PrototypeDeliveryBay Current=new();
            internal int calls;
            internal string Launch(MappedDriver run) { calls++; return "observed"; }
            public static bool operator !(PrototypeDeliveryBay bay) => bay==null;
        }
        internal class Collider
        {
            internal Collider collider => this;
            internal object parent;
            internal string name;
            internal T GetComponentInParent<T>() where T:class => parent as T;
        }
        internal Collider scriptedHit=new();
        MappedDriver Session => this;
        MappedDriver Run => this;
        bool IsNightActive => true;
        bool Seated => false;
        string _launchNotice;
        double _noticeUntil;
        float _vertical;
        bool _jumpRequested, _jumping;
        internal float ReadyAt => _actionTime;
        internal bool Entered => !enabled && _truck==truck && truckId==truck.netId &&
            !_jumping && !_jumpRequested && _vertical==0 && truck.Matches(true,0,true);
        internal readonly TestWinch winch=new();
        TestWinch NearestHudWinch() => winch;
        internal void Request(bool secure) => RequestWinchAction(secure);
        internal readonly MappedTruck truck=new();
        MappedTruck _truck;
        TestWinch _winch;
        internal int truckId=1;
        uint winchId;
        float _actionTime, _lastInput, _serverYaw, _serverPitch, viewPitch;
        bool _holdingScreen, _brake, _reel, _sprint, low;
        Vector2 _move;
        bool IsAlive => true;
        bool IsSpectator => false;
        bool CanStand() => true;
        bool TryCrewUse() => false;
        void CancelDragging(string reason) {}
        void ReceiveDragInput(bool drag) { if (drag) throw new Exception("unexpected drag"); }
        TestWinch NearestWinch(float range) => Vector3.Distance(position,winch.position)<range ? winch : null;
        object connectionToClient => null;
        void TargetExitBlocked(object owner,int id) => throw new Exception("unexpected denial");
        MappedDriver _controller => this;
        MappedDriver transform => this;
        Vector3 position;
        bool enabled;
        internal bool Exited => enabled && _truck==null && truckId==0 && position==truck.position &&
            _move==Vector2.zero && truck.Matches(false,0,true);

        internal bool ReelHeld => _reel;
        internal MappedDriver(bool onFoot=false)
        {
            _revivalGeneration=0;
            if (onFoot) { enabled=true; truckId=0; return; }
            _truck=truck;
            truck.SetDriven(true);
        }
        internal System.Collections.Generic.Queue<System.Action> delayed;
        internal void Packet(Vector2 move,float yaw,float pitch,bool sprint,bool crouch,bool reel,
                             bool drag,bool brake,bool interact,uint generation)
        {
            void Apply() => CmdFieldInput(move,yaw,pitch,sprint,crouch,reel,drag,brake,interact,generation);
            if (delayed==null) Apply(); else delayed.Enqueue(Apply);
        }

        internal void Action(int action)
        {
            if (action!=0 || !_holdingScreen || (_truck!=null && !_brake) || _move!=Vector2.zero || _lastInput!=Time.time)
                throw new Exception("missing same-frame stopped input before Use");
            CmdAction(action);
        }
    }

    partial class PrototypePlayer
    {
        MappedDriver mappedDriver;
        void CheckSteeringPackets(bool delay)
        {
            var host=mappedDriver;
            var truck=host.truck;
            var body=new PrototypeCarcass { Secured=true };
            host.winch._cargo.Add(body);
            Check(FieldKeys.Assign(FieldAction.Left,Key.Q) && FieldKeys.Assign(FieldAction.Right,Key.P),
                  "steering remap");
            var left=FieldKeys.For(FieldAction.Left);
            var right=FieldKeys.For(FieldAction.Right);
            var gas=FieldKeys.For(FieldAction.Forward);
            var brake=FieldKeys.For(FieldAction.Brake);
            var use=FieldKeys.For(FieldAction.Use);
            var release=FieldKeys.For(FieldAction.Release);
            // Supply whole keyboard states. Only rising edges count as presses.
            var previous=new Keyboard();
            void Send(Key[] down,params string[] expected)
            {
                var kb=new Keyboard(down);
                for (int i=0;i<down.Length;i++)
                    kb.allKeys[i]=new Button(down[i],true,!previous[down[i]].isPressed);
                previous=kb;
                Time.unscaledTime+=Time.deltaTime;
                Frame(kb,null,expected);
                host.Tick();
            }
            Send(new[]{gas,left},"forward");
            Check(truck.Matches(true,1,false,-1),"left throttle");
            if (delay)
            {
                // Script a reliable backlog. Alive, same generation throughout.
                host.delayed=new();
                Time.deltaTime=.06f;
                Send(new[]{gas,right},"forward");
                Send(new[]{brake},"neutral");
                Check(host.delayed.Count==2 && truck.Matches(true,1,false,-1),"premature steering change");
                Time.unscaledTime+=.20f;
                host.Tick();
                Check(truck.Matches(true,0,true),"stale steering not stopped");
                host.delayed.Dequeue()();
                host.Tick();
                Check(truck.Matches(true,1,false,1),"delayed axis not fresh on receipt");
                host.delayed.Dequeue()();
                host.Tick();
                Check(truck.Matches(true,0,true),"ordered brake lost");
                return;
            }

            // At 20 ms/frame two intermediate states never get sampled.
            Send(new[]{gas,right});
            Send(new[]{gas,left});
            Check(truck.Matches(true,1,false,-1),"axis edge forced an early send");
            Send(new[]{gas,left,right},"forward");
            Check(truck.Matches(true,1,false),"opposing steering did not cancel");
            Send(new[]{gas,right});
            Send(new[]{gas,right});
            Send(new[]{gas,right},"forward");
            Check(truck.Matches(true,1,false,1),"right after overlap");
            Send(new[]{brake,right});
            Send(new[]{brake,right});
            Send(new[]{brake,right},"input");
            Check(truck.Matches(true,0,true,1),"brake silently zeroed held steering");
            Send(new[]{brake});
            Check(truck.Matches(true,0,true,1),"steering release forced early neutral");
            Send(new[]{brake,use},"input","action0");
            Check(host.Exited,"Use did not flush released steer before exit");

            // Keep the client cab ID stale until the exit acknowledgement.
            // A held brake must not become a jump when the ID clears.
            Send(new[]{brake},"neutral");
            truckId=host.truckId;
            Send(new[]{brake,release},"release");
            Check(!body.Released,"early G bypassed exit cooldown");
            Send(new[]{release});
            Send(new[]{release},"input");
            Send(new[]{release});
            Send(new[]{release});
            Send(new[]{release},"input");
            Check(Time.time>=host.ReadyAt && !body.Released,"held G replayed");
            Send(Array.Empty<Key>());
            Send(new[]{release},"release");
            Check(body.Released && host.Exited,"fresh G between field samples did not unload");
        }

        void CheckDeliveryTransitions(Key gas,Key brake,Key use,Key release)
        {
            // Keep each frame beyond the normal send interval. Sample one
            // millisecond before each gate, then hold past it without an edge.
            var host=mappedDriver;
            var cargo=new PrototypeCarcass { Secured=true };
            host.winch._cargo.Add(cargo);
            var revision=host.winch.OperationRevision;
            var bay=MappedDriver.PrototypeDeliveryBay.Current;
            void At(float time,Keyboard keys,params string[] expected)
            {
                Time.deltaTime=time-Time.time;
                Time.unscaledTime=time;
                NetworkTime.time=time;
                Frame(keys,null,expected);
                host.Tick();
                truckId=host.truckId;
            }
            void Idle() => At(Time.time+.06f,new Keyboard(),"input");
            void Early(Key key,string command)
            {
                var ready=host.ReadyAt;
                Idle();
                At(ready-.001f,new Keyboard(key),"input",command);
                var held=new Keyboard { allKeys=new[]{new Button(key,true,false)} };
                At(ready+.06f,held,"input");
                Check(host.ReadyAt==ready,"early or held edge extended cooldown");
                Idle();
            }
            At(Time.time+.06f,new Keyboard(brake,use),"input","action0");
            Check(host.Exited && host.ReadyAt==Time.time+.12f,"first exit");
            Early(release,"release");
            Check(!cargo.Released && host.winch.OperationRevision==revision,"premature unload");
            At(Time.time+.06f,new Keyboard(release),"input","release");
            Check(cargo.Released && !cargo.Secured && host.winch._cargo.Count==0 &&
                  host.winch.OperationRevision==revision+1 && host.ReadyAt==Time.time+.12f,"fresh unload");

            host.scriptedHit.parent=host.truck;
            Early(use,"action0");
            Check(host.Exited,"early re-entry");
            At(Time.time+.06f,new Keyboard(use),"input","action0");
            Check(host.Entered,"re-entry should disable controller and brake");
            At(Time.time+.06f,new Keyboard(gas),"forward");
            Check(host.truck.Matches(true,1,false),"missing clearance throttle");
            At(Time.time+.06f,new Keyboard(brake),"neutral");
            Check(host.truck.Matches(true,0,true),"missing clearance brake");
            var exit=new Keyboard { allKeys=new[]{new Button(brake,true,false),new Button(use,true,true)} };
            At(Time.time+.06f,exit,"input","action0");
            Check(host.Exited && host.ReadyAt==Time.time+.12f,"second exit");

            host.scriptedHit.parent=bay;
            host.scriptedHit.name="OrbitalButton";
            Early(use,"action0");
            Check(bay.calls==0,"early console action");
            At(Time.time+.06f,new Keyboard(use),"input","action0");
            var hold=new Keyboard { allKeys=new[]{new Button(use,true,false)} };
            At(host.ReadyAt+.01f,hold,"input");
            Idle();
            Check(bay.calls==1 && host.Exited && host.winch.OperationRevision==revision+1,
                  "console dispatch count, driver state or repeat unload");
        }

        void CheckMappedDrive(string mode)
        {
            bool simultaneous=mode.EndsWith("simultaneous");
            Time.deltaTime=.02f;
            DevelopmentCheatsEnabled=true;
            mappedDriver=new MappedDriver();
            truckId=mappedDriver.truckId;
            if (mode is "steering" or "backlog")
            {
                CheckSteeringPackets(mode=="backlog");
                return;
            }
            void Step(Keyboard kb,params string[] expected)
            {
                Time.unscaledTime+=Time.deltaTime;
                Frame(kb,null,expected);
                mappedDriver.Tick();
                truckId=mappedDriver.truckId;
            }
            Keyboard Held(params Key[] keys)
            {
                var kb=new Keyboard(keys);
                for (int i=0;i<keys.Length;i++) kb.allKeys[i]=new Button(keys[i],true,false);
                return kb;
            }
            if (mode.StartsWith("remap-"))
            {
                Check(FieldKeys.Assign(FieldAction.Forward,Key.I) &&
                      FieldKeys.Assign(FieldAction.Brake,Key.K) &&
                      FieldKeys.Assign(FieldAction.Use,Key.L),"remap failed");
                Check(FieldKeys.Assign(FieldAction.Release,Key.U),"release remap failed");
                Step(new Keyboard(Key.W,Key.Space,Key.E,Key.G),"input");
                Check(mappedDriver.truck.Matches(true,0,false),"old keys still active");
                Step(new Keyboard());
                Step(new Keyboard());
            }
            var gas=FieldKeys.For(FieldAction.Forward);
            var brake=FieldKeys.For(FieldAction.Brake);
            var use=FieldKeys.For(FieldAction.Use);
            if (mode.EndsWith("delivery"))
            {
                CheckDeliveryTransitions(gas,brake,use,FieldKeys.For(FieldAction.Release));
                return;
            }
            Step(new Keyboard(gas),"forward");
            Step(Held(gas));
            Step(Held(gas));
            Step(Held(gas),"forward");
            Check(mappedDriver.truck.Matches(true,1,false),"straight throttle");
            if (simultaneous)
            {
                // Use forces an early packet. LeaveTruck can park the truck
                // before another fixed driver tick ever applies the pedal.
                Step(new Keyboard(brake,use),"input","action0");
            }
            else
            {
                Step(new Keyboard(brake));
                Check(mappedDriver.truck.Matches(true,1,false),"brake bypassed ordinary packet cadence");
                Step(Held(brake));
                Step(Held(brake),"neutral");
                Check(mappedDriver.truck.Matches(true,0,true),"brake never reached driven truck");
                var exit=Held(brake,use);
                exit.allKeys[1]=new Button(use,true,true);
                Step(exit,"input","action0");
            }
            Check(mappedDriver.Exited,"voluntary exit did not park and restore controller");
            Step(Held(brake,use));
            Step(Held(brake,use),"input");
            Step(new Keyboard());
            Check(mappedDriver.Exited,"held keys retriggered action or jump");
        }
    }
}
