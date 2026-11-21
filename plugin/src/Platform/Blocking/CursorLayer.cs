using System;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace ReConfig.Platform.Blocking
{
    /// <summary>
    /// Frees the cursor while the overlay is open, and keeps the game from locking or hiding it again.
    /// </summary>
    /// <remarks>
    /// The setters of <see cref="Cursor.lockState"/> and <see cref="Cursor.visible"/> are patched (as UnityExplorer
    /// does): while blocking, a value the game sets is remembered instead of applied, and put back on release, so the
    /// cursor ends up the way the game last asked for, even if it changed its mind while the overlay was open (a
    /// match ending, a menu opening). If the patch can't be applied, the cursor is freed again every frame instead,
    /// and restored to what it was when the overlay opened.
    /// </remarks>
    internal sealed class CursorLayer : IBlockLayer
    {
        private static bool s_blocking;
        private static bool s_self;
        private static CursorLockMode s_wantedLock;
        private static bool s_wantedVisible;

        private readonly Harmony _harmony;
        private readonly ManualLogSource _log;
        private bool _patchTried;
        private bool _patched;

        public CursorLayer(Harmony harmony, ManualLogSource log)
        {
            _harmony = harmony;
            _log = log;
        }

        public string Name => _patched ? "cursor (freed, game's changes kept for later)" : "cursor (freed every frame)";

        public bool Engage()
        {
            if (!_patchTried)
            {
                _patchTried = true;
                _patched = TryPatch();
            }
            s_wantedLock = Cursor.lockState;
            s_wantedVisible = Cursor.visible;
            s_blocking = true;
            Free();
            return true;
        }

        public void Maintain() => Free();

        public void Release()
        {
            if (!s_blocking) return;
            s_blocking = false;
            Set(s_wantedLock, s_wantedVisible);
        }

        private static void Free() => Set(CursorLockMode.None, true);

        private static void Set(CursorLockMode lockState, bool visible)
        {
            s_self = true;
            try
            {
                if (Cursor.lockState != lockState) Cursor.lockState = lockState;
                if (Cursor.visible != visible) Cursor.visible = visible;
            }
            finally
            {
                s_self = false;
            }
        }

        private bool TryPatch()
        {
            try
            {
                var lockSetter = AccessTools.PropertySetter(typeof(Cursor), nameof(Cursor.lockState));
                var visibleSetter = AccessTools.PropertySetter(typeof(Cursor), nameof(Cursor.visible));
                if (lockSetter == null || visibleSetter == null) return false;
                _harmony.Patch(lockSetter, new HarmonyMethod(typeof(CursorLayer), nameof(LockStatePrefix)));
                _harmony.Patch(visibleSetter, new HarmonyMethod(typeof(CursorLayer), nameof(VisiblePrefix)));
                return true;
            }
            catch (Exception e)
            {
                _log.LogWarning("Couldn't watch the game's cursor changes (" + e.GetType().Name + ": " + e.Message + "); the cursor is freed every frame instead.");
                return false;
            }
        }

        // Parameter names must match the setters' ("value").
        private static bool LockStatePrefix(CursorLockMode value)
        {
            if (!s_blocking || s_self) return true;
            s_wantedLock = value;
            return false;
        }

        private static bool VisiblePrefix(bool value)
        {
            if (!s_blocking || s_self) return true;
            s_wantedVisible = value;
            return false;
        }
    }
}
