using System;

namespace PovPlus;

internal enum BlmSignalHealth
{
    Ready = 0,
    CancelFallback = 1,
    CastInfoFallback = 2,
    BaseOnlyFallback = 3,
}

internal readonly record struct BlmSignalSnapshot(
    uint Frame,
    nint ActorId,
    uint ClassJobId,
    bool IsCombatJobPve,
    bool IsBlackMagePve,
    bool IsPvP,
    bool InCombat,
    bool IsWeaponDrawn,
    bool WeaponJustDrawn,
    bool WeaponJustSheathed,
    bool IsJumping,
    bool IsAirborne,
    bool JustTookOff,
    bool JustLanded,
    float LandingDropMeters,
    bool IsMountedOrFlying,
    bool IsSwimming,
    bool IsWarping,
    bool WarpJustStarted,
    bool WarpJustArrived,
    float WarpDistanceMeters,
    uint WarpActionId,
    bool CastingActive,
    uint CastingActionId,
    BlmSkillFamily CastingFamily,
    float CastFraction,
    float CastTotalSeconds,
    BlmActionEvent LatestEvent,
    BlmSignalHealth SignalHealth);

internal interface IImmersiveSignalSource : IDisposable
{
    BlmSignalSnapshot Update();
    void Pause();
}

// Framework-thread ownership only. Render passes consume a snapshot and never
// attach hooks, poll the game, or run the skill classifier.
internal sealed class ImmersiveSignalSession(
    Func<IImmersiveSignalSource> create, Action<Exception> report) : IDisposable
{
    private IImmersiveSignalSource? source;
    private bool sampling;
    internal bool Failed { get; private set; }
    internal BlmSignalSnapshot Current { get; private set; }

    internal static bool Requested(bool enabled, bool thirdPerson, bool legacyBinding, bool shoulder,
        ImmersiveAlgorithmMode mode) =>
        enabled && (shoulder || (thirdPerson && !legacyBinding)) &&
        ImmersiveMotionRouter.NormalizeMode(mode) == ImmersiveAlgorithmMode.BasePlusBlm;

    internal void Update(bool requested, bool visible)
    {
        if (!requested)
        {
            if (source != null || Failed) Stop();
            return;
        }
        if (Failed) return;
        try
        {
            if (!visible)
            {
                // Avoid hook churn when movement switches views on every stop.
                if (sampling)
                {
                    Current = default;
                    sampling = false;
                    source!.Pause();
                }
                return;
            }
            source ??= create();
            sampling = true;
            Current = source.Update();
        }
        catch (Exception ex) { Fail(ex); }
    }

    internal void Fail(Exception ex)
    {
        // Stay on base motion until explicitly re-enabled. Do not propagate
        // a failed sheet read into the normal shoulder camera stop path.
        if (Failed) return;
        Stop();
        Failed = true;
        report(ex);
    }

    internal void Stop()
    {
        var old = source;
        source = null;
        Current = default;
        sampling = Failed = false;
        try { old?.Dispose(); }
        catch (Exception ex) { report(ex); }
    }

    public void Dispose() => Stop();
}
