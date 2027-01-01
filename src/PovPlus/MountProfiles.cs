using System;
using System.Collections.Generic;

namespace PovPlus;

[Serializable]
public sealed record MountProfile
{
    private ShoulderProfile mountedShoulder = ShoulderProfile.Riding();
    public ShoulderProfile MountedShoulder
    {
        get => mountedShoulder;
        set => mountedShoulder = value ?? ShoulderProfile.Riding();
    }
    public bool ShoulderFlightFramingEnabled;
    private FlightReticleMode flightReticle;
    public FlightReticleMode ShoulderFlightReticle
    {
        get => flightReticle;
        set => flightReticle = Enum.IsDefined(value) ? value : FlightReticleMode.Always;
    }
    public float ShoulderFlightHorizontalPercent = ShoulderFlightFraming.DefaultHorizontal;
    public float ShoulderFlightVerticalPercent = ShoulderFlightFraming.DefaultVertical;
    public float ShoulderFlightFramingSeconds = ShoulderFlightFraming.DefaultSeconds;
    public float ShoulderFlightLevelPercent = ShoulderFlightFraming.DefaultLevel;
    public float ShoulderFlightAimPercent = ShoulderFlightFraming.DefaultAim;
    public float ShoulderFlightPullback = ShoulderFlightFraming.DefaultPullback;
    internal ShoulderFlightFraming.Settings FlightComposition => new(
        ShoulderFlightHorizontalPercent, ShoulderFlightVerticalPercent, ShoulderFlightFramingSeconds,
        ShoulderFlightLevelPercent, ShoulderFlightAimPercent, ShoulderFlightPullback);
    public bool ShoulderFlightMotionEnabled = true;
    public float ShoulderFlightSwayPercent = ShoulderFlightMotion.DefaultSway;
    public float ShoulderFlightBankDegrees = ShoulderFlightMotion.DefaultBankDegrees;
    public float ShoulderFlightWeatherPercent;
    public float ShoulderGlideBlurPercent = GlideEffects.DefaultBlur;
    public float ShoulderGlideVibrationPercent = GlideEffects.DefaultVibration;
    public bool ShoulderGlideFovEnabled;
    public float ShoulderGlideFovDegrees = ShoulderLens.DefaultGlideDegrees;
    public float ShoulderGlideEnterDelay;
    public float ShoulderGlideEnterSeconds = ShoulderGlideTransition.DefaultEnterSeconds;
    public float ShoulderGlideExitDelay;
    public float ShoulderGlideExitSeconds = ShoulderGlideTransition.DefaultExitSeconds;

    internal MountProfile Copy() => this with { MountedShoulder = MountedShoulder with { } };
}

// The sheet row ID is stable across summons, character models and client languages.
// An unedited mount gets an isolated working copy, but never pins the shared defaults.
internal sealed class MountProfiles
{
    internal readonly MountProfile Shared = new();
    internal Dictionary<ushort, MountProfile> Saved { get; set; } = new();
    internal MountProfile Current { get; private set; }
    internal ushort Id { get; private set; }
    internal bool Riding { get; private set; }
    internal bool Pending => Riding && Id == 0;
    internal bool Dedicated => Id != 0 && Saved.TryGetValue(Id, out var saved) && saved != null;
    private ushort sharedEditMount;
    internal bool EditingShared => Id != 0 && Id == sharedEditMount;
    internal ushort EditId => EditingShared ? (ushort)0 : Id;

    internal MountProfiles() => Current = Shared;

    // While loading, both the riding flag and the mount ID can disappear.
    // Use the isolated pending profile until a reliable selection is available.
    internal void Track(bool riding, ushort id, bool suspended) =>
        Select(riding || (suspended && Riding), suspended ? (ushort)0 : id);

    internal void Select(bool riding, ushort id)
    {
        if (!riding) id = 0;
        if (Riding == riding && Id == id) return;
        // A wheel or 3D drag can still be waiting for its deferred disk write.
        RememberChanges();
        Riding = riding;
        Id = id;
        // An unknown ID cannot confirm either a remount or a dismount.
        if (!riding || (id != 0 && id != sharedEditMount)) sharedEditMount = 0;
        Refresh();
    }

    // A temporary edit target, never a change to the mount's saved assignment.
    // The camera and every editor (including the wheel) read the same Current.
    internal void SetEditingShared(bool shared)
    {
        if (Id == 0 || EditingShared == shared) return;
        RememberChanges();
        sharedEditMount = shared ? Id : (ushort)0;
        Refresh();
    }

    internal void Refresh()
    {
        if (!Riding || EditingShared) Current = Shared;
        else if (Id != 0 && Saved.TryGetValue(Id, out var saved) && saved != null) Current = saved;
        else Current = Shared.Copy();
    }

    internal void RememberChanges()
    {
        if (EditId != 0 && !Dedicated && Current != Shared) Saved[Id] = Current;
    }

    internal void UseShared()
    {
        if (EditId == 0) return;
        Saved.Remove(Id);
        Refresh();
    }
}
