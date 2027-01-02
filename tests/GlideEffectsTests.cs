using System.Numerics;
using PovPlus;
using SceneCamera = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.Camera;
using RenderCamera = FFXIVClientStructs.FFXIV.Client.Graphics.Render.Camera;

internal static partial class Program
{
    private static unsafe void TestGlideEffects()
    {
        TestGlideBlurFlow();
        foreach (var fps in new[] { 20, 30, 60, 90, 144 })
        {
            float dt = 1f / fps;
            var effect = new GlideEffects();
            for (int i = 0; i < fps; i++) effect.Update(true, false, Vector3.UnitX * 22, dt, 100, 100);
            Check(effect.Blur == 0 && effect.Vibration == Vector2.Zero, "No effects during ordinary fast flight");
            var peak = Vector2.Zero;
            var energy = Vector2.Zero;
            var mean = Vector2.Zero;
            float previous = 0, blur = 0;
            int crosses = 0;
            for (int i = 0; i < fps * 11; i++)
            {
                effect.Update(true, true, Vector3.UnitX * 20, dt, GlideEffects.DefaultBlur, GlideEffects.DefaultVibration);
                Check(effect.Blur >= blur && effect.Blur <= .35001f, "Glide entry has a bounded, monotone fade");
                blur = effect.Blur;
                if (i < fps) continue;
                var delta = effect.Vibration * 1080;
                if (previous <= 0 && delta.Y > 0) crosses++;
                previous = delta.Y;
                peak = Vector2.Max(peak, Vector2.Abs(delta));
                mean += delta;
                energy += delta * delta;
            }
            var rms = Vector2.SquareRoot(energy / (fps * 10));
            Console.WriteLine($"Glide FX {fps}fps: peak {peak.X:F3}/{peak.Y:F3}px, RMS {rms.X:F3}/{rms.Y:F3}px, {crosses / 10f:F1}Hz at 1080p");
            Check(peak.Y <= 1.21f && peak.X <= .46f && rms.X < .5f * rms.Y && mean.Length() / (fps * 10) < .01f,
                "Subtle, vertical-dominant vibration has no sustained offset");
            Check(crosses is >= 80 and <= 86, "Vibration rate independent of frame count");
            Check(fps < 30 ? peak.Y < .35f : rms.Y > .4f, "Very low frame rates attenuate vibration");
            for (int i = 0; i < fps / 2; i++)
            {
                effect.Update(true, false, Vector3.UnitX * 20, dt, 35, 35);
                Check(effect.Blur <= blur, "Exiting glide cannot spring back");
                blur = effect.Blur;
            }
            Check(blur == 0 && effect.Vibration == Vector2.Zero, "No residual vibration after glide");
        }

        var fx = new GlideEffects();
        foreach (float speed in new[] { 0, 6, 12, 18 })
        {
            for (int i = 0; i < 120; i++) fx.Update(true, true, Vector3.UnitX * speed, 1f / 60, 100, 0);
            Check(Near(fx.Blur, CameraTravelSpeed.SmoothRamp(speed, 3, 18)) && fx.Vibration == Vector2.Zero,
                "Glide strength follows speed without requiring camera shake");
        }
        fx.Update(true, false, Vector3.Zero, 1f / 60, 100, 0);
        Check(fx.Blur > 0 && fx.BlurVelocity == Vector3.UnitX * 18, "Keep travel direction during a motionless glide tail");
        fx.Update(true, true, Vector3.UnitX * 20, 1f / 60, 0, 100);
        Check(fx.Blur == 0 && fx.BlurVelocity == Vector3.Zero && fx.Vibration.LengthSquared() > 0, "Vibration works without blur");
        fx.Update(false, true, Vector3.UnitX * 20, 1f / 60, 100, 100);
        Check(fx.Blur == 0 && fx.Vibration == Vector2.Zero, "Landing clears all glide effects");
        fx.Update(true, true, Vector3.UnitX * float.NaN, float.PositiveInfinity, 100, 100);
        Check(fx.Blur == 0 && fx.Vibration == Vector2.Zero, "Invalid motion cannot poison the next flight");

        foreach (var fov in new[] { .75f, 1.6f, 2.5f })
        foreach (var z in new[] { 1.5f, 4f, 20f })
        {
            var lens = new RenderCamera { FoV = fov };
            var scene = new SceneCamera { RenderCamera = &lens, Flags = 3, Vector_1 = new(0, 1, 0), LookAtVector = new(0, 0, -z) };
            var before = scene;
            var shift = new Vector2(.35f / 1080, 1f / 1080);
            var scope = new BodyViewScope(&scene, default(Vector3), vibration: shift);
            Vector3 look = scene.LookAtVector;
            var pixels = new Vector2(look.X, look.Y) * (1080 / (2 * z * MathF.Tan(fov / 2)));
            Check(Vector2.Distance(pixels, new(.35f, 1)) < .001f && scene.Position.Equals(before.Position),
                "Changing zoom or FOV preserves screen amplitude without moving the eye");
            scope.Restore(&scene);
            Check(scene.LookAtVector.Equals(before.LookAtVector) && scene.Vector_1.Equals(before.Vector_1),
                "Glide vibration never feeds back into steering");
        }
    }

    private static void TestGlideBlurFlow()
    {
        Vector2 size = new(1920, 1080);
        var lens = Matrix4x4.CreatePerspectiveFieldOfView(.9f, size.X / size.Y, .1f, 500);
        Vector3 Project(Vector3 v) => GlideBlurFlow.Project(v, lens);
        var right = Project(Vector3.UnitX);
        var up = Project(Vector3.UnitY);
        Check(Near(right.Z, 0) && right.X > 0 && up.Y < 0 && Near(up.Z, 0),
            "Screen flow uses rightward X and downward Y");
        Check(Project(-Vector3.UnitZ) == Vector3.UnitZ && Project(Vector3.UnitZ) == -Vector3.UnitZ,
            "Free look behind the mount reverses expansion");
        var fly = new Vector3(4, 2, -15);
        var heading = Project(fly);
        Check(Vector3.Distance(GlideBlurFlow.Project(fly, Matrix4x4.CreateTranslation(3, 7, -12) * lens),
            heading) < .00001f, "Boom motion and shoulder placement never displace a direction");
        var roll = GlideBlurFlow.Project(fly, Matrix4x4.CreateRotationZ(MathF.PI / 2) * lens);
        Check(roll.X < 0 && roll.Y < 0 && Near(roll.Z, heading.Z), "Camera roll rotates the blur");
        Check(GlideBlurFlow.Project(fly, Matrix4x4.CreatePerspectiveFieldOfView(1.5f, 16f/9, .1f, 500)).X < heading.X,
            "Glide FOV changes the projection of oblique travel");
        Check(Project(new(float.NaN, 2, 3)) == Vector3.UnitZ && Project(default) == Vector3.UnitZ
            && GlideBlurFlow.Project(fly, default) == Vector3.UnitZ, "Unavailable projections fall back to radial");
        var normal = new GlideBlurFlow(heading, size, .35f);
        Check(normal.Samples >= 8 && GlideBlurFlow.Mask(new(.35f, 0)) == 0
            && GlideBlurFlow.Mask(new(.55f, 0)) > .1f, "Wider mask, clear aim and denser default sampling");
        Check(normal.Stroke(new Vector2(heading.X, heading.Y) / heading.Z, 1).Length() < 1e-6f,
            "No smear at the projected flight path");
        foreach (int width in new[] { 1280, 1920, 2560, 3840, 5120 })
        {
            float priorSpan = 0, priorOpacity = 0;
            var viewport = new Vector2(width, width * 9 / 16f);
            for (int percent = 0; percent <= 100; ++percent)
            {
                var kernel = new GlideBlurFlow(Vector3.UnitZ, viewport, percent / 100f);
                float span = kernel.Stroke(Vector2.UnitX, 1).X * width * .5f;
                Check(span >= priorSpan && kernel.Opacity >= priorOpacity && kernel.Opacity < 1,
                    "Exposure and blur weight grow throughout the slider range");
                if (percent == 0) Check(span == 0 && kernel.Opacity == 0, "No residual blur when disabled");
                priorSpan = span;
                priorOpacity = kernel.Opacity;
            }
            var max = new GlideBlurFlow(Vector3.UnitZ, viewport, 1);
            float visible = 0;
            var band = new Vector2(.7f, 0);
            float mask = GlideBlurFlow.Mask(band);
            float length = max.Stroke(band, mask).X * width * .5f;
            for (int i = 1; i <= max.Samples; ++i)
            {
                var s = GlideBlurFlow.Sample(i, max.Samples);
                visible += s.Weight * s.Time * length * mask * max.Opacity;
            }
            Check(priorSpan > Math.Min(.024f * width, 70) && visible > Math.Min(.005f * width, 14),
                "Full strength leaves a visible weighted trail even 15% inside the screen");
            Console.WriteLine($"Glide blur {width}px: rim {priorSpan:F1}px, weighted offset 15% in {visible:F1}px");
        }
        for (int count = 4; count <= GlideBlurFlow.MaxSamples; count++)
        {
            float weight = 0, remaining = 1, last = 1, lastWeight = 0;
            for (int i = count; i > 0; --i)
            {
                var layer = GlideBlurFlow.Sample(i, count);
                weight += layer.Weight;
                remaining *= 1 - layer.Alpha(.98f);
                Check(layer.Time < last && layer.Time > 0 && layer.Weight > lastWeight &&
                    Near(layer.Nearer + weight, 1), "Ordered, tapered samples with normalized cumulative mass");
                last = layer.Time;
                lastWeight = layer.Weight;
            }
            Check(Near(weight, 1) && Near(remaining, .02f), "Changing sample count preserves opacity");
        }

        foreach (Vector3 q in new[] { Vector3.UnitZ, -Vector3.UnitZ, right, up, heading, -heading, roll })
        foreach (Vector2 viewport in new[] { size, new(5120, 1440), new(1440, 1920) })
        {
            var flow = new GlideBlurFlow(q, viewport, 1);
            Check(flow.Samples <= 33, "Bounded high resolution work");
            for (int y = -10; y <= 10; y++)
            for (int x = -10; x <= 10; x++)
            {
                var p = new Vector2(x,y) * .1f;
                var delta = GlideBlurFlow.ClipStroke(p, flow.Stroke(p, GlideBlurFlow.Mask(p)));
                var axis = p * q.Z - new Vector2(q.X, q.Y);
                var uv = Vector2.Abs(p - delta);
                Check(uv.X <= 1 && uv.Y <= 1 && Vector2.Dot(axis, delta) >= 0
                    && Math.Abs(delta.X * axis.Y - delta.Y * axis.X) < 1e-6f,
                    "A clipped streak stays on the projected flight ray and inside the texture");
            }
        }
    }
}
