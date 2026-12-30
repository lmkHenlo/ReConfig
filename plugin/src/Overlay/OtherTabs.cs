using System;
using System.Collections.Generic;
using ReConfig.Config;
using ReConfig.UI;

namespace ReConfig.Overlay
{
    /// <summary>The Mods (ReShade's Add-ons), Settings, Log and About tabs.</summary>
    public sealed partial class OverlayHost
    {
        private string _modsFilter = "";
        private readonly HashSet<string> _modsOpen = new HashSet<string>();
        private string _logFilter = "";
        private bool _logWrap;
        private int _logVersion = -1;
        private List<LogLine> _logLines = new List<LogLine>();
        private bool _logScrollToBottom = true;

        // ================================================================================================ Mods

        private void DrawMods()
        {
            var g = _gui;
            SearchBox("##modsfilter", ref _modsFilter, "Search " + _catalog.Sources.Count + " config files", 0f);
            g.Spacing();
            g.BeginChild("##modlist", new Vec2(0f, 0f), false);
            var width = g.GetContentRegionAvail().X;
            var i = 0;
            foreach (var src in _catalog.Sources)
            {
                i++;
                if (!string.IsNullOrEmpty(_modsFilter) && !Setting.Contains(src.DisplayName, _modsFilter) && !Setting.Contains(src.FileName, _modsFilter) && !Setting.Contains(src.Guid, _modsFilter)) continue;
                g.PushId(i);
                var key = src.FilePath;
                var start = g.GetCursorScreenPos();
                g.BeginGroup();
                g.Dummy(new Vec2(0f, 0f));
                g.SetCursorScreenPos(new Vec2(start.X + g.Style.WindowPadding.X, start.Y + g.Style.WindowPadding.Y));
                var open = _modsOpen.Contains(key);
                if (g.ArrowButton("##open", open ? Dir.Down : Dir.Right))
                {
                    if (open) _modsOpen.Remove(key);
                    else _modsOpen.Add(key);
                    open = !open;
                }
                g.SameLine();
                g.AlignTextToFramePadding();
                var nameCol = src.Error != null ? Style.ColorRed : src.IsLoaded ? g.Style.Colors[(int)StyleCol.Text] : g.Style.Colors[(int)StyleCol.TextDisabled];
                g.TextColored(nameCol, src.DisplayName);
                g.SameLine();
                g.TextDisabled(src.IsSelf ? "(this overlay)" : src.IsCore ? "(mod loader)" : src.Error != null ? "(can't be read)" : src.IsLoaded ? "(loaded)" : "(not loaded)");
                if (open)
                {
                    g.Spacing();
                    var valueX = g.GetWindowWidth() * 0.25f;
                    Row("File:", src.FilePath, valueX);
                    if (!string.IsNullOrEmpty(src.Guid)) Row("GUID:", src.Guid, valueX);
                    if (!string.IsNullOrEmpty(src.Version)) Row("Version:", src.Version, valueX);
                    Row("Settings:", src.Error != null ? "-" : src.SettingCount.ToString(), valueX);
                    Row("Changes:", src.Error != null ? src.Error : src.IsCore ? "Saved now, used when the game next starts." : src.IsLoaded ? "Applied to the running mod and saved." : "Saved to the file, used the next time the mod loads.", valueX);
                    foreach (var w in src.Warnings) Row("Note:", w, valueX);
                    g.Spacing();
                    var bw = (float)Math.Floor((width - g.Style.WindowPadding.X * 2f - g.Style.ItemSpacing.X * 2f) / 3f);
                    if (!src.IsSelf)
                    {
                        if (g.Button(Icons.Pencil + " Edit settings", new Vec2(bw, 0f)))
                        {
                            _focused = src;
                            _focusPending = true;
                            _filter = "";
                            SelectTab(0);
                        }
                    }
                    else if (g.Button(Icons.Cog + " Edit settings", new Vec2(bw, 0f)))
                    {
                        SelectTab(2);
                    }
                    g.SameLine();
                    if (g.Button(Icons.File + " Open file", new Vec2(bw, 0f))) Open(src.FilePath);
                    g.SameLine();
                    if (g.Button(Icons.Folder + " Open folder", new Vec2(bw, 0f))) Open(System.IO.Path.GetDirectoryName(src.FilePath));
                }
                g.Dummy(new Vec2(width - g.Style.WindowPadding.X, 0f));
                g.EndGroup();
                // The bordered box ReShade draws around each add-on.
                var end = g.GetCursorScreenPos();
                var box = new RectF(start.X, start.Y, start.X + width, end.Y - g.Style.ItemSpacing.Y + g.Style.WindowPadding.Y - g.Style.ItemSpacing.Y);
                g.GetWindowDrawList().AddRect(box, g.GetColor(StyleCol.Border), g.Style.ChildRounding);
                g.SetCursorScreenPos(new Vec2(start.X, box.Y1 + g.Style.ItemSpacing.Y));
                g.Dummy(new Vec2(0f, 0f));
                g.PopId();
            }
            if (_catalog.OtherFiles.Count > 0 && string.IsNullOrEmpty(_modsFilter))
            {
                g.Spacing();
                g.TextDisabled("Other config files in " + _catalog.ConfigDirectory + ":");
                foreach (var f in _catalog.OtherFiles)
                {
                    g.PushId(f.Path);
                    if (g.Selectable(Icons.File + " " + f.RelativePath, false)) Open(f.Path);
                    g.SetItemTooltip("Open in its default program. Its format is the mod's own, so it isn't edited in-game.");
                    g.PopId();
                }
            }
            g.EndChild();
        }

        private void Row(string label, string value, float valueX)
        {
            var g = _gui;
            g.TextUnformatted(label);
            g.SameLine(valueX);
            g.PushTextWrapPos(0f);
            g.TextUnformatted(value);
            g.PopTextWrapPos();
        }

        // ================================================================================================ Settings

        private void DrawSettingsTab()
        {
            var g = _gui;
            if (g.Button(Icons.Folder + " Open config folder in explorer", new Vec2(g.GetContentRegionAvail().X, 0f))) Open(_catalog.ConfigDirectory);
            g.Spacing();

            if (g.CollapsingHeader("General", TreeNodeFlags.DefaultOpen))
            {
                var key = _settings.OverlayKey ?? "";
                if (g.KeyBox("Overlay key", ref key)) _settings.OverlayKey = key;
                var splash = _settings.ShowSplash;
                if (g.Checkbox("Show the start-up message", ref splash)) _settings.ShowSplash = splash;
                g.SetItemTooltip("The bar at the top-left when the game starts, with the overlay key.");
                var desc = _settings.ShowDescriptions;
                if (g.Checkbox("Show descriptions under settings", ref desc)) _settings.ShowDescriptions = desc;
                g.SetItemTooltip("As r2modman shows them. Without this, hover a setting to see its description.");
                var adv = _settings.ShowAdvanced;
                if (g.Checkbox("Show advanced settings", ref adv)) _settings.ShowAdvanced = adv;
                g.SetItemTooltip("Settings a mod marks as advanced (ConfigurationManager's IsAdvanced) are hidden unless this is on.");
                var blocking = (int)_settings.InputBlocking;
                if (g.ComboWithButtons("Block game input", InputBlockingNames, ref blocking) && blocking >= 0 && blocking < InputBlockingNames.Length)
                    _settings.InputBlocking = (OverlayInputBlocking)blocking;
                g.SetItemTooltip("Keeps the game from reacting to keyboard and mouse while the overlay is open.\n\nAuto: the game's own input modes if ReConfig knows the game, otherwise whatever it uses (Input System, legacy Input Manager, Rewired); the cursor is freed.\nCursor only: frees the cursor; the game still sees keys and clicks.\nOff: touches neither.\n\nNow: " + _platform.InputBlockingStatus);
                g.Spacing();
            }

            if (g.CollapsingHeader("Overlay & Styling", TreeNodeFlags.DefaultOpen))
            {
                var auto = _settings.FontScale <= 0f;
                if (g.Checkbox("Automatic font size", ref auto))
                    _settings.FontScale = auto ? 0f : CurrentScale(g.IO.DisplaySize.Y);
                g.SetItemTooltip("1x below 1440p, 1.5x from 1440p, 2x from 2160p, like ReShade.");
                g.BeginDisabled(auto);
                double scale = CurrentScale(g.IO.DisplaySize.Y);
                if (g.SliderWithButtons("Font scale", ref scale, 0.5, 4.0, 0.25, 2, false, (scale * 13).ToString("0") + " px (" + scale.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "x)"))
                    _pendingFontScale = (float)(Math.Round(scale * 4.0) / 4.0);
                if (!g.IsAnyItemActive && _pendingFontScale > 0f)
                {
                    _settings.FontScale = _pendingFontScale;
                    _pendingFontScale = -1f;
                }
                g.EndDisabled();
                g.SetItemTooltip("You can also hold Ctrl and turn the mouse wheel over the overlay.");

                double alpha = _settings.Alpha;
                if (g.SliderWithButtons("Global alpha", ref alpha, 0.1, 1.0, 0.01, 2, false)) _settings.Alpha = (float)alpha;
                double rounding = _settings.FrameRounding;
                if (g.SliderWithButtons("Frame rounding", ref rounding, 0.0, 12.0, 1, 0, false)) _settings.FrameRounding = (float)rounding;

                var accentText = _settings.AccentColor ?? "";
                if (!Col.TryParseHex(accentText, out var accent)) accent = Style.DefaultAccent;
                var st = g.Style;
                var width = g.CalcItemWidth();
                g.BeginGroup();
                g.PushId("accent");
                var hex = Col.ToHex(accent, false);
                if (g.InputText("##hex", ref hex, "RRGGBB", InputTextFlags.AutoSelectAll, Math.Max(1f, width - g.FrameHeight() - st.ItemInnerSpacing.X)) && Col.TryParseHex(hex, out var parsed))
                    _settings.AccentColor = Col.ToHex(Col.WithAlpha(parsed, 255));
                g.SameLine(0f, st.ItemInnerSpacing.X);
                var swatchPos = g.GetCursorScreenPos();
                if (g.ColorButton("##swatch", accent, new Vec2(g.FrameHeight(), g.FrameHeight()))) g.OpenPopup("##accentpicker");
                if (g.BeginPopup("##accentpicker", new Vec2(swatchPos.X, swatchPos.Y + g.FrameHeight() + 2f)))
                {
                    g.PushItemWidth(14f * g.FontSize);
                    double r = Col.R(accent), gg = Col.G(accent), b = Col.B(accent);
                    var ch = g.SliderDouble("R", ref r, 0, 255, 0, true);
                    ch |= g.SliderDouble("G", ref gg, 0, 255, 0, true);
                    ch |= g.SliderDouble("B", ref b, 0, 255, 0, true);
                    g.PopItemWidth();
                    if (ch) _settings.AccentColor = Col.ToHex(Col.Rgba((int)r, (int)gg, (int)b));
                    if (g.Button("Red (default)")) _settings.AccentColor = Col.ToHex(Style.DefaultAccent);
                    g.SameLine();
                    if (g.Button("Soft red")) _settings.AccentColor = Col.ToHex(Style.SoftRed);
                    g.SameLine();
                    if (g.Button("ReShade blue")) _settings.AccentColor = Col.ToHex(Style.ReShadeBlue);
                    g.EndPopup();
                }
                g.PopId();
                g.SameLine(0f, st.ItemInnerSpacing.X);
                g.TextUnformatted("Accent colour");
                g.EndGroup();
                g.Spacing();
                var modes = ColorSpaceNames;
                var mode = (int)_settings.ColorSpace;
                if (g.ComboWithButtons("Colour space", modes, ref mode) && mode >= 0 && mode < modes.Length)
                    _settings.ColorSpace = (OverlayColorSpace)mode;
                g.SetItemTooltip("How the overlay's colours are written to the screen.\n\nAuto tests the screen and picks one. Gamma draws the colours unchanged; Linear converts them for a screen that converts them back.\nIf the overlay looks much too dark (black background, deep red), choose Gamma; if it looks washed out, choose Linear.\n\nNow: " + _platform.ColorSpaceStatus);
                g.Spacing();
                if (g.Button(Icons.Undo + " Reset styling", new Vec2(g.CalcItemWidth(), 0f)))
                {
                    _settings.FontScale = 0f;
                    _settings.Alpha = 1f;
                    _settings.FrameRounding = 0f;
                    _settings.AccentColor = Col.ToHex(Style.DefaultAccent);
                    _settings.PanelWidth = 0.35f;
                    _settings.EditorHeight = 0f;
                    _settings.PanelDocked = true;
                    _settings.PanelX = 0.1f;
                    _settings.PanelY = 0.1f;
                    _settings.PanelHeight = 0.75f;
                    _settings.ColorSpace = OverlayColorSpace.Auto;
                }
                g.Spacing();
            }

            g.TextWrapped("These settings are saved in " + MyFileName() + ". Drag the panel's right edge to resize it, and the bar between the mod list and the settings on the Home tab to share the space.");
        }

        private static readonly string[] ColorSpaceNames = { "Auto", "Gamma", "Linear" };
        private static readonly string[] InputBlockingNames = { "Auto", "Cursor only", "Off" };

        private string MyFileName()
        {
            foreach (var s in _catalog.Sources)
                if (s.IsSelf) return s.FileName;
            return "BepInEx/config";
        }

        // ================================================================================================ Log

        private void DrawLog()
        {
            var g = _gui;
            var st = g.Style;
            var buttonW = 8f * g.FontSize;
            SearchBox("##logfilter", ref _logFilter, "Filter", -(g.FrameHeight() + buttonW + 2f * st.ItemSpacing.X + 8f * g.FontSize));
            g.SameLine();
            if (g.Button("Clear Log", new Vec2(buttonW, 0f))) _log.Clear();
            g.SameLine();
            g.Checkbox("Word Wrap", ref _logWrap);
            g.Spacing();

            if (_log.Version != _logVersion)
            {
                _logLines = _log.Snapshot();
                _logVersion = _log.Version;
                _logScrollToBottom = true;
            }

            g.BeginChild("##log", new Vec2(0f, 0f), true);
            if (_logWrap) g.PushTextWrapPos(0f);
            var lineH = g.TextLineHeightWithSpacing();
            var filtered = string.IsNullOrEmpty(_logFilter) ? _logLines : _logLines.FindAll(l => Setting.Contains(l.Text, _logFilter) || Setting.Contains(l.Source, _logFilter));
            if (_logWrap)
            {
                foreach (var l in filtered) LogLineText(l);
            }
            else
            {
                // Only the visible lines are drawn (ImGui's list clipper).
                var avail = g.GetContentRegionAvail().Y;
                var first = (int)Math.Max(0, Math.Floor(g.GetScrollY() / lineH) - 1);
                var count = (int)Math.Ceiling(Math.Max(lineH, g.GetWindowRect().Height) / lineH) + 3;
                if (first > 0) g.Dummy(new Vec2(1f, first * lineH - st.ItemSpacing.Y));
                var last = Math.Min(filtered.Count, first + count);
                for (var i = first; i < last; i++) LogLineText(filtered[i]);
                if (last < filtered.Count) g.Dummy(new Vec2(1f, (filtered.Count - last) * lineH - st.ItemSpacing.Y));
            }
            if (_logWrap) g.PopTextWrapPos();
            if (_logScrollToBottom)
            {
                g.SetScrollY(float.MaxValue);
                _logScrollToBottom = false;
            }
            g.EndChild();
        }

        private void LogLineText(LogLine l)
        {
            var g = _gui;
            var text = "[" + l.Level.ToString().PadRight(7) + ":" + l.Source.PadLeft(10) + "] " + l.Text;
            switch (l.Level)
            {
                case LogLevel.Error:
                case LogLevel.Fatal:
                    g.TextColored(Style.ColorRed, text);
                    break;
                case LogLevel.Warning:
                    g.TextColored(Style.ColorYellow, text);
                    break;
                case LogLevel.Debug:
                    g.TextDisabled(text);
                    break;
                default:
                    g.TextUnformatted(text);
                    break;
            }
        }

        // ================================================================================================ About

        private void DrawAbout()
        {
            var g = _gui;
            if (g.CollapsingHeader(ProductName, TreeNodeFlags.DefaultOpen))
            {
                g.TextUnformatted("Version " + _platform.ModVersion);
                g.TextUnformatted(_platform.GameDescription);
                g.TextUnformatted("BepInEx " + _platform.BepInExVersion);
                g.Spacing();
                g.TextWrapped("An in-game configuration menu for BepInEx 5 mods in Unity games, made to look and work like ReShade's overlay, with a red accent. It edits the same BepInEx config files r2modman edits, picks controls from each setting's own metadata, and applies changes to loaded mods while you play.");
                g.Spacing();
                g.TextWrapped("ReConfig is not affiliated with or endorsed by ReShade or its author. It contains no ReShade code, shaders or executables: the overlay is drawn by its own code, following ReShade's and Dear ImGui's look.");
                g.Spacing();
                g.TextWrapped("Copyright 2026 lmkHenlo. MIT No Attribution (MIT-0) License.");
                g.Spacing();
            }
            if (g.CollapsingHeader("ProggyClean"))
            {
                g.TextWrapped("The overlay's font. Copyright (c) 2004, 2005 Tristan Grimmer. MIT License (see THIRD-PARTY-NOTICES.md).");
                g.Spacing();
            }
            if (g.CollapsingHeader("Fork Awesome"))
            {
                g.TextWrapped("The icons. A fork of Font Awesome 4.7.0 by Dave Gandy (https://forkaweso.me/Fork-Awesome/). SIL Open Font License 1.1 (see THIRD-PARTY-NOTICES.md); the font is included unmodified.");
                g.Spacing();
            }
            if (g.CollapsingHeader("ReShade (design reference)"))
            {
                g.TextWrapped("The overlay's layout, colour scheme and widget behaviour follow ReShade's overlay. Copyright 2014 Patrick Mours. BSD 3-Clause License (see THIRD-PARTY-NOTICES.md).");
                g.Spacing();
            }
            if (g.CollapsingHeader("Dear ImGui (design reference)"))
            {
                g.TextWrapped("Widget metrics, drawing and anti-aliasing follow Dear ImGui. Copyright (c) 2014-2026 Omar Cornut. MIT License (see THIRD-PARTY-NOTICES.md).");
                g.Spacing();
            }
        }
    }
}
