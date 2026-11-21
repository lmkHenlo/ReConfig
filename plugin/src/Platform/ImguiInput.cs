using System;
using System.Collections.Generic;
using ReConfig.UI;
using UnityEngine;

namespace ReConfig.Platform
{
    /// <summary>
    /// Reads mouse, keyboard and typed text from Unity's IMGUI events (<see cref="Event"/>, delivered to OnGUI) into
    /// the GUI's input state. IMGUI events come from the platform in every Unity version and whichever input handling
    /// the game uses (the legacy Input Manager, the Input System package, Rewired), so the overlay needs no input
    /// package and keeps working while the game's own input is turned off.
    /// </summary>
    /// <remarks>
    /// Events arrive one by one before the frame's Repaint event, which is when the GUI frame runs; <see cref="Apply"/>
    /// hands what arrived since the last frame to the GUI. A button or key pressed and released between two frames is
    /// reported as held for one frame, so quick clicks aren't lost.
    /// </remarks>
    internal sealed class ImguiInput
    {
        private static readonly char[] ShortcutSeparators = { ' ', '+', ',', ';', '|' };

        private static readonly Dictionary<KeyCode, GuiKey> GuiKeys = new Dictionary<KeyCode, GuiKey>
        {
            { KeyCode.Tab, GuiKey.Tab },
            { KeyCode.LeftArrow, GuiKey.Left },
            { KeyCode.RightArrow, GuiKey.Right },
            { KeyCode.UpArrow, GuiKey.Up },
            { KeyCode.DownArrow, GuiKey.Down },
            { KeyCode.Home, GuiKey.Home },
            { KeyCode.End, GuiKey.End },
            { KeyCode.PageUp, GuiKey.PageUp },
            { KeyCode.PageDown, GuiKey.PageDown },
            { KeyCode.Insert, GuiKey.Insert },
            { KeyCode.Delete, GuiKey.Delete },
            { KeyCode.Backspace, GuiKey.Backspace },
            { KeyCode.Return, GuiKey.Enter },
            { KeyCode.KeypadEnter, GuiKey.Enter },
            { KeyCode.Escape, GuiKey.Escape },
            { KeyCode.A, GuiKey.A },
            { KeyCode.C, GuiKey.C },
            { KeyCode.V, GuiKey.V },
            { KeyCode.X, GuiKey.X },
            { KeyCode.Z, GuiKey.Z },
            { KeyCode.Y, GuiKey.Y },
            { KeyCode.F, GuiKey.F },
        };

        private static readonly Func<string> GetClipboard = () => GUIUtility.systemCopyBuffer;
        private static readonly Action<string> SetClipboard = s => GUIUtility.systemCopyBuffer = s;

        private readonly HashSet<KeyCode> _held = new HashSet<KeyCode>();
        private readonly HashSet<KeyCode> _tapped = new HashSet<KeyCode>();
        private readonly bool[] _mouse = new bool[3];
        private readonly bool[] _clicked = new bool[3];
        private readonly List<char> _chars = new List<char>();
        private readonly List<string> _pressedModifiers = new List<string>();
        private readonly Dictionary<string, KeyCode[]> _shortcuts = new Dictionary<string, KeyCode[]>();
        private Vec2 _mousePos = new Vec2(-10000f, -10000f);
        private EventModifiers _modifiers;
        private float _wheel;
        private string _pressedCode;

        /// <summary>True while any key or mouse button is held (as far as the events tell).</summary>
        public bool AnythingHeld => _held.Count > 0 || _mouse[0] || _mouse[1] || _mouse[2];

        /// <summary>Checks KeyboardShortcut text: every part must be a KeyCode name. Returns an error or null.</summary>
        public static string ValidateShortcut(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            foreach (var part in text.Split(ShortcutSeparators, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!Enum.IsDefined(typeof(KeyCode), part)) return "'" + part + "' isn't a key name (use names like F1, Home, LeftControl, Alpha1)";
            }
            return null;
        }

        public static bool IsInputEvent(EventType t)
        {
            switch (t)
            {
                case EventType.MouseDown:
                case EventType.MouseUp:
                case EventType.MouseDrag:
                case EventType.ScrollWheel:
                case EventType.KeyDown:
                case EventType.KeyUp:
                    return true;
            }
            return false;
        }

        /// <summary>Takes in one event. Call for every OnGUI event, Layout and Repaint included (they carry the mouse position).</summary>
        public void Handle(Event e)
        {
            var p = e.mousePosition;
            _mousePos = new Vec2(p.x, p.y);
            _modifiers = e.modifiers;
            switch (e.type)
            {
                case EventType.MouseDown:
                    if (e.button >= 0 && e.button < 3)
                    {
                        _mouse[e.button] = true;
                        _clicked[e.button] = true;
                    }
                    break;
                case EventType.MouseUp:
                    if (e.button >= 0 && e.button < 3) _mouse[e.button] = false;
                    break;
                case EventType.ScrollWheel:
                    // IMGUI reports wheel movement in lines (3 per notch on Windows), positive = towards the user;
                    // the GUI wants notches, positive = away.
                    _wheel -= e.delta.y / 3f;
                    break;
                case EventType.KeyDown:
                    if (e.keyCode != KeyCode.None)
                    {
                        if (_held.Add(e.keyCode)) _tapped.Add(e.keyCode);
                        if (_pressedCode == null && !IsModifier(e.keyCode) && !IsMouseKey(e.keyCode))
                        {
                            _pressedCode = e.keyCode.ToString();
                            CollectModifiers(_pressedModifiers);
                        }
                    }
                    // Windows sends typed text as KeyDown events with a character (and usually KeyCode.None).
                    var c = e.character;
                    if (c != '\0' && !char.IsControl(c)) _chars.Add(c);
                    break;
                case EventType.KeyUp:
                    if (e.keyCode != KeyCode.None) _held.Remove(e.keyCode);
                    break;
            }
        }

        /// <summary>True if <paramref name="e"/> is the first KeyDown (not a repeat) of <paramref name="shortcut"/>, with BepInEx's rules: every modifier listed held, no other modifier.</summary>
        public bool IsShortcutPress(Event e, string shortcut)
        {
            if (e.type != EventType.KeyDown || e.keyCode == KeyCode.None || _held.Contains(e.keyCode)) return false;
            var keys = Parse(shortcut);
            if (keys == null || keys.Length == 0 || keys[0] != e.keyCode) return false;
            var mods = e.modifiers;
            bool wantCtrl = false, wantShift = false, wantAlt = false, wantCmd = false;
            for (var i = 1; i < keys.Length; i++)
            {
                var k = keys[i];
                if (!_held.Contains(k) && !FlagFor(k, mods)) return false;
                wantCtrl |= k == KeyCode.LeftControl || k == KeyCode.RightControl;
                wantShift |= k == KeyCode.LeftShift || k == KeyCode.RightShift;
                wantAlt |= k == KeyCode.LeftAlt || k == KeyCode.RightAlt || k == KeyCode.AltGr;
                wantCmd |= IsCommand(k);
            }
            if (!wantCtrl && (mods & EventModifiers.Control) != 0) return false;
            if (!wantShift && (mods & EventModifiers.Shift) != 0) return false;
            if (!wantAlt && (mods & EventModifiers.Alt) != 0) return false;
            if (!wantCmd && (mods & EventModifiers.Command) != 0) return false;
            return true;
        }

        public bool IsHeld(KeyCode key) => _held.Contains(key);

        /// <summary>Hands the input since the last frame to the GUI. Typed text is only passed on while <paramref name="capture"/>.</summary>
        public void Apply(GuiIO io, bool capture)
        {
            io.DisplaySize = new Vec2(Screen.width, Screen.height);
            io.DeltaTime = Mathf.Max(0.0001f, Time.unscaledDeltaTime);
            io.GetClipboard = GetClipboard;
            io.SetClipboard = SetClipboard;
            io.MousePos = _mousePos;
            for (var i = 0; i < 3; i++) io.MouseDown[i] = _mouse[i] || _clicked[i];
            io.MouseWheel = _wheel;

            io.KeyCtrl = (_modifiers & EventModifiers.Control) != 0 || _held.Contains(KeyCode.LeftControl) || _held.Contains(KeyCode.RightControl);
            io.KeyShift = (_modifiers & EventModifiers.Shift) != 0 || _held.Contains(KeyCode.LeftShift) || _held.Contains(KeyCode.RightShift);
            io.KeyAlt = (_modifiers & EventModifiers.Alt) != 0 || _held.Contains(KeyCode.LeftAlt) || _held.Contains(KeyCode.RightAlt);
            io.KeysDown.Clear();
            foreach (var k in _held)
                if (GuiKeys.TryGetValue(k, out var g)) io.KeysDown.Add(g);
            foreach (var k in _tapped)
                if (GuiKeys.TryGetValue(k, out var g)) io.KeysDown.Add(g);

            io.KeyCodePressed = _pressedCode;
            io.ModifierKeyCodes.Clear();
            if (_pressedCode != null) io.ModifierKeyCodes.AddRange(_pressedModifiers);
            if (capture) io.InputChars.AddRange(_chars);
            EndFrame();
        }

        /// <summary>Drops what arrived since the last frame (call on frames the GUI doesn't run).</summary>
        public void EndFrame()
        {
            _wheel = 0f;
            _chars.Clear();
            _tapped.Clear();
            _pressedCode = null;
            _pressedModifiers.Clear();
            for (var i = 0; i < 3; i++) _clicked[i] = false;
        }

        /// <summary>Forgets held keys and buttons (the window lost focus, so their release events won't come).</summary>
        public void Reset()
        {
            _held.Clear();
            for (var i = 0; i < 3; i++) _mouse[i] = false;
            _modifiers = EventModifiers.None;
            EndFrame();
        }

        private KeyCode[] Parse(string shortcut)
        {
            if (string.IsNullOrEmpty(shortcut)) return null;
            if (_shortcuts.TryGetValue(shortcut, out var keys)) return keys;
            var parts = shortcut.Split(ShortcutSeparators, StringSplitOptions.RemoveEmptyEntries);
            keys = new KeyCode[parts.Length];
            for (var i = 0; i < parts.Length; i++)
            {
                if (!Enum.IsDefined(typeof(KeyCode), parts[i]))
                {
                    keys = null;
                    break;
                }
                keys[i] = (KeyCode)Enum.Parse(typeof(KeyCode), parts[i]);
            }
            if (_shortcuts.Count > 32) _shortcuts.Clear();
            _shortcuts[shortcut] = keys;
            return keys;
        }

        private void CollectModifiers(List<string> into)
        {
            into.Clear();
            AddModifier(into, KeyCode.LeftControl, KeyCode.RightControl, EventModifiers.Control);
            AddModifier(into, KeyCode.LeftShift, KeyCode.RightShift, EventModifiers.Shift);
            AddModifier(into, KeyCode.LeftAlt, KeyCode.RightAlt, EventModifiers.Alt);
        }

        private void AddModifier(List<string> into, KeyCode left, KeyCode right, EventModifiers flag)
        {
            var l = _held.Contains(left);
            var r = _held.Contains(right);
            if (l) into.Add(left.ToString());
            if (r) into.Add(right.ToString());
            // No KeyDown seen for the modifier itself (some platforms don't send one): go by the flag.
            if (!l && !r && (_modifiers & flag) != 0) into.Add(left.ToString());
        }

        private static bool FlagFor(KeyCode k, EventModifiers mods)
        {
            switch (k)
            {
                case KeyCode.LeftControl:
                case KeyCode.RightControl:
                    return (mods & EventModifiers.Control) != 0;
                case KeyCode.LeftShift:
                case KeyCode.RightShift:
                    return (mods & EventModifiers.Shift) != 0;
                case KeyCode.LeftAlt:
                case KeyCode.RightAlt:
                case KeyCode.AltGr:
                    return (mods & EventModifiers.Alt) != 0;
            }
            return IsCommand(k) && (mods & EventModifiers.Command) != 0;
        }

        private static bool IsCommand(KeyCode k) =>
            k == KeyCode.LeftWindows || k == KeyCode.RightWindows || k == KeyCode.LeftCommand || k == KeyCode.RightCommand;

        private static bool IsModifier(KeyCode k) =>
            k == KeyCode.LeftControl || k == KeyCode.RightControl || k == KeyCode.LeftShift || k == KeyCode.RightShift ||
            k == KeyCode.LeftAlt || k == KeyCode.RightAlt || k == KeyCode.AltGr || IsCommand(k);

        private static bool IsMouseKey(KeyCode k) => k >= KeyCode.Mouse0 && k <= KeyCode.Mouse6;
    }
}
