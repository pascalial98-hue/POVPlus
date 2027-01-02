using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace PovPlus.Windows;

// ImGui packed colors use ABGR. This palette is scoped to the settings child.
internal readonly struct SettingsTheme : IDisposable
{
    // Navy field, gold eye rim and cyan lens from the plugin's store icon.
    internal const uint Paper = 0xffeee8de, Muted = 0xffdaccbc, Title = 0xffe4f1fa;
    internal const uint Gold = 0xff69ccf5, GoldHover = 0xff97e6fd, GoldPressed = 0xff53acda;
    internal const uint Lens = 0xffdfcd61;
    internal const uint RowHover = 0x33dfcd61, RowAccent = 0xb0dfcd61;
    internal const uint Surface = 0xff28180d, Navigation = 0xff1d1107;
    internal const uint Edge = 0xff57402e, Track = 0xff7e624a, Field = 0xff46311d;
    internal const uint Hover = 0xff58422b, Selected = 0xff403933;
    internal const uint Overlay = 0xe81d1107, Danger = 0xffa5a3ff;
    internal const uint Ghost = 0x92c6b6a5;
    private const uint Glass = 0xbc28180d;
    internal const uint SidebarGlass = 0x7a1d1107, CardGlass = 0x86332010;
    private static readonly (ImGuiCol Slot, uint Color)[] Colors =
    [
        (ImGuiCol.ChildBg, 0u), (ImGuiCol.PopupBg, Navigation), (ImGuiCol.Border, Edge),
        (ImGuiCol.Text, Paper), (ImGuiCol.TextDisabled, Muted), (ImGuiCol.Separator, Edge),
        (ImGuiCol.FrameBg, Field), (ImGuiCol.FrameBgHovered, Hover), (ImGuiCol.FrameBgActive, Selected),
        (ImGuiCol.Header, Selected), (ImGuiCol.HeaderHovered, Hover), (ImGuiCol.HeaderActive, Selected),
        (ImGuiCol.Button, Field), (ImGuiCol.ButtonHovered, Hover), (ImGuiCol.ButtonActive, Selected),
        (ImGuiCol.Tab, Field), (ImGuiCol.TabHovered, Hover), (ImGuiCol.TabActive, Selected),
        (ImGuiCol.CheckMark, Lens), (ImGuiCol.SliderGrab, Lens), (ImGuiCol.SliderGrabActive, Gold),
        (ImGuiCol.ScrollbarBg, Navigation), (ImGuiCol.ScrollbarGrab, Track),
        (ImGuiCol.ScrollbarGrabHovered, Muted), (ImGuiCol.ScrollbarGrabActive, Lens),
        (ImGuiCol.TextSelectedBg, Hover), (ImGuiCol.NavHighlight, Gold)
    ];

    internal static SettingsTheme Push(float em)
    {
        foreach (var (slot, color) in Colors) ImGui.PushStyleColor(slot, color);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(.65f, .52f) * em);
        ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, .42f * em);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, .22f * em);
        ImGui.PushStyleVar(ImGuiStyleVar.GrabRounding, .16f * em);
        return default;
    }

    public void Dispose()
    {
        ImGui.PopStyleVar(4);
        ImGui.PopStyleColor(Colors.Length);
    }

    internal static void DrawSurface()
    {
        var p = ImGui.GetWindowPos();
        var end = p + ImGui.GetWindowSize();
        var draw = ImGui.GetWindowDrawList();
        draw.PushClipRect(p, end, false);
        var rounding = .5f * ImGui.GetFontSize();
        // One backdrop pass under the whole UI. Detached viewports have no game scene behind them.
        if (ImGui.GetWindowViewport().ID == ImGui.GetMainViewport().ID)
        {
            ImGuiHelpers.AddBlurBehind(draw, p, end, blurStrength: 2.6f, rounding: rounding, noiseOpacity: .065f);
            draw.AddRectFilled(p, end, Glass, rounding);
        }
        else draw.AddRectFilled(p, end, Surface, rounding);
        // Keep the resize corner visible with the native background removed.
        var radius = .8f * ImGui.GetFontSize();
        draw.AddLine(end - new Vector2(radius, 3), end - new Vector2(3, radius), Edge, 2);
        draw.PopClipRect();
    }

    internal static void DrawHeaderGrip(float width, bool pinned, string liveView)
    {
        var em = ImGui.GetFontSize();
        var origin = ImGui.GetCursorScreenPos();
        var height = ImGui.GetFrameHeight();
        var center = origin + new Vector2(.62f * em, height / 2);
        ImGui.InvisibleButton("##windowGrip", new Vector2(width, height));
        // Native move updates the root before layout, so child clips and hit boxes
        // follow the same mouse position as the border throughout the drag.
        if (!pinned && ImGui.IsItemActivated() && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
            ImGuiP.StartMouseMovingWindow(ImGuiP.GetCurrentWindow());
        var draw = ImGui.GetWindowDrawList();
        draw.PushClipRect(origin, origin + new Vector2(width, height), true);
        var textY = origin.Y + (height - em) / 2;
        var title = "POV+ Enhanced";
        var labelX = origin.X + 1.6f * em;
        var badgeX = origin.X + width;
        if (liveView != null)
        {
            // Fit the live readout into the existing drag target. On the small
            // live panel, shorten the branding before shortening the view name.
            var name = SettingsUi.Text(liveView);
            var prefix = SettingsUi.Text("当前视角");
            var nameWidth = ImGui.CalcTextSize(name).X;
            var prefixWidth = ImGui.CalcTextSize(prefix).X + .5f * em;
            var available = badgeX - labelX - 1.5f * em;
            if (nameWidth > available)
            {
                name = SettingsUi.Text(liveView switch
                {
                    "第一人称" => "第一", "第三人称" => "第三", "骑乘越肩" => "骑乘", _ => "步行"
                });
                nameWidth = ImGui.CalcTextSize(name).X;
            }
            if (nameWidth + ImGui.CalcTextSize(title).X > available) title = "POV+";
            if (nameWidth + ImGui.CalcTextSize(title).X > available) title = "";
            bool showPrefix = nameWidth + ImGui.CalcTextSize(title).X + prefixWidth <= available;
            badgeX -= nameWidth + (showPrefix ? prefixWidth : 0) + em;
            // At the smallest live panel size with a large font, the badge
            // may need even the icon's space. Keep it inside the grip.
            badgeX = Math.Max(origin.X, badgeX);
            var badge = new Vector2(badgeX, origin.Y);
            draw.AddRectFilled(badge, origin + new Vector2(width, height), Field, height * .5f);
            var text = new Vector2(badgeX + .5f * em, textY);
            if (showPrefix)
            {
                draw.AddText(text, Muted, prefix);
                text.X += prefixWidth;
            }
            var fontSize = em * Math.Clamp((origin.X + width - text.X) / nameWidth, .5f, 1f);
            text.Y += (em - fontSize) / 2;
            draw.AddText(ImGui.GetFont(), fontSize, text, Lens, name);
        }
        if (badgeX >= labelX)
        {
            draw.AddCircle(center, .48f * em, Gold, 24, .10f * em);
            draw.AddCircle(center, .22f * em, Lens, 20, .08f * em);
            draw.AddText(new Vector2(labelX, textY), Paper, title);
        }
        draw.PopClipRect();
        if (liveView != null && ImGui.GetMousePos().X >= badgeX && ImGui.IsItemHovered())
            SettingsUi.Tip(SettingsUi.Both(liveView) + "\n" + SettingsUi.Both("按视角切换键退出第一人称会回到第三人称。在「通用 → 视角切换」开启「混合视角模式」，可用鼠标滚轮或手柄缩放切换第一和第三人称。同时启用越肩视角即可切换三种视角。"));
    }
}
