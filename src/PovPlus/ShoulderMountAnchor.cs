using System;
using System.Numerics;

namespace PovPlus;

internal sealed class ShoulderMountAnchor
{
    private const float StabilityTime = .45f;
    private Vector3? seat;
    private AxisFilter vertical, lateral;
    private Vector3 riderRight;
    private float weight, missingSeconds;
    private uint? previousFrame;
    private nint mount;

    internal void Reset()
    {
        seat = null;
        vertical = lateral = default;
        riderRight = default;
        previousFrame = null;
        weight = missingSeconds = 0;
        mount = 0;
    }

    private struct AxisFilter
    {
        private float first, second;
        private bool ready;

        internal float Correction { get; private set; }

        internal void Update(float value, float strength, float alpha, float seatAlpha)
        {
            if (!ready)
            {
                first = second = value;
                ready = true;
            }
            first += (value - first) * alpha;
            second += (first - second) * alpha;
            // Blend each of the two low-pass stages. Direct motion has
            // weight (1 - mix)^2, matching the slider's requested reduction.
            var mix = 1 - MathF.Sqrt(1 - strength);
            var filtered = float.Lerp(float.Lerp(value, first, mix), float.Lerp(first, second, mix), mix);
            // Match the legacy seat response, but smooth the *amount* of
            // correction, never its world direction from the preceding frame.
            Correction += (filtered - value - Correction) * seatAlpha;
        }
    }

    internal Vector3 Resolve(uint frame, float dt, nint mountIdentity, bool riding, Vector3 root,
        Vector3? head, Vector3 native, float stabilityPercent = 0, float lateralStabilityPercent = 0, float riderYaw = 0)
    {
        if (!float.IsFinite(root.LengthSquared()) || !float.IsFinite(native.LengthSquared())) { Reset(); return native; }
        if (riding && mountIdentity != 0 && mount != mountIdentity) { Reset(); mount = mountIdentity; }
        // Multiple target queries in one camera frame must not advance smoothing twice.
        dt = previousFrame == frame ? 0 : ShoulderRig.Bound(dt, 0, 0.25f, 0);
        previousFrame = frame;
        if (riding && head is Vector3 point && Vector3.DistanceSquared(point, root) <= 32 * 32 && point.Y >= root.Y - 8)
        {
            // Filter the riding pose relative to the actor. Climbing or dropping
            // moves the pivot by the full change in altitude in this same frame.
            var shoulder = point - root - new Vector3(0, 0.12f, 0);
            var height = ShoulderRig.Bound(stabilityPercent, 0, 100, 0) * .01f;
            var side = ShoulderRig.Bound(lateralStabilityPercent, 0, 100, 0) * .01f;
            var alpha = height > 0 || side > 0 ? 1 - MathF.Exp(-dt / StabilityTime) : 0;
            var seatAlpha = 1 - MathF.Exp(-dt / .09f);
            if (height > 0) vertical.Update(shoulder.Y, height, alpha, seatAlpha);
            else vertical = default;

            // Project before the original world-space seat smoothing. Otherwise
            // turning a long mount would look like lateral rider sway.
            if (side > 0 && float.IsFinite(riderYaw))
            {
                var (sin, cos) = MathF.SinCos(riderYaw);
                if (dt > 0 || !seat.HasValue) riderRight = new Vector3(cos, 0, -sin);
                lateral.Update(Vector3.Dot(shoulder, riderRight), side, alpha, seatAlpha);
            }
            else lateral = default;
            seat = seat.HasValue ? Vector3.Lerp(seat.Value, shoulder, seatAlpha) : shoulder;
            missingSeconds = 0;
        }
        else missingSeconds += dt;
        if (seat == null) return native;
        var tracking = riding && missingSeconds <= 0.25f;
        weight = Math.Clamp(weight + (tracking ? 1 : -1) * dt / 0.12f, 0, 1);
        if (!tracking && weight == 0) { Reset(); return native; }
        var pivot = seat.Value + riderRight * lateral.Correction;
        pivot.Y += vertical.Correction;
        return Vector3.Lerp(native, root + pivot, weight);
    }
}
