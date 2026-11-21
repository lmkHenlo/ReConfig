using System;
using System.Diagnostics;
using System.IO;
using BepInEx;
using BepInEx.Logging;
using ReConfig.Config;
using ReConfig.Overlay;
using ReConfig.Platform;
using ReConfig.Platform.Blocking;
using ReConfig.UI;
using ReConfig.UI.Fonts;
using UnityEngine;

namespace ReConfig
{
    /// <summary>
    /// ReConfig's entry point. Owns the overlay: reads input from OnGUI's events and draws in OnGUI's repaint, blocks
    /// game input while the overlay is open, and finds config files once every plugin has loaded (Start).
    /// </summary>
    [BepInPlugin(Guid, Name, Version)]
    public sealed class Plugin : BaseUnityPlugin, IOverlayPlatform
    {
        public const string Guid = "com.reconfig";
        public const string Name = "ReConfig";
        public const string Version = "0.1.0";

        /// <summary>After closing, game input comes back once every key and button is up (so the key that closed the
        /// overlay isn't also seen by the game), or after this long at most.</summary>
        private const float ReleaseTimeout = 0.5f;

        internal static ManualLogSource Log;

        private Settings _settings;
        private FontAtlas _atlas;
        private Gui _gui;
        private ConfigCatalog _catalog;
        private OverlayHost _host;
        private UnityRenderer _renderer;
        private ImguiInput _input;
        private InputBlocker _blocker;
        private LogBuffer _logBuffer;
        private LogCapture _logCapture;
        private System.Collections.Generic.List<FontSource> _fontSources;
        private float _fontSize;
        private float _nextExternalCheck;
        private bool _broken;
        private bool _started;
        private bool _releasePending;
        private int _closedFrame;
        private float _closedTime;

        private void Awake()
        {
            Log = Logger;
            useGUILayout = false;
            try
            {
                _settings = new Settings(Config);
                _logBuffer = new LogBuffer();
                _logCapture = new LogCapture(_logBuffer);
                _logCapture.LoadExisting();
                BepInEx.Logging.Logger.Listeners.Add(_logCapture);

                SafeFile.BackupDirectory = Path.Combine(Path.Combine(Paths.CachePath, Name), "backups");
                SafeFile.LogWarning = s => Log.LogWarning(s);
                ConfigSource.ValidateKeyboardShortcut = ImguiInput.ValidateShortcut;

                _fontSources = FontLoader.Load(Log);
                if (_fontSources.Count == 0) throw new InvalidOperationException("no font could be loaded");
                _atlas = new FontAtlas();
                _gui = new Gui(_atlas);
                _input = new ImguiInput();
                _blocker = new InputBlocker(Guid, Log) { Mode = _settings.InputBlocking };
                _catalog = new ConfigCatalog(Paths.ConfigPath, () => Discovery.LiveSources(Guid, Log));
                _host = new OverlayHost(_gui, _catalog, _settings, this, _logBuffer);
                _renderer = new UnityRenderer(Log) { Requested = _settings.ColorSpace };
                if (!_renderer.Init(out var error)) throw new InvalidOperationException("the overlay can't be drawn: " + error);

                Log.LogInfo(Name + " " + Version + " loaded (drawing with " + _renderer.ShaderName + "). Press " + _settings.OverlayKey + " to open the overlay.");
            }
            catch (Exception e)
            {
                _broken = true;
                Log.LogError(Name + " couldn't start: " + e);
            }
        }

        private void Start()
        {
            // Every plugin's Awake has run by now, so their config files exist and are bound.
            if (_broken) return;
            try
            {
                _catalog.Rescan();
                var errors = 0;
                foreach (var s in _catalog.Sources)
                {
                    if (s.Error != null)
                    {
                        errors++;
                        Log.LogWarning(s.FilePath + ": " + s.Error);
                    }
                    foreach (var w in s.Warnings) Log.LogWarning(s.FilePath + ": " + w);
                }
                Log.LogInfo("Found " + _catalog.Sources.Count + " config files (" + (_catalog.Sources.Count - errors) + " readable) and " + _catalog.OtherFiles.Count + " other files in " + Paths.ConfigPath + ".");
                if (_settings.ShowSplash) _host.ShowSplash(Time.realtimeSinceStartup, 12);
                _started = true;
            }
            catch (Exception e)
            {
                _broken = true;
                Log.LogError(Name + " couldn't read the config files: " + e);
            }
        }

        private void Update()
        {
            if (_broken || !_started) return;
            try
            {
                if (_releasePending && Time.frameCount > _closedFrame &&
                    (!_input.AnythingHeld || Time.realtimeSinceStartup - _closedTime >= ReleaseTimeout))
                {
                    _releasePending = false;
                    _blocker.Release();
                }

                var mode = _settings.InputBlocking;
                if (mode != _blocker.Mode)
                {
                    _blocker.Mode = mode;
                    if (_blocker.Blocking)
                    {
                        _blocker.Release();
                        _blocker.Block();
                    }
                }

                if (_host.IsOpen)
                {
                    if (Time.realtimeSinceStartup >= _nextExternalCheck)
                    {
                        _nextExternalCheck = Time.realtimeSinceStartup + 1f;
                        foreach (var s in _catalog.Sources) s.CheckForExternalChanges();
                    }
                    if (_gui.ActiveId == 0) _settings.Flush();
                }
                _blocker.Maintain();
            }
            catch (Exception e)
            {
                Fail("Update", e);
            }
        }

        private void LateUpdate()
        {
            // The game can lock the cursor during its Update (photo mode, for one).
            if (_blocker != null && !_broken) _blocker.MaintainCursor();
        }

        private void OnApplicationFocus(bool focused)
        {
            // Key and button releases that happen while the game is in the background never arrive.
            if (!focused) _input?.Reset();
        }

        private void Toggle()
        {
            if (_host.IsOpen)
            {
                _host.Close();
                _settings.Flush();
                _releasePending = true;
                _closedFrame = Time.frameCount;
                _closedTime = Time.realtimeSinceStartup;
            }
            else
            {
                _host.Open();
                _releasePending = false;
                if (!_blocker.Blocking) _blocker.Block();
            }
        }

        private void OnGUI()
        {
            if (_broken || !_started) return;
            var e = Event.current;
            try
            {
                GUI.depth = -1000;
                if (e.type != EventType.Repaint && e.type != EventType.Layout)
                {
                    HandleEvent(e);
                    return;
                }
                _input.Handle(e);
                if (e.type != EventType.Repaint) return;

                var now = Time.realtimeSinceStartup;
                if (!_host.NeedsFrame(now))
                {
                    _input.EndFrame();
                    return;
                }
                var colorSpace = _settings.ColorSpace;
                if (colorSpace != _renderer.Requested)
                {
                    _renderer.Requested = colorSpace;
                    if (colorSpace == OverlayColorSpace.Auto) _renderer.Retest();
                }
                var size = _host.TargetFontSize(Screen.height);
                if (size != _fontSize)
                {
                    if (_fontSize > 0f) _atlas.Clear();
                    _gui.SetFont(new UI.Fonts.Font(_atlas, _fontSources, size));
                    _fontSize = size;
                }
                _input.Apply(_gui.IO, _host.IsOpen);
                _gui.NewFrame();
                _host.Frame(now);
                _renderer.Render(_gui.Render());
            }
            catch (Exception ex)
            {
                Fail("drawing", ex);
            }
        }

        /// <summary>One input event: the overlay key and Esc open and close the overlay; while open, the overlay takes every input event.</summary>
        private void HandleEvent(Event e)
        {
            var typing = _gui.ActiveId != 0;
            if (e.type == EventType.KeyDown && e.keyCode != KeyCode.None && !typing)
            {
                var toggle = _input.IsShortcutPress(e, _settings.OverlayKey) ||
                             (_host.IsOpen && e.keyCode == KeyCode.Escape && !_input.IsHeld(KeyCode.Escape) && !_gui.IsAnyPopupOpen);
                if (toggle)
                {
                    _input.Handle(e);
                    Toggle();
                    e.Use();
                    return;
                }
            }
            _input.Handle(e);
            // Other OnGUI code (other mods' windows) doesn't see input meant for the overlay.
            if (_host.IsOpen && ImguiInput.IsInputEvent(e.type)) e.Use();
        }

        private void Fail(string where, Exception e)
        {
            Log.LogError(Name + " stopped after an error while " + where + ": " + e);
            _broken = true;
            try
            {
                _host?.Close();
                _blocker?.Release();
            }
            catch
            {
                // Already failing.
            }
        }

        private void OnApplicationQuit()
        {
            Shutdown();
        }

        private void OnDestroy()
        {
            Shutdown();
            _renderer?.Dispose();
            _blocker?.Dispose();
            if (_logCapture != null) BepInEx.Logging.Logger.Listeners.Remove(_logCapture);
        }

        private void Shutdown()
        {
            try
            {
                if (_host != null && _host.IsOpen) _host.Close();
                _releasePending = false;
                _blocker?.Release();
                _catalog?.CommitAll();
                _settings?.Flush();
            }
            catch (Exception e)
            {
                Log?.LogWarning("While closing: " + e.Message);
            }
        }

        // ================================================================================================ IOverlayPlatform

        void IOverlayPlatform.OpenPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception)
            {
                Application.OpenURL("file:///" + path.Replace('\\', '/'));
            }
        }

        string IOverlayPlatform.ModVersion => Version;
        string IOverlayPlatform.GameDescription => Application.productName + " " + Application.version + ", Unity " + Application.unityVersion;
        string IOverlayPlatform.BepInExVersion => typeof(BepInEx.Bootstrap.Chainloader).Assembly.GetName().Version.ToString();
        bool IOverlayPlatform.InputBlockingWorks => _blocker == null || _blocker.Works;
        string IOverlayPlatform.InputBlockingStatus => _blocker != null ? _blocker.Status : "";
        string IOverlayPlatform.ColorSpaceStatus => _renderer != null ? _renderer.ColorSpaceStatus : "";
    }
}
