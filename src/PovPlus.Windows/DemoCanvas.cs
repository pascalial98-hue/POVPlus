using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace PovPlus.Windows;

// Diagrams share a 224 × 128 drawing space. Only an open tooltip constructs a canvas.
internal readonly partial struct DemoCanvas
{
    private readonly ImDrawListPtr draw;
    private readonly Vector2 origin, size;
    private readonly float scale;
    private const uint Head = SettingsTheme.Lens, Camera = SettingsTheme.Gold, Ghost = SettingsTheme.Ghost;
    private const uint X = FramingScene.AxisX, Y = FramingScene.AxisY, Z = FramingScene.AxisZ;
    private const float Rad = MathF.PI / 180;
    private static readonly Configuration Defaults = new();

    internal DemoCanvas(ImDrawListPtr draw, Vector2 origin, Vector2 size)
    {
        this.draw = draw;
        this.origin = origin;
        this.size = size;
        scale = size.X / 224;
    }

    internal void Draw(DemoGroup group, DemoPart part, double seconds, Configuration c, bool riding, Vector3? draftOffsets = null)
    {
        draw.PushClipRect(origin, origin + size, true);
        draw.AddRectFilled(origin, origin + size, SettingsTheme.Navigation, 5 * scale);
        draw.AddRect(origin, origin + size, SettingsTheme.Edge, 5 * scale);
        var phase = (float)(seconds % 2.6 / 2.6);
        var amplitude = Pulse(phase);
        switch (group)
        {
            case DemoGroup.Offset: Offset(EyeOffsets(c, draftOffsets), part, amplitude); break;
            case DemoGroup.Lean: Lean(c, part, amplitude); break;
            case DemoGroup.Limits: Limits(c, part, phase); break;
            case DemoGroup.Follow: Follow(c, part, phase); break;
            case DemoGroup.BodyPose: BodyPose(c, phase); break;
            case DemoGroup.FlightFraming: FlightFraming(c.Mounts.Current, part, seconds); break;
            case DemoGroup.ThirdPerson: ThirdPerson(c, seconds); break;
            case DemoGroup.Immersive: Immersive(c, part, seconds); break;
            case DemoGroup.Combat: Combat(c, part, seconds); break;
            case DemoGroup.Motion:
            case DemoGroup.Speed: Motion(c, riding, group == DemoGroup.Speed, part, seconds); break;
            case DemoGroup.Flight:
            case DemoGroup.Glide: Flight(c.Mounts.Current, group == DemoGroup.Glide, part, seconds); break;
        }
        draw.PopClipRect();
    }

    internal static float Smooth(float x)
    {
        x = Math.Clamp(x, 0, 1);
        return x * x * (3 - 2 * x);
    }
    internal static float Pulse(float phase) => Smooth(1 - Math.Abs(2 * phase - 1));
    private static uint Ink(uint color, bool selected) => selected ? color : (color & 0xffffffu) | 0x45000000;
    private static bool On(DemoPart focus, DemoPart part) => focus == DemoPart.All || focus == part;
    private Vector2 P(Vector2 p) => origin + p * scale;
    private static Vector2 Dir(float degrees) => new(MathF.Sin(degrees * Rad), -MathF.Cos(degrees * Rad));
    private static Vector2 Rotate(Vector2 p, float angle)
    {
        var (s, c) = MathF.SinCos(angle);
        return new(p.X * c - p.Y * s, p.X * s + p.Y * c);
    }
    private void Line(Vector2 a, Vector2 b, uint color, float width = 1.5f) =>
        draw.AddLine(P(a), P(b), color, width * scale);
    private void Circle(Vector2 center, float r, uint color) =>
        draw.AddCircle(P(center), r * scale, color, 32, 1.5f * scale);
    private void Dot(Vector2 center, float r, uint color) => draw.AddCircleFilled(P(center), r * scale, color, 16);
    private void Text(Vector2 at, string text, uint color) => draw.AddText(P(at), color, text);
    private void Cross(Vector2 p, uint color, float r = 5)
    {
        Line(p - new Vector2(r, 0), p + new Vector2(r, 0), color);
        Line(p - new Vector2(0, r), p + new Vector2(0, r), color);
    }
    private void Poly(ReadOnlySpan<Vector2> points, uint color)
    {
        for (int i = 1; i < points.Length; i++) Line(points[i - 1], points[i], color);
    }
    private void Frame(Vector2 center, float width, float height, float angle, uint color)
    {
        var a = Rotate(new(-width / 2, -height / 2), angle);
        var b = Rotate(new(width / 2, -height / 2), angle);
        Poly([center + a, center + b, center - a, center - b, center + a], color);
    }
    private void Ray(Vector2 center, float degrees, float length, uint color)
    {
        var tip = center + Dir(degrees) * length;
        Line(center, tip, color);
        Dot(tip, 2.5f, color);
    }
    private void Arc(Vector2 center, float radius, float a, float b, uint color)
    {
        var prev = center + Dir(a) * radius;
        for (int i = 1; i <= 20; i++)
        {
            var next = center + Dir(float.Lerp(a, b, i / 20f)) * radius;
            Line(prev, next, color);
            prev = next;
        }
    }
    private void Cone(Vector2 p, float angle, float halfWidth, float length, uint color)
    {
        var left = p + Dir(angle - halfWidth) * length;
        var right = p + Dir(angle + halfWidth) * length;
        Poly([left, p, right], color);
        Line(left, right, color, 1);
    }

    internal static Vector4 EyeOffsets(Configuration config, Vector3? draft) => draft.HasValue
        ? new Vector4(draft.Value, 0)
        : new Vector4(config.SETTINGS_CameraOffsetX, config.SETTINGS_CameraOffsetY, config.SETTINGS_CameraOffsetZ, config.CameraTiltOffset);

    internal static bool OffsetIsZero(Vector4 offsets, DemoPart part) => part switch
    {
        DemoPart.X => offsets.X == 0,
        DemoPart.Y => offsets.Y == 0,
        DemoPart.Z => offsets.Z == 0,
        DemoPart.Roll => offsets.W == 0,
        _ => offsets == Vector4.Zero
    };

    private void Offset(Vector4 offsets, DemoPart focus, float t)
    {
        // Front and profile of the same head; +Z in this diagram points forwards.
        var front = new Vector2(58, 57); var side = new Vector2(171, 57);
        var ink = Ink(Head, focus == DemoPart.All);
        Poly([new(39, 70), new(33, 51), new(35, 33), new(44, 24), new(60, 21), new(77, 25), new(84, 38), new(82, 58), new(74, 76), new(62, 87), new(54, 87), new(39, 70)], ink);
        Poly([new(77, 81), new(77, 93), new(96, 103)], ink);
        Poly([new(43, 79), new(42, 93), new(25, 103)], ink);
        Poly([new(146, 88), new(145, 73), new(136, 59), new(133, 42), new(139, 30), new(152, 22), new(169, 23), new(180, 33), new(182, 46), new(180, 52), new(188, 64), new(181, 66), new(180, 77), new(170, 82), new(160, 82), new(161, 95), new(174, 103)], ink);
        Line(new(44, 51), new(53, 52), ink); Line(new(63, 52), new(72, 51), ink);
        Line(new(172, 51), new(179, 50), ink);
        var dx = On(focus, DemoPart.X) ? offsets.X : 0;
        var dy = On(focus, DemoPart.Y) ? -offsets.Y : 0;
        var dz = On(focus, DemoPart.Z) ? offsets.Z : 0;
        // Magnify millimetre-scale edits but keep both markers inside the portrait.
        static float OffsetPixels(float value) => 23 * MathF.Tanh(8 * value);
        var f = front + t * new Vector2(OffsetPixels(dx), OffsetPixels(dy));
        var s = side + t * new Vector2(OffsetPixels(dz), OffsetPixels(dy));
        float tilt = offsets.W * t;
        if (OffsetIsZero(offsets, focus))
        {
            float sample = t * 2 - 1;
            if (On(focus, DemoPart.X)) f.X += 8 * sample;
            if (On(focus, DemoPart.Y)) { f.Y += 6 * sample; s.Y += 6 * sample; }
            if (On(focus, DemoPart.Z)) s.X += 8 * sample;
            if (On(focus, DemoPart.Roll)) tilt = .17f * sample;
        }
        Cross(front, Ghost); Cross(side, Ghost);
        Line(front - new Vector2(24, 0), front + new Vector2(24, 0), Ink(X, On(focus, DemoPart.X)));
        Line(front - new Vector2(0, 20), front + new Vector2(0, 20), Ink(Y, On(focus, DemoPart.Y)));
        Line(side - new Vector2(22, 0), side + new Vector2(22, 0), Ink(Z, On(focus, DemoPart.Z)));
        Frame(front, 49, 36, 0, Ghost);
        if (On(focus, DemoPart.Roll)) Frame(f, 49, 36, tilt, Camera);
        Cross(f, Ink(Camera, focus != DemoPart.Z)); Cross(s, Ink(Camera, focus != DemoPart.X && focus != DemoPart.Roll));
        Text(new(47, 102), "X / Y", Ink(X, focus != DemoPart.Z)); Text(new(161, 102), "Z / Y", Ink(Z, focus != DemoPart.X));
    }

    private void Lean(Configuration c, DemoPart focus, float t)
    {
        // Look first, then translate and continue rotating together at the boundary.
        float boundary = .51f;
        float look = Smooth(t / boundary);
        float push = Smooth((t - boundary) / (1 - boundary));
        if (focus == DemoPart.Sensitivity) push = MathF.Pow(push, Math.Clamp(.35f / c.FirstPersonLeanSensitivity, .35f, 3.5f));
        bool side = focus is DemoPart.All or DemoPart.X or DemoPart.SideAngle or DemoPart.Sensitivity;
        bool forward = focus is DemoPart.All or DemoPart.Z or DemoPart.ForwardAngle or DemoPart.Sensitivity;
        var top = new Vector2(48, 76); var profile = new Vector2(153, 54);
        var sidePos = top + new Vector2(c.FirstPersonLeanSide * 100 * push, 0);
        var frontPos = profile + new Vector2(c.FirstPersonLeanForward * 100 * push, 0);
        Circle(top + new Vector2(Defaults.FirstPersonLeanSide * 100, 0), 8, Ghost);
        Circle(profile + new Vector2(Defaults.FirstPersonLeanForward * 100, 0), 8, Ghost);
        Arc(top, 35, 0, c.FirstPersonYawDegrees, Ink(X, side)); Ray(top, c.FirstPersonYawDegrees, 35, Ghost);
        Arc(profile, 34, 90, 90 + c.FirstPersonLookDownDegrees, Ink(Z, forward)); Ray(profile, 90 + c.FirstPersonLookDownDegrees, 34, Ghost);
        Line(top, sidePos, Ink(X, On(focus, DemoPart.X)), 3);
        Line(profile, frontPos, Ink(Z, On(focus, DemoPart.Z)), 3);
        Circle(sidePos, 8, Ink(Head, side)); Circle(frontPos, 8, Ink(Head, forward));
        Ray(sidePos, c.FirstPersonYawDegrees * look + c.FirstPersonLeanExtraSideDegrees * push, 42, Ink(Camera, side && focus != DemoPart.X));
        Ray(frontPos, 90 + c.FirstPersonLookDownDegrees * look + c.FirstPersonLeanExtraDownDegrees * push, 36, Ink(Camera, forward && focus != DemoPart.Z));
        Text(new(35, 102), "X", Ink(X, side)); Text(new(159, 102), "Z", Ink(Z, forward));
    }

    private void Limits(Configuration c, DemoPart focus, float phase)
    {
        var top = new Vector2(54, 76); var side = new Vector2(160, 64);
        bool soft = c.FirstPersonSoftLimits;
        bool horizontal = focus is DemoPart.All or DemoPart.X or DemoPart.Zone;
        bool vertical = focus != DemoPart.X;
        float sweep = phase < .5f ? 4 * phase - 1 : 3 - 4 * phase;
        // Round each turn and spend extra time traversing the configured soft zone.
        float Angle(float limit)
        {
            var u = Smooth(Math.Abs(sweep));
            if (limit <= 0) return 0;
            float zone = soft ? Math.Min(c.FirstPersonSoftZoneDegrees, limit) : 0;
            float edge = 1 - zone / limit;
            if (zone > 0) u = u < edge / (1 + zone / limit) ? u * (1 + zone / limit) : edge + (u - edge / (1 + zone / limit)) * (1 + zone / limit) / 2;
            return MathF.CopySign(limit * u, sweep);
        }
        Arc(top, 34, -80, 80, Ghost); Arc(side, 34, 90 - 60, 90 + 75, Ghost);
        Arc(top, 40, -c.FirstPersonYawDegrees, c.FirstPersonYawDegrees, Ink(X, horizontal));
        Arc(side, 40, 90 - c.FirstPersonLookUpDegrees, 90 + c.FirstPersonLookDownDegrees, Ink(Y, vertical));
        if (soft)
        {
            float zone = c.FirstPersonSoftZoneDegrees;
            Arc(top, 37, c.FirstPersonYawDegrees - Math.Min(zone, c.FirstPersonYawDegrees), c.FirstPersonYawDegrees, Ink(Camera, horizontal));
            Arc(top, 37, -c.FirstPersonYawDegrees, -c.FirstPersonYawDegrees + Math.Min(zone, c.FirstPersonYawDegrees), Ink(Camera, horizontal));
            Arc(side, 37, 90 - c.FirstPersonLookUpDegrees, 90 - c.FirstPersonLookUpDegrees + Math.Min(zone, c.FirstPersonLookUpDegrees), Ink(Camera, vertical && focus != DemoPart.Down));
            Arc(side, 37, 90 + c.FirstPersonLookDownDegrees - Math.Min(zone, c.FirstPersonLookDownDegrees), 90 + c.FirstPersonLookDownDegrees, Ink(Camera, vertical && focus != DemoPart.Up));
        }
        float pitch = focus == DemoPart.Up ? -Math.Abs(Angle(c.FirstPersonLookUpDegrees)) : focus == DemoPart.Down ? Math.Abs(Angle(c.FirstPersonLookDownDegrees)) :
            Angle(sweep < 0 ? c.FirstPersonLookUpDegrees : c.FirstPersonLookDownDegrees);
        Circle(top, 6, Ink(Head, horizontal)); Circle(side, 6, Ink(Head, vertical));
        Ray(top, Angle(c.FirstPersonYawDegrees), 38, Ink(Camera, horizontal));
        Ray(side, 90 + pitch, 38, Ink(Camera, vertical));
        Text(new(46, 102), "X", Ink(X, horizontal)); Text(new(155, 102), "Y", Ink(Y, vertical));
    }

    // The left pose bows in place. The right pose represents steady running,
    // where sustained forward pitch is reduced and a little gait motion remains.
    private void BodyPose(Configuration c, float phase)
    {
        float bow = 90 * (Smooth(phase / .37f) - Smooth((phase - .56f) / .38f));
        float stride = MathF.Sin(2 * MathF.Tau * phase);
        Line(new(111, 10), new(111, 117), SettingsTheme.Edge, 1);
        PoseHeading(8, "原地弯腰");
        PoseHeading(121, "跑动前倾");
        BodyProfile(new(27, 79), bow, bow, 0, c);
        BodyProfile(new(142, 79 - 2 * stride * stride), 22 + 3 * stride, 2 + 1.5f * stride, stride, c);
    }

    private void PoseHeading(float x, string key) =>
        draw.AddText(ImGui.GetFont(), 13 * scale, P(new(x, 6)), SettingsTheme.Paper, SettingsUi.Text(key));

    private void BodyProfile(Vector2 hip, float bend, float cameraPitch, float stride, Configuration c)
    {
        var up = Dir(bend);
        var forward = Dir(90 + bend);
        var shoulder = hip + 26 * up;
        var head = shoulder + 10 * up;
        var eye = head + 5 * forward + 1.5f * up;
        // A dotted line projects the uncorrected body direction beyond the eye.
        for (int d = 9; d < 40; d += 6) Line(eye + d * forward, eye + (d + 3) * forward, Head, 1);
        float facing = 90 + cameraPitch;
        if (c.FirstPersonLimitLook)
        {
            float top = facing - c.FirstPersonLookUpDegrees;
            float bottom = facing + c.FirstPersonLookDownDegrees;
            Arc(eye, 20, top, bottom, SettingsTheme.Muted);
            Line(eye + 16 * Dir(top), eye + 22 * Dir(top), SettingsTheme.Muted);
            Line(eye + 16 * Dir(bottom), eye + 22 * Dir(bottom), SettingsTheme.Muted);
        }
        var backKnee = hip + new Vector2(-4 - 8 * stride, 16);
        var frontKnee = hip + new Vector2(3 + 8 * stride, 16);
        Poly([hip, backKnee, hip + new Vector2(-5 - 11 * stride, 33 - 5 * Math.Max(0, stride))], SettingsTheme.Muted);
        Poly([hip, frontKnee, hip + new Vector2(2 + 12 * stride, 33 - 5 * Math.Max(0, -stride))], Head);
        Line(hip, shoulder, Head, 2.8f);
        var elbow = shoulder + new Vector2(-4 - 5 * stride, 12);
        Poly([shoulder, elbow, elbow + new Vector2(7, 7)], Head);
        Circle(head, 6, Head);
        Line(head + forward * 5, head + forward * 8 - up * 2, Head);
        Dot(eye, 2, Camera);
        var end = eye + 27 * Dir(facing);
        Line(eye, end, Camera, 2);
        Poly([end - 5 * Dir(facing - 28), end, end - 5 * Dir(facing + 28)], Camera);
    }

    private void Follow(Configuration c, DemoPart focus, float phase)
    {
        for (int i = 0; i < 3; i++)
        {
            var axis = i == 0 ? DemoPart.X : i == 1 ? DemoPart.Y : DemoPart.Roll;
            var center = new Vector2(39 + i * 73, 67);
            var weight = (i == 0 ? c.HeadYawWeight : i == 1 ? c.HeadPitchWeight : c.HeadRollWeight) / 100;
            var smooth = (i == 0 ? c.Settings_YawSmoothing : i == 1 ? c.Settings_PitchSmoothing : c.Settings_RollSmoothing) / 100;
            bool active = On(focus, axis);
            float wave = phase * MathF.Tau;
            float reference = 39 * MathF.Sin(wave);
            float camera = weight * 39 * MathF.Sin(wave - .95f * smooth);
            var color = Ink(FramingScene.AxisColor(i), active);
            if (i == 2)
            {
                Frame(center, 38, 25, 39 * MathF.Sin(wave - .95f * .60f) * Rad, Ghost);
                Frame(center, 29, 19, camera * Rad, Ink(Camera, active));
            }
            else
            {
                float facing = i == 1 ? 90 : 0;
                Cone(center, facing + 39 * MathF.Sin(wave - .95f * .60f), 18, 29, Ghost);
                Cone(center, facing + camera, 18, 25, Ink(Camera, active));
            }
            Circle(center, 8, Ink(Head, active)); Ray(center, (i == 1 ? 90 : 0) + reference, 16, Ink(Head, active));
            Text(center + new Vector2(-5, 30), i == 0 ? "X" : i == 1 ? "Y" : "Z", color);
        }
    }
}
