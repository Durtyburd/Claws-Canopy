// Geometry probes for the existing single exit. Collision answers are scripted,
// not predictions of PhysX overlap or CharacterController depenetration.
using System;
using UnityEngine;

namespace UnityEngine
{
    class Collider : Handle
    {
        public bool enabled=true,isTrigger=false;
        public Collider gameObject => this;
        public bool activeInHierarchy => true;
        public Handle attachedRigidbody;
        public Collider bounds => this;
        public Vector3 min;
    }
    class CharacterController : Collider {}
    record struct RaycastHit(Vector3 point,Vector3 normal,Collider collider)
    {
        public Handle rigidbody => collider.attachedRigidbody;
    }
}

namespace ClawCanopy.Prototype
{
    partial class PrototypeTruck
    {
        class Body : Handle
        {
            public Vector3 position,linearVelocity,angularVelocity;
            public Quaternion rotation;
            public bool isKinematic,awake;
            public void WakeUp() => awake=true;
        }
        readonly Body _body=new();
        Transform exitPoint => ExitPoint;
        const int groundLayers=-1;
        readonly Collider[] _chassis={new(),new()};
        public PrototypeTruck() => Support(0,0);
        public void Support(float box,float wheel)
        {
            _chassis[0].min=Vector3.up*box;
            _chassis[1].min=Vector3.up*wheel;
            foreach (var col in _chassis) col.attachedRigidbody=_body;
        }
        public void RemoveHull() { foreach (var col in _chassis) col.enabled=false; }
        public void DisableTruck()
        {
            _health=_charge=0;
            _body.position=new(25,-2,70);
            _body.linearVelocity=_body.angularVelocity=Vector3.up;
        }
        public bool Reset => Parked && _body.awake && !_body.isKinematic &&
            _body.position==new Vector3(0,.3f,0) && _body.linearVelocity==default &&
            _body.angularVelocity==default && _health==maxHealth && _charge==batteryCapacity &&
            float.IsNegativeInfinity(_lastInputTime);
    }

    partial class PrototypePlayer
    {
        bool isServer => true;
        float _actionTime;
        // Record the server call boundary only. No Mirror delivery or HUD timing.
        object connectionToClient=new();
        int blockedNotices;
        void TargetExitBlocked(object owner,uint id)
        {
            Require(owner!=null && owner==connectionToClient && _truck && id==_truck.netId && id==truckId,
                    "blocked exit addressed to wrong driver or truck");
            blockedNotices++;
        }
        void CheckRecovery(string mode,PrototypeTruck truck)
        {
            _controller.enabled=false;
            Vector3 expected=default;
            void Pose(float roll,float rootY,float z=25,float yaw=0)
            {
                float a=roll*MathF.PI/180;
                var v=Anchor;
                truck.transform.position=new(25,rootY,z);
                truck.transform.roll=a;
                truck.transform.yaw=yaw;
                truck.transform.forward=new(MathF.Sin(yaw),0,MathF.Cos(yaw));
                truck.ExitPoint.position=truck.transform.position+Quaternion.LookRotation(truck.transform.forward)*
                    new Vector3(v.x*MathF.Cos(a)-v.y*MathF.Sin(a),
                                v.x*MathF.Sin(a)+v.y*MathF.Cos(a),v.z);
                Physics.floorY=z==69 ? -2.75f : 0;
                truck.Support(rootY-(roll==0 ? -1 : roll==180 ? 2.2f : 1.3f),
                              rootY-(roll==0 ? 0 : roll==180 ? 1 : 1.51f));
                expected=new(25+v.x*MathF.Cos(yaw)+v.z*MathF.Sin(yaw),Physics.floorY+.1f,
                             z+v.z*MathF.Cos(yaw)-v.x*MathF.Sin(yaw));
            }
            void Blocked(bool obstacle=true)
            {
                Physics.blocked=obstacle;
                int prior=blockedNotices;
                ExitPress();
                Require(blockedNotices==prior+(connectionToClient==null ? 0 : 1),
                        "expected one blocked exit notice per accepted connected press");
                Require(_truck==truck && truckId==truck.netId && !truck.Parked &&
                        !_controller.enabled && _move==new Vector2(1,-1),"lost control on blocked exit");
            }
            void Exited()
            {
                Require(blockedNotices==(mode=="retry" ? 1 : mode=="blocked-retry" ? 2 : 0),
                        "successful exit changed notice count");
                Require(_truck==null && truckId==0 && truck.Parked && _controller.enabled &&
                        (transform.position-expected).sqrMagnitude<.00001f,"exit state or landing");
                View(false,63);
            }
            if (mode.StartsWith("rim-"))
            {
                Pose(0,0,25,.63f);
                Physics.profile=mode;
                if (mode=="rim-reach") { Physics.floorY=-1.25f; expected+=Vector3.down*1.25f; }
                if (mode is "rim-deck" or "rim-slope" or "rim-reach" or "rim-tolerance")
                {
                    ExitPress();
                    Exited();
                    Require(Physics.rimMask==15,"missing world rim");
                }
                else
                {
                    Blocked(mode=="rim-blocked");
                    Require(Physics.checks==1 && (Physics.rimMask==0)==(mode=="rim-blocked"),
                        "clearance must precede rim rejection");
                }
                return;
            }
            switch (mode)
            {
                case "side-solid":
                case "side-mesh":
                case "other-side":
                case "yaw":
                    Pose(mode=="other-side" ? -90 : 90,1.51f,25,mode=="yaw" ? MathF.PI/2 : 0);
                    Physics.solid=mode=="side-solid";
                    ExitPress();
                    Exited();
                    Require(Physics.bottom>0 && Physics.checks==1,"no supported clearance query");
                    break;
                case "roof":
                    Pose(180,2.2f);
                    ExitPress();
                    Exited();
                    break;
                case "ledge":
                case "ceiling":
                case "rolled-blocked":
                case "steep":
                case "dynamic":
                case "controller":
                case "vertical":
                case "no-hull":
                    Pose(90,1.51f);
                    if (mode=="ledge") Physics.supported=false;
                    if (mode=="ceiling") Physics.ceiling=1.75f;
                    if (mode=="steep") Physics.normalY=.65f;
                    if (mode=="dynamic") Physics.surface.attachedRigidbody=new Handle();
                    if (mode=="controller") Physics.surface=new CharacterController();
                    if (mode=="vertical") truck.transform.forward=Vector3.up;
                    if (mode=="no-hull") truck.RemoveHull();
                    Blocked(mode=="rolled-blocked");
                    Require(Physics.checks==(mode is "ceiling" or "rolled-blocked" ? 1 : 0),
                            "incorrect clearance stage");
                    break;
                case "bank-over-bed":
                    // 11:43:38Z settled bank-across. The original ray started
                    // below the bank and could place the driver on the riverbed.
                    Pose(0,-2.405334f,69);
                    Physics.upperY=-.628f;
                    Blocked(false);
                    Require(Physics.checks==0,"high bank reached clearance stage");
                    break;
                case "upper-limit":
                case "lower-limit":
                case "below-limit":
                case "above-limit":
                    Pose(0,0);
                    Physics.floorY=mode switch {
                        "upper-limit"=>1.25f, "lower-limit"=>-1.25f,
                        "below-limit"=>-1.251f, _=>1.251f };
                    if (mode is "below-limit" or "above-limit") { Blocked(false); break; }
                    expected+=Vector3.up*Physics.floorY;
                    ExitPress();
                    Exited();
                    break;
                case "river":
                case "river-blocked":
                    Pose(0,-2.75f,69); // Forest river bed, exit at z=70.
                    Require(truck.CanDrive,"water affected drive eligibility");
                    if (mode=="river-blocked") { Blocked(); break; }
                    ExitPress();
                    Exited();
                    FallCheck();
                    Require(IsAlive && RiverNightView.Submerged(transform.position+Vector3.up*1.65f)>0,
                            "submerged living exit");
                    break;
                case "owner-missing":
                    connectionToClient=null;
                    Blocked();
                    break;
                case "blocked-retry":
                    Pose(0,0);
                    Blocked();
                    float ready=_actionTime;
                    Require(MathF.Abs(ready-Time.time-.12f)<.00001f,"blocked exit cooldown duration");
                    Time.time=ready-.001f;
                    ExitPress();
                    Require(blockedNotices==1 && Physics.checks==1 && _actionTime==ready,
                            "early blocked retry notified or extended cooldown");
                    Time.time=ready;
                    Blocked();
                    Require(Physics.checks==2,"eligible blocked retry skipped placement");
                    Physics.blocked=false;
                    Time.time=_actionTime;
                    ExitPress();
                    Exited();
                    break;
                case "retry":
                    Pose(0,0);
                    Blocked();
                    Physics.blocked=false;
                    Time.time+=.10f;
                    ExitPress();
                    Require(_truck==truck && Physics.checks==1,"retry ignored cooldown");
                    Time.time+=.03f;
                    ExitPress();
                    Exited();
                    Require(Physics.checks==2 && Motion().z<0,"held reverse lost at exit");
                    Time.time+=.2f;
                    Require(Motion()==default,"stale driver input continued walking");
                    break;
                case "clearance":
                    Pose(0,0);
                    ExitPress();
                    Exited();
                    Require(MathF.Abs(Physics.bottom-transform.position.y)<.001f &&
                            MathF.Abs(Physics.top-transform.position.y-Height)<.001f &&
                            Physics.radius==Radius,"standing clearance");
                    break;
                case "void-base":
                case "void-field":
                    transform.position=new(mode=="void-base" ? 0 : 25,-16,0);
                    Physics.blocked=true;
                    FallCheck();
                    Require(blockedNotices==0,"fall cleanup notified driver");
                    Require(mode=="void-base" ? IsAlive && _truck==truck :
                            !IsAlive && _truck==null && truck.Parked,"base footprint fall policy");
                    break;
                case "blocked-death":
                    Blocked();
                    health=0;
                    LeaveTruck();
                    Require(Physics.checks==1 && truck.Parked && truckId==0 && blockedNotices==1,
                            "death retained driver or repeated blocked notice");
                    break;
                case "settle":
                    truck.DisableTruck();
                    Blocked();
                    Require(!truck.CanDrive,"immobilized truck can drive");
                    Settle(truck);
                    Require(_truck==null && truckId==0 && truck.Reset,"settlement retained driver or damage");
                    break;
                default: throw new Exception(mode);
            }
        }
    }
}
