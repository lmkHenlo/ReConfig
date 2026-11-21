using System;
using System.Collections.Generic;
using System.IO;

namespace ReConfig.Config
{
    /// <summary>A file in the config folder that isn't a BepInEx .cfg (a mod's own JSON, YAML, INI or text file).</summary>
    public sealed class OtherConfigFile
    {
        public string Path;
        public string RelativePath;
        public long Length;
    }

    /// <summary>
    /// Every config file ReConfig knows about: live sources from loaded plugins (supplied by the plugin side)
    /// and the .cfg files in BepInEx/config that no loaded plugin owns. Like r2modman, other config formats are listed
    /// so they can be opened, but not edited in-game.
    /// </summary>
    public sealed class ConfigCatalog
    {
        public static readonly string[] OtherExtensions = { ".json", ".yml", ".yaml", ".ini", ".txt" };

        public readonly List<ConfigSource> Sources = new List<ConfigSource>();
        public readonly List<OtherConfigFile> OtherFiles = new List<OtherConfigFile>();
        public string ConfigDirectory { get; }
        public string ScanError;
        private readonly Func<List<ConfigSource>> _liveProvider;

        public ConfigCatalog(string configDirectory, Func<List<ConfigSource>> liveProvider)
        {
            ConfigDirectory = configDirectory;
            _liveProvider = liveProvider;
        }

        /// <summary>Finds every source again. Pending edits are written first.</summary>
        public void Rescan()
        {
            foreach (var s in Sources) s.Commit();
            Sources.Clear();
            OtherFiles.Clear();
            ScanError = null;

            var live = _liveProvider != null ? _liveProvider() : new List<ConfigSource>();
            var owned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in live)
            {
                Sources.Add(s);
                if (!string.IsNullOrEmpty(s.FilePath)) owned.Add(Normalize(s.FilePath));
            }

            var files = new List<string>();
            try
            {
                if (Directory.Exists(ConfigDirectory)) Collect(ConfigDirectory, files, 0);
                else ScanError = "The config folder doesn't exist yet: " + ConfigDirectory;
            }
            catch (Exception e)
            {
                ScanError = "The config folder couldn't be read: " + e.Message;
            }

            foreach (var f in files)
            {
                var ext = Path.GetExtension(f).ToLowerInvariant();
                if (ext == ".cfg")
                {
                    if (owned.Contains(Normalize(f))) continue;
                    Sources.Add(new FileConfigSource(f));
                }
                else if (Array.IndexOf(OtherExtensions, ext) >= 0)
                {
                    long len = 0;
                    try { len = new FileInfo(f).Length; }
                    catch { /* listed anyway */ }
                    OtherFiles.Add(new OtherConfigFile { Path = f, RelativePath = Relative(f), Length = len });
                }
            }

            Sources.Sort(CompareSources);
            OtherFiles.Sort((a, b) => string.Compare(a.RelativePath, b.RelativePath, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Loaded mods first, then mods that aren't loaded, BepInEx itself last; each group by name.</summary>
        private static int CompareSources(ConfigSource a, ConfigSource b)
        {
            int Rank(ConfigSource s) => s.IsCore ? 2 : s.IsLoaded ? 0 : 1;
            var c = Rank(a).CompareTo(Rank(b));
            if (c != 0) return c;
            c = string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
            return c != 0 ? c : string.Compare(a.FileName, b.FileName, StringComparison.OrdinalIgnoreCase);
        }

        private static void Collect(string dir, List<string> into, int depth)
        {
            foreach (var f in Directory.GetFiles(dir)) into.Add(f);
            if (depth >= 3) return;
            foreach (var d in Directory.GetDirectories(dir))
            {
                var name = Path.GetFileName(d);
                if (name.StartsWith(".", StringComparison.Ordinal)) continue;
                try { Collect(d, into, depth + 1); }
                catch { /* an unreadable sub-folder doesn't stop the scan */ }
            }
        }

        private string Relative(string f)
        {
            var root = Normalize(ConfigDirectory);
            var full = Normalize(f);
            if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return full.Substring(root.Length).TrimStart(System.IO.Path.DirectorySeparatorChar, '/');
            return System.IO.Path.GetFileName(f);
        }

        public static string Normalize(string p)
        {
            try { return System.IO.Path.GetFullPath(p).TrimEnd(System.IO.Path.DirectorySeparatorChar, '/'); }
            catch { return p; }
        }

        public void CommitAll()
        {
            foreach (var s in Sources) s.Commit();
        }
    }
}
