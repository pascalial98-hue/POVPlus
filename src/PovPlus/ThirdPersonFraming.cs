using System;
using System.Numerics;

namespace PovPlus;

// Screen-space lead for the ordinary third-person orbit. Measure the path
// in world space and use logical yaw to distinguish steering from strafing.
internal sealed class ThirdPersonFraming
{
    internal const float DefaultPercent = 5f, MaxPercent = 10f;
    internal const float DefaultReturn = 0.7f, MinReturn = 0.2f, MaxReturn = 1.6f;
    internal const float ReferenceDepthMeters = 6f;
    private const float HalfStrengthBeyondReferenceMeters = 5f;

    // Both third-person effects compensate for zoom in screen space. Keep that
    // near the character, then ease out with a flat tangent and no far cutoff.
    internal static float DistanceWeight(float distance)
    {
        if (!float.IsFinite(distance) || distance <= ReferenceDepthMeters) return 1f;
        var extra = (distance - ReferenceDepthMeters) / HalfStrengthBeyondReferenceMeters;
        return 1f / (1f + extra * extra);
    }

    private nint actor;
    private bool mounted;
    private Vector2 previous, segment, heading, lastRight;
    private float elapsed, lastPeriod, turning, strafing, steering;
    private float inner, lead;

    private void ClearTravel()
    {
        segment = heading = lastRight = default;
        elapsed = lastPeriod = turning = strafing = steering = 0;
    }

    internal void Reset()
    {
        actor = 0;
        ClearTravel();
        inner = lead = 0;
    }

    // Only a persistent change in the same direction should move the frame.
    // A short tap or a reversal starts over without pulling the camera across.
    private static float Sustained(float value, ref float duration, float dt, float start, float full)
    {
        if (value == 0 || duration * value < 0) duration = 0;
        if (value == 0) return 0;
        duration = MathF.CopySign(Math.Min(full, MathF.Abs(duration) + dt), value);
        return value * CameraTravelSpeed.SmoothRamp(MathF.Abs(duration), start, full);
    }

    private void SampleTravel(Vector2 delta, float yaw, float dt)
    {
        // Accumulate short segments before measuring direction. This keeps
        // quantization at high frame rates and repeated positions out of the turn rate.
        segment += delta;
        elapsed += dt;
        if (elapsed < 0.02f) return;
        var distance = segment.Length();
        var speed = distance / elapsed;
        if (speed <= 0.5f)
        {
            if (elapsed >= 0.06f) ClearTravel();
            return;
        }

        var next = segment / distance;
        var right = new Vector2(MathF.Cos(yaw), -MathF.Sin(yaw));
        // Treat a jump of about 20 degrees in one segment as a new heading.
        // Differentiating across it would turn a key tap into two sharp bends.
        var change = next - heading;
        var interval = 0.5f * (lastPeriod + elapsed);
        var rate = lastPeriod > 0 && change.LengthSquared() < 0.12f
            ? Vector2.Dot(change, right) / interval : 0;
        rate *= CameraTravelSpeed.SmoothRamp(MathF.Abs(rate), 0.08f, 0.25f);

        // Even an eased strafe can look like a smooth bend. Reserve strong
        // lead for the part of the path change shared by the orbit. An orbit
        // alone cannot add lead, and a fixed view keeps a small turn cue.
        var path = Math.Clamp(0.42f * rate, -1f, 1f);
        var orbit = Vector2.Dot(heading, lastRight - right) / elapsed;
        var shared = Math.Clamp(0.6f * orbit, Math.Min(path, 0), Math.Max(path, 0));
        var bend = Sustained(float.Lerp(path, shared, 0.92f), ref turning, elapsed, 0.08f, 0.17f);

        var side = Vector2.Dot(next, right);
        side *= CameraTravelSpeed.SmoothRamp(MathF.Abs(side), 0.05f, 0.22f);
        var strafe = Sustained(side, ref strafing, elapsed, 0.10f, 0.25f);
        steering = Math.Clamp(bend + 0.06f * strafe, -1f, 1f) * CameraTravelSpeed.SmoothRamp(speed, 0.5f, 4f);

        heading = next;
        lastRight = right;
        lastPeriod = elapsed;
        segment = default;
        elapsed = 0;
    }

    internal void Update(nint player, Vector3 position, bool riding, float yaw, float dt,
        bool freeLook, float percent, float returnSeconds)
    {
        if (player == 0 || !float.IsFinite(position.LengthSquared()) || !float.IsFinite(yaw) ||
            !float.IsFinite(dt) || dt < 0 || dt > 0.25f || percent <= 0)
        {
            Reset();
            return;
        }
        if (dt == 0) return;
        var point = new Vector2(position.X, position.Z);
        var delta = point - previous;
        previous = point;
        var limit = Math.Max(3, 40 * dt);
        if (player != actor || mounted != riding || delta.LengthSquared() > limit * limit)
        {
            Reset();
            actor = player;
            mounted = riding;
            return;
        }

        if (freeLook) ClearTravel();
        else SampleTravel(delta, yaw, dt);
        var target = steering * (ShoulderRig.Bound(percent, 0, MaxPercent, DefaultPercent) / 100);

        // Exact two-stage response. Follow a new turn promptly, ease back
        // without overshoot, and reach 95% of the return in the selected time.
        var release = ShoulderRig.Bound(returnSeconds, MinReturn, MaxReturn, DefaultReturn);
        var returning = inner * target >= 0 && MathF.Abs(target) < MathF.Abs(inner);
        var step = 4.744f * dt / (returning ? release : 0.32f);
        var decay = MathF.Exp(-step);
        lead = target + (lead - target + step * (inner - target)) * decay;
        inner = target + (inner - target) * decay;
        if (target == 0 && MathF.Abs(lead) + MathF.Abs(inner) < 0.00002f) inner = lead = 0;
    }

    internal Vector3 Offset(nint player, float yaw, float distance, float fov, float aspect)
    {
        if (actor != player || lead == 0 || !float.IsFinite(yaw) || !float.IsFinite(distance) ||
            distance <= 0.3f || !float.IsFinite(fov) || !float.IsFinite(aspect)) return default;
        var width = 2 * distance * MathF.Tan(0.5f * Math.Clamp(fov, 0.1f, 2.8f)) * Math.Clamp(aspect, 0.5f, 4f);
        var pan = Math.Clamp(lead * width, -2f, 2f) * CameraTravelSpeed.SmoothRamp(distance, 0.3f, 1.2f)
                  * DistanceWeight(distance);
        return new Vector3(MathF.Cos(yaw), 0, -MathF.Sin(yaw)) * pan;
    }
}
