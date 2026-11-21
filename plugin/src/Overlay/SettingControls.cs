using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using ReConfig.Config;
using ReConfig.UI;

namespace ReConfig.Overlay
{
    /// <summary>One row of the settings editor: the control chosen for the setting, its ↶ button, tooltip and menu.</summary>
    public sealed partial class OverlayHost
    {
        private struct Edit
        {
            public bool Changed;
            public string Value;
            /// <summary>A control in a popup (outside the row's group) is being dragged.</summary>
            public bool Dragging;
            /// <summary>A control in a popup was released this frame.</summary>
            public bool Released;
        }

        private void DrawSetting(ConfigSource src, Setting s)
        {
            var g = _gui;
            g.PushId(s.Section + "\u0001" + s.Key);
            g.BeginDisabled(s.ReadOnly);
            g.BeginGroup();
            Edit edit;
            try
            {
                edit = DrawControl(s);
            }
            catch (Exception e)
            {
                edit = default;
                g.TextColored(Style.ColorRed, s.DisplayName + ": " + e.Message);
            }
            var group = g.EndGroup();
            g.EndDisabled();

            var tooltip = g.IsItemHoveredForTooltip() && !g.IsAnyItemActive;
            if (g.BeginPopupContextItem("##context"))
            {
                SettingContextMenu(src, s);
                g.EndPopup();
            }

            var dragging = group.Active || edit.Dragging;
            if (edit.Changed)
            {
                // While a slider is dragged (or a step button held) the change applies but isn't written yet.
                if (!src.TrySetValue(s, edit.Value, dragging)) ShowMessage(s.DisplayName + ": " + s.LastError, true);
            }
            // Written once the control lets go: a click, a commit, or the end of a drag.
            if ((edit.Changed && !dragging) || group.Deactivated || edit.Released) src.Commit();

            if (!s.IsDefault && !s.ReadOnly && s.HasDefault && !s.Orphan)
            {
                g.SameLine();
                if (g.SmallButton(Icons.Undo))
                {
                    if (!src.TrySetValue(s, s.DefaultText, false)) ShowMessage(s.DisplayName + ": " + s.LastError, true);
                }
                g.SetItemTooltip("Reset to default (" + ShortValue(s, s.DefaultText) + ")");
            }
            if (tooltip) g.SetTooltip(SettingTooltip(s));

            if (_settings.ShowDescriptions && s.Description.Length > 0)
            {
                g.PushColor(StyleCol.Text, g.Style.Colors[(int)StyleCol.TextDisabled]);
                g.TextWrapped(s.Description);
                g.PopColor();
            }
            if (s.LastError != null) g.TextWrappedColored(Style.ColorRed, s.LastError);
            g.PopId();
        }

        private Edit DrawControl(Setting s)
        {
            var g = _gui;
            var label = s.DisplayName + (s.Orphan ? " (unused)" : "");
            var value = s.Value;
            var e = new Edit();
            switch (s.Control)
            {
                case ControlKind.Checkbox:
                {
                    var b = string.Equals(value?.Trim(), "true", StringComparison.OrdinalIgnoreCase);
                    if (g.Checkbox(label, ref b))
                    {
                        e.Changed = true;
                        e.Value = b ? "true" : "false";
                    }
                    break;
                }
                case ControlKind.Slider:
                {
                    if (!Setting.TryNumber(value, out var v)) v = s.Min;
                    string fmt = null;
                    if (s.ShowAsPercent && s.Max > s.Min) fmt = ((v - s.Min) / (s.Max - s.Min) * 100.0).ToString("0", CultureInfo.InvariantCulture) + "%";
                    if (g.SliderWithButtons(label, ref v, s.Min, s.Max, s.Step, s.Decimals, s.IsInteger, fmt))
                    {
                        e.Changed = true;
                        e.Value = TomlText.FormatNumber(v, s.IsInteger, 10);
                    }
                    break;
                }
                case ControlKind.Combo:
                {
                    var index = -1;
                    for (var i = 0; i < s.Options.Length; i++)
                        if (string.Equals(s.Options[i], value?.Trim(), StringComparison.OrdinalIgnoreCase)) index = i;
                    if (g.ComboWithButtons(label, s.Options, ref index, value) && index >= 0)
                    {
                        e.Changed = true;
                        e.Value = s.Options[index];
                    }
                    break;
                }
                case ControlKind.Flags:
                    e = FlagsControl(s, label, value);
                    break;
                case ControlKind.Number:
                    e = NumberControl(s, label, value);
                    break;
                case ControlKind.Key:
                {
                    var k = value ?? "";
                    if (g.KeyBox(label, ref k))
                    {
                        e.Changed = true;
                        e.Value = k;
                    }
                    break;
                }
                case ControlKind.Color:
                    e = ColorControl(s, label, value);
                    break;
                case ControlKind.Vector:
                    e = VectorControl(s, label, value);
                    break;
                default:
                {
                    var t = value ?? "";
                    if (g.InputText(label, ref t))
                    {
                        e.Changed = true;
                        e.Value = t;
                    }
                    break;
                }
            }
            return e;
        }

        /// <summary>[Flags] enums: a combo whose list has a checkbox for each value.</summary>
        private Edit FlagsControl(Setting s, string label, string value)
        {
            var g = _gui;
            var e = new Edit();
            var chosen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in (value ?? "").Split(new[] { ',' }))
                if (p.Trim().Length > 0) chosen.Add(p.Trim());
            if (g.BeginCombo(label, value))
            {
                foreach (var o in s.Options)
                {
                    var on = chosen.Contains(o);
                    if (g.Checkbox(o + "##flag", ref on))
                    {
                        if (on)
                        {
                            if (o == "None" || o == "All")
                                chosen.Clear();
                            else
                                chosen.Remove("None");
                            chosen.Add(o);
                        }
                        else
                        {
                            chosen.Remove(o);
                        }
                        var ordered = new List<string>();
                        foreach (var x in s.Options)
                            if (chosen.Contains(x)) ordered.Add(x);
                        e.Changed = true;
                        e.Value = string.Join(", ", ordered.ToArray());
                    }
                }
                g.EndCombo();
            }
            return e;
        }

        /// <summary>Numbers with no range: a text box (whole numbers also get ImGui's "-" "+" buttons).</summary>
        private Edit NumberControl(Setting s, string label, string value)
        {
            var g = _gui;
            var e = new Edit();
            var st = g.Style;
            var buttonSize = g.FrameHeight();
            var width = g.CalcItemWidth();
            var text = value ?? "";
            g.BeginGroup();
            g.PushId(label);
            var inputW = s.IsInteger ? Math.Max(1f, width - 2f * (st.ItemInnerSpacing.X + buttonSize)) : width;
            if (g.InputText("##value", ref text, null, InputTextFlags.CharsNumeric | InputTextFlags.AutoSelectAll, inputW))
            {
                e.Changed = true;
                e.Value = text.Trim();
            }
            if (s.IsInteger)
            {
                Setting.TryNumber(value, out var v);
                g.SameLine(0f, st.ItemInnerSpacing.X);
                if (g.Button("-", new Vec2(buttonSize, 0f), Gui.ButtonFlags.Repeat) && v > s.Min)
                {
                    e.Changed = true;
                    e.Value = TomlText.FormatNumber(v - 1, true, 0);
                }
                g.SameLine(0f, st.ItemInnerSpacing.X);
                if (g.Button("+", new Vec2(buttonSize, 0f), Gui.ButtonFlags.Repeat) && v < s.Max)
                {
                    e.Changed = true;
                    e.Value = TomlText.FormatNumber(v + 1, true, 0);
                }
            }
            g.PopId();
            g.SameLine(0f, st.ItemInnerSpacing.X);
            g.TextUnformatted(label);
            g.EndGroup();
            return e;
        }

        /// <summary>Colours: hex text box and a swatch; the swatch opens R, G, B, A sliders.</summary>
        private Edit ColorControl(Setting s, string label, string value)
        {
            var g = _gui;
            var st = g.Style;
            var e = new Edit();
            if (!Col.TryParseHex(value, out var col)) col = Col.Rgba(255, 255, 255);
            var width = g.CalcItemWidth();
            var swatch = g.FrameHeight();
            g.BeginGroup();
            g.PushId(label);
            var hex = value ?? "";
            if (g.InputText("##hex", ref hex, "RRGGBBAA", InputTextFlags.AutoSelectAll, Math.Max(1f, width - swatch - st.ItemInnerSpacing.X)))
            {
                e.Changed = true;
                e.Value = hex.Trim();
            }
            g.SameLine(0f, st.ItemInnerSpacing.X);
            var swatchPos = g.GetCursorScreenPos();
            if (g.ColorButton("##swatch", col, new Vec2(swatch, swatch))) g.OpenPopup("##picker");
            g.SetItemTooltip("#" + Col.ToHex(col) + "\nClick to change.");
            if (g.BeginPopup("##picker", new Vec2(swatchPos.X, swatchPos.Y + swatch + 2f)))
            {
                g.PushItemWidth(14f * g.FontSize);
                double r = Col.R(col), gg = Col.G(col), b = Col.B(col), a = Col.A(col);
                var changed = false;
                bool Channel(string name, ref double v, ref Edit ed)
                {
                    var c = g.SliderDouble(name, ref v, 0, 255, 0, true);
                    if (g.IsItemActive()) ed.Dragging = true;
                    if (g.IsItemDeactivated()) ed.Released = true;
                    return c;
                }
                changed |= Channel("R", ref r, ref e);
                changed |= Channel("G", ref gg, ref e);
                changed |= Channel("B", ref b, ref e);
                changed |= Channel("A", ref a, ref e);
                g.PopItemWidth();
                if (changed)
                {
                    e.Changed = true;
                    e.Value = Col.ToHex(Col.Rgba((int)r, (int)gg, (int)b, (int)a));
                }
                g.ColorButton("##preview", Col.Rgba((int)r, (int)gg, (int)b, (int)a), new Vec2(14f * g.FontSize, g.FrameHeight()));
                g.EndPopup();
            }
            g.PopId();
            g.SameLine(0f, st.ItemInnerSpacing.X);
            g.TextUnformatted(label);
            g.EndGroup();
            return e;
        }

        /// <summary>Vector2/3/4 and Quaternion: one number box per component.</summary>
        private Edit VectorControl(Setting s, string label, string value)
        {
            var g = _gui;
            var st = g.Style;
            var e = new Edit();
            var n = Math.Max(2, s.VectorComponents);
            if (!ConfigSource.TryParseVector(value, n, out var comps)) comps = new double[n];
            var width = g.CalcItemWidth();
            var each = Math.Max(1f, (float)Math.Floor((width - st.ItemInnerSpacing.X * (n - 1)) / n));
            g.BeginGroup();
            g.PushId(label);
            for (var i = 0; i < n; i++)
            {
                if (i > 0) g.SameLine(0f, st.ItemInnerSpacing.X);
                var t = comps[i].ToString("0.######", CultureInfo.InvariantCulture);
                if (g.InputText("##c" + i, ref t, null, InputTextFlags.CharsNumeric | InputTextFlags.AutoSelectAll, each) && Setting.TryNumber(t, out var v))
                {
                    comps[i] = v;
                    e.Changed = true;
                    e.Value = ConfigSource.FormatVector(comps);
                }
            }
            g.PopId();
            g.SameLine(0f, st.ItemInnerSpacing.X);
            g.TextUnformatted(label);
            g.EndGroup();
            return e;
        }

        private void SettingContextMenu(ConfigSource src, Setting s)
        {
            var g = _gui;
            var w = 18f * g.FontSize;
            if (s.HasDefault && !s.Orphan && !s.ReadOnly)
            {
                if (g.Button(Icons.Undo + " Reset to default", new Vec2(w, 0f)))
                {
                    if (!src.TrySetValue(s, s.DefaultText, false)) ShowMessage(s.DisplayName + ": " + s.LastError, true);
                    g.CloseCurrentPopup();
                }
            }
            if (g.Button(Icons.Copy + " Copy value", new Vec2(w, 0f)))
            {
                g.IO.SetClipboard(s.Value);
                g.CloseCurrentPopup();
            }
            if (g.Button(Icons.Copy + " Copy name ([" + s.Section + "] " + s.Key + ")", new Vec2(w, 0f)))
            {
                g.IO.SetClipboard(s.Section + "." + s.Key);
                g.CloseCurrentPopup();
            }
        }

        private static string ShortValue(Setting s, string v)
        {
            if (v == null) return "";
            if (v.Length == 0) return s.Control == ControlKind.Key ? "none" : "empty";
            return v.Length > 40 ? v.Substring(0, 37) + "..." : v;
        }

        private string SettingTooltip(Setting s)
        {
            var sb = new StringBuilder();
            if (s.Description.Length > 0) sb.Append(s.Description).Append("\n\n");
            if (s.Orphan)
            {
                sb.Append("This value is in the file, but the mod's current version doesn't use it (BepInEx keeps such values). It's edited as text.\n\n");
            }
            else
            {
                if (!string.IsNullOrEmpty(s.TypeName)) sb.Append("Type: ").Append(s.TypeName);
                if (s.HasDefault) sb.Append("    Default: ").Append(ShortValue(s, s.DefaultText));
                if (s.Control == ControlKind.Slider) sb.Append("    Range: ").Append(TomlText.FormatNumber(s.Min, s.IsInteger, 10)).Append(" to ").Append(TomlText.FormatNumber(s.Max, s.IsInteger, 10));
                else if (s.Options != null && (s.Control == ControlKind.Combo || s.Control == ControlKind.Flags)) sb.Append("\nValues: ").Append(string.Join(", ", s.Options)).Append(s.Control == ControlKind.Flags ? " (more than one can be on)" : "");
                sb.Append("\n");
                if (s.Control == ControlKind.Slider) sb.Append("Ctrl+click the slider to type a value.\n");
            }
            sb.Append('[').Append(s.Section).Append("] ").Append(s.Key).Append('\n');
            sb.Append(ControlMapper.Describe(s.Hint));
            if (s.ReadOnly) sb.Append("\nThe mod marks this setting read-only.");
            return sb.ToString();
        }
    }
}
