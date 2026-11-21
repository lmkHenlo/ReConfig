using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace ReConfig.Config
{
    /// <summary>
    /// A config file the overlay can edit: either a loaded plugin's settings in memory (<c>LiveConfigSource</c>) or
    /// a .cfg file with no plugin in memory (<see cref="FileConfigSource"/>).
    /// </summary>
    public abstract class ConfigSource
    {
        public string DisplayName = "";
        public string Version = "";
        public string Guid = "";
        public string FilePath = "";
        public string FileName => string.IsNullOrEmpty(FilePath) ? "" : Path.GetFileName(FilePath);
        /// <summary>The mod's code is in memory, so changes reach it while the game runs.</summary>
        public bool IsLoaded;
        /// <summary>ReConfig's own settings (shown on the Settings tab instead of Home).</summary>
        public bool IsSelf;
        /// <summary>BepInEx's own BepInEx.cfg (read at start-up only).</summary>
        public bool IsCore;
        public readonly List<SettingSection> Sections = new List<SettingSection>();
        /// <summary>Why the file couldn't be read, or null.</summary>
        public string Error;
        public readonly List<string> Warnings = new List<string>();
        /// <summary>A short note shown after the last save ("Saved com.x.cfg").</summary>
        public string LastMessage;
        public DateTime LastMessageTime;
        public bool LastMessageIsError;

        /// <summary>Optional check for KeyboardShortcut text (the Unity side validates key names).</summary>
        public static Func<string, string> ValidateKeyboardShortcut = s => null;

        public int SettingCount
        {
            get
            {
                var n = 0;
                foreach (var s in Sections) n += s.Settings.Count;
                return n;
            }
        }

        public IEnumerable<Setting> AllSettings()
        {
            foreach (var sec in Sections)
                foreach (var s in sec.Settings)
                    yield return s;
        }

        public abstract string GetValue(Setting s);

        /// <summary>
        /// Changes a value. <paramref name="transient"/> = part of a drag: applied (live sources) but not yet written;
        /// <see cref="Commit"/> writes it. Returns false with <see cref="Setting.LastError"/> set if the value is invalid.
        /// </summary>
        public abstract bool TrySetValue(Setting s, string value, bool transient);

        /// <summary>Writes pending (transient) changes, if any.</summary>
        public abstract void Commit();

        public abstract bool HasPendingChanges { get; }

        /// <summary>Picks up changes made to the file outside the game. Returns true if anything changed.</summary>
        public abstract bool CheckForExternalChanges();

        /// <summary>Re-reads everything from disk (the Reload button).</summary>
        public abstract void Reload();

        protected void Report(string message, bool error = false)
        {
            LastMessage = message;
            LastMessageIsError = error;
            LastMessageTime = DateTime.UtcNow;
        }

        // ------------------------------------------------------------------------------------------------ checks

        /// <summary>
        /// Checks and normalises a value for a control. Returns the value to store, or null with <paramref name="error"/>.
        /// </summary>
        public static string Normalize(Setting s, string value, out string error)
        {
            error = null;
            value = value ?? "";
            switch (s.Control)
            {
                case ControlKind.Checkbox:
                    if (!TomlText.TryParseBool(value, out var b))
                    {
                        error = "must be true or false";
                        return null;
                    }
                    return b ? "true" : "false";
                case ControlKind.Slider:
                case ControlKind.Number:
                {
                    if (!Setting.TryNumber(value, out var v))
                    {
                        error = "isn't a number";
                        return null;
                    }
                    if (s.IsInteger) v = Math.Round(v);
                    if (s.HasRange || s.IsInteger) v = Math.Max(s.Min, Math.Min(s.Max, v));
                    return TomlText.FormatNumber(v, s.IsInteger, 10);
                }
                case ControlKind.Combo:
                    foreach (var o in s.Options)
                        if (string.Equals(o, value.Trim(), StringComparison.OrdinalIgnoreCase)) return o;
                    error = "must be one of: " + string.Join(", ", s.Options);
                    return null;
                case ControlKind.Flags:
                {
                    var parts = value.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                    var chosen = new List<string>();
                    foreach (var p in parts)
                    {
                        string match = null;
                        foreach (var o in s.Options)
                            if (string.Equals(o, p.Trim(), StringComparison.OrdinalIgnoreCase)) match = o;
                        if (match == null)
                        {
                            error = "'" + p.Trim() + "' isn't one of: " + string.Join(", ", s.Options);
                            return null;
                        }
                        if (!chosen.Contains(match)) chosen.Add(match);
                    }
                    // Keep the options' own order, like BepInEx writes [Flags] enums.
                    var ordered = new List<string>();
                    foreach (var o in s.Options)
                        if (chosen.Contains(o)) ordered.Add(o);
                    if (ordered.Count == 0)
                    {
                        if (Array.IndexOf(s.Options, "None") >= 0) return "None";
                        error = "choose at least one value";
                        return null;
                    }
                    return string.Join(", ", ordered.ToArray());
                }
                case ControlKind.Key:
                {
                    var e = ValidateKeyboardShortcut(value.Trim());
                    if (e != null)
                    {
                        error = e;
                        return null;
                    }
                    return value.Trim();
                }
                case ControlKind.Color:
                {
                    var t = value.Trim().TrimStart(new[] { '#' });
                    if (!Regex.IsMatch(t, "^[0-9A-Fa-f]{6}([0-9A-Fa-f]{2})?$"))
                    {
                        error = "must be a hex colour, RRGGBB or RRGGBBAA";
                        return null;
                    }
                    if (t.Length == 6) t += "FF";
                    return t.ToUpperInvariant();
                }
                case ControlKind.Vector:
                {
                    if (!TryParseVector(value, s.VectorComponents, out var comps))
                    {
                        error = "must have " + s.VectorComponents + " numbers";
                        return null;
                    }
                    return FormatVector(comps);
                }
                default:
                    return value;
            }
        }

        private static readonly string[] Axes = { "x", "y", "z", "w" };

        /// <summary>Reads Unity's JsonUtility form {"x":1.0,"y":2.0}, or plain "1, 2".</summary>
        public static bool TryParseVector(string s, int n, out double[] comps)
        {
            comps = new double[n];
            if (string.IsNullOrEmpty(s)) return false;
            if (s.IndexOf('{') >= 0)
            {
                for (var i = 0; i < n; i++)
                {
                    var m = Regex.Match(s, "\"" + Axes[i] + "\"\\s*:\\s*(-?[0-9.eE+-]+)");
                    if (!m.Success || !Setting.TryNumber(m.Groups[1].Value, out comps[i])) return false;
                }
                return true;
            }
            var parts = s.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != n) return false;
            for (var i = 0; i < n; i++)
                if (!Setting.TryNumber(parts[i], out comps[i])) return false;
            return true;
        }

        public static string FormatVector(double[] comps)
        {
            var sb = new StringBuilder("{");
            for (var i = 0; i < comps.Length; i++)
            {
                if (i > 0) sb.Append(',');
                var t = comps[i].ToString("0.0#########", CultureInfo.InvariantCulture);
                sb.Append('"').Append(Axes[i]).Append("\":").Append(t);
            }
            return sb.Append('}').ToString();
        }

        /// <summary>Puts settings in each section in ConfigurationManager's order (Order attribute descending, then file order).</summary>
        protected void SortSettings()
        {
            foreach (var sec in Sections)
            {
                var indexed = new List<KeyValuePair<int, Setting>>();
                for (var i = 0; i < sec.Settings.Count; i++) indexed.Add(new KeyValuePair<int, Setting>(i, sec.Settings[i]));
                indexed.Sort((a, b) =>
                {
                    var c = b.Value.Order.CompareTo(a.Value.Order);
                    return c != 0 ? c : a.Key.CompareTo(b.Key);
                });
                sec.Settings.Clear();
                foreach (var kv in indexed) sec.Settings.Add(kv.Value);
            }
        }
    }
}
