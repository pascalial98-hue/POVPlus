using System;

namespace PovPlus;

internal sealed class ShoulderZoom
{
    internal const float SliderMin = 0.25f, SliderMax = 10, DefaultMin = 1.5f, DefaultMax = 4;
    internal const float MountedMax = 20;
    private bool mounted;
    internal float Selected { get; private set; }
    private float original, lastWritten;
    internal float LastWritten => lastWritten;
    internal bool Scrolled { get; private set; }
    private bool wheelUsed;
    // Reaching a boundary from another view is not a profile edit.
    private float? entryBaseline;
    internal bool BoundaryEntry => entryBaseline.HasValue;
    internal void ObserveProfile(float distance, bool hybridEnabled)
    {
        if (!hybridEnabled || entryBaseline != distance) entryBaseline = null;
    }

    // Keep the native input and collision solvers working in physical distance,
    // including when the shoulder slider goes below the ordinary orbit minimum.
    internal static void ApplyFloor(ref CameraValueOverride owned, ref float nativeMin, float userMin)
    {
        var ordinaryMin = owned.Underlying(nativeMin);
        if (userMin < ordinaryMin) owned.Apply(ref nativeMin, userMin);
        else owned.Restore(ref nativeMin);
    }

    internal static (float Min, float Max) Range(float min, float max, bool mounted = false)
    {
        var limit = mounted ? MountedMax : SliderMax;
        min = ShoulderRig.Bound(min, SliderMin, limit, DefaultMin);
        max = ShoulderRig.Bound(max, SliderMin, limit, DefaultMax);
        return (Math.Min(min, max), Math.Max(min, max));
    }

    internal void Begin(float thirdPerson, float remembered, bool mounted = false, float? boundary = null)
    {
        this.mounted = mounted;
        original = lastWritten = thirdPerson;
        entryBaseline = boundary.HasValue ? remembered : null;
        Selected = ShoulderRig.Bound(boundary ?? remembered, SliderMin, mounted ? MountedMax : SliderMax, ShoulderRig.DefaultDistance);
        Scrolled = wheelUsed = false;
    }

    internal static float PhysicalDistance(float baseDistance, float offset) => Math.Max(SliderMin, baseDistance + offset);

    internal float Update(float nativeDistance, float nativeMin, float nativeMax, float min, float max, float blend,
        float offset = 0)
    {
        Scrolled = false;
        (min, max) = Range(min, max, mounted);
        Selected = Math.Clamp(Selected, min, max);
        var low = Math.Clamp(PhysicalDistance(min, offset), nativeMin, nativeMax);
        var high = Math.Clamp(PhysicalDistance(max, offset), nativeMin, nativeMax);
        var target = Math.Clamp(Selected + offset, low, high);
        var delta = Math.Clamp(nativeDistance, nativeMin, nativeMax) - Math.Clamp(lastWritten, nativeMin, nativeMax);
        if (MathF.Abs(delta) > 0.00001f)
        {
            wheelUsed = true;
            var scrolled = Math.Clamp(target + delta, low, high);
            if (scrolled != target)
            {
                // Convert actual wheel movement back into the unshifted profile.
                var next = Math.Clamp(scrolled - offset, min, max);
                Scrolled = MathF.Abs(next - Selected) > 0.00001f;
                if (Scrolled) entryBaseline = null;
                Selected = next;
                target = scrolled;
            }
        }
        // Only the automatic approach can begin outside the shoulder interval.
        // A wheel step takes over from the remembered shoulder distance.
        lastWritten = wheelUsed || blend >= 1 ? target :
            Math.Clamp(float.Lerp(original, target, blend), nativeMin, nativeMax);
        return lastWritten;
    }
}

// A temporary orbit belongs to the automatic ride, not to the serializable
// mount profile. Keep the unclamped request until a real mount ID is available.
internal struct MountEntryZoom
{
    private float requested, savedDistance;
    private ushort mountId;
    private ShoulderProfile? source;
    internal readonly bool Active => requested > 0;

    internal MountEntryZoom(float distance) =>
        requested = float.IsFinite(distance) && distance > 0 ? distance : 0;

    internal float Resolve(ShoulderProfile profile, ushort id, bool editingShared)
    {
        if (!Active) return profile.Distance;
        if (editingShared || (id != 0 && mountId != 0 && id != mountId) ||
            (ReferenceEquals(source, profile) && savedDistance != profile.Distance))
        {
            this = default;
            return profile.Distance;
        }
        if (id != 0) mountId = id;
        source = profile;
        savedDistance = profile.Distance;
        var range = ShoulderZoom.Range(profile.MinDistance, profile.MaxDistance, mounted: true);
        return Math.Clamp(requested, range.Min, range.Max);
    }

    internal void Scroll(float value)
    {
        if (Active && float.IsFinite(value) && value > 0) requested = value;
    }
}
