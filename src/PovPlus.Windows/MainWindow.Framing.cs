using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace PovPlus.Windows;

public partial class MainWindow
{
    private const float DefaultYaw = .73f, DefaultPitch = .47f;
    private float previewYaw = DefaultYaw, previewPitch = DefaultPitch;
    private bool cameraSelected, orbiting, framingDirty;
    private ShoulderProfile dragProfile;
    private int dragAxis = -1;
    private Vector2 grabBasis, mouseStart, orbitStart;
    private float grabValue;
    private FramingScene grabScene;
    private Vector2 grabPlane;

    private void FinishFramingEdit()
    {
        dragAxis = -1;
        dragProfile = null;
        orbiting = false;
        if (!framingDirty) return;
        Config.Save();
        framingDirty = false;
    }

    private void ResetRigOrbit()
    {
        previewYaw = DefaultYaw;
        previewPitch = DefaultPitch;
    }

    private void DrawStudioRig(string scene, float seconds, bool original, bool guides, Vector2 size)
    {
        var em = ImGui.GetFontSize();
        var start = ImGui.GetCursorScreenPos();
        bool mounted = scene is "mounted" or "rideMotion" or "film" or "bank" or "glide";
        bool framing = scene is "mounted" or "walk";
        bool editable = framing && !original && !(mounted && Config.Mounts.Pending);
        var cfg = original ? PreviewBaseline : Config;
        var profile = mounted ? cfg.Mounts.Current.MountedShoulder : cfg.WalkingShoulder;
        // A preview tab, mount or preset can change while the mouse is down.
        // Never let a held gizmo take ownership of the replacement profile.
        if (dragAxis >= 0 && (!editable || !ReferenceEquals(dragProfile, profile)))
            FinishFramingEdit();
        if (size.X <= 0 || size.Y <= 0) return;
        ImGui.PushID(scene);
        ImGui.PushID(mounted ? Config.Mounts.Id : -1);
        ImGui.InvisibleButton("##framingVolume", size);
        ImGui.PopID();
        ImGui.PopID();
        if (!ImGui.IsItemVisible()) return;
        var mouse = ImGui.GetMousePos();
        if (ImGui.IsItemActive() && orbiting)
        {
            var delta = (mouse - mouseStart) / em;
            previewYaw = MathF.IEEERemainder(orbitStart.X + delta.X * .085f, MathF.Tau);
            previewPitch = Math.Clamp(orbitStart.Y + delta.Y * .06f, .28f, 1.05f);
        }

        var (near, far) = ShoulderZoom.Range(profile.MinDistance, profile.MaxDistance, mounted);
        var anchorHeight = mounted ? 2.12f : 1.55f;
        var sideLimit = mounted ? ShoulderRig.RidingSideLimit : 1;
        var minHeight = mounted ? ShoulderRig.RidingMinHeight : -.6f;
        var maxHeight = mounted ? ShoulderRig.RidingMaxHeight : .8f;
        var defaults = mounted ? RidingDefaults : WalkingDefaults;
        var basis = new Vector3(ShoulderRig.Bound(profile.Side, -sideLimit, sideLimit, defaults.Side),
            anchorHeight + ShoulderRig.Bound(profile.Height, minHeight, maxHeight, defaults.Height),
            ShoulderRig.Bound(profile.Distance, near, far, Math.Clamp(defaults.Distance, near, far)));
        seconds = float.IsFinite(seconds) ? Math.Max(0, seconds) % 12 : 0;
        var pose = PreviewAt(scene, seconds);
        var arm = Vector3.Normalize(pose.Eye - pose.Target);
        var extent = MeasureRig(scene, pose, near, far, mounted, arm);
        var projection = dragAxis >= 0 ? grabScene : new FramingScene(start, size, em, previewYaw, previewPitch, extent.Side,
            extent.Low, extent.High, extent.Near, extent.Far, mounted, framing, arm);
        if (editable)
        {
            demoScene = projection;
            demoMounted = mounted;
            demoList = ImGui.GetWindowDrawList();
            demoPlotMin = start;
            demoPlotMax = start + size;
            hoverDemo.FramingBottom = demoPlotMax.Y;
            demoPlotFrame = ImGui.GetFrameCount();
        }
        var camera = projection.Project(pose.Eye);
        var overPlot = ImGui.IsItemHovered();
        var overCamera = editable && overPlot && Vector2.Distance(mouse, camera) <= .75f * em;
        var hoverAxis = editable && cameraSelected && overPlot && !overCamera
            ? HitAxis(projection, camera, mouse, em) : -1;
        if (ImGui.IsItemActivated() && overPlot)
        {
            mouseStart = mouse;
            if (hoverAxis >= 0)
            {
                grabScene = projection;
                dragAxis = hoverAxis;
                dragProfile = profile;
                grabBasis = projection.Basis(dragAxis);
                grabValue = dragAxis == 1 ? profile.Height : basis[dragAxis];
            }
            else if (overCamera)
            {
                cameraSelected = true;
                dragAxis = 3;
                dragProfile = profile;
                grabScene = projection;
                grabPlane = new(basis.X, profile.Height);
            }
            else
            {
                if (ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left)) ResetRigOrbit();
                orbitStart = new(previewYaw, previewPitch);
                orbiting = true;
            }
        }

        if (editable && dragAxis >= 0 && ImGui.IsItemActive() && !ImGui.IsItemActivated())
        {
            var delta = mouse - mouseStart;
            float next = 0, before = 0;
            if (dragAxis < 3) next = grabValue + Vector2.Dot(delta, grabBasis) / grabBasis.LengthSquared();
            switch (dragAxis)
            {
                case 3:
                    if (ImGui.IsMouseDragging(ImGuiMouseButton.Left, -1f))
                    {
                        // Invert the projected XY plane. At a side view the X
                        // axis is edge-on, so a vertical drag affects only Y.
                        var x = grabScene.X;
                        var y = grabScene.Y;
                        float dx = MathF.Abs(x.X) > .14f * y.Length() ? delta.X / x.X : 0;
                        float dy = (delta.Y - x.Y * dx) / y.Y;
                        float side = Math.Clamp(grabPlane.X + dx, -sideLimit, sideLimit);
                        float height = Math.Clamp(grabPlane.Y + dy, minHeight, maxHeight);
                        framingDirty |= side != profile.Side || height != profile.Height;
                        profile.Side = side;
                        profile.Height = height;
                    }
                    break;
                case 0: before = profile.Side; next = Math.Clamp(next, -sideLimit, sideLimit); profile.Side = next; break;
                case 1: before = profile.Height; next = Math.Clamp(next, minHeight, maxHeight); profile.Height = next; break;
                default:
                    before = profile.Distance;
                    if (mounted) plugin.Shoulder?.UseProfileDistance();
                    profile.SetBaseDistance(next, mounted);
                    next = profile.Distance;
                    break;
            }
            framingDirty |= next != before;
            pose = PreviewAt(scene, seconds);
            camera = projection.Project(pose.Eye);
        }
        if (editable) demoPose = pose;
        if (dragAxis >= 0 || orbiting || hoverAxis >= 0) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeAll);
        else if (overCamera) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);

        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(start, start + size, SettingsTheme.Surface, .45f * em);
        draw.PushClipRect(start, start + size, true);
        projection.DrawStage(draw, extent.Side, extent.Near, extent.Far, mounted, guides,
            pose.Rotation, pose.Stride, pose.Travel);
        if (guides)
        {
            var ground = projection.Project(new(pose.Eye.X, 0, pose.Eye.Z));
            draw.AddLine(camera, ground, SettingsTheme.Track, .09f * em);
            draw.AddCircleFilled(ground, .16f * em, SettingsTheme.Gold, 16);
            if (framing)
            {
                var zNear = projection.Project(pose.Target + arm * near);
                var zFar = projection.Project(pose.Target + arm * far);
                draw.AddLine(zNear, zFar, 0x7debba87, .24f * em);
                var dir = projection.HandleDirection(2);
                var tick = new Vector2(-dir.Y, dir.X) * (.28f * em);
                draw.AddLine(zNear - tick, zNear + tick, FramingScene.AxisZ, .10f * em);
                draw.AddLine(zFar - tick, zFar + tick, FramingScene.AxisZ, .10f * em);
            }
            else DrawRigTrail(draw, projection, scene, seconds, pose, camera, em);
        }
        if (framing && size.Y >= em * 13 && size.X >= em * 16)
        {
            // An optical inset follows the edited pose within the same UI frame.
            // Leave the camera, handles and the mouse drag target unobstructed.
            var inset = LensPreview.Fit(new Vector2(size.X*.40f, size.Y*.26f),pose.Aspect);
            var corner = start + new Vector2(size.X-inset.X-.55f*em,.55f*em);
            bool Clear(Vector2 point, float margin) => point.X < corner.X-margin || point.Y > corner.Y+inset.Y+margin;
            if (Clear(camera,3*em) && Clear(projection.Project(new Vector3(0,anchorHeight,0)),1.5f*em))
            {
                draw.PushClipRect(corner,corner+inset,true);
                var optical = new PreviewCamera(pose,corner,inset,.025f);
                LensPreview.Draw(draw,optical,cfg,scene,seconds,pose,original ? beforeRoute : previewRoute,
                    optics.BaseFov,optics.Pitch,false,null);
                draw.PopClipRect();
                draw.AddRect(corner,corner+inset,SettingsTheme.Edge,3);
            }
        }
        DrawCamera(draw, projection, camera, em, editable && (cameraSelected || overCamera), pose);
        if (editable && cameraSelected)
            for (var axis = 0; axis < 3; axis++)
                DrawHandle(draw, projection, camera, axis, em, axis == dragAxis || axis == hoverAxis);
        draw.PopClipRect();
    }

    private FramingScene demoScene;
    private PreviewFrame demoPose;
    private Vector2 demoPlotMin, demoPlotMax;
    private int demoPlotFrame = -1;

    // Right-hand controls report hover after the monitor child ends. Its draw
    // list is still owned by this ImGui frame. Never reuse it in another frame.
    private ImDrawListPtr demoList;
    private bool demoMounted;

    private void DrawStudioRigDemo()
    {
        if (demoPlotFrame != ImGui.GetFrameCount() || !Config.HoverDemosEnabled ||
            !hoverDemo.Inline(demoMounted)) return;
        var riding = demoMounted;
        var profile = riding ? Config.Mounts.Current.MountedShoulder : Config.WalkingShoulder;
        var defaults = riding ? RidingDefaults : WalkingDefaults;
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
        var draw = demoList;
        var em = SettingsUi.Em;
        Vector2 ProjectOffset(Vector3 v) => demoScene.Project(new Vector3(v.X, v.Y, 0) + demoScene.Arm * v.Z);
        var a = ProjectOffset(start);
        var b = ProjectOffset(end);
        var offset = Vector3.Lerp(start, end, DemoCanvas.Pulse(phase));
        var target = new Vector3(offset.X, offset.Y, 0);
        var sample = demoPose with { Target = target, Eye = target + demoScene.Arm * offset.Z };
        var moving = demoScene.Project(sample.Eye);
        var color = FramingScene.AxisColor(axis);
        draw.PushClipRect(demoPlotMin, demoPlotMax, false);
        draw.AddCircle(ProjectOffset(ghost), .72f * em, SettingsTheme.Ghost, 24, 1.5f);
        draw.AddLine(a, b, color, 2.4f);
        var d = demoScene.HandleDirection(axis);
        var tip = moving + d * em * 1.6f;
        var normal = new Vector2(-d.Y, d.X) * em * .2f;
        draw.AddLine(moving, tip, color, 1.5f);
        draw.AddTriangleFilled(tip, tip - d * em * .45f + normal, tip - d * em * .45f - normal, color);
        DrawCamera(draw, demoScene, moving, em, true, sample);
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
            if (u == Vector2.Zero) continue;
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
        if (dir == Vector2.Zero) return;
        var color = active ? SettingsTheme.Paper : FramingScene.AxisColor(axis);
        var tip = camera + dir * (2.17f * em);
        var basePoint = tip - dir * (.50f * em);
        var normal = new Vector2(-dir.Y, dir.X) * (.21f * em);
        draw.AddLine(camera + dir * (.64f * em), basePoint, color, em * (active ? .20f : .14f));
        draw.AddTriangleFilled(tip, basePoint + normal, basePoint - normal, color);
        var label = axis == 0 ? "X" : axis == 1 ? "Y" : "Z";
        draw.AddText(tip + dir * (.53f * em) - ImGui.CalcTextSize(label) / 2, color, label);
    }

    private static void DrawCamera(ImDrawListPtr draw, FramingScene scene, Vector2 camera, float em,
        bool selected, PreviewFrame pose)
    {
        // Draw a section of the real optical cone. Shorten the section for
        // wide lenses without changing aperture, optical axis or roll.
        var optical = pose.Target - pose.Eye;
        var distance = optical.Length();
        var forward = optical / distance;
        var right = Vector3.Normalize(Vector3.Cross(forward, pose.Up));
        var up = Vector3.Cross(right, forward);
        var tangent = MathF.Tan(pose.Fov * .5f);
        var length = Math.Min(distance, Math.Min(1.65f, 1.6f / (tangent * Math.Max(1, pose.Aspect))));
        var target = camera + scene.Direction(optical);
        var front = camera + scene.Direction(forward) * length;
        var dx = scene.Direction(right) * (length * tangent * pose.Aspect);
        var dy = scene.Direction(up) * (length * tangent);
        draw.AddLine(camera, target, 0x7669ccf5);
        draw.AddCircle(target, .15f * em, SettingsTheme.Gold, 12);
        Span<Vector2> corners = [front - dx - dy, front + dx - dy, front + dx + dy, front - dx + dy];
        for (int i = 0; i < corners.Length; ++i)
        {
            var next = corners[(i + 1) % 4];
            draw.AddTriangleFilled(camera, corners[i], next, 0x1069ccf5);
            draw.AddLine(camera, corners[i], 0x9669ccf5);
            draw.AddLine(corners[i], next, i == 2 ? SettingsTheme.Gold : 0xb769ccf5, 1.25f);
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
