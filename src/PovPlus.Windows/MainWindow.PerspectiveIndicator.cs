using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace PovPlus.Windows;

public partial class MainWindow
{
    internal static void DrawPerspectiveIndicator(PovPerspective view, float opacity)
    {
        if (opacity <= 0) return;
        var (key, index) = view switch
        {
            PovPerspective.FirstPerson => ("第一人称", 0),
            PovPerspective.Shoulder => ("越肩视角", 1),
            _ => ("第三人称", 2)
        };
        var label = SettingsUi.Text(key);
        var viewport = ImGui.GetMainViewport();
        var draw = ImGui.GetBackgroundDrawList(viewport);
        var em = ImGui.GetFontSize();
        var text = ImGui.CalcTextSize(label);
        var center = viewport.Pos + new Vector2(viewport.Size.X * .5f, Math.Max(2 * em, viewport.Size.Y * .09f));
        var half = new Vector2((text.X + 3.65f * em) * .5f, em);
        var start = Vector2.Round(center - half);
        var end = Vector2.Round(center + half);
        uint Fade(uint color) => (color & 0x00ffffff) | ((uint)((color >> 24) * opacity) << 24);
        draw.AddRectFilled(start, end, Fade(SettingsTheme.Overlay), em);
        draw.AddRect(start, end, Fade(SettingsTheme.Track), em);

        // Near to far. Keep the mark independent of the shoulder cycle setting:
        // a mount or movement can still select shoulder view automatically.
        float x = start.X + .78f * em;
        for (var i = 0; i < 3; i++)
        {
            float width = (i == index ? .76f : .24f) * em;
            draw.AddRectFilled(new(x, center.Y - .12f * em), new(x + width, center.Y + .12f * em),
                Fade(i == index ? SettingsTheme.Gold : SettingsTheme.Muted), .12f * em);
            x += width + .18f * em;
        }
        draw.AddText(Vector2.Round(new Vector2(end.X - .78f * em - text.X, center.Y - text.Y * .5f)),
            Fade(SettingsTheme.Title), label);
    }
}
