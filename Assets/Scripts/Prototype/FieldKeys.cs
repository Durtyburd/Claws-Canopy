using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ClawCanopy.Prototype
{
    // Append actions in save order. Change the preference version if reordering.
    internal enum FieldAction
    {
        Forward, Back, Left, Right, Sprint, Crouch, Brake, Use, Light, Drag, Reel, Secure, Release, Deploy, Service, Buy
    }

    /// <summary>Local keyboard layout shared by the field menu, player input and prompts.
    /// First accessed on the main thread. Only action state crosses the network.</summary>
    internal static class FieldKeys
    {
        private const string Preference = "FieldMenu.Keys.v1";
        private static readonly Key[] Defaults =
        {
            Key.W, Key.S, Key.A, Key.D, Key.LeftShift, Key.C, Key.Space, Key.E, Key.F, Key.V, Key.R, Key.T, Key.G, Key.N, Key.J, Key.B
        };
        private static readonly Key[] Current = Load(PlayerPrefs.GetString(Preference, ""));

        internal static Key For(FieldAction action) => Current[(int)action];

        internal static string Label(FieldAction action)
        {
            var key = For(action);
            string name = Keyboard.current?[key].displayName;
            return string.IsNullOrWhiteSpace(name) ? key.ToString() : name;
        }

        // Exclude system keys, synthetic IME state and the developer menu shortcut.
        private static bool Allowed(Key key) => key >= Key.Space && key <= Key.OEM5 &&
            key != Key.Escape && key != Key.F5 && key != Key.LeftMeta && key != Key.RightMeta;

        // Reject the whole layout on corruption so a fallback cannot duplicate another binding.
        internal static Key[] Load(string saved)
        {
            var values = saved.Split(',');
            if (values.Length == Defaults.Length)
            {
                var keys = new Key[values.Length];
                for (int i = 0; i < keys.Length; i++)
                {
                    if (!int.TryParse(values[i], out int code) || !Allowed((Key)code) ||
                        Array.IndexOf(keys, (Key)code) >= 0) return (Key[])Defaults.Clone();
                    keys[i] = (Key)code;
                }
                return keys;
            }
            return (Key[])Defaults.Clone();
        }

        internal static bool Assign(FieldAction action, Key key)
        {
            if (!Allowed(key)) return false;
            int previous = Array.IndexOf(Current, key);
            if (previous >= 0) Current[previous] = For(action);
            Current[(int)action] = key;
            PlayerPrefs.SetString(Preference, string.Join(",", Array.ConvertAll(Current, k => (int)k)));
            PlayerPrefs.Save();
            return true;
        }

        internal static void Reset()
        {
            Defaults.CopyTo(Current, 0);
            PlayerPrefs.DeleteKey(Preference);
            PlayerPrefs.Save();
        }
    }

    /// <summary>Settings subpage. Poll only while capturing a key in Update, outside IMGUI.</summary>
    internal sealed partial class FieldMenu
    {
        private static readonly string[] KeyTitles =
        {
            "Forward / throttle",
            "Back / reverse",
            "Left / steer left",
            "Right / steer right",
            "Sprint",
            "Crouch",
            "Jump / Brake / Stand",
            "Interact / board / launch",
            "Flashlight",
            "Drag body",
            "Reel winch",
            "Secure cargo",
            "Release / unload",
            "Deploy / restart",
            "Recharge / repair",
            "Buy health",
        };
        private bool _showKeys;
        private int _capture = -1;
        private bool _reserved;

        private void HandleBindingKeys(Keyboard keyboard)
        {
            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                if (_capture < 0) _showKeys = false;
                _capture = -1;
                return;
            }
            if (_capture < 0) return;
            foreach (var control in keyboard.allKeys)
            {
                if (!control.wasPressedThisFrame) continue;
                _reserved = !FieldKeys.Assign((FieldAction)_capture, control.keyCode);
                if (!_reserved) _capture = -1;
                return;
            }
        }

        private void DrawBindings()
        {
            Block(new Rect(48,150,798,428), new Color(.03f,.06f,.065f,.96f));
            Label(new Rect(68,162,740,40),"KEY BINDINGS",Paper,30,false,_title);
            Label(new Rect(68,201,740,26), _capture < 0 ? "Select a key to change it. Assigning a used key swaps the two controls." :
                _reserved ? "Reserved key. Try another or press Esc to cancel." : "Press a key or Esc to cancel.",Amber);
            for (int i = 0; i < KeyTitles.Length; i++)
            {
                float x = 68 + i / 8 * 390;
                float y = 234 + i % 8 * 34;
                var rect = new Rect(x,y,365,31);
                bool active = _capture == i;
                Block(rect, active ? Amber : new Color(1,1,1,rect.Contains(Event.current.mousePosition) ? .19f : .07f));
                Label(new Rect(x+10,y,210,31),KeyTitles[i],active ? Color.black : Paper);
                Label(new Rect(x+220,y,135,31),active ? "PRESS KEY" : FieldKeys.Label((FieldAction)i),active ? Color.black : Amber,14,true);
                if (GUI.Button(rect, GUIContent.none, GUIStyle.none))
                {
                    _capture = i;
                    _reserved = false;
                }
            }
            if (Action(519,"BACK TO SETTINGS",Amber)) { _capture = -1; _showKeys = false; }
            var reset = new Rect(458,519,365,46);
            Block(reset, new Color(1,1,1,reset.Contains(Event.current.mousePosition) ? .19f : .06f));
            Label(new Rect(474,519,335,46),"RESTORE DEFAULT KEYS",Paper,18,false,_body);
            if (GUI.Button(reset,GUIContent.none,GUIStyle.none))
            {
                FieldKeys.Reset();
                _capture = -1;
            }
        }
    }
}
