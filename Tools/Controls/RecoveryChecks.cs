// Offline recovery scenarios. test_controls.py extracts the command gates, drag input,
// reel routing and cargo selection. Assume a stationary clear truck with room for cargo.
// No raycasts, network delivery, physics, collision restoration or claim ownership tests.
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ClawCanopy.Prototype
{
    class PrototypeCarcass
    {
        public static implicit operator bool(PrototypeCarcass body) => body!=null;
        public uint netId => 55;
        public bool IsClaimedBy(uint owner) => owner==1 && !Released;
        public bool IsSecured => Secured;
        public bool IsDelivered => false;
        public bool Secured, Released;
        public void SetSecured(bool value) => Secured = value;
        public void ReleaseClaim() => Released = true;
    }

    partial class TestWinch
    {
        public static implicit operator bool(TestWinch winch) => winch!=null;
        public uint netId => 1;
        uint ClaimId => netId;
        public PrototypeCarcass Target => _target;
        int _securedCount => _cargo.Count;
        ulong _operationRevision=1;
        public TestWinch transform => this;
        public float position = 2;
        public PrototypeCarcass _target;
        public readonly List<PrototypeCarcass> _cargo = new();
        public float _lastReelRequest = -1;
        bool CanSimulate => true;
        bool _reeling;
        public uint _targetNetId;
        public void SetHook(PrototypeCarcass target)
        {
            _target=target;
            _targetNetId=target.netId;
            AdvanceRevision();
        }
        public string _status;
        void PruneCargo() {}
        bool HasCargoRoom(PrototypeCarcass body) => true;
    }

    partial class RecoveryHost : JumpState
    {
        public readonly TestWinch nearby = new();
        public bool _dragHeld, _reel, _dragSuppressedUntilRelease;
        bool _gripLatched => false; // These scenarios exercise the legacy hold only.
        public object _draggedCarcass;
        public uint winchId;
        public int Drops;
        TestWinch _winch;
        float _actionTime;
        bool isServer => true;
        bool IsAlive => true;
        bool Seated => false;
        bool IsDragging => _draggedCarcass != null;
        RecoveryHost transform => this;
        float position => 0;
        static class Vector3 { public static float Distance(float a,float b) => Math.Abs(a-b); }
        TestWinch NearestWinch(float range) => nearby.position < range ? nearby : null;
        TestWinch NearestHudWinch() => nearby;
        public void Request(bool secure) => RequestWinchAction(secure);
        void StandUp() => throw new Exception("Unexpected stand");
        void StopDragging(string status)
        {
            if (IsDragging) Drops++;
            _draggedCarcass = null;
        }
        public void Deliver(int action) => CmdAction(action);
    }

    partial class PrototypePlayer
    {
        RecoveryHost recovery;
        void RequestWinchAction(bool secure)
        {
            events.Add(secure ? "secure" : "release");
            recovery?.Request(secure);
            mappedDriver?.Request(secure);
        }

        // Each frame is 10 ms apart, well inside the 50 ms periodic send window.
        // Record the packet order and simulated claim release, not a successful raycast.
        void CheckFastRelease(string mode)
        {
            Time.deltaTime = .01f;
            var drag = Key.V;
            var reel = Key.R;
            var use = Key.E;
            if (mode == "remapped")
            {
                drag = Key.X;
                reel = Key.Z;
                use = Key.Q;
                Check(FieldKeys.Assign(FieldAction.Drag,drag) && FieldKeys.Assign(FieldAction.Reel,reel)
                    && FieldKeys.Assign(FieldAction.Use,use),"remap failed");
            }
            bool hadDrag = mode != "reel-use";
            bool hadReel = mode != "drag-use" && mode != "release-g";
            var start = hadDrag && hadReel ? new Keyboard(drag,reel) : new Keyboard(hadDrag ? drag : reel);
            Frame(start,null,"input");
            Check(recovery._dragHeld == hadDrag && recovery._reel == hadReel,"wrong initial sample");
            if (hadDrag) recovery._draggedCarcass = new object();

            var idle = new Keyboard();
            var interact = new Keyboard(use);
            switch (mode)
            {
                case "field":
                case "debug":
                    DevelopmentCheatsEnabled = mode=="debug";
                    Frame(new Keyboard(drag,reel,use,DevelopmentCheatsEnabled ? Key.F5 : Key.Escape),
                          null,"neutral");
                    break;
                case "still-held":
                    Frame(new Keyboard(drag,reel,use),null,"input","action0");
                    Check(recovery._dragHeld && recovery._reel && recovery.Drops==0,"Use forced a drop");
                    return;
                case "release-first":
                    Frame(idle,null,"input");
                    Check(Math.Abs(_sendTimer-.04f)<.00001f,"release postponed regular send");
                    Frame(interact,null,"input","action0");
                    break;
                case "keep-reel":
                case "keep-drag":
                    bool keepDrag = mode=="keep-drag";
                    Frame(new Keyboard(keepDrag ? drag : reel,use),null,"input","action0");
                    Check(recovery._dragHeld == keepDrag && recovery._reel != keepDrag,"lost other hold");
                    Frame(idle,null,"input");
                    break;
                case "release-g":
                    var cargo = new PrototypeCarcass { Secured=true };
                    recovery.nearby._cargo.Add(cargo);
                    Frame(new Keyboard(Key.G),null,"input","release");
                    Check(cargo.Released && recovery._dragSuppressedUntilRelease,"G routing changed");
                    break;
                default:
                    if (mode=="due") _sendTimer=0;
                    Frame(interact,null,"input","action0");
                    break;
            }
            Check(!recovery._dragHeld && !recovery._reel && recovery.Drops==(hadDrag ? 1 : 0),
                  "release did not clear exactly the active holds");
            Frame(idle,null);
        }

        void CheckRecovery(string mode)
        {
            if (mode == "drag-range")
            {
                new DragHost().CheckRange();
                return;
            }
            recovery = new RecoveryHost();
            if (mode.StartsWith("fast-"))
            {
                CheckFastRelease(mode.Substring(5));
                return;
            }
            var host = recovery;
            var winch = host.nearby;
            var body = new PrototypeCarcass();
            var cargo = new PrototypeCarcass { Secured=true };
            winch._cargo.Add(cargo);
            var idle = new Keyboard();
            Keyboard Hold(params Key[] keys) => new Keyboard {
                allKeys = keys.Select(k => new Button(k,true,false)).ToArray()
            };

            // Leave the production send timer running. Steps are 60 ms apart, except
            // when checking the winch timeout after refreshes stop.
            void Step(Keyboard keys, params string[] expected)
            {
                Time.unscaledTime += Time.deltaTime;
                Frame(keys,null,expected);
                host.Tick(true);
            }

            switch (mode)
            {
                case "exit-held":
                    truckId=1;
                    host._truck=new JumpTruck();
                    Step(new Keyboard(Key.E,Key.G,Key.W),"forward","action0","release");
                    Check(!cargo.Released,"same-frame exit and Release unloaded");
                    // Model receipt of the successful exit. The separate
                    // disconnect harness exercises LeaveTruck and its refusal.
                    truckId=0;
                    host._truck=null;
                    for (int i=0;i<5;i++) Step(Hold(Key.W,Key.E,Key.G),"forward");
                    Check(!cargo.Released,"held Release replayed after exit");
                    Step(idle,"input");
                    Step(new Keyboard(Key.G),"input","release");
                    Check(cargo.Released,"fresh Release after exit ignored");
                    break;
                case "release-repeat":
                    body.Secured=true;
                    winch._cargo.Add(body);
                    Step(new Keyboard(Key.G),"input","release");
                    Check(body.Released && !cargo.Released,"first Release must unload newest only");
                    for (int i=0;i<5;i++) Step(Hold(Key.G),"input");
                    Check(!cargo.Released,"held Release unloaded twice");
                    Step(idle,"input");
                    Step(new Keyboard(Key.G),"input","release");
                    Check(cargo.Released,"fresh Release failed to unload older cargo");
                    break;
                case "remap":
                    Check(FieldKeys.Assign(FieldAction.Drag,Key.R) &&
                          FieldKeys.Assign(FieldAction.Release,Key.T),"recovery swaps");
                    Step(new Keyboard(Key.R),"input");
                    Check(host._dragHeld && !host._reel,"R should request drag only");
                    Step(Hold(Key.R),"input");
                    Check(host._dragHeld,"held drag dropped");
                    Step(new Keyboard(Key.V),"input");
                    Check(!host._dragHeld && host._reel && winch.Requested,"V should reel only");
                    float before = winch._lastReelRequest;
                    Step(Hold(Key.V),"input");
                    Check(winch._lastReelRequest > before,"held reel did not refresh");
                    winch.SetHook(body);
                    Step(new Keyboard(Key.G),"input","secure");
                    Check(body.Secured && winch._target == null,"G should secure after swap");
                    Step(idle,"input");
                    Step(idle,"input");
                    Step(new Keyboard(Key.T),"input","release");
                    Check(body.Released && !body.Secured && winch._cargo.Single()==cargo,"T should unload newest");
                    break;
                case "hook":
                case "unload":
                case "no-winch":
                    // Characterize the shared G press, without assigning either action priority.
                    if (mode == "hook") winch.SetHook(body);
                    if (mode == "no-winch") winch.position = 6;
                    host._draggedCarcass = new object();
                    Step(new Keyboard(Key.V,Key.G),"input","release");
                    Check(host.Drops == 1 && !host._dragHeld && host._dragSuppressedUntilRelease,
                          "G did not cancel the active drag");
                    Check(body.Released == (mode=="hook") && winch._target == null &&
                          cargo.Released == (mode=="unload"),"wrong G target for " + mode);
                    Step(Hold(Key.V,Key.G),"input");
                    Check(!host._dragHeld,"held drag restarted after cancel");
                    Step(idle,"input");
                    Step(new Keyboard(Key.V),"input");
                    Check(host._dragHeld,"fresh drag did not re-arm");
                    break;
                case "release-edge":
                    host._draggedCarcass = new object();
                    Step(new Keyboard(Key.V),"input");
                    Step(new Keyboard(Key.G),"input","release");
                    Check(host.Drops==1 && host._dragSuppressedUntilRelease && cargo.Released,
                          "V up and G down must drop once and reach winch");
                    break;
                case "secure-release":
                    winch.SetHook(body);
                    Step(new Keyboard(Key.T,Key.G),"input","secure","release");
                    Check(body.Secured && !body.Released && !host._dragSuppressedUntilRelease,
                          "second action should encounter the shared cooldown");
                    Step(Hold(Key.T,Key.G),"input");
                    Step(Hold(Key.T,Key.G),"input");
                    Step(Hold(Key.T,Key.G),"input");
                    Check(winch._cargo.Count == 2,"held buttons repeated");
                    break;
                case "drag-reel":
                    host._draggedCarcass = new object();
                    Step(new Keyboard(Key.V,Key.R),"input");
                    Check(host._dragHeld && host._reel && !winch.Requested,"active drag allowed reeling");
                    Step(Hold(Key.R),"input");
                    Check(host.Drops == 1 && winch.Requested,"reel did not resume after drop");
                    break;
                case "driver":
                    truckId = 1;
                    host._truck = new JumpTruck();
                    Step(new Keyboard(Key.R,Key.G),"input","release");
                    Check(host._reel && !winch.Requested && cargo.Released,"driver routing");
                    break;
                case "field-menu":
                case "debug-menu":
                    DevelopmentCheatsEnabled = mode=="debug-menu";
                    Key toggle = DevelopmentCheatsEnabled ? Key.F5 : Key.Escape;
                    winch.SetHook(body);
                    Step(new Keyboard(Key.R),"input");
                    float last = winch._lastReelRequest;
                    Check(winch.Requested,"no initial reel request");
                    Step(new Keyboard(Key.V,Key.R),"input");
                    last = winch._lastReelRequest;
                    Check(host._dragHeld && host._reel,"missing pre-menu holds");
                    // Assume the drag acquired a separate body between input ticks.
                    host._draggedCarcass = new object();
                    _sendTimer = 1;
                    var menu = new Keyboard(toggle,Key.V,Key.R,Key.T,Key.G);
                    Step(menu,"neutral");
                    Check(host.Drops==1 && !host._reel && !host._dragHeld && winch.Requested,
                          "opening should release drag and stop refreshing reel");
                    Step(new Keyboard(Key.V,Key.R,Key.T,Key.G),"neutral");
                    Check(winch._lastReelRequest==last && winch._target==body && !cargo.Released,
                          "menu leaked recovery");
                    Time.unscaledTime = last+.49f;
                    Check(winch.Requested,"reel timed out early");
                    Time.unscaledTime = last+.51f;
                    Check(!winch.Requested,"winch refresh did not expire");
                    Step(menu);
                    Check(!host._reel && !host._dragHeld && winch._target==body && !cargo.Released,
                          "closing leaked recovery");
                    Step(Hold(Key.V,Key.R,Key.T,Key.G),"input");
                    Check(host._dragHeld && host._reel && winch.Requested && winch._target==body && !cargo.Released,
                          "holds should resume without replaying press actions");
                    break;
                default: throw new ArgumentException(mode);
            }
        }
    }
}
