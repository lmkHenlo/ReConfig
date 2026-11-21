using System.Collections.Generic;

namespace ReConfig.UI
{
    public enum GuiKey
    {
        None,
        Tab,
        Left,
        Right,
        Up,
        Down,
        Home,
        End,
        PageUp,
        PageDown,
        Insert,
        Delete,
        Backspace,
        Enter,
        Escape,
        A,
        C,
        V,
        X,
        Z,
        Y,
        F,
    }

    /// <summary>
    /// What the backend tells the GUI each frame (like ImGuiIO): display size, time, mouse, keys and typed text.
    /// </summary>
    public sealed class GuiIO
    {
        public Vec2 DisplaySize;
        public float DeltaTime = 1f / 60f;
        public Vec2 MousePos = new Vec2(-10000f, -10000f);
        public readonly bool[] MouseDown = new bool[3];
        /// <summary>Wheel notches this frame, positive = away from the user (scroll up).</summary>
        public float MouseWheel;
        public bool KeyCtrl;
        public bool KeyShift;
        public bool KeyAlt;
        public readonly HashSet<GuiKey> KeysDown = new HashSet<GuiKey>();
        public readonly List<char> InputChars = new List<char>();

        /// <summary>
        /// For key-capture boxes: the name of the non-modifier key pressed this frame as BepInEx/Unity
        /// <c>KeyCode</c> names it ("F1", "Home", "Alpha1"...), or null. Modifiers held are in
        /// <see cref="ModifierKeyCodes"/> ("LeftControl", "LeftShift"...).
        /// </summary>
        public string KeyCodePressed;
        public readonly List<string> ModifierKeyCodes = new List<string>();

        public float KeyRepeatDelay = 0.275f;
        public float KeyRepeatRate = 0.050f;
        public float MouseDoubleClickTime = 0.30f;
        public float MouseDoubleClickMaxDist = 6f;

        public System.Func<string> GetClipboard = () => "";
        public System.Action<string> SetClipboard = s => { };

        // Outputs for the backend.
        /// <summary>True while a text field or key box has keyboard focus.</summary>
        public bool WantTextInput;
        /// <summary>True when the mouse is over a GUI window this frame.</summary>
        public bool WantCaptureMouse;

        public void EndOfFrameReset()
        {
            MouseWheel = 0f;
            InputChars.Clear();
            KeyCodePressed = null;
            ModifierKeyCodes.Clear();
        }
    }
}
