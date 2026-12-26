using System.Numerics;
using PovPlus;
using SceneCamera = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.Camera;
using RenderCamera = FFXIVClientStructs.FFXIV.Client.Graphics.Render.Camera;

internal static partial class Program
{
    private static unsafe void TestGlideEffects()
    {
        foreach (var fps in new[] { 20, 30, 60, 90, 144 })
        {
            float dt = 1f / fps;
            var effect = new GlideEffects();
            for (int i = 0; i < fps; i++) effect.Update(true, false, 22, dt, 100, 100);
            Check(effect.Blur == 0 && effect.Vibration == Vector2.Zero, "No effects during ordinary fast flight");
            var peak = Vector2.Zero;
            var energy = Vector2.Zero;
            var mean = Vector2.Zero;
            float previous = 0, blur = 0;
            int crosses = 0;
            for (int i = 0; i < fps * 11; i++)
            {
                effect.Update(true, true, 20, dt, GlideEffects.DefaultBlur, GlideEffects.DefaultVibration);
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
                effect.Update(true, false, 20, dt, 35, 35);
                Check(effect.Blur <= blur, "Exiting glide cannot spring back");
                blur = effect.Blur;
            }
            Check(blur == 0 && effect.Vibration == Vector2.Zero, "No residual vibration after glide");
        }

        var fx = new GlideEffects();
        foreach (float speed in new[] { 0, 6, 12, 18 })
        {
            for (int i = 0; i < 120; i++) fx.Update(true, true, speed, 1f / 60, 100, 0);
            Check(Near(fx.Blur, CameraTravelSpeed.SmoothRamp(speed, 3, 18)) && fx.Vibration == Vector2.Zero,
                "Glide strength follows speed without requiring camera shake");
        }
        fx.Update(true, true, 20, 1f / 60, 0, 100);
        Check(fx.Blur == 0 && fx.Vibration.LengthSquared() > 0, "Vibration works without blur");
        fx.Update(false, true, 20, 1f / 60, 100, 100);
        Check(fx.Blur == 0 && fx.Vibration == Vector2.Zero, "Landing clears all glide effects");
        fx.Update(true, true, float.NaN, float.PositiveInfinity, 100, 100);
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
}
