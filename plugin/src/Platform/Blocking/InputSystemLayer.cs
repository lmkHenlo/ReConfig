using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace ReConfig.Platform.Blocking
{
    /// <summary>
    /// Blocks the Input System package by turning off its keyboard and mouse devices
    /// (<c>InputSystem.DisableDevice</c>), and turns back on exactly the ones it turned off. A turned-off device sends
    /// nothing, so every action map, the menus' input module and anything polling <c>Keyboard.current</c> see no
    /// input. A device plugged in while the overlay is open is turned off too.
    /// </summary>
    /// <remarks>
    /// All through reflection: ReConfig doesn't reference the Input System package, so it loads in games without it,
    /// and the method shapes that changed between package versions (DisableDevice gained an optional parameter) are
    /// matched at run time. The overlay itself reads IMGUI events, which a turned-off device doesn't affect.
    /// </remarks>
    internal sealed class InputSystemLayer : IBlockLayer
    {
        private readonly PropertyInfo _devices;
        private readonly MethodInfo _disable;
        private readonly MethodInfo _enable;
        private readonly PropertyInfo _enabled;
        private readonly Type _keyboard;
        private readonly Type _mouse;
        private readonly List<object> _turnedOff = new List<object>();

        private InputSystemLayer(Type inputSystem, Type device, Type keyboard, Type mouse)
        {
            _devices = inputSystem.GetProperty("devices", BindingFlags.Public | BindingFlags.Static);
            _disable = FindDeviceMethod(inputSystem, "DisableDevice", device);
            _enable = FindDeviceMethod(inputSystem, "EnableDevice", device);
            _enabled = device.GetProperty("enabled", BindingFlags.Public | BindingFlags.Instance);
            _keyboard = keyboard;
            _mouse = mouse;
        }

        /// <summary>The layer, or null if the game doesn't use the Input System package (or it has an unexpected shape).</summary>
        public static InputSystemLayer TryCreate()
        {
            var asm = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "Unity.InputSystem");
            if (asm == null) return null;
            var inputSystem = asm.GetType("UnityEngine.InputSystem.InputSystem");
            var device = asm.GetType("UnityEngine.InputSystem.InputDevice");
            var keyboard = asm.GetType("UnityEngine.InputSystem.Keyboard");
            var mouse = asm.GetType("UnityEngine.InputSystem.Mouse");
            if (inputSystem == null || device == null || keyboard == null || mouse == null) return null;
            var layer = new InputSystemLayer(inputSystem, device, keyboard, mouse);
            return layer._devices != null && layer._disable != null && layer._enable != null && layer._enabled != null ? layer : null;
        }

        public string Name => "Input System keyboard and mouse";

        public bool Engage()
        {
            TurnOffNew();
            return true;
        }

        public void Maintain() => TurnOffNew();

        public void Release()
        {
            foreach (var d in _turnedOff)
            {
                try
                {
                    Call(_enable, d);
                }
                catch (Exception)
                {
                    // Device removed while the overlay was open.
                }
            }
            _turnedOff.Clear();
        }

        private void TurnOffNew()
        {
            if (!(_devices.GetValue(null, null) is IEnumerable devices)) return;
            List<object> toDisable = null;
            foreach (var d in devices)
            {
                if (d == null || !(_keyboard.IsInstanceOfType(d) || _mouse.IsInstanceOfType(d))) continue;
                if (!(bool)_enabled.GetValue(d, null)) continue; // already off (by the game, or by us)
                (toDisable ?? (toDisable = new List<object>())).Add(d);
            }
            if (toDisable == null) return;
            foreach (var d in toDisable)
            {
                Call(_disable, d);
                _turnedOff.Add(d);
            }
        }

        private static void Call(MethodInfo m, object device)
        {
            var ps = m.GetParameters();
            var args = new object[ps.Length];
            args[0] = device;
            for (var i = 1; i < ps.Length; i++)
            {
                // ParameterInfo.HasDefaultValue is .NET 4.5+; DefaultValue is DBNull when there is none.
                var d = ps[i].DefaultValue;
                args[i] = d != null && !(d is DBNull) && !(d is Missing) ? d : (ps[i].ParameterType.IsValueType ? Activator.CreateInstance(ps[i].ParameterType) : null);
            }
            m.Invoke(null, args);
        }

        private static MethodInfo FindDeviceMethod(Type inputSystem, string name, Type device)
        {
            MethodInfo best = null;
            foreach (var m in inputSystem.GetMethods(BindingFlags.Public | BindingFlags.Static))
            {
                if (m.Name != name) continue;
                var ps = m.GetParameters();
                if (ps.Length == 0 || ps[0].ParameterType != device) continue;
                var restOptional = ps.Skip(1).All(p => p.IsOptional);
                if (!restOptional) continue;
                if (best == null || ps.Length < best.GetParameters().Length) best = m;
            }
            return best;
        }
    }
}
