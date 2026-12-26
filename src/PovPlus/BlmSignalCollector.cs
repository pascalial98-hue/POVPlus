using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Hooking;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using LuminaAction = Lumina.Excel.Sheets.Action;
using LuminaClassJob = Lumina.Excel.Sheets.ClassJob;
using NativeCharacter = FFXIVClientStructs.FFXIV.Client.Game.Character.Character;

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

// Read-only observer for all combat PvE action signals, cast lifecycle, weapon state,
// airborne/landing transitions, and displacement/warp skills across all combat jobs.
// Uses only verified Dalamud 15.0.4.3 / FFXIVClientStructs 7.58.1.9792 hooks & Lumina sheets
// with independent fault isolation and graceful fallback to base motion.
internal sealed unsafe class BlmSignalCollector : IDisposable
{
    private const float MaxDeltaTimeSeconds = 0.25f;
    private const float TeleportResetDistanceMeters = 45f;
    private const float LedgeFallVelocityThreshold = -2.6f;
    private const float LedgeFallMinDurationSeconds = 0.08f;
    private const float LedgeFallMinDropMeters = 0.35f;
    private const float WarpMoveSpeedThreshold = 12f;
    private const float WarpMoveStepThreshold = 0.35f;
    private const float WarpStopSpeedThreshold = 9.5f;
    private const float WarpStopSettleSeconds = 0.05f;
    private const float WarpNoMoveTimeoutSeconds = 0.35f;
    private const float WarpMaxDurationSeconds = 1.20f;
    private const int DedupRingSize = 16;
    private const int MaxPendingEvents = 8;

    private struct WarpState
    {
        public bool Active;
        public bool Moving;
        public uint ActionId;
        public Vector3 StartPosition;
        public float ElapsedSeconds;
        public float StillElapsedSeconds;
        public float DistanceMeters;
        public bool PendingStartEdge;
    }

    private readonly object gate = new();
    private Hook<ActionEffectHandler.Delegates.Receive>? actionEffectHook;
    private Hook<ActionManager.Delegates.OnCastCancelled>? castCancelledHook;
    private bool castInfoReadable = true;
    private bool detourFaultLogged;
    private bool disposed;

    private readonly Queue<BlmActionEvent> pendingEvents = new(MaxPendingEvents);
    private readonly Dictionary<uint, BlmSkillFamily> actionFamilyCache = new();
    private readonly Dictionary<uint, byte> classJobRoleCache = new();
    private readonly Func<uint, BlmSkillFamily> resolveCastFamily;
    private uint cachedActionClassJobId;
    private uint activeResolveClassJobId;
    private byte activeResolveCasterRole;
    private readonly uint[] recentGlobalSequences = new uint[DedupRingSize];
    private int globalSeqRingCursor;
    private readonly ulong[] recentSourceKeys = new ulong[DedupRingSize];
    private int sourceKeyRingCursor;

    private uint nextEventSequence;
    private uint lastPolledFrame;
    private uint latestEventFrame;
    private BlmActionEvent latestEvent;

    private nint trackedActor;
    private bool hasActorSample;
    private Vector3 lastPosition;
    private bool prevWeaponDrawn;
    private bool prevAirborne;
    private float airPeakY;
    private float ledgeFallTime;
    private float ledgeStartY;
    private bool ledgeAirborne;

    private bool polledResponseSeeded;
    private uint lastPolledResponseGlobalSeq;

    private BlmCastTracker castTracker;
    private WarpState warp;

    internal BlmSignalSnapshot Current { get; private set; }

    internal bool ActionEffectHookActive => actionEffectHook != null;
    internal bool CastCancelHookActive => castCancelledHook != null;
    internal bool IsCombatJobPve => Current.IsCombatJobPve;
    internal bool IsBlackMagePve => Current.IsBlackMagePve;
    internal bool IsThaumaturgePve => Current.IsBlackMagePve && Current.ClassJobId == BlmCatalog.ThaumaturgeClassJobId;
    internal bool IsPvP => Current.IsPvP;
    internal bool IsDegraded => SignalHealth != BlmSignalHealth.Ready;

    internal BlmSignalHealth SignalHealth
    {
        get
        {
            if (actionEffectHook != null)
                return castCancelledHook != null ? BlmSignalHealth.Ready : BlmSignalHealth.CancelFallback;
            return castInfoReadable ? BlmSignalHealth.CastInfoFallback : BlmSignalHealth.BaseOnlyFallback;
        }
    }

    internal BlmSignalCollector()
    {
        resolveCastFamily = ResolveActiveCastFamilyLocked;
        TryAttachActionEffectHook();
        TryAttachCastCancelledHook();
        Current = new BlmSignalSnapshot(
            Frame: 0,
            ActorId: 0,
            ClassJobId: 0,
            IsCombatJobPve: false,
            IsBlackMagePve: false,
            IsPvP: false,
            InCombat: false,
            IsWeaponDrawn: false,
            WeaponJustDrawn: false,
            WeaponJustSheathed: false,
            IsJumping: false,
            IsAirborne: false,
            JustTookOff: false,
            JustLanded: false,
            LandingDropMeters: 0f,
            IsMountedOrFlying: false,
            IsSwimming: false,
            IsWarping: false,
            WarpJustStarted: false,
            WarpJustArrived: false,
            WarpDistanceMeters: 0f,
            WarpActionId: 0,
            CastingActive: false,
            CastingActionId: 0,
            CastingFamily: BlmSkillFamily.None,
            CastFraction: 0f,
            CastTotalSeconds: 0f,
            LatestEvent: BlmActionEvent.None,
            SignalHealth: SignalHealth);
    }

    private void TryAttachActionEffectHook()
    {
        try
        {
            var address = (nint)ActionEffectHandler.MemberFunctionPointers.Receive;
            if (address == 0)
            {
                Service.Log.Warning("POV+ immersive ActionEffectHandler.Receive address unavailable; degrading to CastInfo polling.");
                return;
            }
            actionEffectHook = Service.GameInteropProvider.HookFromAddress<ActionEffectHandler.Delegates.Receive>(
                address, OnActionEffectReceive);
            actionEffectHook.Enable();
        }
        catch (Exception ex)
        {
            actionEffectHook?.Dispose();
            actionEffectHook = null;
            Service.Log.Warning(ex, "POV+ immersive ActionEffectHandler.Receive hook unavailable; degrading to CastInfo polling.");
        }
    }

    private void TryAttachCastCancelledHook()
    {
        try
        {
            var address = (nint)ActionManager.MemberFunctionPointers.OnCastCancelled;
            if (address == 0)
            {
                Service.Log.Warning("POV+ immersive ActionManager.OnCastCancelled address unavailable; using cast-state timeout fallback.");
                return;
            }
            castCancelledHook = Service.GameInteropProvider.HookFromAddress<ActionManager.Delegates.OnCastCancelled>(
                address, OnCastCancelled);
            castCancelledHook.Enable();
        }
        catch (Exception ex)
        {
            castCancelledHook?.Dispose();
            castCancelledHook = null;
            Service.Log.Warning(ex, "POV+ immersive ActionManager.OnCastCancelled hook unavailable; using cast-state timeout fallback.");
        }
    }

    internal void Reset()
    {
        lock (gate)
        {
            ResetActorTrackingLocked();
            pendingEvents.Clear();
            Array.Clear(recentGlobalSequences);
            Array.Clear(recentSourceKeys);
            globalSeqRingCursor = 0;
            sourceKeyRingCursor = 0;
            lastPolledFrame = 0;
            latestEventFrame = 0;
            latestEvent = BlmActionEvent.None;
            Current = Current with
            {
                Frame = 0,
                ActorId = 0,
                IsCombatJobPve = false,
                IsBlackMagePve = false,
                WeaponJustDrawn = false,
                WeaponJustSheathed = false,
                IsJumping = false,
                IsAirborne = false,
                JustTookOff = false,
                JustLanded = false,
                LandingDropMeters = 0f,
                IsWarping = false,
                WarpJustStarted = false,
                WarpJustArrived = false,
                WarpDistanceMeters = 0f,
                WarpActionId = 0,
                CastingActive = false,
                CastingActionId = 0,
                CastingFamily = BlmSkillFamily.None,
                CastFraction = 0f,
                CastTotalSeconds = 0f,
                LatestEvent = BlmActionEvent.None,
                SignalHealth = SignalHealth,
            };
        }
    }

    internal BlmSignalSnapshot Update()
    {
        var framework = Framework.Instance();
        if (framework == null) return Current;
        return Update(framework->FrameCounter, framework->FrameDeltaTime);
    }

    internal BlmSignalSnapshot Update(uint frame, float deltaTime)
    {
        if (disposed) return Current;

        var localPlayer = Service.ObjectTable?.LocalPlayer;
        if (localPlayer == null || localPlayer.Address == 0)
        {
            lock (gate)
            {
                ResetActorTrackingLocked();
                pendingEvents.Clear();
                Current = new BlmSignalSnapshot(
                    Frame: frame,
                    ActorId: 0,
                    ClassJobId: 0,
                    IsCombatJobPve: false,
                    IsBlackMagePve: false,
                    IsPvP: Service.ClientState?.IsPvP == true,
                    InCombat: false,
                    IsWeaponDrawn: false,
                    WeaponJustDrawn: false,
                    WeaponJustSheathed: false,
                    IsJumping: false,
                    IsAirborne: false,
                    JustTookOff: false,
                    JustLanded: false,
                    LandingDropMeters: 0f,
                    IsMountedOrFlying: false,
                    IsSwimming: false,
                    IsWarping: false,
                    WarpJustStarted: false,
                    WarpJustArrived: false,
                    WarpDistanceMeters: 0f,
                    WarpActionId: 0,
                    CastingActive: false,
                    CastingActionId: 0,
                    CastingFamily: BlmSkillFamily.None,
                    CastFraction: 0f,
                    CastTotalSeconds: 0f,
                    LatestEvent: latestEvent,
                    SignalHealth: SignalHealth);
                lastPolledFrame = frame;
                return Current;
            }
        }

        var actorAddress = localPlayer.Address;
        var classJobId = localPlayer.ClassJob.RowId;
        var nativeCharacter = (NativeCharacter*)actorAddress;
        var battleChara = (BattleChara*)actorAddress;
        var castInfo = battleChara != null ? battleChara->GetCastInfo() : null;
        castInfoReadable = castInfo != null;

        var isPvP = Service.ClientState?.IsPvP == true || (nativeCharacter != null && nativeCharacter->IsInPvP());
        var casterRole = ResolveClassJobRole(classJobId);
        var isCombatJobPve = JobSkillClassifier.IsCombatRole(casterRole) && !isPvP;
        var isBlackMagePve = isCombatJobPve && BlmCatalog.IsBlackMageOrThaumaturge(classJobId);
        var condition = Service.Condition;
        var inCombat = condition != null
            ? condition[ConditionFlag.InCombat]
            : localPlayer.StatusFlags.HasFlag(StatusFlags.InCombat);
        var isMountedOrFlying = condition != null && (
            condition[ConditionFlag.Mounted] ||
            condition[ConditionFlag.RidingPillion] ||
            condition[ConditionFlag.InFlight]);
        var isSwimming = condition != null && (
            condition[ConditionFlag.Swimming] ||
            condition[ConditionFlag.Diving]);
        var conditionJumping = condition != null && (
            condition[ConditionFlag.Jumping] ||
            condition[ConditionFlag.Jumping61]);
        var isWeaponDrawn = localPlayer.StatusFlags.HasFlag(StatusFlags.WeaponOut);
        var position = localPlayer.Position;

        var rawIsCasting = localPlayer.IsCasting;
        var rawCastActionType = localPlayer.CastActionType;
        var rawCastActionId = localPlayer.CastActionId;
        var rawCurrentCastTime = localPlayer.CurrentCastTime;
        var rawTotalCastTime = localPlayer.TotalCastTime;
        var rawCastSourceSeq = castInfo != null ? (ushort)castInfo->SourceSequence : (ushort)0;

        var dt = float.IsFinite(deltaTime) && deltaTime > 0f && deltaTime <= MaxDeltaTimeSeconds ? deltaTime : 0f;

        lock (gate)
        {
            if (lastPolledFrame == frame && trackedActor == actorAddress && hasActorSample)
            {
                // Promote a newly arrived hook event if this frame hasn't promoted one yet,
                // while staying strictly idempotent for repeated same-frame reads.
                if (latestEventFrame != frame && pendingEvents.Count > 0)
                {
                    PromoteNextEventLocked(frame);
                    var promotedWarpStart = false;
                    if (warp.Active && warp.PendingStartEdge)
                    {
                        warp.PendingStartEdge = false;
                        promotedWarpStart = true;
                        if (IsFinite(position) && !IsFinite(warp.StartPosition))
                            warp.StartPosition = position;
                    }
                    castTracker.ReadVisibleCast(
                        out var syncedCastingActive,
                        out var syncedCastingActionId,
                        out var syncedCastingFamily,
                        out var syncedCastFraction,
                        out var syncedCastTotalSeconds);
                    Current = Current with
                    {
                        CastingActive = syncedCastingActive,
                        CastingActionId = syncedCastingActionId,
                        CastingFamily = syncedCastingFamily,
                        CastFraction = syncedCastFraction,
                        CastTotalSeconds = syncedCastTotalSeconds,
                        LatestEvent = latestEvent,
                        IsWarping = warp.Active,
                        WarpJustStarted = Current.WarpJustStarted || promotedWarpStart,
                        WarpActionId = warp.Active ? warp.ActionId : Current.WarpActionId,
                        SignalHealth = SignalHealth,
                    };
                }
                return Current;
            }

            if (trackedActor != actorAddress)
            {
                ResetActorTrackingLocked();
                trackedActor = actorAddress;
            }

            // Degraded fallback when ActionEffectHandler.Receive hook is unavailable:
            // poll BattleChara.CastInfo.ResponseGlobalSequence / ResponseActionId.
            if (actionEffectHook == null && castInfo != null)
            {
                PollCastInfoResponseLocked(castInfo, classJobId, casterRole, isCombatJobPve, isPvP);
            }

            // 1. Weapon draw / sheathe transitions (StatusFlags.WeaponOut).
            var weaponJustDrawn = hasActorSample && !prevWeaponDrawn && isWeaponDrawn;
            var weaponJustSheathed = hasActorSample && prevWeaponDrawn && !isWeaponDrawn;
            prevWeaponDrawn = isWeaponDrawn;

            // 2. Teleport / discontinuity detection & movement step.
            var posFinite = IsFinite(position);
            var stepDistance = 0f;
            var verticalVelocity = 0f;
            var discontinuity = !hasActorSample || !posFinite || !IsFinite(lastPosition) ||
                                !float.IsFinite(deltaTime) || deltaTime > MaxDeltaTimeSeconds;
            if (!discontinuity)
            {
                stepDistance = Vector3.Distance(position, lastPosition);
                if (!float.IsFinite(stepDistance) || stepDistance > TeleportResetDistanceMeters)
                {
                    discontinuity = true;
                }
                else if (dt > 0f)
                {
                    verticalVelocity = (position.Y - lastPosition.Y) / dt;
                }
            }

            // 3. Real warp (Aetherial Manipulation / Between the Lines) start & arrival tracking.
            var warpJustStarted = false;
            var warpJustArrived = false;
            var warpDistance = 0f;
            var warpActionId = 0u;
            UpdateWarpTrackingLocked(
                position,
                posFinite,
                discontinuity,
                stepDistance,
                dt,
                out warpJustStarted,
                out warpJustArrived,
                out warpDistance,
                out warpActionId);

            // 4. Jump / airborne / landing tracking (includes ledge drops when ConditionFlag.Jumping is unset).
            UpdateAirborneTrackingLocked(
                position,
                posFinite,
                discontinuity || isMountedOrFlying || isSwimming || warp.Active,
                conditionJumping,
                verticalVelocity,
                dt,
                out var isAirborne,
                out var justTookOff,
                out var justLanded,
                out var landingDropMeters);

            // 5. All-combat-job PvE cast lifecycle tracking (CastBegin / progress / slidecast grace / fallback CastCancel).
            UpdateCastTrackingLocked(
                classJobId,
                casterRole,
                isCombatJobPve,
                rawIsCasting,
                rawCastActionType,
                rawCastActionId,
                rawCastSourceSeq,
                rawCurrentCastTime,
                rawTotalCastTime,
                dt,
                out var castingActive,
                out var castingActionId,
                out var castingFamily,
                out var castFraction,
                out var castTotalSeconds);

            // 6. Promote at most one queued action event for this frame.
            if (pendingEvents.Count > 0 && latestEventFrame != frame)
            {
                PromoteNextEventLocked(frame);
            }

            if (posFinite)
            {
                lastPosition = position;
                hasActorSample = true;
            }
            lastPolledFrame = frame;

            Current = new BlmSignalSnapshot(
                Frame: frame,
                ActorId: actorAddress,
                ClassJobId: classJobId,
                IsCombatJobPve: isCombatJobPve,
                IsBlackMagePve: isBlackMagePve,
                IsPvP: isPvP,
                InCombat: inCombat,
                IsWeaponDrawn: isWeaponDrawn,
                WeaponJustDrawn: weaponJustDrawn,
                WeaponJustSheathed: weaponJustSheathed,
                IsJumping: conditionJumping || isAirborne,
                IsAirborne: isAirborne,
                JustTookOff: justTookOff,
                JustLanded: justLanded,
                LandingDropMeters: landingDropMeters,
                IsMountedOrFlying: isMountedOrFlying,
                IsSwimming: isSwimming,
                IsWarping: warp.Active,
                WarpJustStarted: warpJustStarted,
                WarpJustArrived: warpJustArrived,
                WarpDistanceMeters: warpDistance,
                WarpActionId: warpActionId,
                CastingActive: castingActive,
                CastingActionId: castingActionId,
                CastingFamily: castingFamily,
                CastFraction: castFraction,
                CastTotalSeconds: castTotalSeconds,
                LatestEvent: latestEvent,
                SignalHealth: SignalHealth);
            return Current;
        }
    }

    private void OnActionEffectReceive(
        uint casterEntityId,
        NativeCharacter* casterPtr,
        Vector3* targetPos,
        ActionEffectHandler.Header* header,
        ActionEffectHandler.TargetEffects* effects,
        GameObjectId* targetEntityIds)
    {
        try
        {
            if (!disposed && header != null)
            {
                ObserveActionEffect(casterEntityId, *header);
            }
        }
        catch (Exception ex)
        {
            ReportDetourFault(ex, "ActionEffectHandler.Receive");
        }

        actionEffectHook!.Original(casterEntityId, casterPtr, targetPos, header, effects, targetEntityIds);
    }

    private void OnCastCancelled(ActionManager* thisPtr)
    {
        try
        {
            if (!disposed && thisPtr != null)
            {
                ObserveCastCancelled(thisPtr);
            }
        }
        catch (Exception ex)
        {
            ReportDetourFault(ex, "ActionManager.OnCastCancelled");
        }

        castCancelledHook!.Original(thisPtr);
    }

    private void ObserveActionEffect(uint casterEntityId, ActionEffectHandler.Header header)
    {
        if (casterEntityId == 0 || header.ActionType != BlmCatalog.ActionTypeAction) return;

        var localPlayer = Service.ObjectTable?.LocalPlayer;
        if (localPlayer == null || localPlayer.Address == 0 || localPlayer.EntityId != casterEntityId) return;

        var nativeCharacter = (NativeCharacter*)localPlayer.Address;
        var isPvP = Service.ClientState?.IsPvP == true || (nativeCharacter != null && nativeCharacter->IsInPvP());
        if (isPvP) return;

        var classJobId = localPlayer.ClassJob.RowId;
        var casterRole = ResolveClassJobRole(classJobId);
        var isCombatJobPve = JobSkillClassifier.IsCombatRole(casterRole);
        var currentPosition = localPlayer.Position;

        lock (gate)
        {
            ProcessActionConfirmationLocked(
                header.ActionId,
                header.GlobalSequence,
                header.SourceSequence,
                classJobId,
                casterRole,
                isCombatJobPve,
                currentPosition);
        }
    }

    private void ObserveCastCancelled(ActionManager* thisPtr)
    {
        if (ActionManager.StaticAddressPointers.pInstance != null && thisPtr != ActionManager.Instance())
            return;

        var localPlayer = Service.ObjectTable?.LocalPlayer;
        if (localPlayer == null || localPlayer.Address == 0) return;

        var nativeCharacter = (NativeCharacter*)localPlayer.Address;
        var isPvP = Service.ClientState?.IsPvP == true || (nativeCharacter != null && nativeCharacter->IsInPvP());
        var classJobId = localPlayer.ClassJob.RowId;
        var casterRole = ResolveClassJobRole(classJobId);
        if (isPvP || !JobSkillClassifier.IsCombatRole(casterRole)) return;

        var actionType = (byte)thisPtr->CastActionType;
        var actionId = thisPtr->CastActionId;
        var elapsed = SanitizeNonNegative(thisPtr->CastTimeElapsed);
        var total = SanitizeNonNegative(thisPtr->CastTimeTotal);

        lock (gate)
        {
            activeResolveClassJobId = classJobId;
            activeResolveCasterRole = casterRole;
            if (castTracker.OnCastCancelled(
                actionType,
                actionId,
                elapsed,
                total,
                out var cancelActionId,
                out var cancelFamily,
                out var cancelElapsed,
                out var cancelTotal,
                resolveCastFamily))
            {
                EnqueueEventLocked(cancelActionId, cancelFamily, BlmActionEventKind.CastCancel, cancelElapsed, cancelTotal);
            }
        }
    }

    private void PollCastInfoResponseLocked(CastInfo* castInfo, uint classJobId, byte casterRole, bool isCombatJobPve, bool isPvP)
    {
        var globalSeq = castInfo->ResponseGlobalSequence;
        if (!polledResponseSeeded)
        {
            lastPolledResponseGlobalSeq = globalSeq;
            polledResponseSeeded = true;
            return;
        }
        if (globalSeq == 0 || globalSeq == lastPolledResponseGlobalSeq) return;
        lastPolledResponseGlobalSeq = globalSeq;
        if (isPvP || (byte)castInfo->ResponseActionType != BlmCatalog.ActionTypeAction) return;

        ProcessActionConfirmationLocked(
            castInfo->ResponseActionId,
            globalSeq,
            (ushort)castInfo->ResponseSourceSequence,
            classJobId,
            casterRole,
            isCombatJobPve,
            lastPosition);
    }

    private void ProcessActionConfirmationLocked(
        uint actionId,
        uint globalSequence,
        ushort sourceSequence,
        uint classJobId,
        byte casterRole,
        bool isCombatJobPve,
        Vector3 currentPosition)
    {
        if (actionId == 0) return;
        if (globalSequence != 0 && HasRecentGlobalSequenceLocked(globalSequence)) return;
        if (sourceSequence != 0 && HasRecentSourceKeyLocked(sourceSequence, actionId)) return;

        if (BlmCatalog.IsAutoAttack(actionId))
        {
            if (globalSequence != 0) RecordGlobalSequenceLocked(globalSequence);
            EnqueueEventLocked(actionId, BlmSkillFamily.None, BlmActionEventKind.MeleeStrike, 0f, 0f);
            return;
        }

        if (!isCombatJobPve) return;

        var family = ResolveActionFamilyLocked(actionId, classJobId, casterRole);
        if (family == BlmSkillFamily.None) return;

        if (globalSequence != 0) RecordGlobalSequenceLocked(globalSequence);
        if (sourceSequence != 0) RecordSourceKeyLocked(sourceSequence, actionId);

        if (castTracker.TryConfirmCast(actionId, sourceSequence, out var confirmedFamily, out var elapsed, out var total))
        {
            var resolvedConfirmed = confirmedFamily != BlmSkillFamily.None ? confirmedFamily : family;
            if (resolvedConfirmed == BlmSkillFamily.Warp)
                BeginWarpTrackingLocked(actionId, currentPosition);
            EnqueueEventLocked(actionId, resolvedConfirmed, BlmActionEventKind.CastSuccess, elapsed, total);
            return;
        }

        // Instant spell, weaponskill, trait/proc instant, or oGCD ability.
        if (family == BlmSkillFamily.Warp)
            BeginWarpTrackingLocked(actionId, currentPosition);

        EnqueueEventLocked(actionId, family, BlmActionEventKind.InstantCast, 0f, 0f);
    }

    private void BeginWarpTrackingLocked(uint actionId, Vector3 currentPosition)
    {
        warp = new WarpState
        {
            Active = true,
            Moving = false,
            ActionId = actionId,
            StartPosition = IsFinite(currentPosition) ? currentPosition : lastPosition,
            ElapsedSeconds = 0f,
            StillElapsedSeconds = 0f,
            DistanceMeters = 0f,
            PendingStartEdge = true,
        };
    }

    private byte ResolveClassJobRole(uint classJobId)
    {
        if (classJobId == 0) return 0;

        lock (gate)
        {
            if (classJobRoleCache.TryGetValue(classJobId, out var cached))
                return cached;

            byte role = 0;
            var sheet = Service.DataManager?.GetExcelSheet<LuminaClassJob>();
            if (sheet != null && sheet.TryGetRow(classJobId, out var row))
            {
                role = row.Role;
            }
            else if (BlmCatalog.IsBlackMageOrThaumaturge(classJobId))
            {
                role = JobSkillClassifier.RoleRangedOrCaster;
            }

            classJobRoleCache[classJobId] = role;
            return role;
        }
    }

    private BlmSkillFamily ResolveActiveCastFamilyLocked(uint actionId) =>
        ResolveActionFamilyLocked(actionId, activeResolveClassJobId, activeResolveCasterRole);

    private BlmSkillFamily ResolveActionFamilyLocked(uint actionId, uint classJobId, byte casterRole)
    {
        if (actionId == 0) return BlmSkillFamily.None;

        if (cachedActionClassJobId != classJobId)
        {
            actionFamilyCache.Clear();
            cachedActionClassJobId = classJobId;
        }

        if (actionFamilyCache.TryGetValue(actionId, out var cached))
            return cached;

        BlmSkillFamily family;
        var actionSheet = Service.DataManager?.GetExcelSheet<LuminaAction>();
        if (actionSheet != null && actionSheet.TryGetRow(actionId, out var row))
        {
            var meta = new ActionMetadata(
                ActionId: actionId,
                ActionCategory: (byte)Math.Min(row.ActionCategory.RowId, (uint)byte.MaxValue),
                Cast100ms: row.Cast100ms,
                Recast100ms: row.Recast100ms,
                CooldownGroup: row.CooldownGroup,
                CastType: row.CastType,
                EffectRange: row.EffectRange,
                Range: JobSkillClassifier.NormalizeWeaponRange(row.Range, classJobId),
                AttackType: JobSkillClassifier.NormalizeAttackType(row.AttackType.RowId),
                DeadTargetBehaviour: row.DeadTargetBehaviour,
                AffectsPosition: row.AffectsPosition,
                TargetArea: row.TargetArea,
                CanTargetHostile: row.CanTargetHostile,
                CanTargetSelf: row.CanTargetSelf,
                CanTargetParty: row.CanTargetParty,
                CanTargetAlly: row.CanTargetAlly,
                IsPvP: row.IsPvP,
                HasSelfStatus: row.StatusGainSelf.RowId != 0,
                CasterRole: casterRole);
            family = JobSkillClassifier.ClassifyAction(meta);
        }
        else if (JobSkillClassifier.TryGetExactSkillFamily(actionId, out var exact))
        {
            family = exact;
        }
        else
        {
            family = BlmSkillFamily.None;
        }

        actionFamilyCache[actionId] = family;
        return family;
    }

    private void UpdateCastTrackingLocked(
        uint classJobId,
        byte casterRole,
        bool isCombatJobPve,
        bool rawIsCasting,
        byte rawCastActionType,
        uint rawCastActionId,
        ushort rawSourceSeq,
        float rawCurrentCastTime,
        float rawTotalCastTime,
        float dt,
        out bool castingActive,
        out uint castingActionId,
        out BlmSkillFamily castingFamily,
        out float castFraction,
        out float castTotalSeconds)
    {
        activeResolveClassJobId = classJobId;
        activeResolveCasterRole = casterRole;
        castTracker.Update(
            isCombatJobPve,
            rawIsCasting,
            rawCastActionType,
            rawCastActionId,
            rawSourceSeq,
            rawCurrentCastTime,
            rawTotalCastTime,
            dt,
            out var emittedKind,
            out var emittedActionId,
            out var emittedFamily,
            out var emittedElapsed,
            out var emittedTotal,
            out castingActive,
            out castingActionId,
            out castingFamily,
            out castFraction,
            out castTotalSeconds,
            resolveCastFamily);

        if (emittedKind != BlmActionEventKind.None)
            EnqueueEventLocked(emittedActionId, emittedFamily, emittedKind, emittedElapsed, emittedTotal);
    }

    private void UpdateWarpTrackingLocked(
        Vector3 position,
        bool posFinite,
        bool discontinuity,
        float stepDistance,
        float dt,
        out bool warpJustStarted,
        out bool warpJustArrived,
        out float warpDistance,
        out uint warpActionId)
    {
        warpJustStarted = false;
        warpJustArrived = false;
        warpDistance = 0f;
        warpActionId = 0;

        if (!warp.Active) return;

        if (discontinuity && stepDistance > TeleportResetDistanceMeters)
        {
            // Cross-zone or >45m teleport is not an Aetherial Manipulation / Between the Lines dash.
            warp = default;
            return;
        }

        if (warp.PendingStartEdge)
        {
            warp.PendingStartEdge = false;
            warpJustStarted = true;
            if (posFinite && !IsFinite(warp.StartPosition))
                warp.StartPosition = position;
        }

        warp.ElapsedSeconds += dt;
        if (posFinite && IsFinite(warp.StartPosition))
            warp.DistanceMeters = Vector3.Distance(position, warp.StartPosition);

        var speed = dt > 1e-4f ? stepDistance / dt : 0f;
        if (!warp.Moving)
        {
            if (speed >= WarpMoveSpeedThreshold || stepDistance >= WarpMoveStepThreshold)
            {
                warp.Moving = true;
                warp.StillElapsedSeconds = 0f;
            }
            else if (warp.ElapsedSeconds >= WarpNoMoveTimeoutSeconds)
            {
                warpDistance = warp.DistanceMeters;
                warpActionId = warp.ActionId;
                warp = default;
                warpJustArrived = true;
                return;
            }
        }
        else
        {
            if (speed <= WarpStopSpeedThreshold)
            {
                warp.StillElapsedSeconds += dt;
                if (warp.StillElapsedSeconds >= WarpStopSettleSeconds)
                {
                    warpDistance = warp.DistanceMeters;
                    warpActionId = warp.ActionId;
                    warp = default;
                    warpJustArrived = true;
                    return;
                }
            }
            else
            {
                warp.StillElapsedSeconds = 0f;
            }
        }

        if (warp.ElapsedSeconds >= WarpMaxDurationSeconds)
        {
            warpDistance = warp.DistanceMeters;
            warpActionId = warp.ActionId;
            warp = default;
            warpJustArrived = true;
            return;
        }

        warpDistance = warp.DistanceMeters;
        warpActionId = warp.ActionId;
    }

    private void UpdateAirborneTrackingLocked(
        Vector3 position,
        bool posFinite,
        bool suppressAirborne,
        bool conditionJumping,
        float verticalVelocity,
        float dt,
        out bool isAirborne,
        out bool justTookOff,
        out bool justLanded,
        out float landingDropMeters)
    {
        isAirborne = false;
        justTookOff = false;
        justLanded = false;
        landingDropMeters = 0f;

        if (!posFinite || suppressAirborne)
        {
            prevAirborne = false;
            ledgeAirborne = false;
            ledgeFallTime = 0f;
            airPeakY = posFinite ? position.Y : 0f;
            ledgeStartY = airPeakY;
            return;
        }

        if (conditionJumping)
        {
            ledgeAirborne = false;
            ledgeFallTime = 0f;
            isAirborne = true;
        }
        else if (verticalVelocity < LedgeFallVelocityThreshold)
        {
            if (ledgeFallTime == 0f)
                ledgeStartY = lastPosition.Y;
            ledgeFallTime += dt;
            if (ledgeFallTime >= LedgeFallMinDurationSeconds && (ledgeStartY - position.Y) >= LedgeFallMinDropMeters)
                ledgeAirborne = true;
            isAirborne = ledgeAirborne;
        }
        else
        {
            ledgeFallTime = 0f;
            ledgeAirborne = false;
            isAirborne = false;
        }

        if (isAirborne)
        {
            if (!prevAirborne)
            {
                justTookOff = true;
                airPeakY = MathF.Max(position.Y, ledgeStartY);
            }
            else
            {
                airPeakY = MathF.Max(airPeakY, position.Y);
            }
        }
        else if (prevAirborne)
        {
            justLanded = true;
            landingDropMeters = MathF.Max(0f, airPeakY - position.Y);
            airPeakY = position.Y;
        }
        else
        {
            airPeakY = position.Y;
            ledgeStartY = position.Y;
        }

        prevAirborne = isAirborne;
    }

    private void EnqueueEventLocked(
        uint actionId,
        BlmSkillFamily family,
        BlmActionEventKind kind,
        float elapsedSeconds,
        float totalCastSeconds)
    {
        if (pendingEvents.Count >= MaxPendingEvents)
            pendingEvents.Dequeue();

        nextEventSequence++;
        if (nextEventSequence == 0) nextEventSequence = 1;
        pendingEvents.Enqueue(new BlmActionEvent(
            nextEventSequence,
            actionId,
            family,
            kind,
            SanitizeNonNegative(elapsedSeconds),
            SanitizeNonNegative(totalCastSeconds)));
    }

    private void PromoteNextEventLocked(uint frame)
    {
        if (pendingEvents.Count == 0) return;
        latestEvent = pendingEvents.Dequeue();
        latestEventFrame = frame;
    }

    private bool HasRecentGlobalSequenceLocked(uint globalSequence)
    {
        for (var i = 0; i < recentGlobalSequences.Length; i++)
            if (recentGlobalSequences[i] == globalSequence)
                return true;
        return false;
    }

    private void RecordGlobalSequenceLocked(uint globalSequence)
    {
        recentGlobalSequences[globalSeqRingCursor] = globalSequence;
        globalSeqRingCursor = (globalSeqRingCursor + 1) % recentGlobalSequences.Length;
    }

    private static ulong MakeSourceKey(ushort sourceSequence, uint actionId) =>
        ((ulong)sourceSequence << 32) | actionId;

    private bool HasRecentSourceKeyLocked(ushort sourceSequence, uint actionId)
    {
        var key = MakeSourceKey(sourceSequence, actionId);
        for (var i = 0; i < recentSourceKeys.Length; i++)
            if (recentSourceKeys[i] == key)
                return true;
        return false;
    }

    private void RecordSourceKeyLocked(ushort sourceSequence, uint actionId)
    {
        recentSourceKeys[sourceKeyRingCursor] = MakeSourceKey(sourceSequence, actionId);
        sourceKeyRingCursor = (sourceKeyRingCursor + 1) % recentSourceKeys.Length;
    }

    private void ResetActorTrackingLocked()
    {
        trackedActor = 0;
        hasActorSample = false;
        lastPosition = Vector3.Zero;
        prevWeaponDrawn = false;
        prevAirborne = false;
        airPeakY = 0f;
        ledgeFallTime = 0f;
        ledgeStartY = 0f;
        ledgeAirborne = false;
        polledResponseSeeded = false;
        lastPolledResponseGlobalSeq = 0;
        castTracker.Reset();
        warp = default;
    }

    private void ReportDetourFault(Exception ex, string hookName)
    {
        if (detourFaultLogged) return;
        detourFaultLogged = true;
        Service.Log.Warning(ex, $"POV+ immersive signal observer encountered an error in {hookName}; continuing safely.");
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    private static float SanitizeNonNegative(float value) =>
        float.IsFinite(value) && value > 0f ? value : 0f;

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;

        try { actionEffectHook?.Disable(); } catch { }
        try { actionEffectHook?.Dispose(); } catch { }
        actionEffectHook = null;

        try { castCancelledHook?.Disable(); } catch { }
        try { castCancelledHook?.Dispose(); } catch { }
        castCancelledHook = null;

        lock (gate)
        {
            ResetActorTrackingLocked();
            pendingEvents.Clear();
            actionFamilyCache.Clear();
            classJobRoleCache.Clear();
            cachedActionClassJobId = 0;
        }
    }
}
