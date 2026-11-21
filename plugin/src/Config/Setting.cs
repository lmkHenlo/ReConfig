using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace ReConfig.Config
{
    /// <summary>
    /// What is known about a setting, from a live BepInEx entry or from the comments BepInEx writes above it in
    /// the file. The control is chosen from this, never from the setting's name.
    /// </summary>
    public sealed class SettingMeta
    {
        public string TypeName;
        public bool IsEnum;
        public bool IsFlags;
        public string[] ListValues;
        public bool HasRange;
        public double RangeMin;
        public double RangeMax;
        public string DefaultText;
        public bool HasDefault;
        public string Description = "";

        // ConfigurationManager's ConfigurationManagerAttributes, when a plugin supplies them.
        public bool? Browsable;
        public bool? ReadOnly;
        public bool? IsAdvanced;
        public int? Order;
        public string DispName;
        public bool ShowRangeAsPercent;

        private static readonly HashSet<string> IntegerTypes = new HashSet<string> { "Byte", "SByte", "Int16", "UInt16", "Int32", "UInt32", "Int64", "UInt64" };
        private static readonly HashSet<string> FloatTypes = new HashSet<string> { "Single", "Double", "Decimal" };

        public static bool IsIntegerType(string t) => t != null && IntegerTypes.Contains(t);
        public static bool IsFloatType(string t) => t != null && FloatTypes.Contains(t);

        public static bool IsKnownTypeName(string t)
        {
            return t == "Boolean" || t == "String" || t == "KeyboardShortcut" || t == "Color" || t == "Vector2" || t == "Vector3" || t == "Vector4" || t == "Quaternion" || IsIntegerType(t) || IsFloatType(t);
        }

        public static double IntegerMin(string t)
        {
            switch (t)
            {
                case "Byte": case "UInt16": case "UInt32": case "UInt64": return 0;
                case "SByte": return sbyte.MinValue;
                case "Int16": return short.MinValue;
                case "Int32": return int.MinValue;
                default: return long.MinValue;
            }
        }

        public static double IntegerMax(string t)
        {
            switch (t)
            {
                case "Byte": return byte.MaxValue;
                case "SByte": return sbyte.MaxValue;
                case "Int16": return short.MaxValue;
                case "UInt16": return ushort.MaxValue;
                case "Int32": return int.MaxValue;
                case "UInt32": return uint.MaxValue;
                default: return long.MaxValue;
            }
        }
    }

    public enum ControlKind
    {
        Checkbox,
        Slider,
        Combo,
        Flags,
        Number,
        Text,
        Key,
        Color,
        Vector,
    }

    /// <summary>When a change to the setting takes effect.</summary>
    public enum ApplyHint
    {
        /// <summary>The mod listens for changes to this setting.</summary>
        Immediate,
        /// <summary>The mod is loaded and doesn't listen for changes: it uses the new value when it next reads it, which for some settings is the next start.</summary>
        WhenRead,
        /// <summary>The description says the setting is only read at certain times (a restart, start-up, hosting starting).</summary>
        SaysRestart,
        /// <summary>The mod isn't loaded (disabled, or not installed): the value is used the next time it loads.</summary>
        AfterRestart,
    }

    public sealed class SettingSection
    {
        public string Name;
        public readonly List<Setting> Settings = new List<Setting>();
    }

    /// <summary>One setting as the overlay sees it: metadata, the chosen control, and access to its value.</summary>
    public sealed class Setting
    {
        public ConfigSource Source;
        public string Section;
        public string Key;
        public string DisplayName;
        public string Description = "";
        public string TypeName;
        public ControlKind Control;
        public bool IsInteger;
        public bool HasRange;
        public double Min;
        public double Max;
        public double Step = 1;
        public int Decimals;
        public bool ShowAsPercent;
        public string[] Options;
        public int VectorComponents;
        public bool HasDefault;
        public string DefaultText;
        public bool ReadOnly;
        public bool Advanced;
        public bool Hidden;
        public int Order;
        /// <summary>In the file but not bound by the mod's code (BepInEx keeps such values as "orphaned").</summary>
        public bool Orphan;
        public ApplyHint Hint;
        /// <summary>Set when the last attempt to change the value failed.</summary>
        public string LastError;

        /// <summary>The value as the user edits it (strings unescaped; everything else as BepInEx writes it).</summary>
        public string Value => Source.GetValue(this);

        public bool IsDefault
        {
            get
            {
                if (!HasDefault) return true;
                var v = Value;
                if (v == DefaultText) return true;
                switch (Control)
                {
                    case ControlKind.Checkbox:
                        return string.Equals(v, DefaultText, StringComparison.OrdinalIgnoreCase);
                    case ControlKind.Slider:
                    case ControlKind.Number:
                        if (TryNumber(v, out var a) && TryNumber(DefaultText, out var b))
                        {
                            var threshold = IsInteger ? 0.5 : Math.Max(Step * 0.75, 1e-9);
                            return Math.Abs(a - b) < threshold;
                        }
                        return false;
                    case ControlKind.Combo:
                    case ControlKind.Flags:
                    case ControlKind.Key:
                        return NormalizeList(v) == NormalizeList(DefaultText);
                    case ControlKind.Color:
                        return string.Equals(v, DefaultText, StringComparison.OrdinalIgnoreCase);
                }
                return false;
            }
        }

        private static string NormalizeList(string s)
        {
            if (s == null) return "";
            var parts = s.Split(new[] { ',', '+' }, StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i < parts.Length; i++) parts[i] = parts[i].Trim().ToLowerInvariant();
            Array.Sort(parts, StringComparer.Ordinal);
            return string.Join(",", parts);
        }

        public static bool TryNumber(string s, out double v)
        {
            return double.TryParse((s ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v);
        }

        /// <summary>Text used by the search box.</summary>
        public bool Matches(string filter)
        {
            if (string.IsNullOrEmpty(filter)) return true;
            return Contains(DisplayName, filter) || Contains(Key, filter) || Contains(Section, filter) || Contains(Description, filter);
        }

        internal static bool Contains(string s, string f) => s != null && s.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0;

        public override string ToString() => "[" + Section + "] " + Key;
    }

    /// <summary>Chooses the control for a setting from its metadata, the way r2modman and ConfigurationManager would.</summary>
    public static class ControlMapper
    {
        // Descriptions that say a value is only picked up at certain times ("Needs a game restart.", "Read at startup.",
        // "Read when hosting starts."). Used for the tooltip only; never to pick a control.
        private static readonly Regex RestartWords = new Regex(@"\b(restart|relaunch|read (at|on) start-?up|read when [^.]*starts?|(on|at) (the )?next (start|launch))\b", RegexOptions.IgnoreCase);

        public static void Apply(Setting s, SettingMeta m)
        {
            s.TypeName = m.TypeName ?? "";
            s.Description = m.Description ?? "";
            s.HasDefault = m.HasDefault;
            s.DefaultText = m.DefaultText ?? "";
            s.DisplayName = string.IsNullOrEmpty(m.DispName) ? s.Key : m.DispName;
            s.ReadOnly = m.ReadOnly == true;
            s.Advanced = m.IsAdvanced == true;
            s.Hidden = m.Browsable == false;
            s.Order = m.Order ?? 0;
            s.ShowAsPercent = m.ShowRangeAsPercent;

            var t = s.TypeName;
            if (t == "Boolean")
            {
                s.Control = ControlKind.Checkbox;
            }
            else if (m.ListValues != null && m.ListValues.Length > 0)
            {
                s.Options = m.ListValues;
                s.Control = m.IsFlags ? ControlKind.Flags : ControlKind.Combo;
            }
            else if (SettingMeta.IsIntegerType(t) || SettingMeta.IsFloatType(t))
            {
                s.IsInteger = SettingMeta.IsIntegerType(t);
                if (m.HasRange && m.RangeMax > m.RangeMin)
                {
                    s.Control = ControlKind.Slider;
                    s.HasRange = true;
                    s.Min = m.RangeMin;
                    s.Max = m.RangeMax;
                }
                else
                {
                    s.Control = ControlKind.Number;
                    s.Min = s.IsInteger ? SettingMeta.IntegerMin(t) : double.MinValue;
                    s.Max = s.IsInteger ? SettingMeta.IntegerMax(t) : double.MaxValue;
                }
                ChooseStep(s);
            }
            else if (t == "KeyboardShortcut")
            {
                s.Control = ControlKind.Key;
            }
            else if (t == "Color")
            {
                s.Control = ControlKind.Color;
            }
            else if (t == "Vector2" || t == "Vector3" || t == "Vector4" || t == "Quaternion")
            {
                s.Control = ControlKind.Vector;
                s.VectorComponents = t == "Vector2" ? 2 : t == "Vector3" ? 3 : 4;
            }
            else
            {
                s.Control = ControlKind.Text;
            }

            if (s.Source != null && !s.Source.IsLoaded) s.Hint = ApplyHint.AfterRestart;
            else if (RestartWords.IsMatch(s.Description)) s.Hint = ApplyHint.SaysRestart;
            else s.Hint = ApplyHint.WhenRead;
        }

        /// <summary>
        /// ReShade's step rule: 1 for integers; for floats 1/100 of the range rounded down to a power of ten. The step
        /// sets the decimals shown, and dragged values are rounded to them.
        /// </summary>
        private static void ChooseStep(Setting s)
        {
            if (s.IsInteger)
            {
                s.Step = 1;
                s.Decimals = 0;
                return;
            }
            var range = s.HasRange ? s.Max - s.Min : 0;
            var step = range > 0 ? Math.Pow(10, Math.Floor(Math.Log10(range)) - 2) : 0.01;
            if (step < 1e-6) step = 1e-6;
            s.Step = step;
            var decimals = Math.Max(0, (int)-Math.Floor(Math.Log10(step) + 1e-9));
            // Never show fewer decimals than the default value has.
            decimals = Math.Max(decimals, DecimalsOf(s.DefaultText));
            s.Decimals = Math.Min(decimals, 6);
        }

        private static int DecimalsOf(string s)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            s = s.Trim();
            if (s.IndexOfAny(new[] { 'e', 'E' }) >= 0) return 0;
            var dot = s.IndexOf('.');
            return dot < 0 ? 0 : s.Length - dot - 1;
        }

        /// <summary>One line for the tooltip on when a change takes effect.</summary>
        public static string Describe(ApplyHint h)
        {
            switch (h)
            {
                case ApplyHint.Immediate: return "Applies right away: the mod listens for changes to this setting.";
                case ApplyHint.WhenRead: return "Saved right away. The mod uses it the next time it reads it; settings it only reads at start-up need a game restart.";
                case ApplyHint.SaysRestart: return "Saved right away. Its description says when it takes effect (a restart, or a moment such as hosting starting).";
                default: return "Saved to the file. The mod isn't loaded, so it's used the next time the mod loads.";
            }
        }
    }
}
