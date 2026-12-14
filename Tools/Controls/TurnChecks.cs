// Offline response to a fixed rear direction (-Z). Target detection and AI timing
// are separate. Commands arrive synchronously when Update sends them. The fixture
// records Euler arguments and pull targets, without camera rendering or physics.
using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ClawCanopy.Prototype
{
    partial class DragHost
    {
        float _serverPitch, _serverYaw, viewPitch, _lastInput;
        double _rearUntil;
        PrototypeHuntTarget _rearSource;
        internal void StartTurnWindow()
        {
            if (!WarnRear(new PrototypeHuntTarget(),NetworkTime.time+TurnSeconds) || !RearThreat)
                throw new Exception("rear threat not active");
        }
        bool _holdingScreen, _sprint, _brake, _reel, low;
        bool IsSpectator => false;
        bool CanStand() => true;
        Vector2 _move;
        Quaternion rotation;
        internal int PullCount => aim.target.pulls;
        internal Vector3 Hand => aim.target.lastHand;

        internal void SetGeneration(uint value) => _revivalGeneration=value;
        internal void LookPacket(Vector2 movement,float yaw,float pitch,bool sprint=false,
            bool crouch=false,bool reel=false,bool drag=false,bool brake=false,bool interact=false,uint generation=0) =>
            CmdFieldInput(movement,yaw,pitch,sprint,crouch,reel,drag,brake,interact,generation);

        internal void ExpectPose(float yaw,float pitch)
        {
            bool Near(float a,float b) => MathF.Abs(a-b) < .001f;
            if (!Near(rotation.yaw,yaw) || !Near(rotation.pitch,0) || !Near(rotation.roll,0) ||
                !Near(viewPitch,pitch) || !Near(_serverPitch,pitch) || !Near(_serverYaw,yaw))
                throw new Exception($"expected server {yaw}/{pitch}, got {rotation} pitch {viewPitch}");
            var look = LookDirection;
            float heading = Mathf.Atan2(look.x,look.z)*Mathf.Rad2Deg;
            if (!Near(Mathf.DeltaAngle(heading,yaw),0) || !Near(-Mathf.Asin(look.y)*Mathf.Rad2Deg,pitch))
                throw new Exception($"unexpected host look direction {look}");
        }
    }

    partial class PrototypePlayer
    {
        SeatServer turnHost;

        void CheckTurn(string mode)
        {
            turnHost = new SeatServer();
            NetworkTime.time = Time.time;
            turnHost.StartTurnWindow();
            _menu.Sensitivity = DefaultSensitivity;
            var idle = new Keyboard();
            var turn = new Mouse { delta = new(1500,0) };
            void Step(Keyboard kb, Mouse mouse, params string[] expected)
            {
                Time.unscaledTime += Time.deltaTime;
                NetworkTime.time = Time.time;
                Check(turnHost.RearThreat,"input outside turn window");
                Frame(kb,mouse,expected);
                turnHost.TurnStep();
            }
            void Pose(float yaw,float pitch)
            {
                Check(MathF.Abs(_yaw-yaw)<.001f && MathF.Abs(_pitch-pitch)<.001f,
                      $"expected local {yaw}/{pitch}, got {_yaw}/{_pitch}");
                turnHost.ExpectPose(yaw%360,pitch);
            }
            switch (mode)
            {
                case "fresh":
                    Frame(idle,turn,"input");
                    Check(turnHost.LookDirection.z < -.999f,"look delayed until physics");
                    turnHost.TurnStep();
                    Pose(180,0);
                    Check(turnHost.LookDirection.z < -.999f,"not facing rear");
                    Step(idle,new Mouse { delta = new(-3000,0) },"input");
                    Pose(-180,0);
                    Step(idle,new Mouse { delta = new(6000,0) },"input");
                    Pose(540,0);
                    break;
                case "timing":
                    Time.deltaTime = .01f;
                    Step(idle,null,"input");
                    Step(idle,turn);
                    Check(MathF.Abs(_yaw-180)<.001f,"local turn waited for server");
                    turnHost.ExpectPose(0,0);
                    Time.deltaTime = .041f;
                    Step(idle,null,"input");
                    Pose(180,0);
                    break;
                case "pitch":
                    Step(idle,new Mouse { delta = new(1500,2000) },"input");
                    Pose(180,-80);
                    Step(idle,new Mouse { delta = new(0,-2000) },"input");
                    Pose(180,80);
                    foreach (float p in new[]{-120f,120f})
                    {
                        turnHost.LookPacket(default,180,p);
                        turnHost.TurnStep();
                        turnHost.ExpectPose(180,Math.Sign(p)*80);
                    }
                    break;
                case "cursor":
                    _cursorLocked = false;
                    Step(idle,turn,"neutral");
                    Pose(0,0);
                    _cursorLocked = true;
                    Step(null,turn,"neutral");
                    Pose(0,0);
                    Step(idle,turn,"input");
                    Pose(180,0);
                    break;
                case "menu":
                case "debug":
                    DevelopmentCheatsEnabled = mode == "debug";
                    var key = new Keyboard(DevelopmentCheatsEnabled ? Key.F5 : Key.Escape);
                    var sweep = new Mouse { delta = new(1500,-600) };
                    Step(key,sweep,"neutral");
                    Pose(0,0);
                    Step(idle,sweep,"neutral");
                    Pose(0,0);
                    Step(key,sweep);
                    Pose(0,0);
                    Step(idle,turn,"input");
                    Pose(180,0);
                    break;
                case "grip":
                case "legacy":
                case "menu-grip":
                case "menu-legacy":
                    bodyUse = turnHost;
                    bodyUse.AimAtCargo();
                    bool legacy = mode.EndsWith("legacy");
                    var keep = legacy ? new Keyboard { allKeys = new[]{new Button(Key.V,true,false)} } : idle;
                    Step(new Keyboard(legacy ? Key.V : Key.E),null,"input");
                    Step(keep,null,"input");
                    var anchor = turnHost.Hand;
                    int count = turnHost.PullCount;
                    Check(count > 0,"missing initial pull");
                    if (mode.StartsWith("menu-"))
                    {
                        Step(new Keyboard(Key.Escape),turn,"neutral");
                        Pose(0,0);
                        Check(legacy ? turnHost.GripReleased : turnHost.Latched,"menu grip behavior");
                        return;
                    }
                    Step(keep,turn,"input");
                    Pose(180,0);
                    Check(legacy ? turnHost.HasGrip : turnHost.Latched,"turn released cargo");
                    Check(turnHost.PullCount == count+1 && turnHost.Hand == anchor,
                          "turn stopped or redirected pull");
                    break;
                default: throw new ArgumentException(mode);
            }
        }
    }
}
