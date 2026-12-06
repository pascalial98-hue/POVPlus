using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace PovPlus.Windows;

// An orthographic view of the camera rig. +X is right, +Y is up and +Z is back.
internal readonly struct FramingScene
{
    internal readonly Vector2 X, Y, Z;
    private readonly Vector2 origin;
    private readonly Vector3 towardViewer;
    private readonly float scale;
    internal const uint AxisX = 0xff8b94f5, AxisY = 0xffa7df94, AxisZ = 0xffebba87;

    internal FramingScene(Vector2 start, Vector2 size, float em, float yaw, float pitch,
        float sideLimit, float minY, float maxY, float near, float far, bool riding)
    {
        var (s, c) = MathF.SinCos(yaw);
        var (sp, cp) = MathF.SinCos(pitch);
        towardViewer = new(s * cp, sp, c * cp);
        var x = new Vector2(c, s * sp);
        var y = new Vector2(0, -cp);
        var z = new Vector2(-s, c * sp);
        // Fit the actual stage and the complete travel of the handles independently.
        // In particular the ground plane needs no empty handle margin above a tall rider.
        var floor = Bounds(new(-sideLimit - .25f, 0, -1.5f), new(sideLimit + .25f, 0, far + .25f));
        var actor = Bounds(new(-.45f, 0, riding ? -1.3f : -.3f), new(.45f, riding ? 2.52f : 1.93f, riding ? .87f : .3f));
        var stageLo = Vector2.Min(floor.Lo, actor.Lo);
        var stageHi = Vector2.Max(floor.Hi, actor.Hi);
        var cam = Bounds(new(-sideLimit, minY, near), new(sideLimit, maxY, far));
        float margin = .55f * em, handles = 3.2f * em;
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
    internal Vector2 Basis(int axis) => axis == 0 ? X : axis == 1 ? Y : Z;
    internal static uint AxisColor(int axis) => axis == 0 ? AxisX : axis == 1 ? AxisY : AxisZ;
    internal Vector2 HandleDirection(int axis)
    {
        var u = Vector2.Normalize(Basis(axis));
        // Keep the two horizontal handles below the camera, clear of the vertical handle,
        // even when the user orbits around to the other side of the rig.
        return axis != 1 && u.Y < 0 ? -u : u;
    }

    internal void DrawStage(ImDrawListPtr draw, float sideLimit, float near, float far, bool riding)
    {
        var edge = sideLimit + .25f;
        FloorBand(draw, -edge, edge, -1.5f, far + .25f, 0xff392819);
        FloorBand(draw, -edge, edge, near, far, 0xff4b3421);
        for (int i = 0; i <= far; ++i)
            draw.AddLine(Project(new(-edge, 0, i)), Project(new(edge, 0, i)), SettingsTheme.Edge);
        for (int i = -(int)sideLimit; i <= sideLimit; ++i)
            draw.AddLine(Project(new(i, 0, -1.5f)), Project(new(i, 0, far + .25f)), SettingsTheme.Edge);
        draw.AddLine(Project(new(-edge, 0, near)), Project(new(edge, 0, near)), SettingsTheme.Track);
        draw.AddLine(Project(new(-edge, 0, far)), Project(new(edge, 0, far)), SettingsTheme.Track);
        draw.AddTriangleFilled(Project(new(0, .01f, -1.5f)), Project(new(-.20f, .01f, -1.16f)),
            Project(new(.20f, .01f, -1.16f)), SettingsTheme.Lens);
        var previousFlags = draw.Flags;
        draw.Flags &= ~ImDrawListFlags.AntiAliasedFill; // Adjacent mesh faces share solid edges.
        if (riding) DrawMount(draw);
        var hip = riding ? 1.40f : .84f;
        var legSpread = riding ? .35f : .13f;
        for (int sign = -1; sign <= 1; sign += 2)
        {
            var foot = new Vector3(sign * legSpread, riding ? .67f : .12f, -.05f);
            Limb(draw, new(sign * .15f, hip, 0), foot, .16f, 0xffac9679);
            Ellipsoid(draw, foot, new(.105f, .10f, .19f), 0xff968063);
        }
        Ellipsoid(draw, new(0, hip + .32f, 0), new(.28f, .42f, .18f), 0xffd8bea0);
        for (int sign = -1; sign <= 1; sign += 2)
        {
            var hand = new Vector3(sign * .32f, hip + .08f, riding ? -.32f : -.05f);
            Limb(draw, new(sign * .24f, hip + .54f, 0), hand, .13f, 0xffc1ab8b);
            Ellipsoid(draw, hand, new(.075f, .09f, .08f), 0xffead2b6);
        }
        Ellipsoid(draw, new(0, hip + .85f, -.015f), new(.185f, .225f, .19f), 0xffefdcc5);
        draw.Flags = previousFlags;
    }

    private void DrawMount(ImDrawListPtr draw)
    {
        for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
                Limb(draw, new(.23f * x, .95f, .43f * z), new(.28f * x, .06f, .53f * z), .17f, 0xff917961);
        Ellipsoid(draw, new(0, 1.02f, .03f), new(.38f, .39f, .80f), 0xffb1987b);
        Limb(draw, new(0, 1.1f, -.40f), new(0, 1.63f, -.8f), .36f, 0xffb1987b);
        Ellipsoid(draw, new(0, 1.65f, -.93f), new(.16f, .22f, .32f), 0xffc6ae94);
    }

    private void FloorBand(ImDrawListPtr draw, float left, float right, float front, float back, uint color)
    {
        draw.AddQuadFilled(Project(new(left, 0, front)), Project(new(right, 0, front)),
            Project(new(right, 0, back)), Project(new(left, 0, back)), color);
    }

    private void Limb(ImDrawListPtr draw, Vector3 a, Vector3 b, float diameter, uint color)
    {
        var width = Math.Max(1, diameter * scale);
        draw.AddLine(Project(a), Project(b), color, width);
        draw.AddCircleFilled(Project(a), width / 2, color, 12);
        draw.AddCircleFilled(Project(b), width / 2, color, 12);
    }

    private readonly record struct Face(Vector3 A, Vector3 B, Vector3 C, Vector3 D, Vector3 Normal, float Light);
    private static readonly Face[] Sphere = BuildSphere();

    private static Face[] BuildSphere()
    {
        const int rings = 6, slices = 12;
        var faces = new Face[rings * slices];
        var light = Vector3.Normalize(new Vector3(-.45f, .9f, -.25f));
        static Vector3 Vertex(int row, int col)
        {
            var (h, r) = MathF.SinCos(MathF.PI * ((float)row / rings - .5f));
            var (s, c) = MathF.SinCos(MathF.Tau * col / slices);
            return new(r * c, h, r * s);
        }
        for (int row = 0; row < rings; ++row)
            for (int col = 0; col < slices; ++col)
            {
                var a = Vertex(row, col); var b = Vertex(row, col + 1);
                var c = Vertex(row + 1, col + 1); var d = Vertex(row + 1, col);
                var n = Vector3.Normalize(a + b + c + d);
                faces[row * slices + col] = new(a, b, c, d, n, .78f + .21f * Vector3.Dot(n, light));
            }
        return faces;
    }

    private void Ellipsoid(ImDrawListPtr draw, Vector3 center, Vector3 radii, uint color)
    {
        var view = towardViewer / radii;
        foreach (var f in Sphere)
        {
            if (Vector3.Dot(f.Normal, view) <= 0) continue;
            var rgb = 0xff000000u | (uint)((color & 255) * f.Light) |
                (uint)(((color >> 8) & 255) * f.Light) << 8 | (uint)(((color >> 16) & 255) * f.Light) << 16;
            draw.AddQuadFilled(Project(center + radii * f.A), Project(center + radii * f.B),
                Project(center + radii * f.C), Project(center + radii * f.D), rgb);
        }
    }
}
