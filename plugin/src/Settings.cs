using System;
using BepInEx.Configuration;
using ReConfig.Overlay;
using ReConfig.UI;

namespace ReConfig
{
    /// <summary>
    /// ReConfig's own settings (BepInEx/config/com.reconfig.cfg), edited on the overlay's Settings
    /// tab or in r2modman. Layout values that change while dragging are held in memory and written when the drag ends.
    /// </summary>
    internal sealed class Settings : IOverlaySettings
    {
        private readonly ConfigEntry<KeyboardShortcut> _overlayKey;
        private readonly ConfigEntry<bool> _showSplash;
        private readonly ConfigEntry<bool> _showDescriptions;
        private readonly ConfigEntry<bool> _showAdvanced;
        private readonly ConfigEntry<float> _fontScale;
        private readonly ConfigEntry<float> _alpha;
        private readonly ConfigEntry<float> _frameRounding;
        private readonly ConfigEntry<string> _accent;
        private readonly ConfigEntry<float> _panelWidth;
        private readonly ConfigEntry<float> _editorHeight;
        private readonly ConfigEntry<bool> _panelDocked;
        private readonly ConfigEntry<float> _panelX;
        private readonly ConfigEntry<float> _panelY;
        private readonly ConfigEntry<float> _panelHeight;
        private readonly ConfigEntry<OverlayColorSpace> _colorSpace;
        private readonly ConfigEntry<OverlayInputBlocking> _inputBlocking;

        private float? _panelWidthPending;
        private float? _editorHeightPending;
        private float? _panelXPending;
        private float? _panelYPending;
        private float? _panelHeightPending;

        public Settings(ConfigFile config)
        {
            _overlayKey = config.Bind("General", "OverlayKey", new KeyboardShortcut(UnityEngine.KeyCode.End),
                "Key that opens and closes the overlay. End by default: ReShade uses Home, so with ReShade installed one key doesn't open both. Modifiers can be added, e.g. \"F1 + LeftControl\".");
            _showSplash = config.Bind("General", "ShowSplash", true,
                "Show the start-up bar with the overlay key at the top-left when the game starts.");
            _showDescriptions = config.Bind("Overlay", "ShowDescriptions", false,
                "Show each setting's description under it. Off = hover a setting to see it.");
            _showAdvanced = config.Bind("Overlay", "ShowAdvanced", false,
                "Show settings that mods mark as advanced (ConfigurationManager's IsAdvanced).");
            _fontScale = config.Bind("Overlay", "FontScale", 0f, new ConfigDescription(
                "Text size as a multiple of 13 px. 0 = automatic, like ReShade: 1 below 1440p, 1.5 from 1440p, 2 from 2160p. Ctrl + mouse wheel over the overlay changes it.",
                new AcceptableValueRange<float>(0f, 4f)));
            _alpha = config.Bind("Overlay", "Alpha", 1f, new ConfigDescription(
                "Opacity of the whole overlay (ReShade's Global alpha).", new AcceptableValueRange<float>(0.1f, 1f)));
            _frameRounding = config.Bind("Overlay", "FrameRounding", 0f, new ConfigDescription(
                "Corner rounding of frames, buttons and windows, in pixels (ReShade's Frame rounding).", new AcceptableValueRange<float>(0f, 12f)));
            _accent = config.Bind("Overlay", "AccentColor", "D51717FF",
                "Accent colour as RRGGBBAA hex (alpha is ignored). D51717FF = red (default); F06464FF = soft red (ReShade's blue turned red); 6496F0FF = ReShade's blue.");
            _inputBlocking = config.Bind("General", "BlockGameInput", OverlayInputBlocking.Auto,
                "Keeps the game from reacting to keyboard and mouse while the overlay is open. Auto uses the game's own input modes when ReConfig knows the game, " +
                "otherwise whatever the game uses (the Input System package, the legacy Input Manager, Rewired), and frees the cursor. " +
                "CursorOnly only frees the cursor (the game still sees keys and clicks). Off touches neither.");
            _colorSpace = config.Bind("Overlay", "ColorSpace", OverlayColorSpace.Auto,
                "How the overlay's colours are written to the screen. Auto tests the screen when the overlay first draws (and after a resolution change). " +
                "Gamma draws the colours unchanged; Linear converts them for a screen that converts back. If the overlay looks much too dark (near-black background, deep red), choose Gamma; if it looks washed out, choose Linear.");
            _panelWidth = config.Bind("Layout", "PanelWidth", 0.35f, new ConfigDescription(
                "Width of the overlay panel as a fraction of the screen (ReShade docks it at 0.35). Drag the panel's right edge to change it.",
                new AcceptableValueRange<float>(0.15f, 0.9f)));
            _panelDocked = config.Bind("Layout", "PanelDocked", true,
                "true: the panel is docked on the left at full height, like ReShade's. false: it is a window you can move (drag its title bar or a tab) and resize (drag its right edge, bottom edge or corner). " +
                "Dragging the docked panel's title bar undocks it. Dropping it on the left edge of the screen, double-clicking the empty part of the title bar or the menu at its top-left docks it again.");
            _panelX = config.Bind("Layout", "PanelX", 0.1f, new ConfigDescription(
                "Left edge of the undocked panel, as a fraction of the screen width.", new AcceptableValueRange<float>(-1f, 1f)));
            _panelY = config.Bind("Layout", "PanelY", 0.1f, new ConfigDescription(
                "Top edge of the undocked panel, as a fraction of the screen height.", new AcceptableValueRange<float>(0f, 1f)));
            _panelHeight = config.Bind("Layout", "PanelHeight", 0.75f, new ConfigDescription(
                "Height of the undocked panel, as a fraction of the screen height.", new AcceptableValueRange<float>(0.15f, 1f)));
            _editorHeight = config.Bind("Layout", "EditorHeight", 0f, new ConfigDescription(
                "Height in pixels of the settings editor on the Home tab. 0 = automatic. Drag the bar above it to change it.",
                new AcceptableValueRange<float>(0f, 4000f)));
        }

        public string OverlayKey
        {
            get => _overlayKey.Value.Serialize();
            set => _overlayKey.Value = KeyboardShortcut.Deserialize(value ?? "");
        }

        public bool ShowSplash { get => _showSplash.Value; set => _showSplash.Value = value; }
        public bool ShowDescriptions { get => _showDescriptions.Value; set => _showDescriptions.Value = value; }
        public bool ShowAdvanced { get => _showAdvanced.Value; set => _showAdvanced.Value = value; }
        public float FontScale { get => _fontScale.Value; set => _fontScale.Value = value; }
        public float Alpha { get => _alpha.Value; set => _alpha.Value = value; }
        public float FrameRounding { get => _frameRounding.Value; set => _frameRounding.Value = (float)Math.Round(value); }
        public string AccentColor { get => _accent.Value; set => _accent.Value = value; }
        public float PanelWidth { get => _panelWidthPending ?? _panelWidth.Value; set => _panelWidthPending = value; }
        public float EditorHeight { get => _editorHeightPending ?? _editorHeight.Value; set => _editorHeightPending = value; }
        public bool PanelDocked { get => _panelDocked.Value; set => _panelDocked.Value = value; }
        public float PanelX { get => _panelXPending ?? _panelX.Value; set => _panelXPending = value; }
        public float PanelY { get => _panelYPending ?? _panelY.Value; set => _panelYPending = value; }
        public float PanelHeight { get => _panelHeightPending ?? _panelHeight.Value; set => _panelHeightPending = value; }
        public OverlayColorSpace ColorSpace { get => _colorSpace.Value; set => _colorSpace.Value = value; }
        public OverlayInputBlocking InputBlocking { get => _inputBlocking.Value; set => _inputBlocking.Value = value; }

        /// <summary>Writes layout values once nothing is being dragged.</summary>
        public void Flush()
        {
            if (_panelWidthPending.HasValue)
            {
                _panelWidth.Value = (float)Math.Round(_panelWidthPending.Value, 3);
                _panelWidthPending = null;
            }
            if (_editorHeightPending.HasValue)
            {
                _editorHeight.Value = (float)Math.Round(_editorHeightPending.Value);
                _editorHeightPending = null;
            }
            if (_panelXPending.HasValue)
            {
                _panelX.Value = (float)Math.Round(_panelXPending.Value, 4);
                _panelXPending = null;
            }
            if (_panelYPending.HasValue)
            {
                _panelY.Value = (float)Math.Round(_panelYPending.Value, 4);
                _panelYPending = null;
            }
            if (_panelHeightPending.HasValue)
            {
                _panelHeight.Value = (float)Math.Round(_panelHeightPending.Value, 4);
                _panelHeightPending = null;
            }
        }
    }
}
