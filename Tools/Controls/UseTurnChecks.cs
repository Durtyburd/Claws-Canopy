// Model Update -> ordered command delivery -> LateUpdate for a stationary
// player. Mouse input, camera rotation and received aim use production code.
// Crew fallback at +Z. A dinosaur collider at +X. No interpolation or RTT.
using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ClawCanopy.Prototype
{
    partial class PrototypePlayer
    {
        void CheckUseTurn(string scenario)
        {
            if (scenario.StartsWith("gate-"))
            {
                CheckUsePackets(scenario.Substring(5));
                return;
            }
            var parts=scenario.Split('-');
            bool toCrew=parts[0]=="crew", hold=parts[2]=="hold";
            string timing=parts[1];
            priorityActor=CrewFixture.PrototypePlayer.TurnScene();
            _menu.Sensitivity=DefaultSensitivity;
            var idle=new Keyboard();
            var use=new Keyboard(Key.E);
            var held=new Keyboard { allKeys=new[]{new Button(Key.E,true,false)} };
            string Step(float dt,float degrees,Keyboard keyboard)
            {
                Time.unscaledTime+=dt;
                Time.deltaTime=dt;
                Keyboard.current=keyboard;
                Mouse.current=new Mouse { delta=new(degrees/DefaultSensitivity,0) };
                events.Clear();
                Update();
                return priorityActor.Render(_yaw,_pitch);
            }

            string previous=Step(.06f,toCrew ? 90 : 0,idle);
            Check(previous==(toCrew ? "dino" : "crew"),"initial HUD target");
            float turn=toCrew ? -90 : 90;
            if (timing=="rendered" || timing=="synced")
            {
                previous=Step(timing=="rendered" ? .01f : .06f,turn,idle);
                Check(previous==(toCrew ? "crew" : "dino"),"changed camera did not update HUD");
                Check(MathF.Abs(priorityActor.ReceivedYaw-(timing=="synced" ? _yaw : toCrew ? 90 : 0))<.01f,
                      "unexpected pre-press server aim");
                turn=0;
            }
            string shown=Step(timing=="due" ? .06f : .01f,turn,use);
            string commands=string.Join(",",events);
            float received=priorityActor.ReceivedYaw;
            Check(commands==(toCrew ? "input,action0" : "input"),"wrong packet count/order: "+commands);
            Check(MathF.Abs(received-_yaw)<.01f,"stale server pose");
            Check(shown==(toCrew ? "drop" : "dino"),"wrong post-command HUD "+shown);
            float remaining=timing=="due" ? .05f : timing=="rendered" ? .03f : .04f;
            Check(MathF.Abs(_sendTimer-remaining)<.00001f,"Use shifted the scheduled movement send");
            Check(MathF.Abs(_yaw-(toCrew ? 0 : 90))<.01f,"mouse turn not applied");
            if (hold)
            {
                Step(.01f,0,held);
                Check(events.Count==0,"held Use caused another early send");
                Step(.45f,0,held);
                Check(string.Join(",",events)=="input","hold repeated action");
            }
            Step(.08f,0,idle);
            string result=priorityActor.Outcome;
            Check(result==(toCrew ? "crew" : hold ? "hook" : "grip"),"wrong target "+result);
        }

        void CheckUsePackets(string mode)
        {
            Time.deltaTime=.01f;
            var idle=new Keyboard();
            Frame(idle,null,"input");
            var use=new Keyboard(Key.E);
            if (mode=="seat" || mode=="unlocked")
            {
                Seated=mode=="seat";
                _cursorLocked=Seated;
                Frame(use,null);
                return;
            }
            if (mode=="field" || mode=="debug")
            {
                DevelopmentCheatsEnabled=mode=="debug";
                var toggle=new Keyboard(mode=="field" ? Key.Escape : Key.F5,Key.E);
                Frame(toggle,null,"neutral");
                Frame(use,null);
                Frame(toggle,null);
                return;
            }
            Check(FieldKeys.Assign(FieldAction.Use,Key.Q),"Use remap");
            Frame(use,null);
            Frame(new Keyboard(Key.Q),null,"input","action0");
            var held=new Keyboard { allKeys=new[]{new Button(Key.Q,true,false)} };
            Frame(held,null);
            Time.deltaTime=.021f;
            Frame(held,null,"input");
        }
    }
}

namespace ClawCanopy.Prototype.CrewFixture
{
    public sealed partial class PrototypePlayer
    {
        bool turnScene;
        internal static PrototypePlayer TurnScene()
        {
            var actor=Setup("tap");
            actor.turnScene=true;
            actor.crew.position=new Vector3(0,actor.EyeHeight-.5f,2);
            return actor;
        }
        internal float ReceivedYaw => _serverYaw;
        internal string Outcome => CarryingCrew && crew.IsCarriedByCrew ? "crew" :
            _gripLatched ? "grip" : nearby.Target!=null ? "hook" : "none";
        internal string Render(float yaw,float pitch)
        {
            _yaw=yaw;
            _pitch=pitch;
            DisplayPose();
            hint=null;
            Preview();
            return hint switch {
                "Tap E to recover crewmate" => "crew",
                "Tap E to put down crewmate" => "drop",
                "dinosaur" => "dino",
                _ => throw new Exception("unexpected preview: "+hint)
            };
        }
    }
}
