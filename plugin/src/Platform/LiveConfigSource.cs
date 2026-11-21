using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using ReConfig.Config;

namespace ReConfig.Platform
{
    /// <summary>
    /// A loaded plugin's <see cref="ConfigFile"/>. Values go through BepInEx itself (TomlTypeConverter and
    /// BoxedValue), so the mod gets its SettingChanged events and BepInEx writes the file as it always does.
    /// Edits made to the file outside the game are pulled in before anything is written, so they're never lost.
    /// </summary>
    internal sealed class LiveConfigSource : ConfigSource
    {
        private readonly ConfigFile _file;
        private readonly Dictionary<Setting, ConfigEntryBase> _entries = new Dictionary<Setting, ConfigEntryBase>();
        private readonly Dictionary<Setting, ConfigDefinition> _orphans = new Dictionary<Setting, ConfigDefinition>();
        private Dictionary<string, string> _snapshot = new Dictionary<string, string>();
        private FileStamp _stamp;
        private bool _savePaused;
        private bool _saveBackup;
        private bool _needsSave;
        private bool _dirty;
        private int _entryCount;

        private static readonly PropertyInfo OrphanedEntriesProp = typeof(ConfigFile).GetProperty("OrphanedEntries", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo FileSettingChangedField = typeof(ConfigFile).GetField("SettingChanged", BindingFlags.Instance | BindingFlags.NonPublic);

        public ConfigFile File => _file;

        public LiveConfigSource(ConfigFile file, string name, string version, string guid, bool core = false)
        {
            _file = file;
            IsCore = core;
            DisplayName = name;
            Version = version ?? "";
            Guid = guid ?? "";
            FilePath = file.ConfigFilePath;
            IsLoaded = true;
            Build();
            TakeSnapshot();
        }

        private static string KeyOf(string section, string key) => section + "\u0001" + key;

        private IDictionary<ConfigDefinition, string> Orphans()
        {
            try
            {
                return OrphanedEntriesProp?.GetValue(_file, null) as IDictionary<ConfigDefinition, string>;
            }
            catch
            {
                return null;
            }
        }

        private List<KeyValuePair<ConfigDefinition, ConfigEntryBase>> Entries()
        {
            return ((IDictionary<ConfigDefinition, ConfigEntryBase>)_file).ToList();
        }

        private void Build()
        {
            Sections.Clear();
            _entries.Clear();
            _orphans.Clear();
            Error = null;
            var fileListeners = HasFileLevelListeners();
            var all = Entries();
            _entryCount = all.Count;
            var bySection = new SortedDictionary<string, SettingSection>(StringComparer.Ordinal);
            SettingSection Sec(string name)
            {
                if (!bySection.TryGetValue(name, out var sec))
                {
                    sec = new SettingSection { Name = name };
                    bySection[name] = sec;
                }
                return sec;
            }

            foreach (var kv in all)
            {
                var entry = kv.Value;
                var s = new Setting { Source = this, Section = kv.Key.Section, Key = kv.Key.Key };
                try
                {
                    ControlMapper.Apply(s, MetaOf(entry));
                }
                catch (Exception e)
                {
                    ControlMapper.Apply(s, new SettingMeta { TypeName = entry.SettingType.Name });
                    Warnings.Add(s + ": " + e.Message);
                }
                if (IsCore) s.Hint = ApplyHint.AfterRestart;
                else if (s.Hint == ApplyHint.WhenRead && (fileListeners || HasEntryListeners(entry))) s.Hint = ApplyHint.Immediate;
                _entries[s] = entry;
                Sec(kv.Key.Section).Settings.Add(s);
            }

            var orphans = Orphans();
            if (orphans != null)
            {
                foreach (var kv in orphans.ToList())
                {
                    var s = new Setting { Source = this, Section = kv.Key.Section, Key = kv.Key.Key, Orphan = true };
                    ControlMapper.Apply(s, new SettingMeta());
                    s.Hint = ApplyHint.WhenRead;
                    _orphans[s] = kv.Key;
                    Sec(kv.Key.Section).Settings.Add(s);
                }
            }
            foreach (var sec in bySection.Values) Sections.Add(sec);
            SortSettings();
        }

        // ------------------------------------------------------------------------------------------------ metadata

        private static SettingMeta MetaOf(ConfigEntryBase entry)
        {
            var t = entry.SettingType;
            var m = new SettingMeta
            {
                TypeName = t.Name,
                Description = entry.Description?.Description ?? "",
                IsEnum = t.IsEnum,
                IsFlags = t.IsEnum && t.GetCustomAttributes(typeof(FlagsAttribute), true).Length > 0,
            };
            try
            {
                m.DefaultText = t == typeof(string) ? entry.DefaultValue as string ?? "" : TomlTypeConverter.ConvertToString(entry.DefaultValue, t);
                m.HasDefault = true;
            }
            catch
            {
                m.HasDefault = false;
            }

            var acceptable = entry.Description?.AcceptableValues;
            if (acceptable != null)
            {
                var at = acceptable.GetType();
                if (at.IsGenericType && at.GetGenericTypeDefinition() == typeof(AcceptableValueRange<>))
                {
                    var min = at.GetProperty("MinValue")?.GetValue(acceptable, null);
                    var max = at.GetProperty("MaxValue")?.GetValue(acceptable, null);
                    if (min != null && max != null && IsNumeric(min) && IsNumeric(max))
                    {
                        m.HasRange = true;
                        m.RangeMin = Convert.ToDouble(min);
                        m.RangeMax = Convert.ToDouble(max);
                    }
                }
                else if (at.IsGenericType && at.GetGenericTypeDefinition() == typeof(AcceptableValueList<>))
                {
                    if (at.GetProperty("AcceptableValues")?.GetValue(acceptable, null) is IEnumerable values)
                    {
                        var list = new List<string>();
                        foreach (var v in values) list.Add(t == typeof(string) ? v as string ?? "" : TomlTypeConverter.ConvertToString(v, t));
                        m.ListValues = list.ToArray();
                    }
                }
                else
                {
                    // A plugin's own AcceptableValueBase: read its description line the way r2modman would.
                    var line = acceptable.ToDescriptionString() ?? "";
                    var e = new CfgEntry();
                    e.Metadata.Add(line.TrimStart('#', ' '));
                    var parsed = CfgDocument.ReadMeta(e);
                    m.HasRange = parsed.HasRange;
                    m.RangeMin = parsed.RangeMin;
                    m.RangeMax = parsed.RangeMax;
                    m.ListValues = parsed.ListValues;
                }
            }
            if (m.ListValues == null && t.IsEnum) m.ListValues = Enum.GetNames(t);

            ReadConfigurationManagerAttributes(entry, m);
            return m;
        }

        private static bool IsNumeric(object o) => o is byte || o is sbyte || o is short || o is ushort || o is int || o is uint || o is long || o is ulong || o is float || o is double || o is decimal;

        /// <summary>ConfigurationManager's attribute class is copied into each plugin, so it's read by name.</summary>
        private static void ReadConfigurationManagerAttributes(ConfigEntryBase entry, SettingMeta m)
        {
            var tags = entry.Description?.Tags;
            if (tags == null) return;
            foreach (var tag in tags)
            {
                if (tag == null || tag.GetType().Name != "ConfigurationManagerAttributes") continue;
                object Get(string name)
                {
                    var tt = tag.GetType();
                    var f = tt.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (f != null) return f.GetValue(tag);
                    var p = tt.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    return p != null && p.CanRead ? p.GetValue(tag, null) : null;
                }
                if (Get("Browsable") is bool b) m.Browsable = b;
                if (Get("ReadOnly") is bool r) m.ReadOnly = r;
                if (Get("IsAdvanced") is bool a) m.IsAdvanced = a;
                if (Get("Order") is int o) m.Order = o;
                if (Get("DispName") is string d && d.Length > 0) m.DispName = d;
                if (Get("ShowRangeAsPercent") is bool pct) m.ShowRangeAsPercent = pct;
            }
        }

        /// <summary>Someone subscribed to this entry's SettingChanged event.</summary>
        private static bool HasEntryListeners(ConfigEntryBase entry)
        {
            try
            {
                var f = entry.GetType().GetField("SettingChanged", BindingFlags.Instance | BindingFlags.NonPublic);
                return f?.GetValue(entry) is Delegate d && d.GetInvocationList().Length > 0;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Someone other than the entries themselves listens to the file's SettingChanged (each ConfigEntry forwards
        /// it with a handler of its own, which doesn't count).
        /// </summary>
        private bool HasFileLevelListeners()
        {
            try
            {
                if (!(FileSettingChangedField?.GetValue(_file) is Delegate d)) return false;
                foreach (var h in d.GetInvocationList())
                    if (!(h.Target is ConfigEntryBase)) return true;
            }
            catch
            {
                // Unknown BepInEx build: just don't claim it applies right away.
            }
            return false;
        }

        // ------------------------------------------------------------------------------------------------ values

        public override string GetValue(Setting s)
        {
            if (_orphans.TryGetValue(s, out var def))
            {
                var o = Orphans();
                return o != null && o.TryGetValue(def, out var raw) ? raw : "";
            }
            if (!_entries.TryGetValue(s, out var e)) return "";
            try
            {
                return e.SettingType == typeof(string) ? e.BoxedValue as string ?? "" : TomlTypeConverter.ConvertToString(e.BoxedValue, e.SettingType);
            }
            catch (Exception ex)
            {
                return "(" + ex.Message + ")";
            }
        }

        public override bool HasPendingChanges => _savePaused || _needsSave;

        public override bool TrySetValue(Setting s, string value, bool transient)
        {
            s.LastError = null;
            var normalized = Normalize(s, value, out var error);
            if (normalized == null)
            {
                s.LastError = error;
                return false;
            }
            if (!_savePaused && !_needsSave) PullExternalChanges();
            SafeFile.BackupOnce(FilePath);

            // Hold BepInEx's save-on-every-change while a slider is dragged; written once on release.
            if (transient && !_savePaused)
            {
                _saveBackup = _file.SaveOnConfigSet;
                _file.SaveOnConfigSet = false;
                _savePaused = true;
            }

            try
            {
                if (_orphans.TryGetValue(s, out var def))
                {
                    var o = Orphans();
                    if (o == null) throw new InvalidOperationException("this BepInEx version doesn't expose unused values");
                    o[def] = normalized;
                    _needsSave = true;
                }
                else if (_entries.TryGetValue(s, out var e))
                {
                    var typed = e.SettingType == typeof(string) ? normalized : TomlTypeConverter.ConvertToValue(normalized, e.SettingType);
                    e.BoxedValue = typed;
                    if (_savePaused || !_file.SaveOnConfigSet) _needsSave = true;
                }
                _dirty = true;
            }
            catch (Exception ex)
            {
                s.LastError = "not accepted: " + (ex.InnerException ?? ex).Message;
                return false;
            }
            if (!transient) Commit();
            return true;
        }

        public override void Commit()
        {
            if (_savePaused)
            {
                _file.SaveOnConfigSet = _saveBackup;
                _savePaused = false;
                _needsSave = true;
            }
            if (!_needsSave && !_dirty) return;
            try
            {
                if (_needsSave) _file.Save();
                _needsSave = false;
                TakeSnapshot();
                if (_dirty)
                {
                    Report(IsCore
                        ? "Saved " + FileName + ". BepInEx reads it when the game starts."
                        : "Saved " + FileName + " and applied to " + DisplayName + ".");
                }
            }
            catch (Exception e)
            {
                Report("Couldn't save " + FileName + ": " + e.Message, true);
            }
            _dirty = false;
        }

        // ------------------------------------------------------------------------------------------------ outside edits

        /// <summary>The file's values as they were on disk the last time ReConfig looked.</summary>
        private void TakeSnapshot()
        {
            _stamp = SafeFile.Stamp(FilePath);
            _snapshot = ReadDisk();
        }

        private Dictionary<string, string> ReadDisk()
        {
            var d = new Dictionary<string, string>();
            try
            {
                if (!System.IO.File.Exists(FilePath)) return d;
                var doc = CfgDocument.Parse(SafeFile.Read(FilePath));
                foreach (var e in doc.Entries) d[KeyOf(e.Section, e.Key)] = e.RawValue;
            }
            catch
            {
                // Unreadable right now (being written): try again next time.
            }
            return d;
        }

        /// <summary>
        /// Applies values that changed on disk since the last look and differ from memory (an edit in r2modman or a
        /// text editor) to the running mod, so the next save doesn't write the old values back.
        /// </summary>
        private bool PullExternalChanges()
        {
            var now = SafeFile.Stamp(FilePath);
            if (now.Equals(_stamp)) return false;
            var disk = ReadDisk();
            var changed = 0;
            var backup = _file.SaveOnConfigSet;
            _file.SaveOnConfigSet = false;
            try
            {
                foreach (var s in AllSettings().ToList())
                {
                    var key = KeyOf(s.Section, s.Key);
                    if (!disk.TryGetValue(key, out var raw)) continue;
                    _snapshot.TryGetValue(key, out var was);
                    if (raw == was) continue;
                    if (_orphans.TryGetValue(s, out var def))
                    {
                        var o = Orphans();
                        if (o != null && (!o.TryGetValue(def, out var mem) || mem != raw))
                        {
                            o[def] = raw;
                            changed++;
                        }
                    }
                    else if (_entries.TryGetValue(s, out var e))
                    {
                        var mem = TomlTypeConverter.ConvertToString(e.BoxedValue, e.SettingType);
                        if (mem == raw) continue;
                        e.SetSerializedValue(raw);
                        changed++;
                    }
                }
            }
            finally
            {
                _file.SaveOnConfigSet = backup;
            }
            _stamp = now;
            _snapshot = disk;
            if (changed > 0) Report("Loaded " + changed + " change(s) made to " + FileName + " outside the game.");
            return changed > 0;
        }

        public override bool CheckForExternalChanges()
        {
            if (_savePaused || _needsSave) return false;
            var changed = false;
            try
            {
                changed = PullExternalChanges();
            }
            catch (Exception e)
            {
                Warnings.Add("Couldn't read changes made outside the game: " + e.Message);
            }
            // The mod may have bound more settings since the list was built.
            if (((IDictionary<ConfigDefinition, ConfigEntryBase>)_file).Count != _entryCount)
            {
                Build();
                changed = true;
            }
            return changed;
        }

        public override void Reload()
        {
            Commit();
            Warnings.Clear();
            try
            {
                if (System.IO.File.Exists(FilePath)) _file.Reload();
                Error = null;
            }
            catch (Exception e)
            {
                Error = "The file couldn't be read: " + e.Message;
            }
            Build();
            TakeSnapshot();
        }
    }
}
