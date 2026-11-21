using System;
using System.Collections.Generic;

namespace ReConfig.Overlay
{
    /// <summary>ReConfig's own settings, as the overlay needs them (BepInEx entries in the plugin).</summary>
    public interface IOverlaySettings
    {
        /// <summary>BepInEx KeyboardShortcut text, e.g. "End" or "F1 + LeftControl".</summary>
        string OverlayKey { get; set; }
        bool ShowSplash { get; set; }
        bool ShowDescriptions { get; set; }
        bool ShowAdvanced { get; set; }
        /// <summary>0 = automatic from the screen height (ReShade: 1.0, 1.5 from 1440p, 2.0 from 2160p).</summary>
        float FontScale { get; set; }
        float Alpha { get; set; }
        float FrameRounding { get; set; }
        /// <summary>RRGGBBAA.</summary>
        string AccentColor { get; set; }
        /// <summary>Panel width as a fraction of the screen (ReShade docks at 0.35).</summary>
        float PanelWidth { get; set; }
        /// <summary>True: docked on the left, full height (ReShade's layout). False: a floating window at PanelX/PanelY.</summary>
        bool PanelDocked { get; set; }
        /// <summary>Floating panel's left edge, as a fraction of the screen width.</summary>
        float PanelX { get; set; }
        /// <summary>Floating panel's top edge, as a fraction of the screen height.</summary>
        float PanelY { get; set; }
        /// <summary>Floating panel's height, as a fraction of the screen height.</summary>
        float PanelHeight { get; set; }
        /// <summary>Height of the settings editor on the Home tab, in pixels (ReShade: VariableListHeight); 0 = automatic.</summary>
        float EditorHeight { get; set; }
        /// <summary>How the overlay's colours are written to the screen; see <see cref="OverlayColorSpace"/>.</summary>
        OverlayColorSpace ColorSpace { get; set; }
        /// <summary>How the game's input is held back while the overlay is open; see <see cref="OverlayInputBlocking"/>.</summary>
        OverlayInputBlocking InputBlocking { get; set; }
    }

    /// <summary>What the overlay asks of the game side.</summary>
    public interface IOverlayPlatform
    {
        /// <summary>Opens a file in its default program, or a folder in Explorer.</summary>
        void OpenPath(string path);
        string ModVersion { get; }
        string GameDescription { get; }
        string BepInExVersion { get; }
        /// <summary>False when a way of blocking game input failed, so the game may react to input while the overlay is open.</summary>
        bool InputBlockingWorks { get; }
        /// <summary>How game input is blocked right now (for the Settings tab).</summary>
        string InputBlockingStatus { get; }
        /// <summary>What the renderer does with colours right now, and why (for the Settings tab).</summary>
        string ColorSpaceStatus { get; }
    }

    /// <summary>
    /// The overlay's colours are sRGB values, like ImGui's. Whether they must be converted to linear before drawing
    /// depends on the surface the overlay ends up on: one that encodes linear values to sRGB as it writes them needs
    /// linear input; one that stores values as written needs the sRGB values unchanged.
    /// </summary>
    public enum OverlayInputBlocking
    {
        /// <summary>The game's own input modes when ReConfig knows the game, otherwise every generic way that applies (Input System, legacy Input Manager, Rewired), and the cursor freed.</summary>
        Auto,
        /// <summary>Only free the cursor; the game still sees keys and clicks.</summary>
        CursorOnly,
        /// <summary>Touch neither the game's input nor the cursor.</summary>
        Off,
    }

    public enum OverlayColorSpace
    {
        /// <summary>Test the screen once (and after a resolution change) and pick Gamma or Linear.</summary>
        Auto,
        /// <summary>Draw the sRGB colours unchanged.</summary>
        Gamma,
        /// <summary>Convert the colours to linear (for a surface that encodes to sRGB on write).</summary>
        Linear,
    }

    public enum LogLevel
    {
        Debug,
        Info,
        Message,
        Warning,
        Error,
        Fatal,
    }

    public struct LogLine
    {
        public LogLevel Level;
        public string Source;
        public string Text;
    }

    /// <summary>The newest BepInEx log lines, for the Log tab. Thread-safe: BepInEx logs from any thread.</summary>
    public sealed class LogBuffer
    {
        private readonly LogLine[] _lines;
        private int _start;
        private int _count;
        private readonly object _lock = new object();
        public int Version { get; private set; }

        public LogBuffer(int capacity = 2000)
        {
            _lines = new LogLine[capacity];
        }

        public void Add(LogLevel level, string source, string text)
        {
            if (text == null) return;
            lock (_lock)
            {
                foreach (var part in text.Replace("\r\n", "\n").Split(new[] { '\n' }))
                {
                    var i = (_start + _count) % _lines.Length;
                    _lines[i] = new LogLine { Level = level, Source = source ?? "", Text = part };
                    if (_count < _lines.Length) _count++;
                    else _start = (_start + 1) % _lines.Length;
                }
                Version++;
            }
        }

        public void Clear()
        {
            lock (_lock)
            {
                _start = 0;
                _count = 0;
                Version++;
            }
        }

        public List<LogLine> Snapshot()
        {
            lock (_lock)
            {
                var l = new List<LogLine>(_count);
                for (var i = 0; i < _count; i++) l.Add(_lines[(_start + i) % _lines.Length]);
                return l;
            }
        }
    }
}
