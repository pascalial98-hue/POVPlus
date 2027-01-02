using System;
using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace PovPlus.Windows;

internal static class SettingsUi
{
    internal enum ButtonKind { Secondary, Primary, Danger }
    internal const string Undo = "\uf2ea", Question = "\uf059", Menu = "\uf142", Close = "\uf00d",
        Import = "\uf56f", Export = "\uf56e", Add = "\uf067", Mirror = "\uf07e";
    internal static float Em => ImGui.GetFontSize();
    internal static float Xs => Em * .25f;
    internal static float Sm => Em * .5f;
    internal static float Md => Em * .75f;
    internal static float Lg => Em * 1.25f;
    internal static bool Bilingual => Plugin.P?.Configuration.Language == PluginLanguage.Bilingual;
    private static string Locale => Service.PluginInterface?.UiLanguage ?? CultureInfo.CurrentUICulture.Name;
    internal static string Text(string key)
    {
        var language = Plugin.P?.Configuration.Language ?? PluginLanguage.Bilingual;
        var text = UiText.Translate(key, language == PluginLanguage.Bilingual ? PluginLanguage.Automatic : language, Locale, true);
        return SafeGlyphs(text);
    }
    // A host can supply its own restricted atlas. Keep the original translation
    // keys and use readable words only when the currently drawn font lacks them.
    internal static unsafe string SafeGlyphs(string text)
    {
        if (text.Contains('翔') && ImGui.GetFont().FindGlyphNoFallback('翔') == null) text = text.Replace("滑翔", "滑行");
        if (text.Contains('轴') && ImGui.GetFont().FindGlyphNoFallback('轴') == null)
            text = text.Replace("出轴", "显示箭头").Replace("轴箭头", "方向箭头").Replace("三轴", "三个方向");
        if (text.Contains('→') && ImGui.GetFont().FindGlyphNoFallback('→') == null) text = text.Replace(" → ", " / ");
        return text;
    }
    internal static string Id(string key) => Text(key) + "###" + key;
    internal static string Both(string key) => Bilingual ? SafeGlyphs(L.T(key)) : Text(key);
    internal static void Tip(string text)
    {
        if (!ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) return;
        ImGui.BeginTooltip();
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + 24 * Em);
        ImGui.TextUnformatted(text);
        ImGui.PopTextWrapPos();
        ImGui.EndTooltip();
    }
    internal static void Translation(string key) { if (Bilingual) Tip(Both(key)); }
    internal static void Note(string text)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, SettingsTheme.Muted);
        ImGui.TextWrapped(text);
        ImGui.PopStyleColor();
    }
    internal static void Caption(string key)
    {
        Note(Text(key));
        Translation(key);
    }
    internal static void Label(string key, HoverDemo demo = null)
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextWrapped(Text(key));
        if (demo?.Offer(key) != true) Translation(key);
    }
    internal static void Help(string key, HoverDemo demo = null)
    {
        ImGui.SameLine(0, Xs);
        Icon(Question, ImGui.GetCursorScreenPos() + new Vector2(0, ImGui.GetStyle().FramePadding.Y), SettingsTheme.Muted);
        ImGui.Dummy(new Vector2(Em, ImGui.GetFrameHeight()));
        if (demo?.Offer(key, overview: true) != true) Tip(Both(key));
    }
    internal static void Icon(string glyph, Vector2 at, uint color)
    {
        var font = Service.PluginInterface?.UiBuilder?.FontIcon ?? ImGui.GetFont();
        ImGui.GetWindowDrawList().AddText(font, Em, at, ImGui.GetColorU32(color), glyph);
    }
    internal static bool IconButton(string id, string glyph, string tooltip)
    {
        var size = ImGui.GetFrameHeight();
        var p = ImGui.GetCursorScreenPos();
        var hit = ImGui.Button("###" + id, new Vector2(size));
        Icon(glyph, p + new Vector2((size - Em) / 2), SettingsTheme.Paper);
        Tip(tooltip);
        return hit;
    }
    internal static bool Button(string key, ButtonKind kind = ButtonKind.Secondary, string caption = null, float width = 0)
    {
        bool primary = kind == ButtonKind.Primary;
        ImGui.PushStyleColor(ImGuiCol.Button, primary ? SettingsTheme.Gold : SettingsTheme.Field);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, primary ? SettingsTheme.GoldHover : SettingsTheme.Hover);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, primary ? SettingsTheme.GoldPressed : SettingsTheme.Selected);
        ImGui.PushStyleColor(ImGuiCol.Text, primary ? SettingsTheme.Navigation : kind == ButtonKind.Danger ? SettingsTheme.Danger : SettingsTheme.Paper);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, primary ? 0 : 1f);
        var result = ImGui.Button((caption ?? Text(key)) + "###" + key, new Vector2(width, 0));
        ImGui.PopStyleVar();
        ImGui.PopStyleColor(4);
        Translation(key);
        return result;
    }
    internal static bool Pill(string id, bool value, string key, HoverDemo demo = null)
    {
        var height = ImGui.GetFrameHeight();
        var width = Em * 2.05f;
        var p = ImGui.GetCursorScreenPos() + new Vector2(0, (height - Em) / 2);
        ImGui.PushStyleColor(ImGuiCol.Button, 0u);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, 0u);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, 0u);
        var click = ImGui.Button(id, new Vector2(width, height));
        ImGui.PopStyleColor(3);
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(p, p + new Vector2(width, Em), ImGui.GetColorU32(value ? SettingsTheme.Lens : SettingsTheme.Track), Em / 2);
        draw.AddCircleFilled(p + new Vector2(value ? width - Em / 2 : Em / 2, Em / 2), Em * .35f,
            ImGui.GetColorU32(value ? SettingsTheme.Surface : SettingsTheme.Muted), 20);
        if (demo?.Offer(key, overview: true) != true) Tip(Both(key));
        return click;
    }
    internal static void SameLineAt(float screenX)
    {
        ImGui.SameLine(0, 0);
        var cursor = ImGui.GetCursorScreenPos();
        ImGui.SetCursorScreenPos(new Vector2(screenX, cursor.Y));
    }

    // Paint before the widgets. The gap between a label and its switch is
    // deliberately not an ImGui item: it cannot steal clicks or help tooltips.
    internal static void HighlightRow(string key, float labelWidth, bool tableRow = false)
    {
        var p = ImGui.GetCursorScreenPos();
        var gap = tableRow ? 0 : ImGui.GetStyle().ItemSpacing.Y * .5f;
        if (ImGui.GetMousePos().Y < p.Y - gap || !ImGui.IsWindowHovered()) return;
        var height = ImGui.GetFrameHeight();
        if (!tableRow)
            height = Math.Max(height, ImGui.CalcTextSize(Text(key), false, Math.Max(Em, labelWidth)).Y
                + ImGui.GetStyle().FramePadding.Y);
        var start = p - new Vector2(Sm, gap);
        var end = p + new Vector2((tableRow ? labelWidth : ImGui.GetContentRegionAvail().X) + Sm, height + gap);
        // In a multi-column table the current clip rect only spans one cell.
        if (!ImGui.IsMouseHoveringRect(start, end, clip: !tableRow)) return;
        var fill = ImGui.GetColorU32(SettingsTheme.RowHover);
        if (tableRow)
        {
            ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg0, fill);
            return;
        }
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(start, end, fill, Xs);
        draw.AddLine(new(start.X + 1, start.Y + Xs), new(start.X + 1, end.Y - Xs),
            ImGui.GetColorU32(SettingsTheme.RowAccent), Math.Max(1, Em * .13f));
    }

    internal static void Card(string title, Action body, Action reset = null, string help = null,
        bool? enabled = null, Action flip = null, string switchKey = null, string blocked = null, Action jump = null, Action headerAction = null, bool disclosure = false, HoverDemo demo = null)
    {
        var draw = ImGui.GetWindowDrawList();
        var p = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        draw.ChannelsSplit(2);
        draw.ChannelsSetCurrent(1);
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(Md, 0));
        if (ImGui.BeginTable("##card" + title, 1, ImGuiTableFlags.PadOuterX | ImGuiTableFlags.NoSavedSettings))
        {
            ImGui.TableNextRow(); ImGui.TableSetColumnIndex(0);
            ImGui.Dummy(new Vector2(0, Xs));
            var edge = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
            if (flip != null && !disclosure && blocked == null) HighlightRow(title, ImGui.GetContentRegionAvail().X);
            ImGui.PushStyleColor(ImGuiCol.Text, SettingsTheme.Title);
            Label(title, demo);
            ImGui.PopStyleColor();
            if (help != null) Help(help, demo);
            if (enabled == false && !disclosure && ImGui.GetItemRectMax().X + 9 * Em < edge)
            {
                ImGui.SameLine(0, Sm);
                Note(Text("已关闭"));
            }
            float trailing = (reset != null ? ImGui.GetFrameHeight() + Sm : 0) + (flip != null ? Em * 2.05f : 0);
            if (headerAction != null) trailing += ImGui.GetFrameHeight() + Sm;
            if (trailing > 0)
            {
                SameLineAt(edge - trailing);
                if (headerAction != null) { headerAction(); if (reset != null || flip != null) ImGui.SameLine(0, Sm); }
                if (reset != null)
                {
                    ImGui.BeginDisabled(blocked != null);
                    if (IconButton("groupReset", Undo, Both("重置本组"))) reset();
                    ImGui.EndDisabled();
                    if (flip != null) ImGui.SameLine(0, Sm);
                }
                if (flip != null)
                {
                    ImGui.BeginDisabled(blocked != null);
                    if (disclosure ? IconButton("##expand", enabled == true ? "\uf077" : "\uf078", Both(title)) : Pill("##enabled", enabled == true, switchKey ?? title, demo)) flip();
                    ImGui.EndDisabled();
                }
            }
            if (blocked != null)
            {
                Note(Text(blocked));
                if (jump != null && Button("前往设置")) jump();
                ImGui.BeginDisabled();
                body();
                ImGui.EndDisabled();
            }
            else if (enabled != false) body();
            ImGui.Dummy(new Vector2(0, Xs));
            ImGui.EndTable();
        }
        ImGui.PopStyleVar();
        var end = new Vector2(p.X + width, ImGui.GetCursorScreenPos().Y - ImGui.GetStyle().ItemSpacing.Y);
        draw.ChannelsSetCurrent(0);
        draw.AddRectFilled(p, end, SettingsTheme.CardGlass, Em * .42f);
        draw.AddRect(p, end, SettingsTheme.Edge, Em * .42f);
        draw.ChannelsMerge();
        ImGui.Dummy(new Vector2(0, Math.Max(0, Lg - 2 * ImGui.GetStyle().ItemSpacing.Y)));
    }

    internal static bool Row(string key, Action control, float controlWidth, string help = null, HoverDemo demo = null)
    {
        var space = ImGui.GetContentRegionAvail().X;
        var start = ImGui.GetCursorPosX();
        var screen = ImGui.GetCursorScreenPos().X;
        var reserved = Math.Min(controlWidth, space * .59f);
        var captionWidth = space - reserved - Sm - (help == null ? 0 : Em + Sm);
        HighlightRow(key, captionWidth);
        ImGui.PushTextWrapPos(start + captionWidth);
        Label(key, demo);
        bool clicked = ImGui.IsItemClicked();
        ImGui.PopTextWrapPos();
        if (help != null) Help(help);
        SameLineAt(screen + space - reserved);
        control();
        return clicked;
    }

    // Each endpoint retains its identity, including when the two head distances cross.
    internal static int RangeTrack(string id, float min, float max, ref float first, ref float second, ref bool draggingSecond,
        float? firstMin = null, float? firstMax = null, float? secondMin = null, float? secondMax = null)
    {
        var width = ImGui.GetContentRegionAvail().X;
        var start = ImGui.GetCursorScreenPos();
        var left = start.X + .4f * Em;
        var travel = Math.Max(Em, width - .8f * Em);
        float At(float v) => left + Math.Clamp((v - min) / (max - min), 0, 1) * travel;
        ImGui.InvisibleButton(id, new Vector2(width, ImGui.GetFrameHeight()));
        var mouse = ImGui.GetMousePos().X;
        if (ImGui.IsItemActivated())
            draggingSecond = first == second ? mouse >= At(first) : Math.Abs(mouse - At(second)) < Math.Abs(mouse - At(first));
        int changed = 0;
        if (ImGui.IsItemActive())
        {
            var position = min + (mouse - left) / travel * (max - min);
            if (draggingSecond)
            {
                var next = Math.Clamp(position, secondMin ?? min, secondMax ?? max);
                if (second != next) { second = next; changed = 2; }
            }
            else
            {
                var next = Math.Clamp(position, firstMin ?? min, firstMax ?? max);
                if (first != next) { first = next; changed = 1; }
            }
        }
        var draw = ImGui.GetWindowDrawList();
        var y = start.Y + ImGui.GetFrameHeight() / 2;
        draw.AddLine(new(left, y), new(left + travel, y), SettingsTheme.Track, .22f * Em);
        draw.AddLine(new(At(first), y), new(At(second), y), SettingsTheme.Lens, .26f * Em);
        draw.AddCircleFilled(new(At(first), y), .33f * Em, SettingsTheme.Paper, 18);
        draw.AddCircleFilled(new(At(second), y), .33f * Em, SettingsTheme.Paper, 18);
        return changed;
    }

    internal static bool Number(string id, ref float value, float min, float max, float reset, string format, float width, HoverDemo demo = null, float? dragSpeed = null)
    {
        ImGui.PushID(id);
        float height = ImGui.GetFrameHeight(), gap = Xs;
        var digits = Math.Min(Math.Max(ImGui.CalcTextSize(Format(max, format)).X + Sm, 3.25f * Em), width * .52f);
        var track = Math.Max(Em * 1.2f, width - digits - height - gap * 2);
        var p = ImGui.GetCursorScreenPos();
        ImGui.SetNextItemWidth(track);
        ImGui.PushStyleColor(ImGuiCol.FrameBg, 0u);
        ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, 0u);
        ImGui.PushStyleColor(ImGuiCol.FrameBgActive, 0u);
        ImGui.PushStyleColor(ImGuiCol.SliderGrab, 0u);
        ImGui.PushStyleColor(ImGuiCol.SliderGrabActive, 0u);
        ImGui.PushStyleColor(ImGuiCol.Text, 0u);
        var changed = ImGui.SliderFloat("##value", ref value, min, max, format, ImGuiSliderFlags.AlwaysClamp | ImGuiSliderFlags.NoInput);
        ImGui.PopStyleColor(6);
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) demo?.Offer(id, readout: Format(value, format));
        var draw = ImGui.GetWindowDrawList();
        var left = p + new Vector2(2, height * .5f);
        var right = left + new Vector2(track - 4, 0);
        var t = max > min ? Math.Clamp((value - min) / (max - min), 0, 1) : 0;
        var knob = Vector2.Lerp(left, right, t);
        draw.AddLine(left, right, ImGui.GetColorU32(SettingsTheme.Track), .22f * Em);
        draw.AddLine(left, knob, ImGui.GetColorU32(SettingsTheme.Lens), .22f * Em);
        draw.AddRectFilled(knob - new Vector2(.13f, .40f) * Em, knob + new Vector2(.13f, .40f) * Em,
            ImGui.GetColorU32(SettingsTheme.Paper), .11f * Em);
        ImGui.SameLine(0, gap);
        ImGui.SetNextItemWidth(digits);
        changed |= ImGui.DragFloat("##readout", ref value, dragSpeed ?? (max - min) / 500f, min, max, format, ImGuiSliderFlags.AlwaysClamp);
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled) && demo?.Offer(id, readout: Format(value, format)) != true)
            Tip(Both("拖动调整，双击或 Ctrl+点击输入数值。"));
        ImGui.SameLine(0, gap);
        if (value != reset)
        {
            if (IconButton("重置", Undo, Both("重置") + " · " + Format(reset, format))) { value = reset; changed = true; }
        }
        else ImGui.Dummy(new Vector2(height));
        if (changed) value = float.IsFinite(value) ? Math.Clamp(value, min, max) : reset;
        ImGui.PopID();
        return changed;
    }
    private static string Format(float value, string format)
    {
        int precision = format.Contains(".3") ? 3 : format.Contains(".2") ? 2 : format.Contains(".1") ? 1 : 0;
        return value.ToString("F" + precision, CultureInfo.CurrentCulture) + format[(format.IndexOf('f') + 1)..].Replace("%%", "%");
    }
}
