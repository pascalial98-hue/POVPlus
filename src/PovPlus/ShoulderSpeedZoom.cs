using System;
using System.Numerics;

namespace PovPlus;

internal sealed class ShoulderSpeedZoom
{
    internal const float DefaultDistance = 0.6f, MaxDistance = 2f;
    internal const float DefaultEnterSeconds = 0.60f, DefaultExitSeconds = 1.26f, MaxSeconds = 3f;
    private const float DeadZone = 0.5f;
    private readonly CameraTravelSpeed travel = new();
    internal float Offset { get; private set; }
    internal float Rate { get; private set; }

    internal void Reset()
    {
        travel.Reset();
        Offset = 0;
        Rate = 0;
    }

    private static float DistanceFraction(float speed, bool riding)
    {
        var normalPace = CameraTravelSpeed.NormalPace(riding);
        var fullSpeed = riding ? 18f : 10f;
        // The broad ramp gives slow travel a little motion. Most of the distance
        // comes from the overlapping ramp around the normal-to-fast transition.
        var broad = CameraTravelSpeed.SmoothRamp(speed, DeadZone, fullSpeed);
        var boost = CameraTravelSpeed.SmoothRamp(speed, normalPace * 0.97f, normalPace * 1.50f);
        return 0.18f * broad + 0.82f * boost;
    }

    internal void Update(Vector3 position, float dt, bool riding, ShoulderProfile profile)
    {
        if ((!profile.SpeedZoomEnabled && Offset == 0) || !travel.Sample(position, dt, riding))
        {
            Reset();
            return;
        }
        if (dt == 0) return;

        var limit = profile.SpeedZoomEnabled ? ShoulderRig.Bound(profile.SpeedZoomDistance, 0, MaxDistance, DefaultDistance) : 0;
        var target = limit * DistanceFraction(travel.Speed, riding);
        var seconds = target > Offset
            ? ShoulderRig.Bound(profile.SpeedZoomEnterSeconds, 0, MaxSeconds, DefaultEnterSeconds)
            : ShoulderRig.Bound(profile.SpeedZoomExitSeconds, 0, MaxSeconds, DefaultExitSeconds);
        // Use the time to settle about 95% towards a fixed target. The defaults
        // preserve the previous 0.20s and 0.42s time constants.
        var previous = Offset;
        Offset = seconds == 0 ? target : float.Lerp(Offset, target, 1 - MathF.Exp(-3 * dt / seconds));
        if (target == 0 && Offset < 0.0001f) Offset = 0;
        var rate = (Offset - previous) / dt;
        Rate = float.IsFinite(rate) ? rate : 0f;
    }
}
