using System;
using System.Numerics;

namespace PovPlus;

// Direction at infinity in the current lens. Screen coordinates span [-1,1],
// with +Y down. Keep W instead of dividing by it: looking sideways gives a
// parallel sweep, and looking back reverses expansion without a pole at 90°.
internal readonly struct GlideBlurFlow
{
    private readonly Vector3 projection;
    private readonly Vector2 metric;
    private readonly float reach;
    internal readonly float Opacity;
    internal readonly int Samples;
    internal const int MaxSamples = 33;
    internal const float ClearRadius = .35f;

    internal static Vector3 Project(Vector3 velocity, Matrix4x4 viewProjection)
    {
        var scale = new Vector3(viewProjection.M14, viewProjection.M24, viewProjection.M34).Length();
        var speed = velocity.Length();
        if (!(scale is > .1f and < 10 && speed > .5f && float.IsFinite(speed))) return Vector3.UnitZ;
        // w = 0 discards camera translation, including shoulder and boom offsets.
        var clip = Vector4.Transform(new Vector4(velocity / speed, 0), viewProjection) / scale;
        var direction = new Vector3(clip.X, -clip.Y, clip.W);
        return direction.LengthSquared() is > .000001f and < 1e6f ? direction : Vector3.UnitZ;
    }

    internal GlideBlurFlow(Vector3 direction, Vector2 size, float amount)
    {
        projection = direction.LengthSquared() is > .000001f and < 1e6f ? direction : Vector3.UnitZ;
        float longest = Math.Max(size.X, size.Y);
        metric = size / longest;
        // Give the upper half of the slider room for long, visible streaks.
        // Soft saturation limits the spacing of samples on ultrawide displays.
        float pixels = .035f * longest * amount * (.6f + .4f * amount);
        pixels /= MathF.Sqrt(1 + pixels * pixels / (92 * 92));
        reach = 2 * pixels / longest;
        Samples = Math.Clamp((int)MathF.Ceiling(pixels / (1 + pixels / 78)), 4, MaxSamples);
        Opacity = .98f * MathF.Sqrt(amount);
    }

    internal static float Inner(float x) => ClearRadius / MathF.Sqrt(MathF.Sqrt(1 + x * x * x * x));

    internal static float Mask(Vector2 p)
    {
        var a = Vector2.Abs(p);
        float radius = Math.Max(a.X, a.Y);
        if (radius <= .001f) return 0;
        float x = Math.Min(a.X, a.Y) / radius;
        // Reach full exposure before the rim. Otherwise multiplying both
        // coverage and stroke length by a falloff hides most of the effect.
        var mask = CameraTravelSpeed.SmoothRamp(radius, Inner(x), .86f);
        // Reduce streaks around HUD text in the corners and at the bottom.
        mask *= 1 - .5f * CameraTravelSpeed.SmoothRamp(x, .48f, 1);
        return mask * (1 - .24f * Math.Max(0, p.Y / radius));
    }

    internal Vector2 Stroke(Vector2 p, float mask)
    {
        var flow = p * projection.Z - new Vector2(projection.X, projection.Y);
        // Compress very long trails without changing the direction or the
        // vanishing point. Use pixel aspect here, including on ultrawide.
        return flow * (reach * 1.25f * MathF.Sqrt(mask / (.5625f + (flow * metric).LengthSquared())));
    }

    // Limit the whole ray, not its components, so the texture cannot wrap
    // or smear a single border texel over the image during lateral flight.
    internal static Vector2 ClipStroke(Vector2 p, Vector2 stroke)
    {
        float fraction = 1;
        if (Math.Abs(p.X - stroke.X) > 1)
            fraction = (p.X + MathF.CopySign(1, stroke.X)) / stroke.X;
        if (Math.Abs(p.Y - stroke.Y) > 1)
            fraction = Math.Min(fraction, (p.Y + MathF.CopySign(1, stroke.Y)) / stroke.Y);
        return stroke * Math.Clamp(fraction, 0, 1);
    }

    // Midpoint quadrature with a tapered tail, drawn far to near. Correct
    // for alpha compositing so the final image has the intended weights.
    internal readonly record struct Layer(float Time, float Weight, float Nearer)
    {
        internal float Alpha(float opacity) => opacity * Weight / (1 - opacity * Nearer);
    }

    internal static Layer Sample(int tap, int count)
    {
        var t = (tap - .5f) / count;
        float sum = .7f * count + .075f / count; // sum of 1 - .9 t² at midpoints
        float n = tap - 1;
        var nearer = n * (1 - .3f * (n * n - .25f) / (count * count));
        // Keep more samples near the sharp end. Uneven spacing also breaks
        // up the repeating outlines caused by evenly spaced long exposures.
        return new(t * (.84f + .16f * t), (1 - .9f * t * t) / sum, nearer / sum);
    }
}
