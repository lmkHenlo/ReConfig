using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ReConfig.Config
{
    /// <summary>One <c>Key = Value</c> line of a .cfg file and the comments above it.</summary>
    public sealed class CfgEntry
    {
        public string Section = "";
        public string Key = "";
        /// <summary>The value exactly as written (trimmed), BepInEx's serialized form.</summary>
        public string RawValue = "";
        public int LineIndex;
        /// <summary>"##" lines above the entry, without the "##".</summary>
        public readonly List<string> Description = new List<string>();
        /// <summary>"#" lines above the entry, without the "#".</summary>
        public readonly List<string> Metadata = new List<string>();
        public bool IsDuplicate;
    }

    /// <summary>
    /// A BepInEx configuration file, read the way BepInEx and r2modman read it, that can change one value while
    /// keeping every other byte: comments, blank lines, unknown lines, line endings and the byte-order mark.
    /// </summary>
    public sealed class CfgDocument
    {
        private readonly List<string> _lines = new List<string>();
        private readonly List<string> _lineEndings = new List<string>();
        public readonly List<CfgEntry> Entries = new List<CfgEntry>();
        public readonly List<string> SectionOrder = new List<string>();
        public bool HasBom { get; private set; }
        public string PluginName { get; private set; }
        public string PluginVersion { get; private set; }
        public string PluginGuid { get; private set; }
        /// <summary>Lines that are neither a comment, a section, a value nor blank (kept, ignored).</summary>
        public int MalformedLines { get; private set; }
        public readonly List<string> Problems = new List<string>();

        public static CfgDocument Parse(byte[] bytes)
        {
            var doc = new CfgDocument();
            var offset = 0;
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                doc.HasBom = true;
                offset = 3;
            }
            var text = new UTF8Encoding(false, false).GetString(bytes, offset, bytes.Length - offset);
            doc.ParseText(text);
            return doc;
        }

        public static CfgDocument ParseString(string text)
        {
            var doc = new CfgDocument();
            doc.ParseText(text);
            return doc;
        }

        private void ParseText(string text)
        {
            // Split keeping each line's own ending ("\r\n", "\n", "\r" or none for the last line).
            var start = 0;
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (c == '\n' || c == '\r')
                {
                    var end = i;
                    var eol = c == '\r' && i + 1 < text.Length && text[i + 1] == '\n' ? "\r\n" : c.ToString();
                    _lines.Add(text.Substring(start, end - start));
                    _lineEndings.Add(eol);
                    i += eol.Length - 1;
                    start = i + 1;
                }
            }
            if (start < text.Length || text.Length == 0)
            {
                _lines.Add(text.Substring(start));
                _lineEndings.Add("");
            }

            var section = "";
            var description = new List<string>();
            var metadata = new List<string>();
            var seen = new Dictionary<string, CfgEntry>(StringComparer.Ordinal);
            var beforeFirstSection = true;
            for (var li = 0; li < _lines.Count; li++)
            {
                var line = _lines[li].Trim();
                if (line.Length == 0) continue;
                if (line.StartsWith("#", StringComparison.Ordinal))
                {
                    if (line.StartsWith("##", StringComparison.Ordinal))
                    {
                        var d = line.Substring(2).Trim();
                        if (beforeFirstSection) ReadHeader(d);
                        else description.Add(d);
                    }
                    else
                    {
                        metadata.Add(line.Substring(1).Trim());
                    }
                    continue;
                }
                if (line.StartsWith("[", StringComparison.Ordinal) && line.EndsWith("]", StringComparison.Ordinal))
                {
                    section = line.Substring(1, line.Length - 2);
                    if (!SectionOrder.Contains(section)) SectionOrder.Add(section);
                    beforeFirstSection = false;
                    description.Clear();
                    metadata.Clear();
                    continue;
                }
                var eq = line.IndexOf('=');
                if (eq <= 0)
                {
                    MalformedLines++;
                    if (Problems.Count < 5) Problems.Add("line " + (li + 1) + " isn't a setting, section or comment and is ignored");
                    continue;
                }
                var key = line.Substring(0, eq).Trim();
                if (key.Length == 0)
                {
                    MalformedLines++;
                    continue;
                }
                var entry = new CfgEntry { Section = section, Key = key, RawValue = line.Substring(eq + 1).Trim(), LineIndex = li };
                entry.Description.AddRange(description);
                entry.Metadata.AddRange(metadata);
                description.Clear();
                metadata.Clear();
                beforeFirstSection = false;
                if (!SectionOrder.Contains(section)) SectionOrder.Add(section);
                var id = section + "\u0001" + key;
                if (seen.TryGetValue(id, out var previous))
                {
                    // BepInEx keeps the last value of a key that appears twice; so does this.
                    previous.IsDuplicate = true;
                    Entries.Remove(previous);
                    if (Problems.Count < 5) Problems.Add("[" + section + "] " + key + " appears more than once; the last one is used");
                }
                seen[id] = entry;
                Entries.Add(entry);
            }
        }

        private void ReadHeader(string line)
        {
            const string created = "Settings file was created by plugin ";
            const string guid = "Plugin GUID:";
            if (line.StartsWith(created, StringComparison.Ordinal))
            {
                var rest = line.Substring(created.Length).Trim();
                var v = rest.LastIndexOf(" v", StringComparison.Ordinal);
                if (v > 0)
                {
                    PluginName = rest.Substring(0, v).Trim();
                    PluginVersion = rest.Substring(v + 2).Trim();
                }
                else
                {
                    PluginName = rest;
                }
            }
            else if (line.StartsWith(guid, StringComparison.Ordinal))
            {
                PluginGuid = line.Substring(guid.Length).Trim();
            }
        }

        public CfgEntry Find(string section, string key)
        {
            foreach (var e in Entries)
                if (e.Section == section && e.Key == key) return e;
            return null;
        }

        /// <summary>Replaces the value of one entry, keeping the key's spelling, the spacing around "=", and the line ending.</summary>
        public bool SetValue(string section, string key, string rawValue)
        {
            var e = Find(section, key);
            if (e == null) return false;
            var line = _lines[e.LineIndex];
            var eq = line.IndexOf('=');
            if (eq < 0) return false;
            var after = line.Substring(eq + 1);
            var lead = after.Length - after.TrimStart((char[])null).Length;
            var prefix = line.Substring(0, eq + 1) + (lead > 0 ? after.Substring(0, lead) : " ");
            _lines[e.LineIndex] = prefix + rawValue;
            e.RawValue = rawValue;
            return true;
        }

        public string GetText()
        {
            var sb = new StringBuilder();
            for (var i = 0; i < _lines.Count; i++)
            {
                sb.Append(_lines[i]);
                sb.Append(_lineEndings[i]);
            }
            return sb.ToString();
        }

        public byte[] GetBytes()
        {
            var body = new UTF8Encoding(false).GetBytes(GetText());
            if (!HasBom) return body;
            var b = new byte[body.Length + 3];
            b[0] = 0xEF;
            b[1] = 0xBB;
            b[2] = 0xBF;
            Buffer.BlockCopy(body, 0, b, 3, body.Length);
            return b;
        }

        // ------------------------------------------------------------------------------------------------ metadata

        /// <summary>Reads BepInEx's metadata comments ("# Setting type:", ranges, lists) into a <see cref="SettingMeta"/>.</summary>
        public static SettingMeta ReadMeta(CfgEntry e)
        {
            var m = new SettingMeta { Description = string.Join("\n", e.Description.ToArray()) };
            foreach (var line in e.Metadata)
            {
                if (TryAfter(line, "Setting type:", out var type)) m.TypeName = type;
                else if (TryAfter(line, "Default value:", out var def))
                {
                    m.DefaultText = def;
                    m.HasDefault = true;
                }
                else if (TryAfter(line, "Acceptable value range:", out var range)) ParseRange(range, m);
                else if (TryAfter(line, "Acceptable values:", out var list))
                {
                    var parts = list.Split(new[] { ',' });
                    var values = new List<string>();
                    foreach (var p in parts)
                    {
                        var t = p.Trim();
                        if (t.Length > 0) values.Add(t);
                    }
                    m.ListValues = values.ToArray();
                }
                else if (line.StartsWith("Multiple values can be set at the same time", StringComparison.Ordinal))
                {
                    m.IsFlags = true;
                }
            }
            if (m.ListValues != null && m.TypeName != null && !SettingMeta.IsKnownTypeName(m.TypeName)) m.IsEnum = true;
            return m;
        }

        private static bool TryAfter(string line, string prefix, out string rest)
        {
            if (line.StartsWith(prefix, StringComparison.Ordinal))
            {
                rest = line.Substring(prefix.Length).Trim();
                return true;
            }
            rest = null;
            return false;
        }

        /// <summary>"From -1000 to 1000", "From 0.05 to 1": keeps signs, decimals and exponents (r2modman's regex doesn't).</summary>
        private static void ParseRange(string s, SettingMeta m)
        {
            var from = s.IndexOf("From", StringComparison.OrdinalIgnoreCase);
            var to = s.LastIndexOf(" to ", StringComparison.OrdinalIgnoreCase);
            if (from < 0 || to < 0 || to <= from) return;
            var a = s.Substring(from + 4, to - from - 4).Trim();
            var b = s.Substring(to + 4).Trim();
            if (double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out var min) &&
                double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out var max))
            {
                m.HasRange = true;
                m.RangeMin = Math.Min(min, max);
                m.RangeMax = Math.Max(min, max);
            }
        }
    }
}
