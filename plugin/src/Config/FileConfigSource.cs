using System;
using System.Collections.Generic;
using System.IO;

namespace ReConfig.Config
{
    /// <summary>
    /// A .cfg file whose plugin isn't in memory (disabled in r2modman, removed, or a file a mod reads itself).
    /// Values are read from and written to the file directly, one line at a time.
    /// </summary>
    public sealed class FileConfigSource : ConfigSource
    {
        private CfgDocument _doc;
        private FileStamp _stamp;
        private readonly Dictionary<string, string> _pending = new Dictionary<string, string>();

        public FileConfigSource(string path)
        {
            FilePath = path;
            IsLoaded = false;
            Load();
        }

        private static string KeyOf(string section, string key) => section + "\u0001" + key;

        private void Load()
        {
            Error = null;
            Warnings.Clear();
            Sections.Clear();
            _doc = null;
            try
            {
                _stamp = SafeFile.Stamp(FilePath);
                if (!_stamp.Exists)
                {
                    Error = "The file no longer exists.";
                    return;
                }
                _doc = CfgDocument.Parse(SafeFile.Read(FilePath));
            }
            catch (UnauthorizedAccessException)
            {
                Error = "Windows didn't allow the file to be read (permissions or a security program).";
                return;
            }
            catch (IOException e)
            {
                Error = "The file couldn't be read: " + e.Message;
                return;
            }
            catch (Exception e)
            {
                Error = "The file couldn't be read: " + e.Message;
                return;
            }

            DisplayName = !string.IsNullOrEmpty(_doc.PluginName) ? _doc.PluginName : Path.GetFileNameWithoutExtension(FilePath);
            Version = _doc.PluginVersion ?? "";
            Guid = _doc.PluginGuid ?? "";
            Warnings.AddRange(_doc.Problems);

            var bySection = new Dictionary<string, SettingSection>();
            foreach (var e in _doc.Entries)
            {
                if (!bySection.TryGetValue(e.Section, out var sec))
                {
                    sec = new SettingSection { Name = e.Section };
                    bySection[e.Section] = sec;
                    Sections.Add(sec);
                }
                var s = new Setting { Source = this, Section = e.Section, Key = e.Key };
                var meta = CfgDocument.ReadMeta(e);
                // An entry with no "# Setting type:" line was left in the file by an older version or written by hand.
                s.Orphan = meta.TypeName == null;
                ControlMapper.Apply(s, meta);
                sec.Settings.Add(s);
            }
            SortSettings();
        }

        public override string GetValue(Setting s)
        {
            var key = KeyOf(s.Section, s.Key);
            string raw;
            if (!_pending.TryGetValue(key, out raw))
            {
                var e = _doc?.Find(s.Section, s.Key);
                raw = e?.RawValue ?? "";
            }
            return s.TypeName == "String" ? TomlText.Unescape(raw) : raw;
        }

        public override bool HasPendingChanges => _pending.Count > 0;

        public override bool TrySetValue(Setting s, string value, bool transient)
        {
            s.LastError = null;
            if (_doc == null)
            {
                s.LastError = Error ?? "the file isn't available";
                return false;
            }
            var normalized = Normalize(s, value, out var error);
            if (normalized == null)
            {
                s.LastError = error;
                return false;
            }
            var raw = s.TypeName == "String" ? TomlText.Escape(normalized) : normalized;
            _pending[KeyOf(s.Section, s.Key)] = raw;
            if (!transient) Commit();
            return true;
        }

        public override void Commit()
        {
            if (_pending.Count == 0) return;
            var pending = new Dictionary<string, string>(_pending);
            _pending.Clear();
            try
            {
                // Someone else changed the file since it was read: start from what's on disk now.
                var now = SafeFile.Stamp(FilePath);
                if (!now.Equals(_stamp))
                {
                    if (!now.Exists)
                    {
                        Report("Not saved: " + FileName + " no longer exists.", true);
                        Load();
                        return;
                    }
                    _doc = CfgDocument.Parse(SafeFile.Read(FilePath));
                }
                var missing = 0;
                foreach (var kv in pending)
                {
                    var parts = kv.Key.Split(new[] { '\u0001' });
                    if (!_doc.SetValue(parts[0], parts[1], kv.Value)) missing++;
                }
                SafeFile.BackupOnce(FilePath);
                SafeFile.WriteAtomic(FilePath, _doc.GetBytes());
                _stamp = SafeFile.Stamp(FilePath);
                Report(missing == 0
                    ? "Saved " + FileName + ". " + DisplayName + " isn't loaded: the change applies the next time it loads."
                    : "Saved " + FileName + ", but " + missing + " setting(s) were no longer in the file.", missing > 0);
            }
            catch (Exception e)
            {
                Report("Couldn't save " + FileName + ": " + e.Message, true);
                // Show what is really in the file.
                Load();
            }
        }

        public override bool CheckForExternalChanges()
        {
            if (_pending.Count > 0) return false;
            var now = SafeFile.Stamp(FilePath);
            if (now.Equals(_stamp)) return false;
            Load();
            return true;
        }

        public override void Reload()
        {
            _pending.Clear();
            Load();
        }

        /// <summary>For tests: the document as it would be written.</summary>
        public string DebugText => _doc?.GetText();
    }
}
