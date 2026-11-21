using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx.Logging;
using ReConfig.UI;
using ReConfig.UI.Fonts;

namespace ReConfig.Platform
{
    /// <summary>
    /// The overlay's fonts: ProggyClean (Dear ImGui's and ReShade's default) and Fork Awesome icons, both shipped
    /// inside the DLL, plus a Windows font for characters ProggyClean doesn't have.
    /// </summary>
    internal static class FontLoader
    {
        private static readonly string[] Fallbacks = { "segoeui.ttf", "arial.ttf", "tahoma.ttf", "verdana.ttf" };

        public static List<FontSource> Load(ManualLogSource log)
        {
            var sources = new List<FontSource>();
            var proggy = Embedded("ProggyClean.ttf", log);
            if (proggy != null) sources.Add(new FontSource { Face = proggy, GlyphOffsetY = 1f });
            var icons = Embedded("forkawesome-webfont.ttf", log);
            if (icons != null) sources.Add(new FontSource { Face = icons, First = Icons.First, Last = Icons.Last });

            var fallback = SystemFont(log);
            if (fallback != null) sources.Add(new FontSource { Face = fallback });
            if (sources.Count == 0 || sources[0].Face != proggy)
            {
                // Without ProggyClean the first usable face sets the metrics.
                log.LogWarning("ProggyClean couldn't be loaded; the overlay uses " + (fallback?.FamilyName ?? "no font") + " instead.");
            }
            return sources;
        }

        private static TrueTypeFont Embedded(string name, ManualLogSource log)
        {
            try
            {
                var asm = Assembly.GetExecutingAssembly();
                using (var s = asm.GetManifestResourceStream("ReConfig." + name))
                {
                    if (s == null)
                    {
                        log.LogWarning("Font " + name + " isn't in the DLL.");
                        return null;
                    }
                    var ms = new MemoryStream();
                    var buffer = new byte[81920];
                    int n;
                    while ((n = s.Read(buffer, 0, buffer.Length)) > 0) ms.Write(buffer, 0, n);
                    var f = TrueTypeFont.Load(ms.ToArray(), 0, out var error);
                    if (f == null) log.LogWarning("Font " + name + " couldn't be read: " + error);
                    return f;
                }
            }
            catch (Exception e)
            {
                log.LogWarning("Font " + name + " couldn't be read: " + e.Message);
                return null;
            }
        }

        private static TrueTypeFont SystemFont(ManualLogSource log)
        {
            string dir;
            try
            {
                // SpecialFolder.Fonts (20) isn't in .NET 3.5's enum; the value works on every runtime.
                dir = Environment.GetFolderPath((Environment.SpecialFolder)20);
                if (string.IsNullOrEmpty(dir)) dir = Path.Combine(Environment.GetEnvironmentVariable("WINDIR") ?? "C:\\Windows", "Fonts");
            }
            catch
            {
                dir = "C:\\Windows\\Fonts";
            }
            foreach (var name in Fallbacks)
            {
                try
                {
                    var path = Path.Combine(dir, name);
                    if (!File.Exists(path)) continue;
                    var f = TrueTypeFont.Load(File.ReadAllBytes(path), 0, out _);
                    if (f != null) return f;
                }
                catch
                {
                    // Try the next one.
                }
            }
            log.LogInfo("No Windows font found for characters ProggyClean lacks; they show as '?'.");
            return null;
        }
    }
}
