using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace ReConfig.Platform.Blocking
{
    /// <summary>
    /// Blocks Unity's legacy Input Manager (UnityEngine.Input): while blocking, key, button, axis and mouse-button
    /// queries answer "nothing pressed", typed text is empty and the wheel is still. The menus' uGUI input module reads
    /// the same calls, so clicks on the game's menus are blocked too. The mouse position isn't touched.
    /// </summary>
    /// <remarks>
    /// The methods are found by name at run time and patched once, on first use, with prefixes that only act while
    /// blocking. Both the public methods and the internal calls they wrap (GetKeyInt and so on) are patched, so a
    /// caller the JIT compiled with the public method inlined is caught too. Other mods' hotkeys
    /// (BepInEx's KeyboardShortcut.IsDown reads this API) are blocked as well while the overlay is open.
    /// The Input class is looked up by name: it is in UnityEngine.CoreModule in Unity 2018.4 and in
    /// UnityEngine.InputLegacyModule in Unity 6, so a compile-time reference would tie ReConfig to one or the other.
    /// </remarks>
    internal sealed class LegacyInputLayer : IBlockLayer
    {
        private static bool s_blocking;

        private static readonly string[] BoolPrefixes = { "GetKey", "GetButton", "GetMouseButton" };
        private static readonly string[] BoolProperties = { "get_anyKey", "get_anyKeyDown" };
        private static readonly string[] FloatMethods = { "GetAxis", "GetAxisRaw" };

        private readonly Harmony _harmony;
        private readonly ManualLogSource _log;
        private bool _patchTried;
        private int _patchedCount;

        public LegacyInputLayer(Harmony harmony, ManualLogSource log)
        {
            _harmony = harmony;
            _log = log;
        }

        public string Name => "legacy Input Manager (" + _patchedCount + " methods)";

        /// <summary>
        /// False when the game turned the Input Manager off (Input System only): its calls then throw, and nothing
        /// reads it, so there's nothing to block.
        /// </summary>
        public static bool IsActive()
        {
            var input = InputType();
            var getKey = input?.GetMethod("GetKey", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(KeyCode) }, null);
            if (getKey == null) return false;
            try
            {
                getKey.Invoke(null, new object[] { KeyCode.None });
                return true;
            }
            catch (Exception)
            {
                // InvalidOperationException (wrapped by Invoke) when the Input Manager is off; anything else also
                // means it can't be used.
                return false;
            }
        }

        private static Type InputType()
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var n = asm.GetName().Name;
                if (n != "UnityEngine.InputLegacyModule" && n != "UnityEngine.CoreModule" && n != "UnityEngine") continue;
                var t = asm.GetType("UnityEngine.Input");
                if (t != null) return t;
            }
            return null;
        }

        public bool Engage()
        {
            if (!_patchTried)
            {
                _patchTried = true;
                _patchedCount = Patch();
            }
            if (_patchedCount == 0) return false;
            s_blocking = true;
            return true;
        }

        public void Maintain()
        {
        }

        public void Release() => s_blocking = false;

        private int Patch()
        {
            var count = 0;
            var failed = new List<string>();
            var input = InputType();
            if (input == null) return 0;
            foreach (var m in input.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                var prefix = PrefixFor(m);
                if (prefix == null) continue;
                try
                {
                    _harmony.Patch(m, new HarmonyMethod(typeof(LegacyInputLayer), prefix));
                    count++;
                }
                catch (Exception e)
                {
                    failed.Add(m.Name + " (" + e.GetType().Name + ")");
                }
            }
            if (failed.Count > 0) _log.LogWarning("Couldn't block some legacy input calls: " + string.Join(", ", failed.ToArray()) + ".");
            return count;
        }

        private static string PrefixFor(MethodInfo m)
        {
            var name = m.Name;
            var ret = m.ReturnType;
            if (m.IsGenericMethodDefinition || name.EndsWith("_Injected", StringComparison.Ordinal)) return null;
            if (ret == typeof(bool))
            {
                foreach (var p in BoolPrefixes)
                    if (name.StartsWith(p, StringComparison.Ordinal)) return nameof(BoolPrefix);
                if (Array.IndexOf(BoolProperties, name) >= 0) return nameof(BoolPrefix);
                return null;
            }
            if (ret == typeof(float) && Array.IndexOf(FloatMethods, name) >= 0) return nameof(FloatPrefix);
            if (ret == typeof(string) && name == "get_inputString") return nameof(StringPrefix);
            if (ret == typeof(Vector2) && name == "get_mouseScrollDelta") return nameof(Vector2Prefix);
            return null;
        }

        private static bool BoolPrefix(ref bool __result)
        {
            if (!s_blocking) return true;
            __result = false;
            return false;
        }

        private static bool FloatPrefix(ref float __result)
        {
            if (!s_blocking) return true;
            __result = 0f;
            return false;
        }

        private static bool StringPrefix(ref string __result)
        {
            if (!s_blocking) return true;
            __result = "";
            return false;
        }

        private static bool Vector2Prefix(ref Vector2 __result)
        {
            if (!s_blocking) return true;
            __result = Vector2.zero;
            return false;
        }
    }
}
