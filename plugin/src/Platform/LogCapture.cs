using System;
using System.IO;
using System.Text.RegularExpressions;
using BepInEx;
using BepInEx.Logging;
using ReConfig.Overlay;
using OverlayLogLevel = ReConfig.Overlay.LogLevel;
using BepLogLevel = BepInEx.Logging.LogLevel;

namespace ReConfig.Platform
{
    /// <summary>Feeds BepInEx's log into the Log tab: the lines already written this session, then every new one.</summary>
    internal sealed class LogCapture : ILogListener
    {
        private readonly LogBuffer _buffer;
        private static readonly Regex LineFormat = new Regex(@"^\[(\w+)\s*:\s*([^\]]*)\]\s?(.*)$");

        public LogCapture(LogBuffer buffer)
        {
            _buffer = buffer;
        }

        public void LoadExisting()
        {
            try
            {
                var path = Path.Combine(Paths.BepInExRootPath, "LogOutput.log");
                if (!File.Exists(path)) return;
                string text;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var r = new StreamReader(fs))
                    text = r.ReadToEnd();
                var lines = text.Replace("\r\n", "\n").Split(new[] { '\n' });
                var start = Math.Max(0, lines.Length - 1500);
                OverlayLogLevel level = OverlayLogLevel.Info;
                var source = "";
                for (var i = start; i < lines.Length; i++)
                {
                    var l = lines[i];
                    if (l.Length == 0) continue;
                    var m = LineFormat.Match(l);
                    if (m.Success)
                    {
                        level = Parse(m.Groups[1].Value);
                        source = m.Groups[2].Value.Trim();
                        _buffer.Add(level, source, m.Groups[3].Value);
                    }
                    else
                    {
                        _buffer.Add(level, source, l);
                    }
                }
            }
            catch
            {
                // The Log tab simply starts empty.
            }
        }

        private static OverlayLogLevel Parse(string s)
        {
            switch (s)
            {
                case "Fatal": return OverlayLogLevel.Fatal;
                case "Error": return OverlayLogLevel.Error;
                case "Warning": return OverlayLogLevel.Warning;
                case "Message": return OverlayLogLevel.Message;
                case "Debug": return OverlayLogLevel.Debug;
                default: return OverlayLogLevel.Info;
            }
        }

        public void LogEvent(object sender, LogEventArgs e)
        {
            try
            {
                var lv = e.Level;
                OverlayLogLevel level;
                if ((lv & BepLogLevel.Fatal) != 0) level = OverlayLogLevel.Fatal;
                else if ((lv & BepLogLevel.Error) != 0) level = OverlayLogLevel.Error;
                else if ((lv & BepLogLevel.Warning) != 0) level = OverlayLogLevel.Warning;
                else if ((lv & BepLogLevel.Message) != 0) level = OverlayLogLevel.Message;
                else if ((lv & BepLogLevel.Debug) != 0) level = OverlayLogLevel.Debug;
                else level = OverlayLogLevel.Info;
                _buffer.Add(level, e.Source?.SourceName ?? "", e.Data?.ToString() ?? "");
            }
            catch
            {
                // Never let the overlay break logging.
            }
        }

        public void Dispose()
        {
        }
    }
}
