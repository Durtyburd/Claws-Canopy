// Synchronous command delivery. One simulated fixed input dispatch after each
// Update. No Rigidbody integration, network scheduling or exit geometry here.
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
        bool _isDriven, _headlights, _reverse, _brake;
        float _throttle, _wheel, _steer, _lastInputTime;
        internal bool Matches(bool driven, float throttle, bool brake) =>
            _isDriven==driven && _throttle==throttle && _steer==0 && _brake==brake && !_reverse;
        internal MappedTruck ExitPoint => this;
        internal Vector3 position => new(1,0,0);
        internal bool TryDriverExit(out Vector3 exit) { exit=position; return true; }
    }

    partial class MappedDriver
    {
        internal record struct Vector3(float x,float y,float z);
        internal readonly MappedTruck truck=new();
        MappedTruck _truck, _winch;
        internal int truckId=1;
        int winchId;
        float _actionTime, _lastInput, _serverYaw, _serverPitch, viewPitch;
        bool _holdingScreen, _brake, _reel, _sprint, low;
        Vector2 _move;
        bool IsAlive => true;
        bool IsSpectator => false;
        bool CanStand() => true;
        bool TryCrewUse() => false;
        void CancelDragging(string reason) {}
        void ReceiveDragInput(bool drag) { if (drag) throw new Exception("unexpected drag"); }
        MappedTruck NearestWinch(float range) => throw new Exception("unexpected reel");
        object connectionToClient => null;
        void TargetExitBlocked(object owner,int id) => throw new Exception("unexpected denial");
        MappedDriver _controller => this;
        MappedDriver transform => this;
        Vector3 position;
        bool enabled;
        internal bool Exited => enabled && _truck==null && truckId==0 && position==truck.position &&
            _move==Vector2.zero && truck.Matches(false,0,true);

        internal MappedDriver()
        {
            _revivalGeneration=0;
            _truck=truck;
            truck.SetDriven(true);
        }
        internal void Packet(Vector2 move,float yaw,float pitch,bool sprint,bool crouch,bool reel,
                             bool drag,bool brake,bool interact,uint generation) =>
            CmdFieldInput(move,yaw,pitch,sprint,crouch,reel,drag,brake,interact,generation);

        internal void Action(int action)
        {
            if (action!=0 || !_holdingScreen || !_brake || _move!=Vector2.zero || _lastInput!=Time.time)
                throw new Exception("missing same-frame stopped input before Use");
            CmdAction(action);
        }
    }

    partial class PrototypePlayer
    {
        MappedDriver mappedDriver;
        void CheckMappedDrive(string mode)
        {
            bool simultaneous=mode.EndsWith("simultaneous");
            Time.deltaTime=.02f;
            DevelopmentCheatsEnabled=true;
            mappedDriver=new MappedDriver();
            truckId=mappedDriver.truckId;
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
                Step(new Keyboard(Key.W,Key.Space,Key.E),"input");
                Check(mappedDriver.truck.Matches(true,0,false),"old keys still active");
                Step(new Keyboard());
                Step(new Keyboard());
            }
            var gas=FieldKeys.For(FieldAction.Forward);
            var brake=FieldKeys.For(FieldAction.Brake);
            var use=FieldKeys.For(FieldAction.Use);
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
