// Run real Update, HandleBodyUse and CmdBodyUse with immediate host delivery.
// The ray target, close winch, attach outcome and character contact are scripted.
// No Unity target detection, rope physics, proxy interpolation or latency runs.
using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ClawCanopy.Prototype
{
    partial class DragHost
    {
        bool DevelopmentCheatsEnabled => false;
        bool debugInvulnerable => false;
        float health=100;
        Vector3 _impact;
        public void SurviveHit()
        {
            var impulse=new Vector3(0,3,8);
            ReceiveImpact(18,impulse);
            if (health!=82 || _impact!=impulse) throw new Exception("missing surviving hit");
        }
        internal class PrototypeHuntTarget { public bool IsDead => true; }
        bool IsDragging => _draggedCarcass != null;
        PrototypeCarcass DraggedCarcass => _draggedCarcass;
        DragHost _camera => this;
        // Crew overlap runs in CrewPriorityChecks with the real preview and roster.
        DragHost AimedCrewBody() => null;
        public static implicit operator bool(DragHost host) => host != null;
        float _yaw, _pitch;
        uint winchId;
        class Hook
        {
            public static implicit operator bool(Hook hook) => hook != null;
            public uint netId => 71;
            public PrototypeCarcass Target;
            public int calls;
            public bool reject;
            public bool TryAttach(PrototypeCarcass body, DragHost host, uint handClaim=0)
            {
                calls++;
                if (reject || Target || !(handClaim==0 ? body.TryClaim(netId) :
                                         body.TryTransferClaim(handClaim,netId))) return false;
                Target = body;
                return true;
            }
        }
        readonly Hook nearby = new();
        Hook _winch;
        Hook NearestWinch(float range) => nearby;
        public uint Pending { get => _pendingBody; set => _pendingBody = value; }
        public bool Use(bool pressed, bool held, float yaw, float pitch)
        {
            _yaw = yaw;
            _pitch = pitch;
            return HandleBodyUse(pressed,held);
        }
        public void DeliverLateBodyUse(bool hook) => CmdBodyUse(aim.target.netId,hook,false,0,0);
        public void ChangeTarget()
        {
            changed = true;
            other.target.netId = 43;
            other.target.worldCenterOfMass = aim.target.worldCenterOfMass;
        }
        public void LookAway() => miss = true;
        public void RejectHook() => nearby.reject = true;
        public void SetOffset(float height, float distance) =>
            aim.target.worldCenterOfMass = new Vector3(height,distance);
        public bool Latched => _gripLatched && !_dragHeld && _draggedCarcass == aim.target &&
                               aim.target.IsClaimedBy(DragClaimId) && _draggedCarcassNetId == aim.target.netId;
        public bool Clear => GripReleased && !other.target.IsAttached && !_gripLatched;
        public int HookCalls => nearby.calls;
        public int HandClaims => aim.target.claims;
        public bool Hooked => _winch == nearby && winchId == nearby.netId && nearby.Target == aim.target &&
                              aim.target.IsClaimedBy(winchId) && !IsDragging && !_gripLatched;

        // Inject unordered physics results only. InteractionRay chooses the winning
        // collider, including whether a different player's capsule blocks the ray.
        public void SetRay(string scene)
        {
            var self = new Collider { owner = this };
            var crew = new Collider { owner = new DragHost() };
            var wall = new Collider();
            var near = new RaycastHit(self,.02f);
            var body = new RaycastHit(aim,2f);
            var front = scene == "crew" ? crew : wall;
            scripted = scene switch
            {
                "self" => new[]{new RaycastHit(wall,3),near,body},
                "crew" => new[]{new RaycastHit(crew,1),near,body},
                "blocker" => new[]{body,near,new RaycastHit(wall,1)},
                _ => throw new ArgumentException(scene)
            };
            bool found = InteractionRay(position,Vector3.forward,out var hit,4,~0,QueryTriggerInteraction.Ignore);
            if (!found || hit.collider != (scene == "self" ? aim : front))
                throw new Exception("wrong nearest non-self collider: " + scene);
        }

        public void CheckRayLimits()
        {
            bool Found() => InteractionRay(position,Vector3.forward,out _,4,~0,QueryTriggerInteraction.Ignore);
            SetRay("self");
            scripted = new[]{new RaycastHit(new Collider { owner = this },.02f)};
            if (Found()) throw new Exception("self-only ray reused stale target");
            scripted = new RaycastHit[_dragPathHits.Length];
            Array.Fill(scripted,new RaycastHit(aim,2));
            if (Found()) throw new Exception("saturated buffer selected an uncertain target");
        }
    }

    partial class PrototypePlayer
    {
        SeatServer bodyUse;
        // One local Update stream. Bridge the separate mock receivers only once
        // the gesture succeeds. Assume a ready cable and a clear chassis ray.
        void HookToCab(Key use,bool overlap)
        {
            var host=mappedDriver=new MappedDriver(onFoot:true);
            if (overlap) Check(FieldKeys.Assign(FieldAction.Reel,Key.Z),"reel remap");
            var reel=FieldKeys.For(FieldAction.Reel);
            var secure=FieldKeys.For(FieldAction.Secure);
            var previous=new Keyboard();
            Time.unscaledTime=0;
            void At(float t,Key[] keys,params string[] events)
            {
                var kb=new Keyboard(keys);
                for (int i=0;i<keys.Length;i++)
                    kb.allKeys[i]=new Button(keys[i],true,!previous[keys[i]].isPressed);
                previous=kb;
                Time.deltaTime=t-Time.time;
                Time.unscaledTime=t;
                Frame(kb,null,events);
                host.Tick();
            }
            var empty=Array.Empty<Key>();
            var e=new[]{use};
            At(.01f,e,"input");
            Check(bodyUse.Pending!=0,"missing pin");
            var pull=overlap ? new[]{use,reel} : new[]{reel};
            At(.44f,overlap ? pull : e,"input");
            Check(host.ReelHeld==overlap && bodyUse.HookCalls==0,"pre-hook Reel sample");
            At(.47f,overlap ? pull : e);
            Check(bodyUse.Hooked && bodyUse.Pending==0 && host.ReadyAt==0,"hook consumed action or retained pin");
            var cargo=new PrototypeCarcass();
            host.winch.SetHook(cargo);
            At(.50f,pull,"input");
            Check(host.ReelHeld,"Reel missing");
            At(.51f,overlap ? new[]{use,secure} : new[]{secure},"input","secure");
            Check(!host.ReelHeld && cargo.Secured && host.ReadyAt==Time.time+.12f,"Reel up / Secure");
            bodyUse.LookAway();
            host.scriptedHit.parent=host.truck;
            if (overlap) At(.59f,e,"input");
            else At(.59f,e,"input","action0");
            At(.67f,e,"input");
            Check(!host.Entered && host.truckId==0 && bodyUse.Pending==0,"held or early Use entered cab");
            At(.68f,empty);
            At(.69f,e,"input","action0");
            Check(host.Entered && cargo.Secured && bodyUse.HookCalls==1,"fresh cab Use");
        }

        void CheckBody(string mode)
        {
            jumpGrip = bodyUse = new SeatServer();
            bodyUse.AimAtCargo();
            bool remap = mode.StartsWith("mapped-");
            if (remap) mode = mode.Substring(7);
            Key use = remap ? Key.Q : Key.E;
            if (remap) Check(FieldKeys.Assign(FieldAction.Use,use),"use remap");
            if (mode=="cab") { HookToCab(use,remap); return; }
            var down = new Keyboard(use);
            var hold = new Keyboard { allKeys = new[]{new Button(use,true,false)} };
            var up = new Keyboard();
            void Sample(float time, Keyboard keys, params string[] commands)
            {
                Time.unscaledTime = time;
                _sendTimer = 0;
                Frame(keys,null,commands.Length == 0 ? new[]{"input"} : commands);
                bodyUse.FootStep();
            }
            if (remap) Sample(0,new Keyboard(Key.E));
            if (mode == "crew")
            {
                // Same-frame host, looking directly at an available dinosaur body.
                bodyUse.CarryingCrew = true;
                Sample(.2f,new Keyboard(Key.V));
                Check(bodyUse.Clear,"legacy hold grabbed cargo while carrying crew");
                bodyUse.DeliverLateBodyUse(false);
                bodyUse.DeliverLateBodyUse(true);
                Check(bodyUse.Clear && bodyUse.HookCalls == 0,"stale body command escaped carry gate");
                bodyUse.Deliver("development0");
                Check(!bodyUse.debugFlight && bodyUse.Flights == 0,"flight accepted during carry");
                Sample(.4f,down,"input","action0");
                Check(!bodyUse.CarryingCrew && !bodyUse.Seated,"crew drop did not consume Use");
                Sample(.9f,hold);
                Sample(1f,up);
                Check(bodyUse.Clear && bodyUse.HookCalls == 0,"drop became a dinosaur hold");
                Sample(1.2f,down);
                Sample(1.3f,up);
                Check(bodyUse.Latched,"new grip blocked after crew drop");
                return;
            }
            if (mode.StartsWith("ray-"))
            {
                string scene = mode.Substring(4);
                if (scene == "limits") { bodyUse.CheckRayLimits(); return; }
                bool late = scene.StartsWith("late-");
                if (late) scene = scene.Substring(5);
                bodyUse.SetRay(late || scene == "legacy" ? "self" : scene);
                if (scene == "legacy")
                {
                    Sample(0,new Keyboard(Key.V));
                    Check(bodyUse.HasGrip && !bodyUse.Latched,"self blocked V acquisition");
                    return;
                }
                if (!late && scene != "self")
                {
                    Sample(0,down,"input","action0");
                    Check(bodyUse.Clear,"blocked press grabbed through " + scene);
                    return;
                }
                Sample(0,down);
                if (late) bodyUse.SetRay(scene);
                Sample(.1f,up);
                Check(late ? bodyUse.Clear : bodyUse.Latched,"tap recheck failed for " + scene);
                return;
            }
            if (mode == "fallback")
            {
                bodyUse.LookAway();
                Sample(0,down,"input","action0");
                return;
            }
            Sample(0,down);
            Check(bodyUse.Clear && bodyUse.HookCalls == 0,"body acted on press");
            if (mode.StartsWith("impact-"))
            {
                uint pin=bodyUse.Pending;
                Sample(.2f,hold);
                bodyUse.SurviveHit();
                // Script the resulting sightline. Impact movement is exercised
                // separately in the complete server FixedUpdate harness.
                if (mode=="impact-miss") bodyUse.LookAway();
                Sample(.3f,hold);
                Check(pin!=0 && bodyUse.Pending==pin && bodyUse.Clear,"surviving hit lost pin");
                if (mode=="impact-cab")
                {
                    // Inject a cab acknowledgement while Use is down.
                    truckId=1;
                    Sample(.35f,hold);
                    Check(bodyUse.Pending==0,"cab acknowledgement retained pin");
                    truckId=0;
                }
                if (mode=="impact-tap") Sample(.35f,up);
                else Sample(.45f,hold);
                Check(bodyUse.Pending==0,"gesture did not clear");
                Sample(.6f,up);
                Check(bodyUse.HookCalls==(mode=="impact-hold"?1:0) &&
                      (mode=="impact-hold"?bodyUse.Hooked:mode=="impact-tap"?bodyUse.Latched:bodyUse.Clear),
                      "unexpected pickup result after hit");
                return;
            }
            switch (mode)
            {
                case "hold":
                    Sample(.449f,hold);
                    Check(bodyUse.Clear && bodyUse.HookCalls == 0,"hook too early");
                    Sample(.45f,hold);
                    Check(bodyUse.Hooked,"threshold did not hook");
                    Sample(.6f,hold);
                    Sample(.7f,up);
                    Check(bodyUse.HookCalls == 1 && bodyUse.Hooked,"hold repeated or unhooked");
                    return;
                case "miss":
                case "switch":
                    if (mode == "miss") bodyUse.LookAway();
                    else bodyUse.ChangeTarget();
                    Sample(.46f,hold);
                    Sample(.5f,up);
                    Check(bodyUse.Clear && bodyUse.HookCalls == 0,"lost aim attached a body");
                    return;
                case "menu":
                    Sample(.1f,new Keyboard(Key.Escape),"neutral");
                    Time.unscaledTime = .6f;
                    Frame(new Keyboard(Key.Escape),null);
                    Sample(.7f,up);
                    Check(bodyUse.Clear && bodyUse.HookCalls == 0,"menu replayed pending use");
                    return;
            }
            Sample(.449f,up);
            Check(bodyUse.Latched && bodyUse.HookCalls == 0,"short tap did not latch");
            switch (mode)
            {
                case "jump":
                    Sample(.55f,new Keyboard(Key.Space),"neutral","action9");
                    Check(bodyUse.Latched && bodyUse._jumping,"takeoff broke latch");
                    bodyUse._controller.isGrounded = false;
                    // 5.45 m horizontally is inside the 5.5 m leash, but the 3D distance exceeds it.
                    bodyUse.SetOffset(-1,5.45f);
                    Sample(.65f,up);
                    Check(bodyUse.Latched,"vertical jump arc broke grip");
                    bodyUse.SetOffset(-1,5.51f);
                    Sample(.75f,up);
                    Check(bodyUse.Clear,"jump disabled horizontal leash");
                    return;
                case "drop":
                    bodyUse.LookAway();
                    Sample(.55f,down);
                    Sample(.65f,up);
                    Check(bodyUse.Clear && bodyUse.HookCalls == 0,"look-away release failed");
                    return;
                case "transfer":
                case "reject":
                case "lost":
                    Sample(.55f,down);
                    if (mode == "reject") bodyUse.RejectHook();
                    if (mode == "lost") bodyUse.LookAway();
                    Sample(1.01f,hold);
                    Sample(1.1f,up);
                    Check(bodyUse.HookCalls == (mode == "lost" ? 0 : 1),"wrong transfer count");
                    Check(mode == "transfer" ? bodyUse.Hooked : bodyUse.Latched,"transfer state " + mode);
                    Check(bodyUse.HandClaims==1,"transfer released and reacquired the original claim");
                    return;
                default: throw new ArgumentException(mode);
            }
        }
    }
}
