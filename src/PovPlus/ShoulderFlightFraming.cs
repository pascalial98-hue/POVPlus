using System;
using System.Numerics;

namespace PovPlus;

// Flight direction drives the shot. Input yaw, pitch and the remembered
// wheel distance always remain in the game's original reference frame.
internal sealed class ShoulderFlightFraming
{
    internal const float DefaultHorizontal = 15, DefaultVertical = 14, MaxPercent = 25;
    internal const float DefaultSeconds = 0.7f, MinSeconds = 0.2f, MaxSeconds = 2;
    internal const float DefaultLevel = 65, MinLevel = 50, MaxLevel = 75;
    internal const float DefaultAim = 70, DefaultPullback = 0.35f, MaxPullback = 1;
    internal readonly record struct Settings(float Horizontal, float Vertical, float Seconds,
        float Level = DefaultLevel, float Aim = DefaultAim, float Pullback = DefaultPullback);

    private Vector2 lead, velocity, aim, reach;
    private float entry, weight, pullback, pace;
    internal bool Active => weight > 0;
    internal float DistanceOffset => pullback * weight;
    internal Vector2 Aim => aim * weight;

    internal void Reset()
    {
        lead = velocity = aim = reach = Vector2.Zero;
        entry = weight = pullback = pace = 0;
    }

    // Keep the original spring for ordinary turns. Near full lead, approach
    // critical damping on that axis alone so the shot settles without bouncing.
    // Use the requested direction, not the current position, to let go immediately
    // on a return to center and keep the exact time step for a held target.
    private static void Spring(ref float value, ref float rate, float target, float direction, float seconds, float dt)
    {
        var edge = CameraTravelSpeed.SmoothRamp(MathF.Abs(direction), 0.76f, 1f);
        var damping = float.Lerp(0.66f, 0.95f, edge);
        var frequency = float.Lerp(2.75f, 3.35f, edge) / seconds;
        var step = frequency * dt;
        var damped = MathF.Sqrt(1 - damping * damping);
        var (sin, cos) = MathF.SinCos(damped * step);
        var decay = MathF.Exp(-damping * step);
        var carry = sin / damped;
        var delta = value - target;
        value = target + decay * ((cos + damping * carry) * delta + carry / frequency * rate);
        rate = decay * ((cos - damping * carry) * rate - carry * frequency * delta);
    }

    private static void Follow(ref Vector2 point, ref Vector2 rate, Vector2 direction, Settings settings, float seconds, float dt)
    {
        var target = Composition(direction, settings);
        Spring(ref point.X, ref rate.X, target.X, direction.X, seconds, dt);
        Spring(ref point.Y, ref rate.Y, target.Y, direction.Y, seconds, dt);
    }

    // Positive Y gives the rider more room above. Reserve room for the mount
    // below, but let a dive cross the reticle even from a low cruise position.
    internal static Vector2 Composition(Vector2 direction, Settings settings)
    {
        var x = ShoulderRig.Bound(settings.Horizontal, 0, MaxPercent, DefaultHorizontal) / 100;
        var y = ShoulderRig.Bound(settings.Vertical, 0, MaxPercent, DefaultVertical) / 100;
        var level = ShoulderRig.Bound(settings.Level, MinLevel, MaxLevel, DefaultLevel) / 100 - 0.5f;
        var range = direction.Y >= 0 ? Math.Min(0.28f - level, y) : y + level * Math.Min(1, y / 0.14f);
        return new(direction.X * x, level + direction.Y * range);
    }

    internal static Vector2 Preview(Vector2 from, Vector2 to, Settings settings, float elapsed)
    {
        var point = Composition(from, settings);
        var rate = Vector2.Zero;
        Follow(ref point, ref rate, to, settings,
            ShoulderRig.Bound(settings.Seconds, MinSeconds, MaxSeconds, DefaultSeconds), elapsed);
        return point;
    }

    internal void Update(Vector3 travel, Vector3 turn, float yaw, float dt, bool enabled, bool freeLook,
        Settings settings)
    {
        if (!float.IsFinite(dt) || dt < 0 || dt > 0.25f || !float.IsFinite(yaw) ||
            !float.IsFinite(travel.LengthSquared()) || !float.IsFinite(turn.LengthSquared()))
        {
            Reset();
            return;
        }
        if (dt == 0) return;
        var speed = travel.Length();
        if (enabled && freeLook)
        {
            // Hold the composition, but do not replay old momentum on release.
            velocity = Vector2.Zero;
            pace = speed;
            return;
        }

        // Enter/leave the cinematic rig without springing past the saved shoulder.
        var seconds = ShoulderRig.Bound(settings.Seconds, MinSeconds, MaxSeconds, DefaultSeconds);
        var strength = enabled ? CameraTravelSpeed.SmoothRamp(speed, 0.75f, 4) : 0;
        var starting = !Active;
        var step = 4.744f * dt / seconds;
        var decay = MathF.Exp(-step);
        weight = strength + (weight - strength + step * (entry - strength)) * decay;
        entry = strength + (entry - strength) * decay;
        if (strength == 0)
        {
            velocity = Vector2.Zero;
            pace = 0;
            if (weight < 0.0001f && entry < 0.0001f) Reset();
            return;
        }

        var right = new Vector3(MathF.Cos(yaw), 0, -MathF.Sin(yaw));
        var lateral = Vector3.Dot(travel, right) / speed;
        lateral *= CameraTravelSpeed.SmoothRamp(MathF.Abs(lateral), 0.015f, 0.05f);
        // Turn is the measured normal acceleration. Divide by speed to respond
        // to curvature even when the native camera follows the heading exactly.
        var bend = Math.Clamp(Vector3.Dot(turn, right) / Math.Max(6, speed), -1, 1);
        var sideways = Math.Clamp(lateral + 0.88f * bend, -1, 1);
        var climb = Math.Clamp(travel.Y / speed * 1.4f, -1, 1);
        var direction = new Vector2(sideways, climb);
        reach = Composition(Vector2.One, settings);
        if (starting) lead = Composition(direction, settings);
        else Follow(ref lead, ref velocity, direction, settings, seconds, dt);

        // Aim reacts before the heavier framing. Neither raw mouse movement nor
        // changing the wheel distance can trigger a turn or an acceleration kick.
        var alpha = 1 - MathF.Exp(-dt / (0.08f + 0.10f * seconds));
        var anticipate = ShoulderRig.Bound(settings.Aim, 0, 100, DefaultAim) / 100;
        var desiredAim = new Vector2(0.18f * bend, 0.095f * climb) * anticipate;
        aim = Vector2.Lerp(aim, desiredAim, alpha);
        var acceleration = CameraTravelSpeed.SmoothRamp(speed - pace, 1.5f, 8);
        pace = float.Lerp(pace, speed, 1 - MathF.Exp(-dt / 0.32f));
        var maneuver = Math.Min(1, 0.85f * MathF.Abs(bend) + 0.75f * Math.Max(0, -climb) + acceleration);
        var distance = maneuver * ShoulderRig.Bound(settings.Pullback, 0, MaxPullback, DefaultPullback);
        pullback = float.Lerp(pullback, distance, 1 - MathF.Exp(-dt / (distance > pullback ? 0.2f : 0.45f)));
    }

    // Swing the solved eye around its look-at point on a sphere. The orbit
    // fades near vertical views and when collision has compressed the boom.
    internal bool TryOrbit(Vector3 eye, Vector3 pivot, float blend, out Vector3 orbitEye)
    {
        orbitEye = eye;
        var direction = pivot - eye;
        var radius = direction.Length();
        if (!Active || !float.IsFinite(radius) || radius < 0.25f) return false;
        var forward = direction / radius;
        var right = Vector3.Cross(forward, Vector3.UnitY);
        var horizon = right.Length();
        if (horizon < 0.05f) return false;
        var angle = Aim * (blend * CameraTravelSpeed.SmoothRamp(horizon, 0.05f, 0.35f)
            * CameraTravelSpeed.SmoothRamp(radius, 0.25f, 1.2f));
        if (!float.IsFinite(angle.LengthSquared()) || angle.LengthSquared() < 1e-8f) return false;
        right /= horizon;
        var up = Vector3.Cross(right, forward);
        var rotated = Vector3.Normalize(forward + right * angle.X + up * angle.Y);
        orbitEye = pivot - radius * rotated;
        return true;
    }

    // Pan the entire rendered view, never just the eye. Match projected
    // movement as the glide lens opens, with a cap for extreme wide angles.
    internal static Vector3 Translation(Vector2 sway, Vector3 forward, float baseFov, float renderedFov)
    {
        var distance = forward.Length();
        if (!float.IsFinite(distance) || distance <= 0.25f || !float.IsFinite(sway.LengthSquared())) return default;
        forward /= distance;
        var right = Vector3.Cross(forward, Vector3.UnitY);
        var horizon = right.Length();
        if (horizon <= 0.05f) return default;
        right /= horizon;
        var up = Vector3.Cross(right, forward);
        var gain = 1f;
        if (baseFov > 0.1f && renderedFov > baseFov && renderedFov < MathF.PI)
            gain = Math.Min(2.25f, MathF.Tan(renderedFov * 0.5f) / MathF.Tan(baseFov * 0.5f));
        gain *= CameraTravelSpeed.SmoothRamp(distance, 0.25f, 1.2f)
              * CameraTravelSpeed.SmoothRamp(horizon, 0.05f, 0.35f);
        return (right * sway.X + up * sway.Y) * gain;
    }

    // Integrated smoothstep: gain falls from 1 to 0 across the old hard stop.
    // Both joins preserve velocity and acceleration. Never feed this compression
    // back into the spring or the mount's lag, even on repeated render queries.
    private static float SoftLimit(float value, float limit, float band)
    {
        var magnitude = MathF.Abs(value);
        if (magnitude <= limit - band) return value;
        if (magnitude >= limit + band) return MathF.CopySign(limit, value);
        var t = (limit + band - magnitude) / (2 * band);
        return MathF.CopySign(limit - band * t * t * t * (2 - t), value);
    }

    // A wide glide lens can project a full turn several metres beyond the
    // allowed boom offset. Budget the projection for the entire stroke first,
    // so braking starts while the spring still has room to travel. Both signs
    // share the same gain as the shot passes through the middle.
    private static float ProjectLead(float value, float span, float fullLead, float limit)
    {
        const float knee = 0.08f;
        var reference = Math.Min(fullLead, MaxPercent / 100f);
        var band = knee;
        if (reference > 0)
        {
            var scale = limit / reference;
            span = SoftLimit(span, (1 + knee) * scale, (0.2f + knee) * scale);
            // Cruise height may put the climb endpoint at +28% while a dive
            // can reach -25%. Give that extra climb the same full braking run.
            if (value > 0 && fullLead > reference)
                band = (1 + knee) * fullLead / reference - 1;
        }
        return SoftLimit(value * span, limit, band * limit);
    }

    internal Vector3 Apply(Vector3 ordinary, float yaw, Vector3 forward, float distance, float verticalFov, float aspect,
        Vector3 ridingLag = default)
    {
        if (!Active || !float.IsFinite(yaw)) return ordinary;
        var right = new Vector3(MathF.Cos(yaw), 0, -MathF.Sin(yaw));
        var up = Vector3.Cross(right, forward);
        if (!float.IsFinite(up.LengthSquared()) || up.LengthSquared() < 1e-8f) up = Vector3.UnitY;
        else up = Vector3.Normalize(up.Y < 0 ? -up : up);

        // Replace just the base shoulder framing. Preserve the mounted rig's
        // full lag and turn inertia until the rider approaches a screen edge.
        var height = 2 * ShoulderRig.Bound(distance, ShoulderZoom.SliderMin, ShoulderZoom.MountedMax, 3.5f)
            * MathF.Tan(0.5f * ShoulderRig.Bound(verticalFov, 0.1f, 2.96f, 0.78f));
        var width = height * ShoulderRig.Bound(aspect, 0.5f, 4, 16f / 9);
        // Preserve all configured resting positions (±25% horizontally, -25%
        // to +28% vertically). Ease the remaining travel and the physical caps.
        var leadX = SoftLimit(lead.X, 0.30f, 0.05f);
        var leadY = lead.Y >= 0 ? SoftLimit(lead.Y, 0.30f, 0.02f) : SoftLimit(lead.Y, 0.29f, 0.04f);
        var frameX = ProjectLead(leadX, width, reach.X, 2f);
        var frameY = ProjectLead(leadY, height, reach.Y, 1.5f);
        var x = SoftLimit(frameX + Vector3.Dot(ridingLag, right), 0.38f * width, 0.08f * width);
        var y = SoftLimit(frameY + Vector3.Dot(ridingLag, up), 0.37f * height, 0.07f * height);
        return ordinary + weight * (right * (x - Vector3.Dot(ordinary, right))
            + up * (y - Vector3.Dot(ordinary, up)));
    }
}
