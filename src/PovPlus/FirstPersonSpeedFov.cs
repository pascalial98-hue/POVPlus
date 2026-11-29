using System;
using System.Numerics;

namespace PovPlus;

internal sealed class FirstPersonSpeedFov
{
    internal const float MaxDegrees = 30f;
    private const float RadiansPerDegree = MathF.PI / 180f;
    private const float MaxFov = 170f * RadiansPerDegree;
    private readonly CameraTravelSpeed travel = new();
    private CameraValueOverride lens;
    private float degrees;

    internal static float Sanitize(float value) => float.IsFinite(value) ? Math.Clamp(value, 0, MaxDegrees) : 0;

    // Sprint variants, Peloton variants, and Jog from the client Status sheet.
    internal static bool IsFootSpeedBoost(uint status) => status is 50 or 481 or 1199 or 1342 or 1548 or 1938 or 1985 or 4209 or 4520;

    internal void Update(Vector3 position, float dt, bool riding, bool boosted, float limit)
    {
        if (!travel.Sample(position, dt, riding)) { degrees = 0; return; }
        var pace = CameraTravelSpeed.NormalPace(riding);
        var fraction = riding || boosted ? CameraTravelSpeed.SmoothRamp(travel.Speed, pace + 0.15f, riding ? 18f : 7.5f) : 0;
        var target = Sanitize(limit) * fraction;
        var response = target > degrees ? 0.13f : 0.23f;
        degrees = float.Lerp(degrees, target, 1 - MathF.Exp(-dt / response));
        if (target == 0 && degrees < 0.01f) degrees = 0;
    }

    internal void Apply(ref float extra, float baseFov)
    {
        // The game adds this field to the base lens before its native FOV interpolation.
        var original = lens.Underlying(extra);
        var normal = baseFov + original;
        if (degrees > 0 && normal > 0 && normal < MaxFov)
            lens.Apply(ref extra, original + Math.Min(degrees * RadiansPerDegree, MaxFov - normal));
        else
            lens.Restore(ref extra);
    }

    internal void Restore(ref float extra)
    {
        lens.Restore(ref extra);
        Reset();
    }

    internal void Reset()
    {
        travel.Reset();
        degrees = 0;
    }
}
