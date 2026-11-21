using System;
using System.Collections.Generic;
using System.IO;

namespace ReConfig.Config
{
    /// <summary>When a file was last seen: used to notice edits made outside the game.</summary>
    public struct FileStamp : IEquatable<FileStamp>
    {
        public bool Exists;
        public long Length;
        public long WriteTicks;

        public bool Equals(FileStamp o) => Exists == o.Exists && Length == o.Length && WriteTicks == o.WriteTicks;
        public override bool Equals(object obj) => obj is FileStamp o && Equals(o);
        public override int GetHashCode() => (int)(Length ^ WriteTicks);
    }

    /// <summary>File access that never leaves a half-written config and keeps a copy of the original.</summary>
    public static class SafeFile
    {
        /// <summary>Where backups go (set by the plugin: BepInEx/cache/ReConfig/backups). Null = no backups.</summary>
        public static string BackupDirectory;
        public const int BackupsKept = 5;
        private static readonly HashSet<string> BackedUp = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public static Action<string> LogWarning = s => { };

        public static FileStamp Stamp(string path)
        {
            try
            {
                var fi = new FileInfo(path);
                if (!fi.Exists) return new FileStamp();
                return new FileStamp { Exists = true, Length = fi.Length, WriteTicks = fi.LastWriteTimeUtc.Ticks };
            }
            catch
            {
                return new FileStamp();
            }
        }

        /// <summary>Reads the whole file even while another program has it open for writing.</summary>
        public static byte[] Read(string path)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (fs.Length > 16 * 1024 * 1024) throw new IOException("the file is larger than 16 MB");
                var buf = new byte[fs.Length];
                var read = 0;
                while (read < buf.Length)
                {
                    var n = fs.Read(buf, read, buf.Length - read);
                    if (n <= 0) break;
                    read += n;
                }
                if (read < buf.Length) Array.Resize(ref buf, read);
                return buf;
            }
        }

        /// <summary>The first time a file is changed in this session, keep a copy of it (the newest few per file are kept).</summary>
        public static void BackupOnce(string path)
        {
            if (string.IsNullOrEmpty(BackupDirectory) || BackedUp.Contains(path)) return;
            BackedUp.Add(path);
            try
            {
                if (!File.Exists(path)) return;
                Directory.CreateDirectory(BackupDirectory);
                var name = Path.GetFileName(path);
                var dest = Path.Combine(BackupDirectory, name + "." + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".bak");
                File.Copy(path, dest, true);
                var olds = new List<string>(Directory.GetFiles(BackupDirectory, name + ".*.bak"));
                olds.Sort(StringComparer.Ordinal);
                for (var i = 0; i < olds.Count - BackupsKept; i++)
                {
                    try { File.Delete(olds[i]); }
                    catch { /* an old backup that can't be deleted is harmless */ }
                }
            }
            catch (Exception e)
            {
                LogWarning("Couldn't back up " + path + ": " + e.Message);
            }
        }

        /// <summary>
        /// Writes through a temporary file in the same folder, then swaps it in, so the config is never left half
        /// written. Falls back to copying over the file if the swap isn't possible.
        /// </summary>
        public static void WriteAtomic(string path, byte[] bytes)
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var tmp = path + ".reconfig-tmp";
            File.WriteAllBytes(tmp, bytes);
            try
            {
                if (File.Exists(path))
                {
                    try
                    {
                        File.Replace(tmp, path, null);
                        return;
                    }
                    catch (Exception)
                    {
                        // Replace isn't available everywhere (or the file is open without delete sharing): copy instead.
                    }
                    File.Copy(tmp, path, true);
                }
                else
                {
                    File.Move(tmp, path);
                    return;
                }
            }
            finally
            {
                try
                {
                    if (File.Exists(tmp)) File.Delete(tmp);
                }
                catch
                {
                    // A leftover temp file is harmless.
                }
            }
        }
    }
}
