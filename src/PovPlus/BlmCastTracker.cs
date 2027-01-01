using System;

namespace PovPlus;

// Pure cast-lifecycle state machine with a 1-slot superseded grace buffer so
// chained casts of the same spell (e.g., back-to-back High Fire II / Fire IV)
// match delayed server confirmations to cast #1 without corrupting cast #2.
internal struct BlmCastTracker
{
    internal const float SlidecastGraceSeconds = 0.25f;
    internal const float SupersededCastGraceSeconds = 0.50f;

    private struct CastSlot
    {
        public bool Active;
        public uint ActionId;
        public BlmSkillFamily Family;
        public ushort SourceSequence;
        public float ElapsedSeconds;
        public float TotalSeconds;
        public bool Confirmed;
        public bool Cancelled;
        public bool InGraceWindow;
        public float GraceElapsedSeconds;
    }

    private CastSlot activeCast;
    private CastSlot graceCast;
    private bool suppressUntilCastEnds;
    private ushort suppressedCastSourceSeq;
    private uint suppressedCastActionId;
    private float suppressedCastElapsed;

    internal bool HasGraceCast => graceCast.Active;

    internal void Reset()
    {
        activeCast = default;
        graceCast = default;
        suppressUntilCastEnds = false;
        suppressedCastSourceSeq = 0;
        suppressedCastActionId = 0;
        suppressedCastElapsed = 0f;
    }

    internal void ReadVisibleCast(
        out bool castingActive,
        out uint castingActionId,
        out BlmSkillFamily castingFamily,
        out float castFraction,
        out float castTotalSeconds)
    {
        if (activeCast.Active && !activeCast.Confirmed && !activeCast.Cancelled)
        {
            castingActive = true;
            castingActionId = activeCast.ActionId;
            castingFamily = activeCast.Family;
            castTotalSeconds = activeCast.TotalSeconds;
            castFraction = activeCast.TotalSeconds > 0.001f
                ? Math.Clamp(activeCast.ElapsedSeconds / activeCast.TotalSeconds, 0f, 1f)
                : 0f;
            return;
        }

        castingActive = false;
        castingActionId = 0;
        castingFamily = BlmSkillFamily.None;
        castFraction = 0f;
        castTotalSeconds = 0f;
    }

    internal bool TryConfirmCast(
        uint actionId,
        ushort sourceSequence,
        out BlmSkillFamily family,
        out float elapsed,
        out float total)
    {
        family = BlmSkillFamily.None;
        elapsed = 0f;
        total = 0f;

        // Match an unconfirmed superseded cast first (FIFO) so delayed server
        // confirmation for cast #1 never contaminates an already-started cast #2.
        if (MatchesCast(in graceCast, actionId, sourceSequence))
        {
            family = graceCast.Family;
            total = graceCast.TotalSeconds;
            elapsed = total > 0f ? MathF.Max(graceCast.ElapsedSeconds, total) : graceCast.ElapsedSeconds;
            graceCast = default;
            return true;
        }

        if (MatchesCast(in activeCast, actionId, sourceSequence))
        {
            family = activeCast.Family;
            total = activeCast.TotalSeconds;
            elapsed = total > 0f ? MathF.Max(activeCast.ElapsedSeconds, total) : activeCast.ElapsedSeconds;
            activeCast.Confirmed = true;
            activeCast.InGraceWindow = false;
            graceCast = default;
            return true;
        }

        return false;
    }

    internal bool OnCastCancelled(
        byte actionType,
        uint actionId,
        float elapsed,
        float total,
        out uint cancelActionId,
        out BlmSkillFamily cancelFamily,
        out float cancelElapsed,
        out float cancelTotal,
        Func<uint, BlmSkillFamily>? resolveFamily = null)
    {
        cancelActionId = 0;
        cancelFamily = BlmSkillFamily.None;
        cancelElapsed = 0f;
        cancelTotal = 0f;

        elapsed = SanitizeNonNegative(elapsed);
        total = SanitizeNonNegative(total);
        var resolver = resolveFamily ?? BlmCatalog.GetSkillFamily;

        if (activeCast.Active && !activeCast.Confirmed && !activeCast.Cancelled)
        {
            var resolvedActionId = actionType == BlmCatalog.ActionTypeAction && actionId != 0
                ? actionId
                : activeCast.ActionId;
            var resolvedFamily = resolvedActionId == activeCast.ActionId && activeCast.Family != BlmSkillFamily.None
                ? activeCast.Family
                : resolver(resolvedActionId);
            if (resolvedFamily == BlmSkillFamily.None)
            {
                activeCast = default;
                return false;
            }

            cancelActionId = resolvedActionId;
            cancelFamily = resolvedFamily;
            cancelElapsed = elapsed > 0f ? elapsed : activeCast.ElapsedSeconds;
            cancelTotal = total > 0f ? total : activeCast.TotalSeconds;
            suppressUntilCastEnds = true;
            suppressedCastSourceSeq = activeCast.SourceSequence;
            suppressedCastActionId = resolvedActionId;
            suppressedCastElapsed = cancelElapsed;
            activeCast.Cancelled = true;
            activeCast.Active = false;
            activeCast.InGraceWindow = false;
            return true;
        }

        if (actionType == BlmCatalog.ActionTypeAction && actionId != 0)
        {
            var fallbackFamily = resolver(actionId);
            if (fallbackFamily == BlmSkillFamily.None)
                return false;

            if ((activeCast.Cancelled && activeCast.ActionId == actionId) ||
                (suppressUntilCastEnds && suppressedCastActionId == actionId))
                return false;

            cancelActionId = actionId;
            cancelFamily = fallbackFamily;
            cancelElapsed = elapsed;
            cancelTotal = total;
            suppressUntilCastEnds = true;
            suppressedCastSourceSeq = 0;
            suppressedCastActionId = actionId;
            suppressedCastElapsed = elapsed;
            activeCast = new CastSlot { ActionId = actionId, Family = fallbackFamily, Cancelled = true };
            return true;
        }

        return false;
    }

    internal void Update(
        bool isCombatJobPve,
        bool rawIsCasting,
        byte rawCastActionType,
        uint rawCastActionId,
        ushort rawSourceSeq,
        float rawCurrentCastTime,
        float rawTotalCastTime,
        float dt,
        out BlmActionEventKind emittedKind,
        out uint emittedActionId,
        out BlmSkillFamily emittedFamily,
        out float emittedElapsed,
        out float emittedTotal,
        out bool castingActive,
        out uint castingActionId,
        out BlmSkillFamily castingFamily,
        out float castFraction,
        out float castTotalSeconds,
        Func<uint, BlmSkillFamily>? resolveFamily = null)
    {
        emittedKind = BlmActionEventKind.None;
        emittedActionId = 0;
        emittedFamily = BlmSkillFamily.None;
        emittedElapsed = 0f;
        emittedTotal = 0f;

        if (!isCombatJobPve)
        {
            Reset();
            ReadVisibleCast(out castingActive, out castingActionId, out castingFamily, out castFraction, out castTotalSeconds);
            return;
        }

        if (graceCast.Active)
        {
            graceCast.GraceElapsedSeconds += dt;
            if (graceCast.GraceElapsedSeconds >= SupersededCastGraceSeconds)
                graceCast = default;
        }

        var resolver = resolveFamily ?? BlmCatalog.GetSkillFamily;
        var resolvedFamily = rawIsCasting && rawCastActionType == BlmCatalog.ActionTypeAction && rawCastActionId != 0
            ? resolver(rawCastActionId)
            : BlmSkillFamily.None;
        var isTrackedCast = resolvedFamily != BlmSkillFamily.None;

        if (suppressUntilCastEnds)
        {
            if (!isTrackedCast)
            {
                suppressUntilCastEnds = false;
            }
            else
            {
                var elapsedNow = SanitizeNonNegative(rawCurrentCastTime);
                var matchesSuppressed =
                    (rawSourceSeq != 0 && suppressedCastSourceSeq != 0 && rawSourceSeq == suppressedCastSourceSeq) ||
                    ((rawSourceSeq == 0 || suppressedCastSourceSeq == 0) &&
                     rawCastActionId == suppressedCastActionId &&
                     elapsedNow + 0.15f >= suppressedCastElapsed);
                if (matchesSuppressed)
                {
                    ReadVisibleCast(out castingActive, out castingActionId, out castingFamily, out castFraction, out castTotalSeconds);
                    return;
                }
                suppressUntilCastEnds = false;
            }
        }

        if (isTrackedCast)
        {
            var elapsed = SanitizeNonNegative(rawCurrentCastTime);
            var total = SanitizeNonNegative(rawTotalCastTime);
            var sameCast = activeCast.Active &&
                           !activeCast.InGraceWindow &&
                           activeCast.ActionId == rawCastActionId &&
                           (rawSourceSeq == 0 || activeCast.SourceSequence == 0 || rawSourceSeq == activeCast.SourceSequence) &&
                           elapsed + 0.15f >= activeCast.ElapsedSeconds;

            if (!sameCast)
            {
                // Move an unconfirmed earlier cast into the 1-slot grace buffer
                // so its delayed server Receive matches cast #1 cleanly.
                if (activeCast.Active && !activeCast.Confirmed && !activeCast.Cancelled)
                {
                    graceCast = activeCast;
                    graceCast.InGraceWindow = true;
                    if (!activeCast.InGraceWindow)
                        graceCast.GraceElapsedSeconds = 0f;
                }

                activeCast = new CastSlot
                {
                    Active = true,
                    ActionId = rawCastActionId,
                    Family = resolvedFamily,
                    SourceSequence = rawSourceSeq,
                    ElapsedSeconds = elapsed,
                    TotalSeconds = total,
                    Confirmed = false,
                    Cancelled = false,
                    InGraceWindow = false,
                    GraceElapsedSeconds = 0f,
                };
                emittedKind = BlmActionEventKind.CastBegin;
                emittedActionId = rawCastActionId;
                emittedFamily = resolvedFamily;
                emittedElapsed = elapsed;
                emittedTotal = total;
            }
            else
            {
                if (activeCast.SourceSequence == 0 && rawSourceSeq != 0)
                    activeCast.SourceSequence = rawSourceSeq;
                activeCast.ElapsedSeconds = MathF.Max(activeCast.ElapsedSeconds, elapsed);
                if (total > 0f) activeCast.TotalSeconds = total;
            }

            ReadVisibleCast(out castingActive, out castingActionId, out castingFamily, out castFraction, out castTotalSeconds);
            return;
        }

        // Not currently casting in game state.
        if (!activeCast.Active)
        {
            ReadVisibleCast(out castingActive, out castingActionId, out castingFamily, out castFraction, out castTotalSeconds);
            return;
        }

        if (activeCast.Confirmed || activeCast.Cancelled)
        {
            activeCast = default;
            ReadVisibleCast(out castingActive, out castingActionId, out castingFamily, out castFraction, out castTotalSeconds);
            return;
        }

        // Slidecast grace window: IsCasting can clear tens of milliseconds before
        // ActionEffectHandler.Receive confirms the server hit. Wait briefly before
        // declaring CastCancel unless OnCastCancelled already fired.
        if (!activeCast.InGraceWindow)
        {
            activeCast.InGraceWindow = true;
            activeCast.GraceElapsedSeconds = 0f;
        }
        else
        {
            activeCast.GraceElapsedSeconds += dt;
        }

        if (activeCast.GraceElapsedSeconds >= SlidecastGraceSeconds)
        {
            var cancelled = activeCast;
            activeCast = default;
            emittedKind = BlmActionEventKind.CastCancel;
            emittedActionId = cancelled.ActionId;
            emittedFamily = cancelled.Family;
            emittedElapsed = cancelled.ElapsedSeconds;
            emittedTotal = cancelled.TotalSeconds;
        }

        ReadVisibleCast(out castingActive, out castingActionId, out castingFamily, out castFraction, out castTotalSeconds);
    }

    private static bool MatchesCast(in CastSlot cast, uint actionId, ushort sourceSequence) =>
        cast.Active && !cast.Confirmed && !cast.Cancelled &&
        ((sourceSequence != 0 && cast.SourceSequence != 0 && sourceSequence == cast.SourceSequence) ||
         ((sourceSequence == 0 || cast.SourceSequence == 0) && actionId == cast.ActionId));

    private static float SanitizeNonNegative(float value) =>
        float.IsFinite(value) && value > 0f ? value : 0f;
}
