using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using HarmonyLib;
using ReConfig.Overlay;

namespace ReConfig.Platform.Blocking
{
    /// <summary>
    /// Keeps the game from reacting to keyboard and mouse while the overlay is open, with whichever layers fit the
    /// game. Chosen when the overlay first opens (every plugin and input package is loaded by then) and again when the
    /// setting changes:
    /// <list type="bullet">
    /// <item>Auto: a game's own layer if ReConfig knows the game (Super Battle Golf); otherwise every generic layer that
    /// applies: the Input System package, the legacy Input Manager, Rewired. The cursor is freed in every case.</item>
    /// <item>CursorOnly: only the cursor is freed; the game still sees keys and clicks.</item>
    /// <item>Off: nothing is touched.</item>
    /// </list>
    /// A layer that throws is dropped (and logged) without affecting the others or the overlay.
    /// </summary>
    internal sealed class InputBlocker : IDisposable
    {
        private readonly ManualLogSource _log;
        private readonly Harmony _harmony;
        private readonly List<IBlockLayer> _layers = new List<IBlockLayer>();
        private readonly List<IBlockLayer> _engaged = new List<IBlockLayer>();
        private readonly HashSet<IBlockLayer> _failed = new HashSet<IBlockLayer>();
        private CursorLayer _cursor;
        private LegacyInputLayer _legacy;
        private OverlayInputBlocking? _chosenFor;

        public InputBlocker(string harmonyId, ManualLogSource log)
        {
            _log = log;
            _harmony = new Harmony(harmonyId);
        }

        public OverlayInputBlocking Mode { get; set; }
        public bool Blocking { get; private set; }

        /// <summary>False when a layer failed, so the game may react to some input while the overlay is open.</summary>
        public bool Works => _failed.Count == 0;

        /// <summary>What is used, for the Settings tab.</summary>
        public string Status
        {
            get
            {
                if (_chosenFor == null) return "Chosen when the overlay first opens.";
                if (_layers.Count == 0) return "Not blocking: the game sees every key and click while the overlay is open.";
                var working = _layers.Where(l => !_failed.Contains(l)).Select(l => l.Name).ToArray();
                var failed = _layers.Where(l => _failed.Contains(l)).Select(l => l.Name).ToArray();
                var s = working.Length > 0 ? "Using: " + string.Join("; ", working) + "." : "Nothing usable.";
                if (Mode == OverlayInputBlocking.CursorOnly) s += " The game still sees keys and clicks.";
                if (failed.Length > 0) s += " Failed: " + string.Join("; ", failed) + " (see the log).";
                return s;
            }
        }

        public void Block()
        {
            if (_chosenFor != Mode) Choose();
            Blocking = true;
            foreach (var layer in _layers)
            {
                if (_failed.Contains(layer)) continue;
                Run(layer, () =>
                {
                    if (layer.Engage()) _engaged.Add(layer);
                });
            }
        }

        /// <summary>Every frame while blocking (from Update). Layers that couldn't engage yet try again.</summary>
        public void Maintain()
        {
            if (!Blocking) return;
            foreach (var layer in _layers)
            {
                if (_failed.Contains(layer) || layer == _cursor) continue;
                if (_engaged.Contains(layer)) Run(layer, layer.Maintain);
                else
                    Run(layer, () =>
                    {
                        if (layer.Engage()) _engaged.Add(layer);
                    });
            }
        }

        /// <summary>Every frame while blocking, from LateUpdate (after the game's Update may have locked the cursor).</summary>
        public void MaintainCursor()
        {
            if (Blocking && _cursor != null && _engaged.Contains(_cursor) && !_failed.Contains(_cursor)) Run(_cursor, _cursor.Maintain);
        }

        public void Release()
        {
            if (!Blocking) return;
            Blocking = false;
            // Cursor first, so a game layer that sets the cursor itself (Super Battle Golf's) has the last word.
            if (_cursor != null && _engaged.Contains(_cursor)) Run(_cursor, _cursor.Release);
            foreach (var layer in _engaged.ToArray())
                if (layer != _cursor && !_failed.Contains(layer)) Run(layer, layer.Release);
            _engaged.Clear();
        }

        public void Dispose()
        {
            Release();
            try
            {
                _harmony.UnpatchSelf();
            }
            catch (Exception)
            {
                // Shutting down.
            }
        }

        private void Choose()
        {
            Release();
            _layers.Clear();
            _failed.Clear();
            _chosenFor = Mode;
            if (Mode == OverlayInputBlocking.Off)
            {
                _log.LogInfo("Game input isn't blocked while the overlay is open (setting: Off).");
                return;
            }
            if (Mode == OverlayInputBlocking.Auto)
            {
                IBlockLayer game = TryCreate(SuperBattleGolfLayer.TryCreate);
                if (game != null) _layers.Add(game);
                else
                {
                    var inputSystem = TryCreate(InputSystemLayer.TryCreate);
                    if (inputSystem != null) _layers.Add(inputSystem);
                    if (LegacyInputLayer.IsActive()) _layers.Add(_legacy ?? (_legacy = new LegacyInputLayer(_harmony, _log)));
                    var rewired = TryCreate(RewiredLayer.TryCreate);
                    if (rewired != null) _layers.Add(rewired);
                }
            }
            _layers.Add(_cursor ?? (_cursor = new CursorLayer(_harmony, _log)));
            _log.LogInfo("Blocking game input while the overlay is open with: " + string.Join("; ", _layers.Select(l => l.Name).ToArray()) + ".");
        }

        private T TryCreate<T>(Func<T> create) where T : class
        {
            try
            {
                return create();
            }
            catch (Exception e)
            {
                _log.LogWarning("Couldn't set up " + typeof(T).Name + ": " + e.Message);
                return null;
            }
        }

        private void Run(IBlockLayer layer, Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                if (e is System.Reflection.TargetInvocationException && e.InnerException != null) e = e.InnerException;
                _failed.Add(layer);
                _engaged.Remove(layer);
                _log.LogWarning("Stopped using " + layer.Name + " to block game input (" + e.GetType().Name + ": " + e.Message + "). The overlay still works; the game may react to some input while it's open.");
            }
        }
    }
}
