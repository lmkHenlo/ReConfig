using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace ReConfig.Platform.Blocking
{
    /// <summary>
    /// Blocks Rewired (a popular input plugin that reads devices itself, so the legacy and Input System layers don't
    /// reach it) by turning off every player's keyboard and mouse maps: for each player in
    /// <c>ReInput.players.AllPlayers</c> (the System player included), each map from
    /// <c>player.controllers.maps.GetAllMaps(ControllerType.Keyboard / Mouse)</c> that is enabled gets
    /// <c>enabled = false</c>. A map that the game enables while the overlay is open (a scene changing its map
    /// category) is turned off too. On release exactly the maps this layer turned off are turned back on. Rewired's
    /// controllers themselves have no on/off switch, so maps are the place to do it.
    /// </summary>
    /// <remarks>
    /// Through reflection, so nothing is needed at build time and games without Rewired are unaffected. Names checked
    /// against Rewired_Core.dll: <c>ReInput.isReady</c>, <c>ReInput.players</c> (property), <c>PlayerHelper.AllPlayers</c>,
    /// <c>Player.controllers</c> and <c>ControllerHelper.maps</c> (public fields), <c>MapHelper.GetAllMaps(ControllerType)</c>,
    /// <c>ControllerMap.enabled</c> (get/set).
    /// </remarks>
    internal sealed class RewiredLayer : IBlockLayer
    {
        private readonly PropertyInfo _isReady;
        private readonly PropertyInfo _players;
        private readonly object[] _controllerTypes;
        private readonly List<object> _turnedOff = new List<object>();
        private MethodInfo _getAllMaps;
        private PropertyInfo _enabled;

        private RewiredLayer(Type reInput, Type controllerType)
        {
            _isReady = reInput.GetProperty("isReady", BindingFlags.Public | BindingFlags.Static);
            _players = reInput.GetProperty("players", BindingFlags.Public | BindingFlags.Static);
            _controllerTypes = new[] { Enum.Parse(controllerType, "Keyboard"), Enum.Parse(controllerType, "Mouse") };
        }

        public static RewiredLayer TryCreate()
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (!asm.GetName().Name.StartsWith("Rewired", StringComparison.Ordinal)) continue;
                Type reInput, controllerType;
                try
                {
                    reInput = asm.GetType("Rewired.ReInput");
                    controllerType = asm.GetType("Rewired.ControllerType");
                }
                catch (Exception)
                {
                    continue;
                }
                if (reInput == null || controllerType == null || !controllerType.IsEnum) continue;
                if (!Enum.IsDefined(controllerType, "Keyboard") || !Enum.IsDefined(controllerType, "Mouse")) continue;
                var layer = new RewiredLayer(reInput, controllerType);
                if (layer._isReady != null && layer._players != null) return layer;
            }
            return null;
        }

        public string Name => "Rewired keyboard and mouse maps";

        public bool Engage()
        {
            TurnOff();
            return true;
        }

        // Rewired may not be ready when the overlay first opens, and the game may enable maps while it's open.
        public void Maintain() => TurnOff();

        public void Release()
        {
            foreach (var map in _turnedOff)
            {
                try
                {
                    SetEnabled(map, true);
                }
                catch (Exception)
                {
                    // Map removed while the overlay was open.
                }
            }
            _turnedOff.Clear();
        }

        private void TurnOff()
        {
            if (!(_isReady.GetValue(null, null) is bool ready) || !ready) return;
            var helper = _players.GetValue(null, null);
            if (!(Member(helper, "AllPlayers") is IEnumerable players)) return;
            foreach (var player in players)
            {
                var maps = Member(Member(player, "controllers"), "maps");
                if (maps == null) continue;
                var getAllMaps = _getAllMaps ?? (_getAllMaps = maps.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance).FirstOrDefault(m =>
                    m.Name == "GetAllMaps" && !m.IsGenericMethodDefinition && m.GetParameters().Length == 1 &&
                    m.GetParameters()[0].ParameterType == _controllerTypes[0].GetType()));
                if (getAllMaps == null) continue;
                foreach (var type in _controllerTypes)
                {
                    if (!(getAllMaps.Invoke(maps, new[] { type }) is IEnumerable list)) continue;
                    foreach (var map in list)
                    {
                        if (map == null || !IsEnabled(map)) continue;
                        SetEnabled(map, false);
                        _turnedOff.Add(map);
                    }
                }
            }
        }

        /// <summary>A public property or field (Rewired uses both).</summary>
        private static object Member(object target, string name)
        {
            if (target == null) return null;
            var t = target.GetType();
            var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
            if (p != null) return p.GetValue(target, null);
            return t.GetField(name, BindingFlags.Public | BindingFlags.Instance)?.GetValue(target);
        }

        // ControllerMap.enabled, declared on the base class of KeyboardMap and MouseMap.
        private PropertyInfo EnabledProperty(object map) =>
            _enabled ?? (_enabled = map.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance).FirstOrDefault(p => p.Name == "enabled" && p.PropertyType == typeof(bool) && p.CanWrite));

        private bool IsEnabled(object map) => EnabledProperty(map) is PropertyInfo p && (bool)p.GetValue(map, null);

        private void SetEnabled(object map, bool value) => EnabledProperty(map)?.SetValue(map, value, null);
    }
}
