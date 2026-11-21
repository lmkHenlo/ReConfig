using System;
using System.Reflection;

namespace ReConfig.Platform.Blocking
{
    /// <summary>
    /// Super Battle Golf's own input modes, used instead of the generic layers in that game. The game's InputManager
    /// has a SteamOverlay mode that turns off every action map and the menus' input module; the game sets it only from
    /// the Steam overlay event (GameManager.IsSteamOverlayActive), so using it never fights the game. (Its
    /// ForceDisabled mode isn't used: the game sets and clears that itself around course loads.) On release the
    /// cursor is set back through the game's CursorManager, to the lock state the game wants now.
    /// </summary>
    /// <remarks>
    /// Found by reflection (InputManager, InputMode, GameManager and CursorManager in the game's GameAssembly.dll), so
    /// ReConfig neither needs the game to build nor fails in other games. If a game update renames them, the layer
    /// isn't created and the generic layers are used.
    /// </remarks>
    internal sealed class SuperBattleGolfLayer : IBlockLayer
    {
        private const int SteamOverlayMode = 2048;

        private readonly PropertyInfo _controls;
        private readonly PropertyInfo _modeMask;
        private readonly MethodInfo _enableMode;
        private readonly MethodInfo _disableMode;
        private readonly PropertyInfo _steamOverlayActive;
        private readonly PropertyInfo _cursorLocked;
        private readonly MethodInfo _setCursorLock;
        private readonly object _steamOverlay;
        private bool _owns;

        private SuperBattleGolfLayer(Assembly game)
        {
            const BindingFlags S = BindingFlags.Public | BindingFlags.Static;
            var inputManager = game.GetType("InputManager");
            var inputMode = game.GetType("InputMode");
            var gameManager = game.GetType("GameManager");
            var cursorManager = game.GetType("CursorManager");
            if (inputManager == null || inputMode == null || gameManager == null || cursorManager == null || !inputMode.IsEnum) return;
            if (!Enum.IsDefined(inputMode, "SteamOverlay") || Convert.ToInt32(Enum.Parse(inputMode, "SteamOverlay")) != SteamOverlayMode) return;
            _steamOverlay = Enum.Parse(inputMode, "SteamOverlay");
            _controls = inputManager.GetProperty("Controls", S);
            _modeMask = inputManager.GetProperty("CurrentModeMask", S);
            _enableMode = inputManager.GetMethod("EnableMode", S, null, new[] { inputMode }, null);
            _disableMode = inputManager.GetMethod("DisableMode", S, null, new[] { inputMode }, null);
            _steamOverlayActive = gameManager.GetProperty("IsSteamOverlayActive", S);
            _cursorLocked = cursorManager.GetProperty("CursorLocked", S);
            _setCursorLock = cursorManager.GetMethod("SetCursorLock", S, null, new[] { typeof(bool) }, null);
        }

        private bool Complete =>
            _steamOverlay != null && _controls != null && _modeMask != null && _enableMode != null && _disableMode != null &&
            _steamOverlayActive != null && _cursorLocked != null && _setCursorLock != null;

        /// <summary>The layer when running in Super Battle Golf, otherwise null.</summary>
        public static SuperBattleGolfLayer TryCreate()
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var name = asm.GetName().Name;
                if (name != "GameAssembly" && name != "Assembly-CSharp") continue;
                SuperBattleGolfLayer layer;
                try
                {
                    layer = new SuperBattleGolfLayer(asm);
                }
                catch (Exception)
                {
                    continue;
                }
                if (layer.Complete) return layer;
            }
            return null;
        }

        public string Name => "Super Battle Golf's input modes";

        public bool Engage()
        {
            if (_controls.GetValue(null, null) == null) return false; // not set up yet (very early in start-up)
            if (!HasSteamOverlayMode())
            {
                _enableMode.Invoke(null, new[] { _steamOverlay });
                _owns = true;
            }
            return true;
        }

        /// <summary>Puts the mode back if the Steam overlay closing cleared it.</summary>
        public void Maintain()
        {
            if (_controls.GetValue(null, null) == null) return;
            if (!_owns)
            {
                Engage();
                return;
            }
            if (!HasSteamOverlayMode()) _enableMode.Invoke(null, new[] { _steamOverlay });
        }

        public void Release()
        {
            if (_controls.GetValue(null, null) == null) return;
            if (_owns)
            {
                _owns = false;
                if (!(bool)_steamOverlayActive.GetValue(null, null)) _disableMode.Invoke(null, new[] { _steamOverlay });
            }
            // The game's own cursor state (the overlay freed the cursor while open).
            _setCursorLock.Invoke(null, new[] { _cursorLocked.GetValue(null, null) });
        }

        private bool HasSteamOverlayMode() => (Convert.ToInt32(_modeMask.GetValue(null, null)) & SteamOverlayMode) != 0;
    }
}
