// The HUD and both Use routes share a scripted eye pose and hit list. The
// fixture records target selection, not cable, launch or inventory physics.
using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ClawCanopy.Prototype
{
    partial class PrototypePlayer
    {
        CrewFixture.PrototypePlayer priorityActor;
        void CheckPriority(string mode)
        {
            priorityActor=CrewFixture.PrototypePlayer.Setup(mode);
            Seated=mode=="seated";
            dead=mode=="dead";
            var key=new Keyboard(Key.E);
            var held=new Keyboard { allKeys=new[]{new Button(Key.E,true,false)} };
            var idle=new Keyboard();
            Time.unscaledTime=1;
            void Sample(Keyboard keyboard)
            {
                Keyboard.current=keyboard;
                Mouse.current=null;
                events.Clear();
                Update();
            }
            Sample(key);
            bool command=events.Contains("action0");
            bool hold=mode=="hold" || mode=="drop-hold";
            Time.unscaledTime+=hold ? .46f : .08f;
            if (hold) Sample(held);
            Sample(idle);
            priorityActor.Verify(mode,command);
        }
    }
}

namespace ClawCanopy.Prototype.CrewFixture
{
    public sealed partial class PrototypePlayer
    {
        class PrototypeCarcass
        {
            public uint netId=99;
            public PrototypeCarcass Body => this;
            public bool isKinematic;
            public static implicit operator bool(PrototypeCarcass c) => c!=null;
            public T GetComponent<T>() where T:class => new PrototypeHuntTarget() as T;
        }
        class PrototypeHuntTarget { public bool IsDead => true; }
        class PrototypeWinch
        {
            public uint netId=42;
            public PrototypeCarcass Target;
            public static implicit operator bool(PrototypeWinch w) => w!=null;
            public bool TryAttach(PrototypeCarcass body,PrototypePlayer actor,uint handClaim=0)
            {
                if (handClaim!=(actor.IsDragging ? actor.DragClaimId : 0u)) return false;
                Target=body;
                return true;
            }
        }
        class PrototypeTruck
        {
            public bool IsDriven => false;
            public static implicit operator bool(PrototypeTruck truck) => truck!=null;
        }
        class PrototypeDeliveryBay
        {
            public static PrototypeDeliveryBay Current=new();
            public static Vector3 Pod => default;
            public static implicit operator bool(PrototypeDeliveryBay bay) => bay!=null;
            public int launches;
            public string Launch(PrototypeSessionManager run) { launches++; return "launch"; }
        }
        readonly PrototypeSessionManager Session=new();
        readonly PrototypeWinch nearby=new();
        PrototypeWinch _winch;
        PrototypeWinch NearestWinch(float range) => nearby;
        uint _draggedCarcassNetId=0, winchId;
        uint DragClaimId => netId;
        float _actionTime, _pitch=0, _yaw=0;
        double _noticeUntil;
        int _chair;
        string _launchNotice, hint;
        bool _gripLatched, _dragHeld, _dragSuppressedUntilRelease;
        bool InShip => false;
        PrototypeCarcass _draggedCarcass;
        PrototypeCarcass DraggedCarcass => _draggedCarcass;
        bool TryBeginDragging(PrototypeCarcass body,Collider collider)
        {
            _draggedCarcass=body;
            _draggedCarcassNetId=body.netId;
            return IsDragging=true;
        }
        void StopDragging()
        {
            _draggedCarcass=null;
            _draggedCarcassNetId=0;
            IsDragging=_gripLatched=false;
        }
        void StandUp() => throw new Exception("unexpected stand");
        void MoveCrew(Vector3 point) => position=point;
        void FaceConsole() {}
        bool Raycast(Vector3 eye,Vector3 aim,out RaycastHit hit,float range,int mask,QueryTriggerInteraction query)
            => throw new Exception("unexpected non-use ray");
        string KeyName(FieldAction action) => FieldKeys.Label(action);
        bool ExitBlockedNotice => false; // On-foot crew interactions only.
        void Prompt(float y,string text,bool warning=false) { if (y==620) hint=text; }
        string BodyHint(Collider part,bool close,PrototypeWinch winch) =>
            part && part.GetComponentInParent<PrototypeCarcass>() ? "dinosaur" : null;
        internal uint Pending { set => _pendingBody=value; }
        internal bool Gesture(bool pressed,bool held,float yaw,float pitch)
        {
            _yaw=yaw;
            _pitch=pitch;
            return HandleBodyUse(pressed,held);
        }
        internal void Deliver(int action) => CmdAction(action);
        PrototypePlayer crew;

        internal static PrototypePlayer Setup(string mode)
        {
            var actor=Spawn(1,default);
            actor._camera=new PrototypePlayer { position=Vector3.up*actor.EyeHeight };
            // The crew aim point is visible just to one side of the crosshair.
            // Its disabled capsule supplies no hit unless testing direct contact.
            var body=actor.crew=Spawn(2,new Vector3(.35f,actor.EyeHeight-.5f,2),true);
            if (mode.StartsWith("drop-") && !actor.TryCrewUse()) throw new Exception("initial pickup");
            actor.Seated=mode=="seated";
            if (mode=="dead") actor.health=0;
            if (mode=="revived") body.health=1;
            actor.obstructSideRay=mode=="blocked-side";
            var target=new Collider(new PrototypeCarcass { isKinematic=mode=="proxy" });
            if (mode.Contains("button")) target=new Collider(PrototypeDeliveryBay.Current,"OrbitalButton");
            if (mode.Contains("seat")) target=new Collider(PrototypeDeliveryBay.Current,"OrbitalSeat0");
            float distance=mode=="behind" || mode.EndsWith("-front") ? 1 : 3;
            var hit=new RaycastHit(target,distance);
            actor.hits=mode switch {
                "direct" => new[]{hit,new RaycastHit(new Collider(body),1.8f)},
                "wall" => new[]{hit,new RaycastHit(new Collider(null),1)},
                _ => new[]{hit}
            };
            if (!actor.Seated && actor.IsAlive) actor.Preview();
            return actor;
        }

        internal void Verify(string mode,bool command)
        {
            bool linked=CarryingCrew && crew.IsCarriedByCrew && crew.CrewCarrier==this;
            string result=linked ? "crew" : _gripLatched ? "grip" :
                _winch!=null && winchId==nearby.netId && !_dragHeld && _dragSuppressedUntilRelease ? "hook" :
                _chair!=0 ? "seat" : PrototypeDeliveryBay.Current.launches>0 ? "launch" : "none";
            void VerifyChoice(string prompt,string expected,bool use)
            {
                if (hint!=prompt || result!=expected || command!=use)
                    throw new Exception($"{mode}: prompt={hint}, target={result}, action0={command}");
            }
            const string pickup="Tap E to recover crewmate";
            switch (mode)
            {
                case "tap": case "hold": case "proxy":
                    Console.WriteLine($"{mode}: {hint} -> {result}, action0={command}");
                    VerifyChoice(pickup,"crew",true);
                    break;
                case "direct": case "button": case "seat": VerifyChoice(pickup,"crew",true); break;
                case "button-front": VerifyChoice("E  Launch cargo","launch",true); break;
                case "seat-front": VerifyChoice("E  Sit in pod","seat",true); break;
                case "wall": VerifyChoice(null,"none",true); break;
                case "blocked-side": case "behind": case "revived": VerifyChoice("dinosaur","grip",false); break;
                case "seated": case "dead": VerifyChoice(null,"none",false); break;
                default:
                    if (!mode.StartsWith("drop-")) throw new Exception(mode);
                    VerifyChoice("Tap E to put down crewmate","none",true);
                    if (CarryingCrew || crew.IsCarriedByCrew) throw new Exception("stale carry");
                    break;
            }
        }
    }
}
