using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace PovPlus.Windows;

public partial class MainWindow
{
    private const float DefaultYaw = .73f, DefaultPitch = .47f;
    private float previewYaw = DefaultYaw, previewPitch = DefaultPitch;
    private bool cameraSelected, orbiting, framingDirty, previewCombat;
    private int dragAxis = -1;
    private Vector2 grabBasis, mouseStart, orbitStart;
    private float grabValue;

    private void FinishFramingEdit()
    {
        dragAxis = -1;
        orbiting = false;
        if (!framingDirty) return;
        Config.Save();
        framingDirty = false;
    }

    private void DrawFramingPlot(ShoulderProfile profile, ShoulderProfile defaults, float sideLimit,
        float minHeight, float maxHeight, bool riding)
    {
        var em = ImGui.GetFontSize();
        var width = ImGui.GetContentRegionAvail().X;
        if (width < 7 * em) return;
        var sideLabel = SettingsUi.Text("肩位");
        var heightLabel = SettingsUi.Text("高度");
        var distanceLabel = SettingsUi.Text("基础距离");
        var legendWidth = Math.Max(7 * em, ImGui.CalcTextSize(distanceLabel).X + em);
        bool beside = width > 19 * em + legendWidth;
        var size = new Vector2(width, (riding ? 19f : 14.5f) * em);
        var plotSize = new Vector2(beside ? width - legendWidth - SettingsUi.Sm : width, size.Y);
        var right = ImGui.GetCursorScreenPos().X + width;
        SettingsUi.Caption(!riding && previewCombat ? "虚线为战斗偏移" : "仅基础构图");
        SettingsUi.Tip(SettingsUi.Both("仅显示基础位置，不含战斗、速度或飞行叠加。"));
        if (!riding)
        {
            ImGui.SameLine(0, SettingsUi.Md);
            if (SettingsUi.Button("预览战斗偏移", previewCombat ? SettingsUi.ButtonKind.Primary : SettingsUi.ButtonKind.Secondary))
                previewCombat = !previewCombat;
        }
        SettingsUi.SameLineAt(right - 2 * ImGui.GetFrameHeight() - SettingsUi.Sm);
        if (SettingsUi.IconButton("mirror", SettingsUi.Mirror, SettingsUi.Both("左右肩镜像")))
        { profile.Side = -profile.Side; Config.Save(); }
        ImGui.SameLine(0, SettingsUi.Sm);
        if (SettingsUi.IconButton("resetOrbit", SettingsUi.Undo, SettingsUi.Both("复位观察角度")))
        { previewYaw = DefaultYaw; previewPitch = DefaultPitch; }
        var start = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton("##framingVolume", plotSize);
        var visible = ImGui.IsItemVisible();

        var (near, far) = ShoulderZoom.Range(profile.MinDistance, profile.MaxDistance, riding);
        var anchorHeight = riding ? 2.12f : 1.55f;
        var value = new Vector3(ShoulderRig.Bound(profile.Side, -sideLimit, sideLimit, defaults.Side),
            ShoulderRig.Bound(profile.Height, minHeight, maxHeight, defaults.Height),
            ShoulderRig.Bound(profile.Distance, near, far, Math.Clamp(defaults.Distance, near, far)));
        var mouse = ImGui.GetMousePos();
        var mouseDelta = mouse - mouseStart;
        if (ImGui.IsItemActive() && orbiting)
        {
            previewYaw = MathF.IEEERemainder(orbitStart.X + mouseDelta.X / em * .085f, MathF.Tau);
            previewPitch = Math.Clamp(orbitStart.Y + mouseDelta.Y / em * .06f, .28f, 1.05f);
        }
        // Frame the selected mount, not the entire volume a large mount could use.
        var stageSide = riding ? Math.Min(sideLimit, Math.Max(2, Math.Abs(value.X) + .5f)) : sideLimit;
        var stageLow = riding ? Math.Max(minHeight, Math.Min(-1.5f, value.Y - .5f)) : minHeight;
        var stageHigh = riding ? Math.Min(maxHeight, Math.Max(2, value.Y + .5f)) : maxHeight;
        var scene = new FramingScene(start, plotSize, em, previewYaw, previewPitch, stageSide,
            anchorHeight + stageLow, anchorHeight + stageHigh, near, far, riding);
        demoScene = scene;
        demoPlotMin = start;
        demoPlotMax = start + plotSize;
        hoverDemo.FramingBottom = demoPlotMax.Y;
        demoPlotFrame = ImGui.GetFrameCount();
        var camera = scene.Project(value + new Vector3(0, anchorHeight, 0));
        var overPlot = ImGui.IsItemHovered() && mouse.X < start.X + plotSize.X;
        var overCamera = overPlot && Vector2.Distance(mouse, camera) <= .75f * em;
        var hoverAxis = cameraSelected && overPlot && !overCamera ? HitAxis(scene, camera, mouse, em) : -1;
        if (ImGui.IsItemActivated() && overPlot)
        {
            mouseStart = mouse;
            if (hoverAxis >= 0)
            {
                dragAxis = hoverAxis;
                grabBasis = scene.Basis(dragAxis);
                grabValue = value[dragAxis];
            }
            else if (overCamera)
                cameraSelected = true;
            else
            {
                if (ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
                {
                    previewYaw = DefaultYaw;
                    previewPitch = DefaultPitch;
                }
                orbitStart = new(previewYaw, previewPitch);
                orbiting = true;
            }
        }
        if (dragAxis >= 0 && ImGui.IsItemActive() && !ImGui.IsItemActivated())
        {
            var change = Vector2.Dot(mouse - mouseStart, grabBasis) / grabBasis.LengthSquared();
            var next = grabValue + change;
            float before;
            switch (dragAxis)
            {
                case 0: before = profile.Side; next = Math.Clamp(next, -sideLimit, sideLimit); profile.Side = next; break;
                case 1: before = profile.Height; next = Math.Clamp(next, minHeight, maxHeight); profile.Height = next; break;
                default:
                    before = profile.Distance;
                    profile.SetBaseDistance(next, riding);
                    next = profile.Distance;
                    break;
            }
            framingDirty |= next != before;
            value[dragAxis] = next;
            camera = scene.Project(value + new Vector3(0, anchorHeight, 0));
        }
        if (dragAxis >= 0 || orbiting || hoverAxis >= 0) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeAll);
        else if (overCamera) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);

        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(start, start + plotSize, SettingsTheme.Surface, .45f * em);
        draw.PushClipRect(start, start + plotSize, true);
        if (visible) scene.DrawStage(draw, stageSide, near, far, riding);
        var ground = scene.Project(new(value.X, 0, value.Z));
        draw.AddLine(camera, ground, SettingsTheme.Track, .09f * em);
        draw.AddCircleFilled(ground, .16f * em, SettingsTheme.Gold, 16);
        var zNear = scene.Project(new(value.X, anchorHeight + value.Y, near));
        var zFar = scene.Project(new(value.X, anchorHeight + value.Y, far));
        draw.AddLine(zNear, zFar, 0x9863482c, .30f * em);
        var tick = new Vector2(0, .28f * em);
        draw.AddLine(zNear - tick, zNear + tick, FramingScene.AxisZ, .10f * em);
        draw.AddLine(zFar - tick, zFar + tick, FramingScene.AxisZ, .10f * em);
        if (!riding && previewCombat)
        {
            var combat = Config.CombatShoulder;
            var shift = new Vector3(combat.Side, combat.Height, combat.Distance);
            var ghost = scene.Project(value + new Vector3(0, anchorHeight, 0) + shift);
            DrawCombatGhost(draw, camera, ghost, em);
        }
        DrawCamera(draw, scene, camera, em, cameraSelected || overCamera);
        if (cameraSelected)
            for (var axis = 0; axis < 3; axis++)
                DrawHandle(draw, scene, camera, axis, em, axis == dragAxis || axis == hoverAxis);
        var hint = SettingsUi.Text("拖空白旋转 · 双击复位 · 点相机出轴");
        if (ImGui.CalcTextSize(hint).X + 2 * SettingsUi.Sm > plotSize.X)
            hint = SettingsUi.Text("点相机出轴 · 双击复位");
        var hintSize = ImGui.CalcTextSize(hint);
        var hintPos = start + new Vector2(SettingsUi.Sm, plotSize.Y - em - SettingsUi.Sm);
        draw.AddRectFilled(hintPos - new Vector2(3, 2), hintPos + hintSize + new Vector2(3, 2), SettingsTheme.Overlay, 3);
        draw.AddText(hintPos, SettingsTheme.Muted, hint);
        draw.PopClipRect();
        if (beside) ImGui.SameLine(0, SettingsUi.Sm);
        ImGui.BeginGroup();
        var legend = beside ? legendWidth : width;
        bool row = !beside && ImGui.BeginTable("##threeValues", 3, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoSavedSettings);
        if (row) ImGui.TableNextColumn();
        if (Coordinate("X", "肩位偏移（负值左肩，正值右肩）", sideLabel, ref profile.Side, -sideLimit, sideLimit, defaults.Side, legend, row)) Config.Save();
        if (row) ImGui.TableNextColumn();
        if (Coordinate("Y", "肩位高度", heightLabel, ref profile.Height, minHeight, maxHeight, defaults.Height, legend, row)) Config.Save();
        if (row) ImGui.TableNextColumn();
        var distance = profile.Distance;
        if (Coordinate("Z", "基础距离", distanceLabel, ref distance, riding ? ShoulderZoom.SliderMin : near,
            riding ? ShoulderZoom.MountedMax : far, riding ? defaults.Distance : Math.Clamp(defaults.Distance, near, far), legend, row))
        {
            profile.SetBaseDistance(distance, riding);
            Config.Save();
        }
        if (row) ImGui.EndTable();
        ImGui.EndGroup();
    }

    private bool Coordinate(string axis, string key, string caption, ref float value, float min, float max, float reset, float width, bool inRow)
    {
        ImGui.PushID(key);
        SettingsUi.Note(axis + "  " + caption);
        if (!hoverDemo.Offer(key)) SettingsUi.Tip(SettingsUi.Both(key));
        float available = inRow ? ImGui.GetContentRegionAvail().X : width;
        ImGui.SetNextItemWidth(Math.Max(SettingsUi.Em, available - ImGui.GetFrameHeight() - SettingsUi.Xs));
        ImGui.BeginDisabled(min == max);
        float edit = Math.Clamp(value, min, max);
        var changed = ImGui.DragFloat("##value", ref edit, .01f, min, max, "%.2f m", ImGuiSliderFlags.AlwaysClamp);
        if (changed) value = ShoulderRig.Bound(edit, min, max, reset);
        ImGui.EndDisabled();
        hoverDemo.Offer(key);
        if (value != reset)
        {
            ImGui.SameLine(0, SettingsUi.Xs);
            if (SettingsUi.IconButton("重置", SettingsUi.Undo, SettingsUi.Both("重置") + " · " + reset.ToString("F2") + " m"))
            { value = reset; changed = true; }
        }
        ImGui.PopID();
        return changed;
    }

    private FramingScene demoScene;
    private Vector2 demoPlotMin, demoPlotMax;
    private int demoPlotFrame = -1;

    private void DrawFramingDemo(ShoulderProfile profile, ShoulderProfile defaults, bool riding)
    {
        if (demoPlotFrame != ImGui.GetFrameCount()) return;
        var focus = hoverDemo.Part;
        float phase = (float)(hoverDemo.Seconds % 2.6 / 2.6);
        int axis = focus switch { DemoPart.X => 0, DemoPart.Y => 1, DemoPart.All => (int)(hoverDemo.Seconds / 2.6) % 3, _ => 2 };
        float anchor = riding ? 2.12f : 1.55f;
        var basis = new Vector3(profile.Side, anchor + profile.Height, profile.Distance);
        var start = basis;
        var end = basis;
        var (near, far) = ShoulderZoom.Range(profile.MinDistance, profile.MaxDistance, riding);
        start[axis] = axis switch { 0 => 0, 1 => anchor, _ => near };
        if (focus == DemoPart.Range) end.Z = far;
        else if (axis == 2 && start.Z == end.Z) start.Z = far;
        else if (axis != 2 && start[axis] == end[axis])
        {
            // At zero show a small sweep centred on the actual position.
            start[axis] -= .18f;
            end[axis] += .18f;
        }
        var ghost = new Vector3(defaults.Side, anchor + defaults.Height, defaults.Distance);
        var draw = ImGui.GetWindowDrawList();
        var em = SettingsUi.Em;
        var a = demoScene.Project(start);
        var b = demoScene.Project(end);
        var moving = Vector2.Lerp(a, b, DemoCanvas.Pulse(phase));
        var color = FramingScene.AxisColor(axis);
        draw.PushClipRect(demoPlotMin, demoPlotMax, true);
        draw.AddCircle(demoScene.Project(ghost), .72f * em, SettingsTheme.Ghost, 24, 1.5f);
        draw.AddLine(a, b, color, 2.4f);
        var d = demoScene.HandleDirection(axis);
        var tip = moving + d * em * 1.6f;
        var normal = new Vector2(-d.Y, d.X) * em * .2f;
        draw.AddLine(moving, tip, color, 1.5f);
        draw.AddTriangleFilled(tip, tip - d * em * .45f + normal, tip - d * em * .45f - normal, color);
        DrawCamera(draw, demoScene, moving, em, true);
        draw.PopClipRect();
    }

    internal static void DrawCombatGhost(ImDrawListPtr draw, Vector2 camera, Vector2 ghost, float em)
    {
        var delta = ghost - camera;
        var length = delta.Length();
        if (!float.IsFinite(length) || length < .01f) return;
        var direction = delta / length;
        for (float d = 0; d < Math.Min(length, 120 * em); d += .55f * em)
            draw.AddLine(camera + direction * d, camera + direction * Math.Min(d + .25f * em, length), SettingsTheme.Gold);
        for (int i = 0; i < 8; ++i)
        {
            var a = i * MathF.Tau / 8;
            var b = a + MathF.Tau / 16;
            draw.AddLine(ghost + new Vector2(MathF.Cos(a), MathF.Sin(a)) * (.65f * em),
                ghost + new Vector2(MathF.Cos(b), MathF.Sin(b)) * (.65f * em), SettingsTheme.Gold, .12f * em);
        }
        SettingsUi.Icon("\uf030", ghost - new Vector2(.47f * em), SettingsTheme.Gold);
    }

    private static int HitAxis(FramingScene scene, Vector2 camera, Vector2 mouse, float em)
    {
        var picked = -1;
        var best = .38f * em;
        for (int axis = 0; axis < 3; ++axis)
        {
            var u = scene.HandleDirection(axis);
            var t = Math.Clamp(Vector2.Dot(mouse - camera, u), .84f * em, 2.22f * em);
            var d = Vector2.Distance(mouse, camera + t * u);
            if (d >= best) continue;
            best = d;
            picked = axis;
        }
        return picked;
    }

    private static void DrawHandle(ImDrawListPtr draw, FramingScene scene, Vector2 camera, int axis, float em, bool active)
    {
        var dir = scene.HandleDirection(axis);
        var color = active ? SettingsTheme.Paper : FramingScene.AxisColor(axis);
        var tip = camera + dir * (2.17f * em);
        var basePoint = tip - dir * (.50f * em);
        var normal = new Vector2(-dir.Y, dir.X) * (.21f * em);
        draw.AddLine(camera + dir * (.64f * em), basePoint, color, em * (active ? .20f : .14f));
        draw.AddTriangleFilled(tip, basePoint + normal, basePoint - normal, color);
        var label = axis == 0 ? "X" : axis == 1 ? "Y" : "Z";
        draw.AddText(tip + dir * (.53f * em) - ImGui.CalcTextSize(label) / 2, color, label);
    }

    private static void DrawCamera(ImDrawListPtr draw, FramingScene scene, Vector2 camera, float em, bool selected)
    {
        // The lens faces forward (-Z). The wireframe is a direction cue, independent of game FOV.
        var front = camera - scene.Z * .86f;
        var dx = scene.X * .34f; var dy = scene.Y * .22f;
        Span<Vector2> corners = [front - dx - dy, front + dx - dy, front + dx + dy, front - dx + dy];
        for (int i = 0; i < corners.Length; ++i)
        {
            draw.AddLine(camera, corners[i], 0xff5685aa);
            draw.AddLine(corners[i], corners[(i + 1) % 4], 0xff5685aa);
        }
        draw.AddCircleFilled(camera, .63f * em, SettingsTheme.Navigation, 28);
        draw.AddCircle(camera, .63f * em, selected ? SettingsTheme.Gold : SettingsTheme.Track, 28, .09f * em);
        draw.AddRectFilled(camera - new Vector2(.39f, .22f) * em, camera + new Vector2(.39f, .25f) * em,
            SettingsTheme.Gold, .07f * em);
        draw.AddRectFilled(camera - new Vector2(.26f, .33f) * em, camera + new Vector2(-.02f, -.18f) * em,
            SettingsTheme.Gold, .04f * em);
        draw.AddCircleFilled(camera, .13f * em, SettingsTheme.Navigation, 16);
    }
}
