using System;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ReConfig.Config
{
    /// <summary>
    /// BepInEx's text forms for values in .cfg files, reproduced for files whose plugin isn't loaded (loaded plugins
    /// go through BepInEx's own TomlTypeConverter).
    /// </summary>
    public static class TomlText
    {
        /// <summary>BepInEx 5's TomlTypeConverter.Escape for strings (it leaves backslashes as they are).</summary>
        public static string Escape(string txt)
        {
            if (string.IsNullOrEmpty(txt)) return string.Empty;
            var sb = new StringBuilder(txt.Length + 2);
            foreach (var c in txt)
            {
                switch (c)
                {
                    case '\0': sb.Append(@"\0"); break;
                    case '\a': sb.Append(@"\a"); break;
                    case '\b': sb.Append(@"\b"); break;
                    case '\t': sb.Append(@"\t"); break;
                    case '\n': sb.Append(@"\n"); break;
                    case '\v': sb.Append(@"\v"); break;
                    case '\f': sb.Append(@"\f"); break;
                    case '\r': sb.Append(@"\r"); break;
                    case '\'': sb.Append(@"\'"); break;
                    case '\\': sb.Append(@"\"); break;
                    case '"': sb.Append("\\\""); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }

        private static readonly Regex UnescapedWindowsPath = new Regex(@"^""?\w:\\(?!\\)(?!.+\\\\)");

        /// <summary>BepInEx 5's string reading: Windows paths written with single backslashes are left alone.</summary>
        public static string Unescape(string txt)
        {
            if (string.IsNullOrEmpty(txt)) return txt ?? "";
            if (UnescapedWindowsPath.IsMatch(txt)) return txt;
            var sb = new StringBuilder(txt.Length);
            for (var i = 0; i < txt.Length;)
            {
                var num = txt.IndexOf('\\', i);
                if (num < 0 || num == txt.Length - 1) num = txt.Length;
                sb.Append(txt, i, num - i);
                if (num >= txt.Length) break;
                var c = txt[num + 1];
                switch (c)
                {
                    case '0': sb.Append('\0'); break;
                    case 'a': sb.Append('\a'); break;
                    case 'b': sb.Append('\b'); break;
                    case 't': sb.Append('\t'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'v': sb.Append('\v'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'r': sb.Append('\r'); break;
                    case '\'': sb.Append('\''); break;
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    default: sb.Append('\\').Append(c); break;
                }
                i = num + 2;
            }
            return sb.ToString();
        }

        /// <summary>A number as BepInEx writes it: integers plainly, floats without trailing zeros, invariant culture.</summary>
        public static string FormatNumber(double v, bool isInteger, int decimals)
        {
            if (isInteger) return Math.Round(v).ToString("0", CultureInfo.InvariantCulture);
            var r = Math.Round(v, Math.Max(0, Math.Min(10, decimals)));
            return r.ToString("0.##########", CultureInfo.InvariantCulture);
        }

        public static bool TryParseBool(string s, out bool v)
        {
            return bool.TryParse((s ?? "").Trim(), out v);
        }
    }
}
