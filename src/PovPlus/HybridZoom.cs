using System;

namespace PovPlus;

// One sample owns at most one boundary. Evaluate the requested orbit around
// the native input call, never the interpolated/collision-limited render distance.
internal readonly record struct HybridZoom(PovPerspective From, float Before, float BeforeFov,
    float Selected, bool Outward, uint Frame, bool Gamepad = false)
{
    private const float Epsilon = .00001f;

    // The native camera's vertical axis is calibrated to roughly ±99.
    // Only the game's zoom action may turn stick motion into a view change.
    internal static bool? PadDirection(bool zoomMode, int axisY) =>
        !zoomMode || axisY is >= -14 and <= 14 ? null : axisY < 0;

    internal readonly record struct Switch(PovPerspective To, float Distance = 0);

    internal bool AtNearStop(float minimum, float nativeMin) =>
        Selected <= minimum + Epsilon || Before <= nativeMin + Epsilon;

    // While waiting for confirmation, let third person approach the entry
    // distance, but never pull a manually close orbit back out to that edge.
    // Shoulder zoom already clamps its own base distance with dynamic offsets.
    internal float HeldDistance(Switch step, float nativeMin, float nativeMax, float shoulderMax)
    {
        if (From != PovPerspective.ThirdPerson) return Before;
        var stop = step.To == PovPerspective.Shoulder ? shoulderMax : step.Distance;
        return Math.Min(Before, Math.Clamp(stop, nativeMin, nativeMax));
    }

    internal Switch? Resolve(bool includeShoulder, float after, float fov, float nativeMin,
        float nativeMax, (float Min, float Max) range)
    {
        if (!float.IsFinite(Before) || !float.IsFinite(after) || !(nativeMin >= 0 &&
            nativeMax >= nativeMin && nativeMax > 0 && float.IsFinite(nativeMax))) return null;

        // Prefer the game's actual zoom direction (including reversed controls).
        // At a pinned orbit, use the filtered input direction. Unlike an
        // arbitrary wheel shortcut, a mapped stick is explicit zoom intent.
        var delta = after - Before;
        bool moved = MathF.Abs(delta) > Epsilon;
        bool optical = MathF.Abs(fov - BeforeFov) > Epsilon;
        if (!Gamepad && !moved && !optical && From != PovPerspective.FirstPerson &&
            Before > nativeMin + Epsilon && Before < nativeMax - Epsilon) return null;
        bool outward = moved ? delta > 0 : optical ? fov > BeforeFov : Outward;
        // A custom orbit floor may be zero. Keep a valid positive return
        // distance for the native toggle even at that extreme.
        var closest = Math.Clamp(ShoulderZoom.SliderMin, nativeMin, nativeMax);
        if (From == PovPerspective.FirstPerson)
        {
            if (!outward) return null;
            return includeShoulder ? new(PovPerspective.Shoulder, range.Min)
                : new(PovPerspective.ThirdPerson, closest);
        }
        if (From == PovPerspective.ThirdPerson)
        {
            float edge = includeShoulder ? Math.Clamp(range.Max, nativeMin, nativeMax) : closest;
            if (outward || after > edge + Epsilon) return null;
            // Carry the whole native step across the seam. Snapping to the
            // pre-input distance would swallow a notch (or a stick frame).
            // Clamp only at the far end of the new view, never skip a view.
            return includeShoulder ? new(PovPerspective.Shoulder, Math.Clamp(after, range.Min, range.Max))
                : new(PovPerspective.FirstPerson, closest);
        }

        // Apply the native zoom delta to base distance. Speed, combat and flight
        // offsets do not consume any part of the configured wheel interval.
        float requested = Selected + delta;
        if (!outward && (AtNearStop(range.Min, nativeMin) || requested < range.Min - Epsilon))
            return new(PovPerspective.FirstPerson, closest);
        if (outward && (Selected >= range.Max - Epsilon || requested > range.Max + Epsilon ||
            Before >= nativeMax - Epsilon))
        {
            // A positive speed/flight pullback can put the orbit beyond the
            // base range already. An outward step must not bring it closer.
            var exit = Math.Max(after, Math.Max(requested, range.Max));
            return new(PovPerspective.ThirdPerson, Math.Clamp(exit, nativeMin, nativeMax));
        }
        return null;
    }
}

// Only an approach from farther out needs a fresh gesture. Starting at
// the near stop is intentional, even when confirmation needs multiple inputs.
internal struct ShoulderZoomStop
{
    private long? lastWheel;
    private bool stickHeld;

    internal void ReleasePad() => stickHeld = false;

    internal void Approach(bool gamepad, long now)
    {
        if (gamepad) stickHeld = true;
        else lastWheel = now;
    }

    internal bool BlocksFirstPerson(HybridZoom sample, HybridZoom.Switch? change, float after,
        float minimum, float nativeMin, long now)
    {
        if (sample.From != PovPerspective.Shoulder) return false;
        var enteringFirst = change?.To == PovPerspective.FirstPerson;
        if (!enteringFirst && !(after < sample.Before)) return false;

        // An overshooting notch and one landing exactly on the stop both
        // belong to the approach. Keep extending the quiet window for each
        // blocked notch. A stick only releases on neutral or zoom-button up.
        var continuing = sample.Gamepad ? stickHeld :
            lastWheel is { } last && now - last is >= 0 and <= ZoomGuard.WheelWindowMs;
        if (!continuing && sample.AtNearStop(minimum, nativeMin)) return false;
        Approach(sample.Gamepad, now);
        return enteringFirst;
    }
}

// Wheel notches are discrete and may start before the edge. A held stick
// must spend its full dwell at a single edge, independent of frame rate.
internal struct ZoomGuard
{
    internal const int WheelWindowMs = 350;
    private const int PadHoldMs = 300;
    private HybridZoom? previous;
    private PovPerspective? target;
    private bool shoulderEnabled, mounted;
    private long lastAt, holdStart;

    internal void ReleasePad()
    {
        if (previous is { Gamepad: true }) this = default;
    }

    internal bool Record(HybridZoom sample, bool includeShoulder, bool riding, long now, HybridZoom.Switch? change = null)
    {
        if (previous?.Frame == sample.Frame) return false;
        if (sample.Gamepad && !change.HasValue)
        {
            this = default;
            return false;
        }

        var gap = now - lastAt;
        bool same = previous is { } last && last.Gamepad == sample.Gamepad &&
            last.From == sample.From && last.Outward == sample.Outward &&
            shoulderEnabled == includeShoulder && mounted == riding;
        bool confirmed;
        if (sample.Gamepad)
        {
            // Never count an unobserved frame, a pause or a changed destination.
            if (!same || target != change?.To || previous?.Frame + 1 != sample.Frame || gap is < 0 or > 200)
                holdStart = now;
            confirmed = now - holdStart >= PadHoldMs;
        }
        else confirmed = same && gap is >= 0 and <= WheelWindowMs;

        previous = sample;
        target = change?.To;
        shoulderEnabled = includeShoulder;
        mounted = riding;
        lastAt = now;
        return confirmed;
    }
}
