using System;
using System.Numerics;

namespace PovPlus;

// The two external views share one orbit. Blend only the displacements
// upstream of collision, never the eye, orbit length or player input.
internal struct HybridFramingBlend
{
    private struct Channel
    {
        private Vector3 value, rate, start, startRate;

        internal void Begin(float duration)
        {
            start = value;
            startRate = rate * duration;
        }

        internal void Sample(ref Vector3 target, Quaternion turn, float mix, float slope, float carry, float carrySlope)
        {
            var origin = Vector3.Transform(start, turn);
            var tangent = Vector3.Transform(startRate, turn);
            rate = (target - origin) * slope + tangent * carrySlope;
            target = value = Vector3.Lerp(origin, target, mix) + tangent * carry;
        }

        internal void Set(Vector3 target)
        {
            value = target;
            rate = default;
        }
    }

    private Channel anchor, pan;
    private nint actor;
    private Vector3 root;
    private uint frame;
    private bool shoulder;
    private double? startedAt;
    private float previousYaw, startYaw, seconds, weight;

    internal readonly bool Active => seconds > 0;
    internal readonly float Weight => Active ? weight : 1;

    internal void Start(uint tick, nint player, Vector3 position, bool toShoulder, float duration)
    {
        // A plain third-person camera need not have requested an offset at all.
        if (actor != player || shoulder == toShoulder || unchecked(tick - frame) > 1 ||
            Vector3.DistanceSquared(position, root) > 64)
            this = default;
        var previousDuration = seconds;
        seconds = ShoulderPerspectiveBlend.SanitizeDuration(duration);
        actor = player;
        root = position;
        frame = tick;
        shoulder = toShoulder;
        startYaw = previousYaw;
        // A duration change during a reversal must not magnify a short,
        // fast transition's remaining momentum into a long overshoot.
        var carryTime = Math.Min(previousDuration, seconds);
        anchor.Begin(carryTime);
        pan.Begin(carryTime);
        startedAt = null;
        weight = 0;
    }

    internal void Apply(uint tick, double now, nint player, Vector3 position, bool inShoulder, float yaw,
        ref Vector3 seat, ref Vector3 shift)
    {
        if (!float.IsFinite(yaw) || !float.IsFinite(position.LengthSquared()) ||
            !float.IsFinite(seat.LengthSquared()) || !float.IsFinite(shift.LengthSquared()))
        {
            this = default;
            return;
        }
        // A skipped render callback must not cut a live transition short.
        if (actor != player || shoulder != inShoulder || Vector3.DistanceSquared(position, root) > 64)
            this = default;
        actor = player;
        root = position;
        shoulder = inShoulder;
        previousYaw = yaw;
        frame = tick;
        if (Active)
        {
            var elapsed = Math.Max(0, now - (startedAt ??= now));
            if (elapsed < seconds)
            {
                // Quintic ease with flat velocity and acceleration at both ends.
                // Change direction from the visible position AND its current
                // velocity. The short-lived tangent dies out early in the turn.
                var t = (float)(elapsed / seconds);
                var u = 1 - t;
                var u2 = u * u;
                var u5 = u2 * u2 * u;
                var half = Math.Min(t, u);
                var eased = half * half * half * (10 + half * (6 * half - 15));
                weight = t <= .5f ? eased : 1 - eased;
                var slope = 30 * t * t * u2 / seconds;
                var carry = t * u5 * u;
                var carrySlope = u5 * (1 - 7 * t) / seconds;
                // Seat height is relative to the actor. Pan stays in camera
                // space so orbiting halfway through a zoom keeps the same side.
                anchor.Sample(ref seat, Quaternion.Identity, weight, slope, carry, carrySlope);
                pan.Sample(ref shift, Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw - startYaw),
                    weight, slope, carry, carrySlope);
                return;
            }
            seconds = 0;
        }
        anchor.Set(seat);
        pan.Set(shift);
    }
}
