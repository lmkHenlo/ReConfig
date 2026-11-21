using System;
using System.Collections.Generic;
using System.Text;
using ReConfig.Config;
using ReConfig.UI;

namespace ReConfig.Overlay
{
    /// <summary>
    /// The Home tab, laid out like ReShade's: search row, the list of mods (ReShade's effect list), a splitter, the
    /// settings editor (ReShade's variable editor) and the Reload row.
    /// </summary>
    public sealed partial class OverlayHost
    {
        private string _filter = "";
        private bool _changedOnly;
        private int _expandState; // bit 0: apply this frame; bit 1: expand (1) or collapse (0)
        private bool _allExpanded = true;
        private ConfigSource _focused;
        private bool _focusPending;

        private void DrawHome()
        {
            var g = _gui;
            var st = g.Style;
            var buttonWidth = 12.5f * g.FontSize;

            var total = 0;
            foreach (var s in ModSources()) total += s.SettingCount;
            SearchBox("##filter", ref _filter, "Search " + total + " settings", -(2f * (st.ItemSpacing.X + 2f + buttonWidth)));
            g.SameLine();
            g.ToggleButton((_changedOnly ? "Changed only" : "All settings") + "###changedonly", ref _changedOnly, buttonWidth);
            g.SetItemTooltip("Show only the settings that differ from their defaults.");
            g.SameLine();
            if (g.Button((_allExpanded ? "Collapse all" : "Expand all") + "###expand", new Vec2(buttonWidth, 0f)))
            {
                _allExpanded = !_allExpanded;
                _expandState = 1 | (_allExpanded ? 2 : 0);
            }
            g.Spacing();

            var errors = 0;
            foreach (var s in ModSources())
                if (s.Error != null) errors++;
            if (errors > 0 || _catalog.ScanError != null)
            {
                g.PushTextWrapPos();
                if (_catalog.ScanError != null) g.TextColored(Style.ColorRed, _catalog.ScanError);
                if (errors > 0)
                {
                    g.TextColored(Style.ColorRed, "There were errors reading some config files.");
                    g.TextColored(Style.ColorRed, "Hover the cursor over any red entries below to see the related error messages and/or check the log for more details if there are none.");
                }
                g.PopTextWrapPos();
                g.Spacing();
            }
            if (!_platform.InputBlockingWorks)
            {
                g.TextWrappedColored(Style.ColorYellow, "Some of the game's input couldn't be blocked, so the game may also react to keys and clicks while the overlay is open (see Settings > Block game input, and the log).");
                g.Spacing();
            }

            // 0 = automatic: the settings editor gets most of the height (the list of mods is short).
            var editorH = _settings.EditorHeight > 0f ? Math.Max(20f, _settings.EditorHeight) : (float)Math.Floor(Math.Max(100f, g.GetContentRegionAvail().Y * 0.62f));
            var bottom = g.FrameHeightWithSpacing() + st.ItemSpacing.Y + 17f + editorH;
            bottom = Math.Min(bottom, g.GetContentRegionAvail().Y - 20f);
            g.BeginChild("##mods", new Vec2(0f, -bottom), true);
            DrawModList();
            g.EndChild();

            var dy = g.HorizontalSplitter("##splitter");
            if (dy != 0f) _settings.EditorHeight = Math.Max(20f, editorH - dy);

            g.BeginChild("##settings", new Vec2(0f, -(g.FrameHeightWithSpacing() + st.ItemSpacing.Y)), true);
            DrawEditor();
            g.EndChild();
            _expandState = 0;

            g.Spacing();
            var checkboxWidth = buttonWidth;
            if (g.Button(Icons.Refresh + " Reload", new Vec2(-(2f + checkboxWidth), 0f)))
            {
                _catalog.Rescan();
                foreach (var s in _catalog.Sources) s.Reload();
                ShowMessage("Reloaded " + _catalog.Sources.Count + " config files from disk.");
            }
            g.SetItemTooltip("Look for config files again and read every one from disk (picks up changes made in r2modman or a text editor).");
            g.SameLine();
            var desc = _settings.ShowDescriptions;
            if (g.Checkbox("Descriptions", ref desc)) _settings.ShowDescriptions = desc;
            g.SetItemTooltip("Show each setting's description under it, as r2modman does. Without it, hover a setting to see its description.");
        }

        private bool SourceVisible(ConfigSource s)
        {
            if (string.IsNullOrEmpty(_filter) && !_changedOnly) return true;
            if (s.Error != null) return string.IsNullOrEmpty(_filter) || Setting.Contains(s.DisplayName, _filter);
            foreach (var setting in s.AllSettings())
                if (SettingVisible(s, setting)) return true;
            return false;
        }

        private bool SettingVisible(ConfigSource src, Setting s)
        {
            if (s.Hidden) return false;
            if (s.Advanced && !_settings.ShowAdvanced) return false;
            if (_changedOnly && s.IsDefault) return false;
            if (string.IsNullOrEmpty(_filter)) return true;
            return Setting.Contains(src.DisplayName, _filter) || Setting.Contains(src.FileName, _filter) || s.Matches(_filter);
        }

        // ------------------------------------------------------------------------------------------------ the list

        private void DrawModList()
        {
            var g = _gui;
            var index = 0;
            var any = false;
            foreach (var src in ModSources())
            {
                index++;
                if (!SourceVisible(src)) continue;
                any = true;
                g.PushId(index);
                var nameCol = src.Error != null ? Style.ColorRed : src.IsLoaded ? g.Style.Colors[(int)StyleCol.Text] : g.Style.Colors[(int)StyleCol.TextDisabled];
                g.PushColor(StyleCol.Text, nameCol);
                var label = src.DisplayName + (src.IsLoaded || src.IsCore ? "" : "  (not loaded)");
                if (g.Selectable(label + "##row", _focused == src))
                {
                    _focused = src;
                    _focusPending = true;
                }
                g.PopColor();
                var rowHovered = g.IsItemHoveredForTooltip();
                if (g.BeginPopupContextItem("##ctx")) SourceContextMenu(src);
                var right = string.IsNullOrEmpty(src.Version) ? src.FileName : "v" + src.Version;
                var rw = g.CalcTextSize(right).X;
                g.SameLine(Math.Max(g.GetCursorPosX(), g.GetContentRegionMaxX() - rw));
                g.TextDisabled(right);
                if (rowHovered) g.SetTooltip(SourceTooltip(src));
                g.PopId();
            }
            if (!any)
            {
                g.TextDisabled(string.IsNullOrEmpty(_filter) && !_changedOnly ? "No config files found in " + _catalog.ConfigDirectory : "Nothing matches.");
            }

            if (_catalog.OtherFiles.Count > 0 && string.IsNullOrEmpty(_filter) && !_changedOnly)
            {
                g.Spacing();
                g.TextDisabled("Other files (open in your editor):");
                var i = 0;
                foreach (var f in _catalog.OtherFiles)
                {
                    g.PushId("other" + i++);
                    g.PushColor(StyleCol.Text, g.Style.Colors[(int)StyleCol.TextDisabled]);
                    if (g.Selectable(Icons.File + " " + f.RelativePath + "##of", false)) Open(f.Path);
                    g.PopColor();
                    g.SetItemTooltip(f.Path + "\n\nThis isn't a BepInEx .cfg file, so its format is the mod's own. Click to open it in its default program.");
                    g.PopId();
                }
            }
        }

        private string SourceTooltip(ConfigSource s)
        {
            var sb = new StringBuilder();
            sb.Append(s.DisplayName);
            if (!string.IsNullOrEmpty(s.Version)) sb.Append(' ').Append(s.Version);
            if (!string.IsNullOrEmpty(s.Guid)) sb.Append("  (").Append(s.Guid).Append(')');
            sb.Append('\n').Append(s.FilePath);
            sb.Append("\n\n");
            if (s.Error != null) sb.Append("Error: ").Append(s.Error);
            else if (s.IsCore) sb.Append("BepInEx's own settings: read when the game starts.");
            else if (s.IsLoaded) sb.Append("Loaded. ").Append(s.SettingCount).Append(" settings; changes are applied to the running mod and saved.");
            else sb.Append("Not loaded (disabled, or not installed). ").Append(s.SettingCount).Append(" settings; changes are saved to the file and used the next time the mod loads.");
            foreach (var w in s.Warnings) sb.Append("\nNote: ").Append(w);
            sb.Append("\n\nClick to go to its settings. Right-click for more.");
            return sb.ToString();
        }

        private void SourceContextMenu(ConfigSource src)
        {
            var g = _gui;
            var w = 18f * g.FontSize;
            if (g.Button(Icons.File + " Open file", new Vec2(w, 0f)))
            {
                Open(src.FilePath);
                g.CloseCurrentPopup();
            }
            if (g.Button(Icons.Folder + " Open folder in explorer", new Vec2(w, 0f)))
            {
                Open(System.IO.Path.GetDirectoryName(src.FilePath));
                g.CloseCurrentPopup();
            }
            if (g.Button(Icons.Refresh + " Reload from file", new Vec2(w, 0f)))
            {
                src.Reload();
                ShowMessage("Reloaded " + src.FileName + ".");
                g.CloseCurrentPopup();
            }
            if (src.Error == null && g.ConfirmButton(Icons.Undo + " Reset all to default", w, "Do you really want to reset all values in '" + src.DisplayName + "' to their defaults?"))
            {
                ResetAll(src, null);
                g.CloseAllPopups();
            }
            g.EndPopup();
        }

        private void ResetAll(ConfigSource src, string section)
        {
            var n = 0;
            foreach (var sec in src.Sections)
            {
                if (section != null && sec.Name != section) continue;
                foreach (var s in sec.Settings)
                {
                    if (!s.HasDefault || s.ReadOnly || s.Hidden || s.Orphan || s.IsDefault) continue;
                    if (src.TrySetValue(s, s.DefaultText, true)) n++;
                }
            }
            src.Commit();
            if (n == 0) ShowMessage("Everything was already at its default.");
        }

        // ------------------------------------------------------------------------------------------------ the editor

        private void DrawEditor()
        {
            var g = _gui;
            var index = 0;
            var shown = 0;
            foreach (var src in ModSources())
            {
                index++;
                if (!SourceVisible(src)) continue;
                shown++;
                var focused = _focusPending && _focused == src;
                if (focused || (_expandState & 1) != 0) g.SetNextItemOpen(focused || (_expandState & 2) != 0);
                var right = src.Error != null ? "error" : src.IsCore ? "read at start-up" : !src.IsLoaded ? "not loaded" : src.SettingCount + " settings";
                var open = g.TreeNode(src.DisplayName + "###src" + index, TreeNodeFlags.DefaultOpen, right);
                if (focused)
                {
                    g.SetScrollHereY(0f);
                    _focusPending = false;
                }
                if (!open) continue;
                DrawSourceBody(src);
                g.TreePop();
            }
            if (shown == 0) g.TextDisabled(string.IsNullOrEmpty(_filter) && !_changedOnly ? "No settings to show." : "No settings match.");
        }

        private void DrawSourceBody(ConfigSource src)
        {
            var g = _gui;
            var st = g.Style;

            if (src.Error != null)
            {
                g.TextWrappedColored(Style.ColorRed, src.Error);
                if (g.Button(Icons.Refresh + " Try again")) src.Reload();
                g.Spacing();
                return;
            }

            var backup = st.FramePadding;
            st.FramePadding = new Vec2(backup.X, 0f);
            if (g.ConfirmButton(Icons.Undo + " Reset all to default", g.CalcItemWidth(), "Do you really want to reset all values in '" + src.DisplayName + "' to their defaults?"))
                ResetAll(src, null);
            st.FramePadding = backup;

            if (src.IsCore) g.TextWrappedColored(Style.ColorYellow, "BepInEx reads these when the game starts: changes apply after a restart.");
            else if (!src.IsLoaded) g.TextWrapped("Not loaded (disabled in your mod manager, or not installed). Changes are saved to " + src.FileName + " and used the next time the mod loads.");
            foreach (var w in src.Warnings) g.TextWrappedColored(Style.ColorYellow, w);

            var index = 0;
            foreach (var sec in src.Sections)
            {
                var any = false;
                foreach (var s in sec.Settings)
                    if (SettingVisible(src, s)) { any = true; break; }
                if (!any) continue;
                var label = (string.IsNullOrEmpty(sec.Name) ? "(no section)" : sec.Name) + "###cat" + index++;
                var open = g.TreeNode(label, TreeNodeFlags.DefaultOpen | TreeNodeFlags.NoTreePushOnOpen | TreeNodeFlags.CenterLabel);
                if (g.BeginPopupContextItem("##catctx" + index))
                {
                    if (g.ConfirmButton(Icons.Undo + " Reset all in '" + sec.Name + "' to default", 18f * g.FontSize, "Do you really want to reset all values in '" + sec.Name + "' to their defaults?"))
                    {
                        ResetAll(src, sec.Name);
                        g.CloseAllPopups();
                    }
                    g.EndPopup();
                }
                if (!open) continue;
                foreach (var s in sec.Settings)
                    if (SettingVisible(src, s)) DrawSetting(src, s);
            }
        }
    }
}
