// Script local life changes and delivery order around the extracted Update.
// The server receives actual movement samples through the existing test FIFO.
using UnityEngine;
using UnityEngine.InputSystem;

namespace ClawCanopy.Prototype
{
    partial class PrototypePlayer
    {
        void CheckReviveReel(string mode)
        {
            turnHost=new SeatServer();
            _menu.Sensitivity=DefaultSensitivity;
            var key=mode.StartsWith("remap") ? Key.Z : Key.R;
            if (key!=Key.R) Check(FieldKeys.Assign(FieldAction.Reel,key),"remap Reel");
            var idle=new Keyboard();
            var held=new Keyboard { allKeys=new[]{new Button(key,true,false)} };
            var press=new Keyboard(key);
            var aim=new Mouse { delta=new(120,-50) };
            void Reel(bool expected) => Check(turnHost.ReelForRescue==expected,mode+" server Reel");
            void Step(Keyboard kb,Mouse mouse,params string[] expected)
            {
                Time.unscaledTime+=Time.deltaTime;
                Frame(kb,mouse,expected);
            }
            if (mode=="spawn")
            {
                turnHost.SetGeneration(_revivalGeneration=7);
                StartLocalInput();
            }
            if (mode is "spawn" or "stand" or "deployment")
            {
                if (mode=="deployment") { IsSpectator=true; Step(held,null); IsSpectator=false; }
                if (mode=="stand") { Seated=true; Step(idle,null,"input"); Seated=false; }
                FaceHatch();
                Step(held,null,"input");
                Reel(true);
                return;
            }
            if (mode=="queued")
            {
                delayFieldPacket=true;
                Step(press,null,"input");
                delayFieldPacket=false;
                Reel(false);
            }
            bool fresh=mode.EndsWith("fresh");
            if (!mode.StartsWith("unseen"))
            {
                dead=true;
                Step(fresh ? idle : held,null);
                if (mode=="early") { FaceHatch(); Step(held,null); }
                if (mode=="blur") { OnApplicationFocus(false); Step(null,null); }
                dead=false;
            }
            if (mode=="return") Session.Run.IsNightActive=false;
            else turnHost.SetGeneration(++_revivalGeneration);
            if (mode is not ("late" or "late-fresh" or "early" or "return" or "subtick")) FaceHatch();
            if (mode=="queued")
            {
                // The wrapper captured generation zero before the host revived.
                delayed.Dequeue()();
                Reel(false);
            }
            if (mode=="unseen-unready")
            {
                NetworkClient.ready=false;
                Step(held,null);
                NetworkClient.ready=true;
            }
            if (mode=="immediate-neutral")
            {
                Step(press,null,"input");
                Reel(true);
                Time.deltaTime=.001f;
                Step(idle,null,"input");
                Reel(false);
                return;
            }
            if (mode is "blur" or "missing")
            {
                if (mode=="blur") OnApplicationFocus(true);
                else Step(null,null,"neutral");
                Step(idle,null,"input"); // transient reset on first focus sample
                Step(press,null,"input");
                Reel(false);
            }
            if (mode=="subtick") { _sendTimer=.04f; Time.deltaTime=.01f; Step(held,null); }
            Time.deltaTime=.06f;
            Step(fresh ? press : held,aim,"input");
            turnHost.TurnStep();
            turnHost.ExpectPose(120*DefaultSensitivity,50*DefaultSensitivity);
            Reel(fresh || mode=="return");
            if (mode is "late" or "late-fresh")
            {
                FaceHatch();
                Step(held,null,"input");
                turnHost.TurnStep();
                turnHost.ExpectPose(0,0); // Existing FaceHatch resets earlier aim.
                Reel(fresh);
            }
            if (mode=="remap")
            {
                held.allKeys=new[]{new Button(Key.Z,true,false),new Button(Key.R,true,true)};
                Step(held,null,"input");
                Reel(false);
            }
            Step(idle,null,"input");
            Reel(false);
            Step(press,null,"input");
            Reel(true);
        }
    }
}
