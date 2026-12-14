// Offline input and command routing. The simulated host applies commands synchronously.
// Check the production smoothing arguments and beam endpoints separately from native rendering.
using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace UnityEngine
{
    static partial class Mathf
    {
        public static int RoundToInt(float v) => (int)MathF.Round(v);
        public static float Lerp(float a,float b,float t) => a+(b-a)*Clamp01(t);
        public static float Target, Seconds;
        public static float SmoothDamp(float current,float target,ref float velocity,float seconds)
        {
            Target = target;
            Seconds = seconds;
            return current; // Spy only. No substitute easing curve.
        }
    }
    record Color(float r,float g,float b);
    class Light
    {
        public bool enabled;
        public Color color;
        public float range, intensity, spotAngle, innerSpotAngle;
    }
}

namespace ClawCanopy.Prototype
{
    // Count switch requests independently of the truck's battery and rendering.
    class CabSwitch
    {
        public int toggles;
        public void ToggleHeadlights() => toggles++;
    }

    partial class LightHost
    {
        public CabSwitch _truck;
        public int truckId;
        public float charge = 100;
        public bool lightPowered = true, whiteLight;
        public byte beamSetting = 128;
        float _focus;
        // A living host with charge on dry land. The client decides whether to send.
        bool IsAlive => true;
        int ViewPosition => 0;
        static class RiverNightView { internal static float Submerged(int position) => 0; }
        public void Toggle(bool lens) => CmdLamp(lens);
        public void Focus(byte setting) => CmdFocus(setting);
        public Light Beam(float sample)
        {
            _focus = sample;
            var beam = new Light();
            ApplyBeam(beam,true);
            return beam;
        }
    }

    partial class PrototypePlayer
    {
        readonly LightHost lamp = new();
        byte _sentFocus = 128;
        byte beamSetting => lamp.beamSetting;
        float _focus = .5f, _focusVelocity;

        void CheckLight(string mode)
        {
            var idle = new Keyboard();
            var power = new Keyboard(Key.F);
            var middle = new Mouse { middleButton = new Button(Key.None,true,true) };
            var both = new Mouse { middleButton = middle.middleButton, scroll = new(0,120) };
            void State(bool on, bool white, float focus, byte setting)
            {
                Check(lamp.lightPowered == on && lamp.whiteLight == white, mode + " power/lens");
                Check(Math.Abs(_localFocus-focus)<.00001f && beamSetting == setting,
                      $"{mode} focus {_localFocus}, byte {beamSetting}");
            }

            if (mode == "seat" || mode == "spectator")
            {
                Seated = mode == "seat";
                IsSpectator = !Seated;
                Frame(power,both, Seated ? new[]{"input"} : Array.Empty<string>());
                State(true,false,.5f,128);
                Seated = IsSpectator = false;
                Frame(power,both,"input","lamp","lamp","focus");
                State(false,true,.6f,153);
                return;
            }
            if (mode == "field-menu" || mode == "debug-menu")
            {
                DevelopmentCheatsEnabled = mode == "debug-menu";
                var toggle = new Keyboard(DevelopmentCheatsEnabled ? Key.F5 : Key.Escape, Key.F);
                Frame(toggle,both,"neutral");
                Check(_menu.Open || _debugMenu,"menu failed to open");
                State(true,false,.5f,128);
                Frame(power,both,"neutral");
                State(true,false,.5f,128);
                Frame(toggle,both);
                Check(!_menu.Open && !_debugMenu && _cursorLocked,"menu failed to close");
                State(true,false,.5f,128);
                Frame(power,both,"input","lamp","lamp","focus");
                State(false,true,.6f,153);
                return;
            }
            if (mode == "focus")
            {
                void Scroll(float delta, bool sends)
                {
                    var mouse = new Mouse { scroll = new(0,delta) };
                    Frame(idle,mouse,sends ? new[]{"input","focus"} : new[]{"input"});
                }
                Scroll(1,true);
                State(true,false,.6f,153);
                Scroll(-120,true);
                State(true,false,.5f,128);
                Scroll(.01f,false); // local sub-step stays within the same quantized byte
                State(true,false,.501f,128);
                foreach (bool local in new[]{true,false})
                {
                    isLocalPlayer = local;
                    Mathf.Target = Mathf.Seconds = float.NaN;
                    SampleFocus();
                    Check(Math.Abs(Mathf.Target-(local ? .501f : 128f/255))<.00001f &&
                          Mathf.Seconds == .13f && _focus == .5f,"focus smoothing inputs");
                }
                isLocalPlayer = true;
                Scroll(1200,true);
                Scroll(120,false);
                State(true,false,1,255);
                var tight = lamp.Beam(_localFocus);
                Scroll(-1200,true);
                Scroll(-1,false);
                State(true,false,0,0);
                var wide = lamp.Beam(_localFocus);
                Check(tight.spotAngle < wide.spotAngle && tight.range > wide.range &&
                      tight.intensity > wide.intensity,"scroll direction inverted");
                return;
            }

            if (mode == "driver" || mode == "driver-off")
            {
                bool powered = mode == "driver";
                if (!powered) Frame(power,null,"input","lamp");
                State(powered,false,.5f,128);
                var cab = new CabSwitch();
                lamp._truck = cab;
                lamp.truckId = truckId = 1;
                float before = lamp.charge;
                void CabState(int count, bool white, float focus, byte setting)
                {
                    State(powered,white,focus,setting);
                    Check(cab.toggles == count, $"expected {count} cab toggles, got {cab.toggles}");
                    lamp.TickBattery();
                    Check(lamp.charge == before, "hand lamp drained while driving");
                }
                CabState(0,false,.5f,128);
                Frame(power,null,"input","lamp");
                CabState(1,false,.5f,128);
                Frame(new Keyboard { allKeys = new[]{new Button(Key.F,true,false)} },null,"input");
                CabState(1,false,.5f,128);
                Frame(idle,both,"input","lamp","focus");
                CabState(1,true,.6f,153);
                Frame(power,null,"input","lamp");
                CabState(2,true,.6f,153);

                lamp._truck = null;
                lamp.truckId = truckId = 0;
                State(powered,true,.6f,153);
                lamp.TickBattery();
                Check(powered ? lamp.charge < before : lamp.charge == before, "battery after exit");
                Frame(power,null,"input","lamp");
                State(!powered,true,.6f,153);
                Check(cab.toggles == 2, "foot input reached cab");
                return;
            }
            Check(mode == "foot","unknown light scenario");
            var red = lamp.Beam(.5f);
            Frame(power,null,"input","lamp");
            State(false,false,.5f,128);
            Frame(idle,middle,"input","lamp");
            State(false,true,.5f,128);
            Check(!lamp.Beam(.5f).enabled,"lens powered on lamp");
            Frame(idle,new Mouse { scroll=new(0,120) },"input","focus");
            State(false,true,.6f,153);
            Frame(power,null,"input","lamp");
            State(true,true,.6f,153);
            var white = lamp.Beam(.5f);
            Check(red.enabled && white.enabled && white.color.g > red.color.g,"lens color");
            Frame(idle,middle,"input","lamp");
            State(true,false,.6f,153);
            var held = new Keyboard { allKeys = new[]{new Button(Key.F,true,false)} };
            Frame(held,new Mouse { middleButton=new Button(Key.None,true,false) },"input");
            State(true,false,.6f,153);
        }
    }
}
