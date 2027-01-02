using System.Numerics;
using PovPlus;
using PovPlus.Windows;

// Only the data consumed by the simulation. Keep serialization, services and the
// game window out of the offline tests, and use the actual production profiles.
namespace PovPlus
{
    internal sealed class Configuration
    {
        internal readonly MountProfiles Mounts = new();
        internal readonly ShoulderProfile WalkingShoulder = new();
        internal readonly ShoulderCombatSettings CombatShoulder = new();
        internal bool ThirdPersonFramingEnabled;
        internal float ThirdPersonLeadPercent = ThirdPersonFraming.DefaultPercent;
        internal float ThirdPersonReturnSeconds = ThirdPersonFraming.DefaultReturn;
    }
}

// Record final geometry so clipping can be checked without a native draw list.
namespace Dalamud.Bindings.ImGui
{
    internal sealed class ImDrawListPtr
    {
        internal readonly List<Vector2> Points = new();
        internal void AddLine(Vector2 a, Vector2 b, uint color, float width) => Points.AddRange([a, b]);
        internal void AddTriangleFilled(Vector2 a, Vector2 b, Vector2 c, uint color) => Points.AddRange([a, b, c]);
    }
}

internal static partial class Program
{
    private static void TestPreview()
    {
        var cfg = new Configuration();
        var simulation = new PreviewSimulation();
        PreviewFrame View(string scene, float t = 0, float pitch = 0, float fov = .8f) =>
            simulation.At(cfg, scene, t, fov, 16f / 9, pitch);
        static float Distance(PreviewFrame f) => Vector3.Distance(f.Eye, f.Target);
        static bool Close(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < .0001f;

        var walk = cfg.WalkingShoulder;
        walk.Side = -.4f;
        walk.Height = .2f;
        walk.Distance = 3;
        var still = View("walk");
        Check(Close(still.Target, new(-.4f, 1.75f, 0)) && Close(still.Eye, new(-.4f, 1.75f, 3)),
            "Walking preview uses metre offsets from the anchor");
        Check(still == View("walk", 7), "Static framing does not drift");
        var mount = cfg.Mounts.Current;
        mount.MountedShoulder.Side = 2.4f;
        mount.MountedShoulder.Height = -1.3f;
        mount.MountedShoulder.MaxDistance = 14;
        mount.MountedShoulder.Distance = 11;
        var ride = View("mounted", pitch: .35f);
        Check(Close(ride.Target, new(2.4f, .82f, 0)), "Mounted preview anchor");
        Check(Close(ride.Eye - ride.Target, 11 * new Vector3(0, -MathF.Sin(.35f), MathF.Cos(.35f))),
            "Positive pitch raises sight without changing boom length");
        cfg.Mounts.Select(true, 51);
        cfg.Mounts.Current.MountedShoulder.Distance = 6;
        Check(Near(Distance(View("mounted", pitch: .35f)), 6), "Dedicated mount edit invalidates the clip");
        cfg.Mounts.Select(true, 52);
        Check(ride == View("mounted", pitch: .35f), "Untouched mount inherits shared optics");
        cfg.Mounts.Select(true, 51);
        Check(Near(Distance(View("mounted")), 6), "Returning mount retains its own distance");
        cfg.Mounts.Select(false, 0);

        walk.SpeedZoomEnabled = true;
        walk.SpeedZoomDistance = 1;
        walk.SpeedZoomEnterSeconds = .35f;
        Check(MathF.Abs(Distance(View("motion", 3)) - 4) < .005f, "Sprint adds physical distance");
        walk.SpeedZoomEnabled = false;
        Check(Near(Distance(View("motion", 3)), 3), "Editing speed zoom invalidates past samples");
        var lagged = View("motion", 1.45f);
        walk.Lag = 0;
        Check(lagged.Target.Z > View("motion", 1.45f).Target.Z + .15f, "Movement lag trails forward motion");
        var normal = View("third", 2.4f);
        cfg.ThirdPersonFramingEnabled = true;
        var panned = View("third", 2.4f);
        Check(Vector3.Distance(panned.Target, normal.Target) > .02f && Near(Distance(panned), Distance(normal)),
            "Third-person turn pans without zooming");
        cfg.CombatShoulder.Enabled = true;
        cfg.CombatShoulder.Distance = 1.2f;
        Check(Near(Distance(View("combat", .9f)), 3) && Near(Distance(View("combat", 4)), 4.2f)
            && Near(Distance(View("combat", 8)), 3), "Combat entry and departure");
        cfg.CombatShoulder.Distance = -.5f;
        Check(Near(Distance(View("combat", 4)), 2.5f), "In-place combat edit is reflected immediately");

        mount.ShoulderGlideFovEnabled = true;
        mount.ShoulderGlideFovDegrees = 30;
        mount.ShoulderGlideEnterDelay = .5f;
        mount.ShoulderGlideExitDelay = .25f;
        mount.ShoulderGlideEnterSeconds = mount.ShoulderGlideExitSeconds = 1;
        mount.ShoulderGlideBlurPercent = 60;
        Check(Near(View("glide", 1.4f).Fov, .8f), "Glide respects entry delay");
        Check(Near(View("glide", 2).Fov, .8f + MathF.PI / 12), "Glide entry midpoint in radians");
        Check(Near(View("glide", 6.1f).Fov, .8f + MathF.PI / 6), "Glide respects exit delay");
        Check(Near(View("glide", 6.75f).Fov, .8f + MathF.PI / 12), "Glide exit midpoint");
        Check(Near(View("glide", 8).Fov, .8f), "Glide lens restored");
        mount.ShoulderGlideFovEnabled = false;
        Check(Near(View("glide", 4).Fov, .8f) && Near(View("glide", 4).Blur, .6f),
            "Edge effect remains independent of glide lens");
        Check(View("glide", 2.9f).BlurFlow.X > .05f && View("glide", 5.8f).BlurFlow.X < -.05f
            && View("glide", 3.9f).BlurFlow.Y < -.1f, "Preview streaks follow the turn and climb");
        Check(View("glide", 8).Blur == 0 && View("glide", 8).BlurFlow == Vector3.UnitZ,
            "The preview releases the glide direction after the fade");

        mount.ShoulderFlightFramingEnabled = true;
        var sample = View("film", 3.137f);
        View("film", 10);
        View("film", .2f);
        Check(sample == View("film", 3.137f), "Reverse scrubbing preserves interpolated frames");
        Check(View("film", 2.25f) == View("film", 14.25f), "Twelve-second playback loop");
        mount.ShoulderFlightLevelPercent = 50;
        Check(Vector3.Distance(sample.Target, View("film", 3.137f).Target) > .08f, "Flight composition cache invalidation");
        mount.ShoulderFlightLevelPercent = ShoulderFlightFraming.DefaultLevel;
        Check(sample == View("film", 3.137f), "Replay resets temporal filters");

        var min = new Vector2(83, 27);
        var size = new Vector2(800, 450);
        var center = min + size / 2;
        foreach (float fov in new[] { .75f, MathF.PI / 2 })
        {
            var frame = View("walk", fov: fov);
            var camera = new PreviewCamera(frame, min, size, .15f);
            float focal = size.Y / (2 * MathF.Tan(fov / 2));
            Check(Near(camera.Focal, focal), "Vertical FOV determines pixel focal length");
            Check(Vector2.Distance(camera.Project(frame.Target), center) < .001f, "Optical axis passes through viewport center");
            Check(MathF.Abs(camera.Project(frame.Target + Vector3.UnitX).X - center.X - focal / 3) < .001f,
                "One metre at depth three projects to one third of the focal length");
            Check(!camera.Visible(frame.Eye + Vector3.UnitZ) && !camera.Visible(frame.Eye - .14f * Vector3.UnitZ)
                && camera.Visible(frame.Eye - .16f * Vector3.UnitZ), "Near-plane and behind-eye culling");
            foreach (var axis in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY })
            {
                float extent = (axis.X != 0 ? size.X : size.Y) / 2;
                var edge = axis * (extent * 3 / focal);
                Check(camera.Visible(frame.Target + edge) && !camera.Visible(frame.Target + 1.02f * edge),
                    "Frustum includes the edge but rejects points outside");
                var pixel = camera.Project(frame.Target + edge);
                Check(MathF.Abs(Vector2.Distance(pixel, center) - extent) < .002f, "Projection maps the side plane to the edge");
            }
            var draw = new Dalamud.Bindings.ImGui.ImDrawListPtr();
            camera.Line(draw, frame.Target - 30 * Vector3.UnitX, frame.Target + 30 * Vector3.UnitX, 0xffffffff);
            Check(draw.Points.Count == 2 && MathF.Abs(draw.Points[0].X - min.X) < .002f
                && MathF.Abs(draw.Points[1].X - min.X - size.X) < .002f, "Line clips against both viewport edges");
            draw.Points.Clear();
            camera.Triangle(draw, frame.Eye + Vector3.UnitZ, frame.Target - Vector3.UnitX, frame.Target + Vector3.UnitY, 0xffffffff);
            Check(draw.Points.Count >= 3 && draw.Points.All(p => MathF.Abs(p.X - center.X) <= 400.01f
                && MathF.Abs(p.Y - center.Y) <= 225.01f), "Triangle crossing the eye clips before division");
        }
        var tilted = simulation.At(cfg, "mounted", 0, .78f, 21f / 9, -.42f);
        var wide = new PreviewCamera(tilted, min, new(1050, 450), .15f);
        var corner = min + new Vector2(84, 410);
        Check(Vector2.Distance(wide.Project(tilted.Eye + 3 * wide.Ray(corner)), corner) < .003f,
            "Pitched ultrawide projection inverts the drag ray");
    }
}
