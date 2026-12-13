// test_controls.py injects the production sign calls, RefreshLabel and HUD strings.
// Simulated bounds test wrapping and scale restoration, not real font rendering.
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ClawCanopy.Prototype
{
    partial class Sign
    {
        static readonly Dictionary<string,Sign> Signs = new();
        const int root = 0, x = 0;
        FieldAction _action;
        string _caption;
        float _width, _height, glyph;
        Key _key;
        Keyboard _keyboard;
        Sign _text => this;
        Sign transform => this;
        Sign _renderer => this;
        Sign localBounds => this;
        static class Vector3 { internal const float one = 1; }
        float localScale;
        string text;
        Vector2 size
        {
            get
            {
                var lines = text.Split('\n');
                return new Vector2(lines.Max(l => l.Length)*glyph*.55f, lines.Length*glyph);
            }
        }

        static void ActionLabel(int parent, FieldAction action, string caption,
            float px, float py, float pz, float font, float width, float height)
        {
            Signs.Add(caption.Split(' ')[0], new Sign {
                _action=action, _caption=caption, glyph=font, _width=width, _height=height
            });
        }

        internal static float Verify(string caption, string expected)
        {
            var sign = Signs[caption];
            sign.RefreshLabel();
            string hint = caption == "LAUNCH" ? $"[ HOLD {expected} ]" : $"[ {expected} ]";
            string current = sign.text;
            bool overflow = (hint.Length + 3 + sign._caption.Length)*sign.glyph*.55f > sign._width;
            if (!current.StartsWith(hint) || !current.EndsWith(sign._caption) ||
                overflow != current.Contains('\n'))
                throw new Exception($"Expected {hint} on {caption}, got {current}");
            if (!(sign.localScale > 0 && sign.localScale <= 1) ||
                sign.size.x*sign.localScale > sign._width+.001f ||
                sign.size.y*sign.localScale > sign._height+.001f)
                throw new Exception("Sign exceeded synthetic bounds: " + caption);
            sign.RefreshLabel();
            if (!ReferenceEquals(current,sign.text)) throw new Exception("Reformatted unchanged sign");
            return sign.localScale;
        }
    }

    partial class PrototypePlayer
    {
        const string healthHint = "";
        static float[] VerifyLabels(string deploy, string use, string stand, string buy,
                                    string service)
        {
            Check(Shop().Contains(deploy+" to land"), Shop());
            Check(Pod().Contains(use+" to launch") && Pod().Contains(stand+" to stand"), Pod());
            Check(Truck().Contains(use+" Exit truck") && Truck().Contains(stand+" Brake"), Truck());
            Check(Seat().StartsWith(use+" "), Seat());
            Check(Health().StartsWith(buy+" ") && Power().StartsWith(service+" "), Health()+Power());
            return new[] { Sign.Verify("DEPLOY",deploy), Sign.Verify("LAUNCH",use),
                           Sign.Verify("HEALTH",buy), Sign.Verify("RECHARGE",service) };
        }

        void CheckLabels(bool longNames)
        {
            Keyboard.current = new Keyboard();
            Sign.Create();
            var initial = VerifyLabels("N","E","Space","B","J");
            if (longNames)
            {
                Check(FieldKeys.Assign(FieldAction.Deploy,Key.NumpadMultiply) &&
                      FieldKeys.Assign(FieldAction.Use,Key.NumpadDivide) &&
                      FieldKeys.Assign(FieldAction.Brake,Key.NumpadMinus), "long remaps");
                VerifyLabels("Numpad Multiply","Numpad Divide","Numpad Minus","B","J");
                Keyboard.current = null;
                VerifyLabels("NumpadMultiply","NumpadDivide","NumpadMinus","B","J");
                Keyboard.current = new Keyboard();
                VerifyLabels("Numpad Multiply","Numpad Divide","Numpad Minus","B","J");
                // Exercise the longest fallback enum names as well as spaced device labels.
                var longest = Enum.GetValues<Key>().Where(k => k >= Key.Space && k <= Key.OEM5)
                    .OrderByDescending(k => k.ToString().Length).First();
                FieldKeys.Reset();
                Keyboard.current = null;
                Check(FieldKeys.Assign(FieldAction.Use,longest), "longest fallback");
                VerifyLabels("N",longest.ToString(),"Space","B","J");
            }
            else
            {
                Check(FieldKeys.Assign(FieldAction.Deploy,Key.E) &&
                      FieldKeys.Assign(FieldAction.Brake,Key.N) &&
                      FieldKeys.Assign(FieldAction.Buy,Key.J), "swap bindings");
                VerifyLabels("E","Space","N","J","B");
                Frame(new Keyboard(Key.E),null,"input","action4");
                Frame(new Keyboard(Key.Space),null,"input","action0");
                Seated = true;
                Frame(new Keyboard(Key.Space),null,"input");
                Frame(new Keyboard(Key.N),null,"neutral","action8");
                Seated = false;
            }
            FieldKeys.Reset();
            Check(initial.SequenceEqual(VerifyLabels("N","E","Space","B","J")), "reset scale");
            Frame(new Keyboard(Key.N),null,"input","action4");
            Frame(new Keyboard(Key.E),null,"input","action0");
            // A fresh seated player avoids the previous stand request's retry timer.
            var seated = new PrototypePlayer { Seated = true };
            seated.Frame(new Keyboard(Key.Space),null,"neutral","action8");
        }
    }
}
