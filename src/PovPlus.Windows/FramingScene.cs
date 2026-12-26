using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace PovPlus.Windows;

// An orthographic view of the camera rig. +X is right, +Y is up and +Z is back.
internal readonly struct FramingScene
{
    internal readonly Vector2 X, Y, Z;
    private readonly Vector2 origin;
    private readonly float scale;
    internal readonly Vector3 Arm;
    internal const uint AxisX = 0xff8b94f5, AxisY = 0xffa7df94, AxisZ = 0xffebba87;

    internal FramingScene(Vector2 start, Vector2 size, float em, float yaw, float pitch,
        float sideLimit, float minY, float maxY, float near, float far, bool riding, bool handlesVisible = true, Vector3 arm = default)
    {
        Arm = arm == default ? Vector3.UnitZ : arm;
        var (s, c) = MathF.SinCos(yaw);
        var (sp, cp) = MathF.SinCos(pitch);
        var x = new Vector2(c, s * sp);
        var y = new Vector2(0, -cp);
        var z = new Vector2(-s, c * sp);
        // Fit the actual stage and the complete travel of the handles independently.
        // In particular the ground plane needs no empty handle margin above a tall rider.
        var floor = Bounds(new(-sideLimit - .25f, 0, -1.5f), new(sideLimit + .25f, 0, far + .25f));
        var actor = riding ? Bounds(new(-1.45f, .8f, -1.65f), new(1.45f, 3.18f, 1.35f))
            : Bounds(new(-.45f, 0, -.3f), new(.45f, 1.93f, .3f));
        var stageLo = Vector2.Min(floor.Lo, actor.Lo);
        var stageHi = Vector2.Max(floor.Hi, actor.Hi);
        var cam = Bounds(new(-sideLimit, minY, near), new(sideLimit, maxY, far));
        float margin = .55f * em, handles = (handlesVisible ? 3.2f : 1.15f) * em;
        float Fit(Vector2 span, float reserved) => Math.Min((size.X - reserved) / Math.Max(.01f, span.X),
            (size.Y - reserved) / Math.Max(.01f, span.Y));
        scale = Math.Max(1, Math.Min(Math.Min(Fit(stageHi - stageLo, 2 * margin), Fit(cam.Hi - cam.Lo, 2 * handles)),
            Math.Min(Fit(stageHi - cam.Lo, margin + handles), Fit(cam.Hi - stageLo, margin + handles))));
        X = x * scale; Y = y * scale; Z = z * scale;
        var lo = Vector2.Min(stageLo * scale - new Vector2(margin), cam.Lo * scale - new Vector2(handles));
        var hi = Vector2.Max(stageHi * scale + new Vector2(margin), cam.Hi * scale + new Vector2(handles));
        origin = start + (size - lo - hi) / 2;

        (Vector2 Lo, Vector2 Hi) Bounds(Vector3 low, Vector3 high)
        {
            var center = (low + high) / 2;
            var half = (high - low) / 2;
            var projected = x * center.X + y * center.Y + z * center.Z;
            var ext = Vector2.Abs(x) * half.X + Vector2.Abs(y) * half.Y + Vector2.Abs(z) * half.Z;
            return (projected - ext, projected + ext);
        }
    }

    internal Vector2 Project(Vector3 point) => origin + X * point.X + Y * point.Y + Z * point.Z;
    internal Vector2 Basis(int axis) => axis == 0 ? X : axis == 1 ? Y : Direction(Arm);
    internal static uint AxisColor(int axis) => axis == 0 ? AxisX : axis == 1 ? AxisY : AxisZ;
    internal Vector2 HandleDirection(int axis)
    {
        var basis = Basis(axis);
        if (basis.LengthSquared() < .01f) return Vector2.Zero;
        var u = Vector2.Normalize(basis);
        // Keep the two horizontal handles below the camera, clear of the vertical handle,
        // even when the user orbits around to the other side of the rig.
        return axis != 1 && u.Y < 0 ? -u : u;
    }

    internal Vector2 Direction(Vector3 axis) => X * axis.X + Y * axis.Y + Z * axis.Z;

    internal void DrawStage(ImDrawListPtr draw, float sideLimit, float near, float far, bool riding,
        bool guides = true, Quaternion rotation = default, float stride = 0, Vector3 travel = default)
    {
        var edge = sideLimit + .25f;
        FloorBand(draw, -edge, edge, -1.5f, far + .25f, 0xff302115);
        if (guides)
        {
            FloorBand(draw, -edge, edge, near, far, 0xff392719);
            const uint grid = 0x35675441, boundary = 0x805e4b36;
            float shiftX = travel.X % 1, shiftZ = travel.Z % 1;
            for (float z = MathF.Ceiling(-1.5f + shiftZ) - shiftZ; z <= far; ++z)
                draw.AddLine(Project(new(-edge, 0, z)), Project(new(edge, 0, z)), grid);
            for (float x = MathF.Ceiling(-edge + shiftX) - shiftX; x <= edge; ++x)
                draw.AddLine(Project(new(x, 0, -1.5f)), Project(new(x, 0, far + .25f)), grid);
            draw.AddLine(Project(new(-edge, 0, near)), Project(new(edge, 0, near)), boundary);
            draw.AddLine(Project(new(-edge, 0, far)), Project(new(edge, 0, far)), boundary);
            draw.AddTriangleFilled(Project(new(0, .01f, -1.5f)), Project(new(-.20f, .01f, -1.16f)),
                Project(new(.20f, .01f, -1.16f)), SettingsTheme.Lens);
        }
        if (rotation == default) rotation = Quaternion.Identity;
        var forward = Vector3.Transform(-Vector3.UnitZ, rotation);
        if (riding)
        {
            // Rotate around the rig's existing subject anchor, not the origin.
            // Project each vector separately so banking never tilts the grid.
            var center = new Vector3(0, 2.12f, 0);
            var right = Vector3.Transform(Vector3.UnitX, rotation);
            var up = Vector3.Transform(Vector3.UnitY, rotation);
            if (guides)
            {
                var foot = Project(Vector3.Zero);
                draw.AddLine(Project(center), foot, 0x61776450);
                draw.AddCircle(foot, Math.Max(2, scale * .08f), SettingsTheme.Ghost, 12);
            }
            PaperDart.Draw(draw, new PreviewCamera(origin,X,Y,Z), center, right, forward, up);
        }
        else LensPreview.ExternalWalker(draw, new PreviewCamera(origin,X,Y,Z),rotation,stride);
    }

    private void FloorBand(ImDrawListPtr draw, float left, float right, float front, float back, uint color)
    {
        draw.AddQuadFilled(Project(new(left, 0, front)), Project(new(right, 0, front)),
            Project(new(right, 0, back)), Project(new(left, 0, back)), color);
    }
}
