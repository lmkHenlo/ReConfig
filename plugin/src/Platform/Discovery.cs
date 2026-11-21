using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using ReConfig.Config;

namespace ReConfig.Platform
{
    /// <summary>Finds the ConfigFiles of loaded plugins (and BepInEx's own), for the catalog.</summary>
    internal static class Discovery
    {
        public static List<ConfigSource> LiveSources(string selfGuid, ManualLogSource log)
        {
            var list = new List<ConfigSource>();
            var seen = new HashSet<ConfigFile>();
            foreach (var kv in Chainloader.PluginInfos)
            {
                var info = kv.Value;
                try
                {
                    var plugin = info?.Instance;
                    if (plugin == null) continue;
                    var name = info.Metadata.Name;
                    var version = info.Metadata.Version?.ToString() ?? "";
                    var guid = info.Metadata.GUID;
                    var main = plugin.Config;
                    if (main != null && seen.Add(main))
                    {
                        var src = new LiveConfigSource(main, name, version, guid) { IsSelf = guid == selfGuid };
                        // A plugin that never binds a setting has no file and nothing to show.
                        if (src.SettingCount > 0 || File.Exists(main.ConfigFilePath)) list.Add(src);
                    }
                    // Extra ConfigFiles a plugin keeps in its own fields (static fields aren't read: that could run
                    // a type's static constructor early).
                    for (var t = plugin.GetType(); t != null && t != typeof(BaseUnityPlugin); t = t.BaseType)
                    {
                        foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                        {
                            if (!typeof(ConfigFile).IsAssignableFrom(f.FieldType)) continue;
                            if (!(f.GetValue(plugin) is ConfigFile extra) || !seen.Add(extra)) continue;
                            list.Add(new LiveConfigSource(extra, name + " (" + Path.GetFileName(extra.ConfigFilePath) + ")", version, guid));
                        }
                    }
                }
                catch (Exception e)
                {
                    log.LogWarning("Couldn't read the settings of " + kv.Key + ": " + e.Message);
                }
            }

            try
            {
                var coreProp = typeof(ConfigFile).GetProperty("CoreConfig", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                if (coreProp?.GetValue(null, null) is ConfigFile core && seen.Add(core))
                    list.Add(new LiveConfigSource(core, "BepInEx", typeof(Chainloader).Assembly.GetName().Version.ToString(), "BepInEx", true));
            }
            catch (Exception e)
            {
                log.LogWarning("Couldn't read BepInEx's own settings: " + e.Message);
            }
            return list;
        }
    }
}
