using System;
using System.Numerics;

namespace PovPlus;

// Pure-math dual-view motion engine for base movement, auto-attacks
// and 12 combat PvE skill families (9 BLM curves + MeleeCombo / MeleeAoe / Heal).
// Outputs a world-space pivot offset (meters) and a render-only footstep
// rotation (radians). Never reads or writes the game's camera itself.
internal sealed class BlmMotionEngine
{
    internal const float ThirdPersonReferenceDepthMeters = ThirdPersonFraming.ReferenceDepthMeters;
    internal const float ShoulderReferenceDepthMeters = 3.07f;
    internal const float MinScreenScale = 0.45f;
    internal const float MaxScreenScale = 2.50f;
    internal const float VisibilityGain = 1.05f;
    internal const float ReferenceHalfFovRadians = 27f * MathF.PI / 180f;
    internal const float ThirdPersonHardLimitMeters = 0.200f;
    internal const float ShoulderHardLimitMeters = 0.130f;
    internal const float ThirdPersonBaseLimitMeters = 0.080f;
    internal const float ShoulderBaseLimitMeters = 0.050f;
    internal const float SoftCapKneeFraction = 0.56f;
    internal const float ActiveTurnMultiplier = 0.45f;
    internal const float BlmTurnAttenuateTauSeconds = 0.110f;
    internal const float BlmTurnRecoverTauSeconds = 0.180f;
    internal const float DisplayYawSnapTauSeconds = 0.065f;
    internal const float MaxTransientInvalidHeadSeconds = 0.15f;

    private const float StationarySpeedThreshold = 0.20f;
    private const float GaitFullSpeedThreshold = 0.80f;
    private const float HoldOffsetThresholdMeters = 0.015f;
    private const float PostMoveMoveBlendThreshold = 0.25f;
    private const float PostMoveSettleDurationSeconds = 1.2f;
    private const float NeutralSettleTauSeconds = 0.35f;
    private const float NeutralStableTauSeconds = 1.4f;
    private const float StableHeadSpeedThreshold = 0.025f;
    private const float DeepCrouchDropThresholdMeters = 0.045f;
    private const float GaitCenterTauSeconds = 0.34f;
    private const float GaitCenterTransitionTauSeconds = 0.055f;
    private const float MoveBlendEnterTauSeconds = 0.130f;
    private const float MoveBlendExitTauSeconds = 0.085f;
    private const float DisplayYawSnapThresholdRadians = 0.25f;
    private const float DisplayYawSnapT95Seconds = 3f * DisplayYawSnapTauSeconds;
    private const float DisplayYawSnapEpsilonRadians = 0.005f;
    private const float MaxYawRateInputRadiansPerSecond = 12f;
    private const float TurnSuppressAttackTauSeconds = 0.055f;
    private const float TurnSuppressRecoverTauSeconds = 0.080f;
    private const float VelocityFastTauSeconds = 0.040f;
    private const float VelocitySlowTauSeconds = 0.220f;
    private const float LocalVelTauSeconds = 0.035f;
    private const float YawRateTauSeconds = 0.040f;
    private const float AirborneEnterTauSeconds = 0.045f;
    private const float AirborneExitTauSeconds = 0.080f;
    private const float DepthAttenAttackTauSeconds = 0.030f;
    private const float DepthAttenRecoverTauSeconds = 0.060f;
    private const float SlidecastGraceSeconds = 0.25f;
    private const float WarpMaxStepMeters = 35f;
    private const float WarpMaxDurationSeconds = 1.10f;
    private const float LandingRefractorySeconds = 0.15f;
    private const float HighDropReferenceHeightMeters = 1.0f;
    private const float HighDropFullHeightSpanMeters = 1.85f;
    private const float HighDropMaxExtraGain = 0.38f;
    private const float FreeFallTriggerSpeed = -2.2f;
    private const float FreeFallArrestSpeed = -0.6f;
    private const float FreeFallMinDuration = 0.12f;
    private const float FreeFallMinDropMeters = 0.45f;
    private const float BaseCombatThirdPersonMultiplier = 0.55f;
    private const float BaseCombatShoulderMultiplier = 0.65f;
    private const float SkillCombatMultiplier = 0.92f;
    private const float ChargeCarryDecaySeconds = 0.08f;
    private const float CombatFadeSeconds = 0.12f;
    private const float ZeroSnapEpsilon = 1e-6f;
    private const int RecentSequenceCapacity = 8;

    private static readonly float TanReferenceHalfFov = MathF.Tan(ReferenceHalfFovRadians);

    private bool initialized;
    private uint lastFrame;
    private nint lastActorId;
    private nint lastSkeletonId;
    private Vector3 lastLogicalRoot;
    private Vector3 lastLocalHead;
    private float lastYaw;
    private float invalidHeadElapsed;
    private bool lastWeaponDrawn;
    private bool wasJumping;
    private float lastCastFraction;

    // Neutral posture baseline (frozen on sustained deep hold) and independent gait center.
    private Vector3 neutralBaseline;
    private Vector3 gaitCenter;
    private bool wasMoving;
    private float postMoveSettleRemaining;
    private Vector3 breatheOut;
    private Vector3 breatheMid;
    private const float StrideGain = 2.4f;
    private const float PitchLimit = 0.36f * MathF.PI / 180f;
    private const float RollLimit = 0.30f * MathF.PI / 180f;
    internal Vector2 GaitAngles { get; private set; }
    private Vector3 gaitOut;
    private Vector3 gaitMid;
    private Vector3 changeOut;
    private Vector3 changeMid;

    // Kinematics state.
    private Vector2 worldVelFast;
    private Vector2 worldVelSlow;
    private Vector3 smoothLocalVel;
    private float smoothYawRate;
    private float smoothMoveBlend;
    private float displayYaw;
    private float displayYawLag;
    private float displayYawLagMid;
    private bool yawSnapSmoothing;
    private float smoothTurnLateralSuppress = 1f;
    private float airborneWeight;
    private float warpMuteWeight;

    // Weapon draw/sheathe pulse.
    private bool drawPulseActive;
    private float drawPulseElapsed;
    private float drawPulseSign;
    private Vector3 drawCarryStart;
    private float drawCarryDuration;
    private Vector3 lastDrawOffset;

    // Jump & landing state.
    private float peakAirY;
    private bool freeFalling;
    private float freeFallElapsed;
    private float landingRefractory;
    private bool takeoffPulseActive;
    private float takeoffPulseElapsed;
    private bool landingPulseActive;
    private float landingPulseElapsed;
    private float landingDropScale;
    private Vector3 landingCarryStart;
    private Vector3 lastLandingOffset;

    // Melee strike pulse.
    private bool strikePulseActive;
    private float strikePulseElapsed;
    private Vector3 strikeCarryStart;
    private Vector3 lastStrikeOffset;
    private Vector3 combatFadeStart;
    private float combatFadeRemaining;

    // BLM cast charge state.
    private bool chargeActive;
    private bool chargeReleasing;
    private float castPendingElapsed;
    private bool suppressCastUntilReset;
    private uint suppressedCastActionId;
    private float suppressedCastFraction;
    private BlmSkillFamily chargeFamily;
    private float chargeValue;
    private float chargeCarryStart;
    private float chargeCarryElapsed;
    private float chargeReleaseStartValue;
    private float chargeReleaseElapsed;
    private float chargeReleaseDuration;

    // BLM skill release envelope with smooth handoff carry.
    private bool skillReleaseActive;
    private BlmSkillFamily skillReleaseFamily;
    private float skillReleaseElapsed;
    private float skillReleasePowerScale;
    private Vector3 skillCarryStart;
    private float skillCarryDuration;
    private Vector3 lastSkillReleaseOffset;

    // BLM Warp tracking state.
    private bool warpActive;
    private bool warpMoveSeen;
    private Vector3 warpStartPos;
    private float warpElapsed;
    private float warpTotalDistance;
    private float warpPeakSpeed;
    private float warpSlowElapsed;

    // Event deduplication (zero-allocation fixed ring for resolved sequences).
    private uint lastConsumedSeq;
    private BlmActionEventKind lastConsumedKind;
    private uint lastStrikeSeq;
    private readonly uint[] recentResolvedSkillSeqs = new uint[RecentSequenceCapacity];
    private int recentResolvedSkillCursor;

    // Context weights.
    private float turnWeight = 1f;
    private float baseCombatWeight = 1f;
    private float skillCombatWeight = 1f;
    private float enableWeight;
    private float depthWeight = 1f;

    private Vector3 cachedWorldOffset;

    internal bool IsActive => initialized && (enableWeight > 0f || cachedWorldOffset != Vector3.Zero || GaitAngles != Vector2.Zero);
    internal bool IsWarpTracking => warpActive;
    internal float CurrentTurnWeight => turnWeight;
    internal int SkillReleaseCount { get; private set; }
    internal int LandingPulseCount { get; private set; }

    public void Reset()
    {
        initialized = false;
        lastFrame = 0;
        lastActorId = 0;
        lastSkeletonId = 0;
        lastLogicalRoot = Vector3.Zero;
        lastLocalHead = Vector3.Zero;
        lastYaw = 0f;
        invalidHeadElapsed = 0f;
        lastWeaponDrawn = false;
        wasJumping = false;
        lastCastFraction = 0f;

        neutralBaseline = Vector3.Zero;
        gaitCenter = Vector3.Zero;
        wasMoving = false;
        postMoveSettleRemaining = 0f;
        breatheOut = Vector3.Zero;
        breatheMid = Vector3.Zero;
        GaitAngles = Vector2.Zero;
        gaitOut = Vector3.Zero;
        gaitMid = Vector3.Zero;
        changeOut = Vector3.Zero;
        changeMid = Vector3.Zero;

        worldVelFast = Vector2.Zero;
        worldVelSlow = Vector2.Zero;
        smoothLocalVel = Vector3.Zero;
        smoothYawRate = 0f;
        smoothMoveBlend = 0f;
        displayYaw = 0f;
        displayYawLag = 0f;
        displayYawLagMid = 0f;
        yawSnapSmoothing = false;
        smoothTurnLateralSuppress = 1f;
        airborneWeight = 0f;
        warpMuteWeight = 0f;

        drawPulseActive = false;
        drawPulseElapsed = 0f;
        drawPulseSign = 0f;
        drawCarryStart = Vector3.Zero;
        drawCarryDuration = 0f;
        lastDrawOffset = Vector3.Zero;

        peakAirY = 0f;
        freeFalling = false;
        freeFallElapsed = 0f;
        landingRefractory = 0f;
        takeoffPulseActive = false;
        takeoffPulseElapsed = 0f;
        landingPulseActive = false;
        landingPulseElapsed = 0f;
        landingDropScale = 1f;
        landingCarryStart = Vector3.Zero;
        lastLandingOffset = Vector3.Zero;

        combatFadeStart = Vector3.Zero;
        combatFadeRemaining = 0f;
        ClearSkillState();

        lastConsumedSeq = 0;
        lastConsumedKind = BlmActionEventKind.None;
        lastStrikeSeq = 0;
        Array.Clear(recentResolvedSkillSeqs);
        recentResolvedSkillCursor = 0;

        turnWeight = 1f;
        baseCombatWeight = 1f;
        skillCombatWeight = 1f;
        enableWeight = 0f;
        depthWeight = 1f;

        cachedWorldOffset = Vector3.Zero;
        SkillReleaseCount = 0;
        LandingPulseCount = 0;
    }

    public Vector3 Update(BlmMotionSample sample, BlmMotionSettings settings, bool shoulder, float deltaTime)
    {
        if (!IsFinite(sample.LogicalRoot) ||
            !float.IsFinite(deltaTime) ||
            deltaTime > ImmersiveCameraMotion.MaxDeltaTimeSeconds)
        {
            Reset();
            return Vector3.Zero;
        }

        var rawRelWorld = sample.HeadWorld - sample.DrawnRoot;
        var yawCandidate = ResolveYaw(sample.ModelYaw, sample.CharacterYaw);
        var headSampleValid = sample.Valid &&
                              IsFinite(sample.DrawnRoot) &&
                              IsFinite(sample.HeadWorld) &&
                              IsFinite(rawRelWorld) &&
                              float.IsFinite(yawCandidate);

        if (initialized && sample.ActorId != lastActorId)
        {
            Reset();
            return Vector3.Zero;
        }

        if (initialized && headSampleValid && sample.SkeletonId != lastSkeletonId)
        {
            Reset();
            return Vector3.Zero;
        }

        if (initialized && sample.Frame == lastFrame)
            return cachedWorldOffset;

        if (!headSampleValid && (!initialized || deltaTime <= 0f))
        {
            Reset();
            return Vector3.Zero;
        }

        var skillsEnabled = ImmersiveMotionRouter.NormalizeMode(settings.Mode) == ImmersiveAlgorithmMode.BasePlusBlm
                            && sample.IsCombatJobPve;
        var incomingWarpEvent = skillsEnabled && IsFreshWarpEvent(sample.LatestEvent);

        if (initialized)
        {
            var allowWarpStep = warpActive || incomingWarpEvent;
            var maxStep = allowWarpStep
                ? WarpMaxStepMeters
                : MathF.Max(ImmersiveCameraMotion.TeleportMinDistanceMeters,
                    ImmersiveCameraMotion.TeleportSpeedMetersPerSecond * MathF.Max(0f, deltaTime));
            var rootStepSq = Vector3.DistanceSquared(sample.LogicalRoot, lastLogicalRoot);
            if (!float.IsFinite(rootStepSq) || rootStepSq > maxStep * maxStep)
            {
                Reset();
                return Vector3.Zero;
            }
        }

        if (deltaTime <= 0f)
            return cachedWorldOffset;

        float yaw;
        Vector3 localHead;
        if (headSampleValid)
        {
            invalidHeadElapsed = 0f;
            yaw = yawCandidate;
            localHead = ImmersiveCameraMotion.ToCharacterLocal(rawRelWorld, yaw);
        }
        else
        {
            invalidHeadElapsed += deltaTime;
            if (invalidHeadElapsed > MaxTransientInvalidHeadSeconds + 1e-5f)
            {
                Reset();
                return Vector3.Zero;
            }
            yaw = lastYaw;
            localHead = lastLocalHead;
        }

        var screenScale = ScreenScale(sample.ActualZoom, sample.VerticalFovRadians, shoulder);
        var softnessScale = SoftnessScale(settings.SoftnessMs);

        var turnTarget = (settings.AttenuateOnTurn && sample.ActivelyTurningCamera) ? ActiveTurnMultiplier : 1f;
        var baseCombatTarget = (settings.AttenuateInCombat && sample.InCombat)
            ? (shoulder ? BaseCombatShoulderMultiplier : BaseCombatThirdPersonMultiplier)
            : 1f;
        var skillCombatTarget = (settings.AttenuateInCombat && sample.InCombat) ? SkillCombatMultiplier : 1f;
        var activeAllowed = sample.Enabled && !sample.Suspended && !sample.IsMountedOrFlying && !sample.IsSwimming;
        var enableTarget = activeAllowed ? 1f : 0f;
        var depthTarget = DepthAttenuationTarget(sample.RigLagMeters, sample.SpeedZoomRate);

        if (!initialized)
        {
            initialized = true;
            lastFrame = sample.Frame;
            lastActorId = sample.ActorId;
            lastSkeletonId = sample.SkeletonId;
            lastLogicalRoot = sample.LogicalRoot;
            lastLocalHead = localHead;
            lastYaw = yaw;
            smoothMoveBlend = 0f;
            displayYaw = yaw;
            displayYawLag = 0f;
            displayYawLagMid = 0f;
            yawSnapSmoothing = false;
            smoothTurnLateralSuppress = 1f;
            wasMoving = false;
            postMoveSettleRemaining = 0f;
            lastWeaponDrawn = sample.IsWeaponDrawn;
            wasJumping = sample.IsJumping;
            peakAirY = sample.LogicalRoot.Y;
            neutralBaseline = localHead;
            gaitCenter = localHead;
            turnWeight = turnTarget;
            baseCombatWeight = baseCombatTarget;
            skillCombatWeight = skillCombatTarget;
            enableWeight = enableTarget;
            depthWeight = depthTarget;
            cachedWorldOffset = Vector3.Zero;
            if (sample.LatestEvent.Sequence != 0)
            {
                lastConsumedSeq = sample.LatestEvent.Sequence;
                lastConsumedKind = sample.LatestEvent.Kind;
            }
            return Vector3.Zero;
        }

        // Update context smoothing weights.
        var turnTau = turnTarget < turnWeight
            ? BlmTurnAttenuateTauSeconds
            : BlmTurnRecoverTauSeconds;
        turnWeight = ImmersiveCameraMotion.ApproachExponential(turnWeight, turnTarget, deltaTime, turnTau);
        baseCombatWeight = ImmersiveCameraMotion.ApproachExponential(
            baseCombatWeight, baseCombatTarget, deltaTime, ImmersiveCameraMotion.CombatTransitionTauSeconds);
        skillCombatWeight = ImmersiveCameraMotion.ApproachExponential(
            skillCombatWeight, skillCombatTarget, deltaTime, ImmersiveCameraMotion.CombatTransitionTauSeconds);
        var enableTau = enableTarget > enableWeight
            ? ImmersiveCameraMotion.EnableFadeInTauSeconds
            : ImmersiveCameraMotion.EnableFadeOutTauSeconds;
        enableWeight = ImmersiveCameraMotion.ApproachExponential(enableWeight, enableTarget, deltaTime, enableTau);
        var depthTau = depthTarget < depthWeight ? DepthAttenAttackTauSeconds : DepthAttenRecoverTauSeconds;
        depthWeight = ImmersiveCameraMotion.ApproachExponential(depthWeight, depthTarget, deltaTime, depthTau);

        // Step 1: Process discrete action events (MeleeStrike + combat PvE skill events).
        ProcessEvents(sample, settings, skillsEnabled, shoulder, softnessScale);

        // Step 2: Kinematics extraction & warp tracking.
        var rootDelta = sample.LogicalRoot - lastLogicalRoot;
        var worldVel = rootDelta / deltaTime;
        var stepSpeed = rootDelta.Length() / deltaTime;

        UpdateWarpTracking(sample, settings, skillsEnabled, shoulder, softnessScale, localHead, stepSpeed, deltaTime);

        var localVel = ImmersiveCameraMotion.ToCharacterLocal(worldVel, yaw);
        if (warpActive)
        {
            worldVelFast = Vector2.Zero;
            worldVelSlow = Vector2.Zero;
            smoothLocalVel = Vector3.Zero;
        }
        else
        {
            var horizWorldVel = new Vector2(worldVel.X, worldVel.Z);
            var fastAlpha = 1f - MathF.Exp(-deltaTime / VelocityFastTauSeconds);
            var slowAlpha = 1f - MathF.Exp(-deltaTime / VelocitySlowTauSeconds);
            worldVelFast = Vector2.Lerp(worldVelFast, horizWorldVel, fastAlpha);
            worldVelSlow = Vector2.Lerp(worldVelSlow, horizWorldVel, slowAlpha);
            var localAlpha = 1f - MathF.Exp(-deltaTime / LocalVelTauSeconds);
            smoothLocalVel = Vector3.Lerp(smoothLocalVel, localVel, localAlpha);
        }

        var dYaw = FirstPersonMath.Wrap(yaw - lastYaw);
        var clampedYawRate = Math.Clamp(dYaw / deltaTime, -MaxYawRateInputRadiansPerSecond, MaxYawRateInputRadiansPerSecond);
        smoothYawRate = ImmersiveCameraMotion.ApproachExponential(smoothYawRate, clampedYawRate, deltaTime, YawRateTauSeconds);

        var yawJump = MathF.Abs(FirstPersonMath.Wrap(yaw - displayYaw));
        var freshYawSnap = MathF.Abs(dYaw) > DisplayYawSnapThresholdRadians;
        if (freshYawSnap || (!yawSnapSmoothing && yawJump > DisplayYawSnapThresholdRadians))
        {
            displayYawLag = FirstPersonMath.Wrap(displayYaw - yaw);
            displayYawLagMid = displayYawLag;
            yawSnapSmoothing = true;
        }
        else if (yawSnapSmoothing)
        {
            displayYawLag = FirstPersonMath.Wrap(displayYaw - yaw);
            displayYawLagMid = FirstPersonMath.Wrap(displayYawLagMid - dYaw);
        }

        if (yawSnapSmoothing)
        {
            ImmersiveCameraMotion.AdvanceCriticallyDamped(
                ref displayYawLag, ref displayYawLagMid, 0f, deltaTime, DisplayYawSnapT95Seconds, DisplayYawSnapT95Seconds);
            displayYaw = FirstPersonMath.Wrap(yaw + displayYawLag);
            if (MathF.Abs(displayYawLag) + MathF.Abs(displayYawLagMid) < DisplayYawSnapEpsilonRadians)
            {
                displayYaw = yaw;
                displayYawLag = 0f;
                displayYawLagMid = 0f;
                yawSnapSmoothing = false;
            }
        }
        else
        {
            displayYaw = yaw;
        }

        var horizSpeed = MathF.Sqrt(smoothLocalVel.X * smoothLocalVel.X + smoothLocalVel.Z * smoothLocalVel.Z);
        var moveBlend = SmoothStep5((horizSpeed - StationarySpeedThreshold) / (GaitFullSpeedThreshold - StationarySpeedThreshold));
        var moveBlendTau = moveBlend > smoothMoveBlend ? MoveBlendEnterTauSeconds : MoveBlendExitTauSeconds;
        smoothMoveBlend = ImmersiveCameraMotion.ApproachExponential(smoothMoveBlend, moveBlend, deltaTime, moveBlendTau);

        var lowSpeedFactor = 1f - SmoothStep5((horizSpeed - 0.15f) / 0.35f);
        var highYawFactor = SmoothStep5((MathF.Abs(smoothYawRate) - 0.35f) / 0.85f);
        var inPlaceTurnWeight = lowSpeedFactor * highYawFactor;
        var turnLateralSuppressTarget = 1f - 0.88f * inPlaceTurnWeight;
        var suppressTau = turnLateralSuppressTarget < smoothTurnLateralSuppress
            ? TurnSuppressAttackTauSeconds
            : TurnSuppressRecoverTauSeconds;
        smoothTurnLateralSuppress = ImmersiveCameraMotion.ApproachExponential(
            smoothTurnLateralSuppress, turnLateralSuppressTarget, deltaTime, suppressTau);
        var turnLateralSuppress = smoothTurnLateralSuppress;

        // Step 3: Jump / airborne / landing channel.
        var jumpOffset = UpdateJumpChannel(sample, worldVel.Y, shoulder, softnessScale, deltaTime);
        var isAirborne = sample.IsJumping || freeFalling;
        var airTau = isAirborne ? AirborneEnterTauSeconds : AirborneExitTauSeconds;
        airborneWeight = ImmersiveCameraMotion.ApproachExponential(airborneWeight, isAirborne ? 1f : 0f, deltaTime, airTau);
        warpMuteWeight = warpActive
            ? 1f
            : ImmersiveCameraMotion.ApproachExponential(warpMuteWeight, 0f, deltaTime, 0.04f);
        var groundFactor = (1f - airborneWeight) * (1f - warpMuteWeight);

        // Steps 4–5: Auto-attacks and skill effects share one combat feedback switch.
        // Fade from the last displayed pose so switching off during wind-up cannot
        // produce another peak. Preserve a running fade if the switch is toggled again.
        if (!skillsEnabled && (strikePulseActive || chargeActive || chargeReleasing || skillReleaseActive || suppressCastUntilReset))
        {
            combatFadeStart = CombatFadeOffset + lastStrikeOffset + ChargeOffset + lastSkillReleaseOffset;
            combatFadeRemaining = CombatFadeSeconds;
            ClearSkillState();
        }
        combatFadeRemaining = MathF.Max(0f, combatFadeRemaining - deltaTime);
        var combatOffset = CombatFadeOffset;
        if (skillsEnabled)
        {
            combatOffset += UpdateSkillChannel(sample, settings, shoulder, softnessScale, deltaTime);
            combatOffset += UpdateStrikeChannel(shoulder, softnessScale, deltaTime);
        }

        // Step 6: Neutral baseline (frozen on sustained deep hold) & independent gait center.
        var impactBusy = landingPulseActive || strikePulseActive || skillReleaseActive || isAirborne || warpActive;
        var inPlaceTurning = inPlaceTurnWeight > 0.25f || yawSnapSmoothing;
        var horizWorldVelNow = warpActive ? Vector2.Zero : new Vector2(worldVel.X, worldVel.Z);
        var velChangeMag = (horizWorldVelNow - worldVelSlow).Length();
        UpdateBaselines(localHead, localHead - lastLocalHead, horizSpeed, moveBlend, smoothMoveBlend, velChangeMag, impactBusy, inPlaceTurning, deltaTime);

        // Step 7: Breathe & sustained hold posture + weapon draw/sheathe pulse.
        var breatheOffset = UpdateBreatheChannel(
            sample, localHead, smoothMoveBlend, groundFactor, turnLateralSuppress, shoulder, softnessScale, deltaTime);

        // Step 8: Directional low-lag gait channel.
        var decelExcess = worldVelSlow.Length() - horizWorldVelNow.Length();
        var decelSuppress = 1f - 0.70f * SmoothStep5((decelExcess - 0.25f) / 1.40f);
        var gaitOffset = UpdateGaitChannel(
            localHead, horizSpeed, smoothMoveBlend * decelSuppress, groundFactor, turnLateralSuppress, shoulder, softnessScale, deltaTime);

        // Step 9: Start / stop / reversal inertia channel.
        var changeOffset = UpdateChangeChannel(
            displayYaw, groundFactor, turnLateralSuppress, shoulder, softnessScale, deltaTime);

        // Step 10: Combine channels, convert to world space, apply depth anti-duplication, soft-knee cap & context weights.
        var styleMul = StyleGain(settings.Style);
        var strengthPercent = float.IsFinite(settings.StrengthPercent)
            ? Math.Clamp(settings.StrengthPercent, ImmersiveMotionDefaults.MinStrengthPercent, ImmersiveMotionDefaults.MaxStrengthPercent)
            : ImmersiveMotionDefaults.DefaultStrengthPercent;
        var userGain = styleMul * (strengthPercent / 100f);

        Vector3 worldOffset;
        if (userGain <= 0f || enableWeight <= 0f)
        {
            GaitAngles = Vector2.Zero;
            worldOffset = Vector3.Zero;
        }
        else
        {
            // Bring the extra response in after the initial posture change. Rapid
            // taps, braking and takeoff should not amplify the whole body lean.
            var strideWeight = SmoothStep5((smoothMoveBlend - 0.30f) / 0.60f) * groundFactor * decelSuppress;
            UpdateGaitAngles(gaitOffset, strideWeight * userGain * baseCombatWeight * enableWeight * turnWeight,
                displayYaw, sample.CameraYaw, shoulder, softnessScale, deltaTime);
            var stride = gaitOffset * float.Lerp(1f, StrideGain, strideWeight);
            var baseLocal = (breatheOffset + stride + changeOffset + jumpOffset) * baseCombatWeight;
            var skillLocal = combatOffset * skillCombatWeight;
            var combinedLocal = (baseLocal + skillLocal) * (userGain * VisibilityGain * screenScale);

            var worldPreDepth = ImmersiveCameraMotion.FromCharacterLocal(combinedLocal, displayYaw);
            var depthYaw = float.IsFinite(sample.CameraYaw) ? sample.CameraYaw : displayYaw;
            var worldPostDepth = ApplyCameraDepthAttenuation(worldPreDepth, depthYaw, depthWeight);

            var limit = SoftCapLimit(screenScale, shoulder, userGain);
            var capped = SoftCap(worldPostDepth, limit);
            worldOffset = capped * (enableWeight * turnWeight);

            if (!IsFinite(worldOffset))
            {
                Reset();
                return Vector3.Zero;
            }
            if (worldOffset.LengthSquared() < ZeroSnapEpsilon * ZeroSnapEpsilon)
                worldOffset = Vector3.Zero;
        }

        lastFrame = sample.Frame;
        lastActorId = sample.ActorId;
        if (headSampleValid)
            lastSkeletonId = sample.SkeletonId;
        lastLogicalRoot = sample.LogicalRoot;
        lastLocalHead = localHead;
        lastYaw = yaw;
        lastWeaponDrawn = sample.IsWeaponDrawn;
        wasJumping = sample.IsJumping;
        lastCastFraction = float.IsFinite(sample.CastFraction) ? Math.Clamp(sample.CastFraction, 0f, 1f) : 0f;
        cachedWorldOffset = worldOffset;
        return worldOffset;
    }

    internal static float StyleGain(ImmersiveMotionStyle style) => style switch
    {
        ImmersiveMotionStyle.Gentle => 0.55f,
        ImmersiveMotionStyle.Natural => 1.00f,
        ImmersiveMotionStyle.Strong => 1.80f,
        _ => 1.00f,
    };

    internal static float SmoothStep5(float u)
    {
        if (!float.IsFinite(u) || u <= 0f)
            return 0f;
        if (u >= 1f)
            return 1f;
        return u * u * u * (10f + u * (-15f + 6f * u));
    }

    internal static float ImpulseEnvelope(float elapsed, float peak, float stay, float release)
    {
        if (!float.IsFinite(elapsed) || elapsed <= 0f)
            return 0f;

        var rise = float.IsFinite(peak) && peak > 0f ? SmoothStep5(elapsed / peak) : 1f;
        var hold = float.IsFinite(stay) && stay > 0f ? stay : 0f;
        var peakEnd = (float.IsFinite(peak) && peak > 0f ? peak : 0f) + hold;

        float fall;
        if (elapsed <= peakEnd)
            fall = 1f;
        else if (!float.IsFinite(release) || release <= 0f)
            fall = 0f;
        else
            fall = 1f - SmoothStep5((elapsed - peakEnd) / release);

        return rise * fall;
    }

    internal static float ScreenScale(float actualZoom, float verticalFovRadians, bool shoulder)
    {
        if (!float.IsFinite(actualZoom) || actualZoom <= 0.05f ||
            !float.IsFinite(verticalFovRadians) || verticalFovRadians <= 0.05f || verticalFovRadians >= MathF.PI - 0.05f)
            return 1f;

        var refDepth = shoulder ? ShoulderReferenceDepthMeters : ThirdPersonReferenceDepthMeters;
        var tanHalf = MathF.Tan(verticalFovRadians * 0.5f);
        if (!float.IsFinite(tanHalf) || tanHalf <= 0f)
            return 1f;

        var raw = (actualZoom / refDepth) * (tanHalf / TanReferenceHalfFov);
        return float.IsFinite(raw) ? Math.Clamp(raw, MinScreenScale, MaxScreenScale) : 1f;
    }

    internal static float SoftCapLimit(float screenScale, bool shoulder) =>
        SoftCapLimit(screenScale, shoulder, 1f);

    internal static float SoftCapLimit(float screenScale, bool shoulder, float userGain)
    {
        var s = float.IsFinite(screenScale) && screenScale > 0f ? screenScale : 1f;
        var hard = shoulder ? ShoulderHardLimitMeters : ThirdPersonHardLimitMeters;
        var baseLimit = shoulder ? ShoulderBaseLimitMeters : ThirdPersonBaseLimitMeters;
        var gainScale = float.IsFinite(userGain) ? Math.Clamp(userGain, 0.5f, 2.5f) : 1f;
        return MathF.Min(hard, baseLimit * s * MathF.Max(1f, gainScale));
    }

    internal static Vector3 SoftCap(Vector3 value, float limit)
    {
        if (!IsFinite(value) || !float.IsFinite(limit) || limit <= 0f)
            return Vector3.Zero;

        var lenSq = value.LengthSquared();
        if (!float.IsFinite(lenSq))
        {
            var maxComp = MathF.Max(MathF.Abs(value.X), MathF.Max(MathF.Abs(value.Y), MathF.Abs(value.Z)));
            if (maxComp <= 0f || !float.IsFinite(maxComp))
                return Vector3.Zero;
            var scaled = value / maxComp;
            var scaledLen = scaled.Length();
            return scaledLen > 0f ? scaled * (limit / scaledLen) : Vector3.Zero;
        }

        if (lenSq < 1e-20f)
            return value;

        var len = MathF.Sqrt(lenSq);
        var knee = SoftCapKneeFraction * limit;
        if (len <= knee)
            return value;

        var span = limit - knee;
        if (span <= 0f)
            return value * (limit / len);

        var cappedLen = MathF.Min(limit, knee + span * MathF.Tanh((len - knee) / span));
        return value * (cappedLen / len);
    }

    internal static float DepthAttenuationTarget(float rigLagMeters, float speedZoomRate)
    {
        var lagRatio = float.IsFinite(rigLagMeters) ? MathF.Abs(rigLagMeters) / 0.32f : 0f;
        var zoomRatio = float.IsFinite(speedZoomRate) ? MathF.Abs(speedZoomRate) / 0.8f : 0f;
        var pressure = Math.Clamp(MathF.Max(lagRatio, zoomRatio), 0f, 1f);
        return Math.Clamp(1f - 0.75f * pressure, 0.25f, 1f);
    }

    internal static float SoftnessScale(float softnessMs)
    {
        if (!float.IsFinite(softnessMs))
            return 1f;
        if (softnessMs <= 0f)
            return 0.5f;
        var clamped = Math.Clamp(softnessMs, ImmersiveMotionDefaults.MinSoftnessMs, ImmersiveMotionDefaults.MaxSoftnessMs);
        var delta = (clamped - ImmersiveMotionDefaults.DefaultSoftnessMs) / ImmersiveMotionDefaults.DefaultSoftnessMs;
        return Math.Clamp(1f + 0.35f * delta, 0.75f, 1.40f);
    }

    private Vector3 CombatFadeOffset => combatFadeRemaining > 0f
        ? combatFadeStart * SmoothStep5(combatFadeRemaining / CombatFadeSeconds)
        : Vector3.Zero;

    private Vector3 ChargeOffset => chargeValue > 0f
        ? new Vector3(0f, chargeValue, chargeValue * 0.6f)
        : Vector3.Zero;

    private void ClearSkillState()
    {
        strikePulseActive = false;
        strikePulseElapsed = 0f;
        strikeCarryStart = Vector3.Zero;
        lastStrikeOffset = Vector3.Zero;

        chargeActive = false;
        chargeReleasing = false;
        castPendingElapsed = 0f;
        suppressCastUntilReset = false;
        suppressedCastActionId = 0;
        suppressedCastFraction = 0f;
        chargeFamily = BlmSkillFamily.None;
        chargeValue = 0f;
        chargeCarryStart = 0f;
        chargeCarryElapsed = 0f;
        chargeReleaseStartValue = 0f;
        chargeReleaseElapsed = 0f;
        chargeReleaseDuration = 0f;

        skillReleaseActive = false;
        skillReleaseFamily = BlmSkillFamily.None;
        skillReleaseElapsed = 0f;
        skillReleasePowerScale = 1f;
        skillCarryStart = Vector3.Zero;
        skillCarryDuration = 0f;
        lastSkillReleaseOffset = Vector3.Zero;

        warpActive = false;
        warpMoveSeen = false;
        warpStartPos = Vector3.Zero;
        warpElapsed = 0f;
        warpTotalDistance = 0f;
        warpPeakSpeed = 0f;
        warpSlowElapsed = 0f;
    }

    private bool IsFreshWarpEvent(BlmActionEvent ev)
    {
        if (ev.Sequence == 0 || (ev.Kind != BlmActionEventKind.InstantCast && ev.Kind != BlmActionEventKind.CastSuccess))
            return false;
        if (HasResolvedSkillSequence(ev.Sequence))
            return false;
        var family = ResolveSkillFamily(ev.Family, ev.ActionId);
        return family == BlmSkillFamily.Warp;
    }

    private bool HasResolvedSkillSequence(uint sequence)
    {
        if (sequence == 0)
            return true;
        for (var i = 0; i < RecentSequenceCapacity; i++)
        {
            if (recentResolvedSkillSeqs[i] == sequence)
                return true;
        }
        return false;
    }

    private void RecordResolvedSkillSequence(uint sequence)
    {
        if (sequence == 0)
            return;
        recentResolvedSkillSeqs[recentResolvedSkillCursor] = sequence;
        recentResolvedSkillCursor = (recentResolvedSkillCursor + 1) % RecentSequenceCapacity;
    }

    private void ProcessEvents(
        BlmMotionSample sample,
        BlmMotionSettings settings,
        bool blmSkillsEnabled,
        bool shoulder,
        float softnessScale)
    {
        var ev = sample.LatestEvent;
        if (ev.Kind == BlmActionEventKind.None || ev.Sequence == 0)
            return;

        if (ev.Sequence == lastConsumedSeq && ev.Kind == lastConsumedKind)
            return;

        lastConsumedSeq = ev.Sequence;
        lastConsumedKind = ev.Kind;

        // Consume disabled events too. A cached event must not replay on re-enable.
        if (!blmSkillsEnabled)
            return;

        if (ev.Kind == BlmActionEventKind.MeleeStrike)
        {
            if (ev.Sequence == lastStrikeSeq)
                return;
            lastStrikeSeq = ev.Sequence;
            strikeCarryStart = lastStrikeOffset;
            strikePulseActive = true;
            strikePulseElapsed = 0f;
            return;
        }

        var family = ResolveSkillFamily(ev.Family, ev.ActionId);
        if (family == BlmSkillFamily.None)
            return;

        switch (ev.Kind)
        {
            case BlmActionEventKind.CastBegin:
                suppressCastUntilReset = false;
                suppressedCastActionId = 0;
                suppressedCastFraction = 0f;
                castPendingElapsed = 0f;
                BeginCastCharge(family);
                break;

            case BlmActionEventKind.CastSuccess:
            {
                if (HasResolvedSkillSequence(ev.Sequence))
                    return;
                RecordResolvedSkillSequence(ev.Sequence);
                var staleSameCast = IsStaleConfirmedCast(sample, ev, lastCastFraction);
                if (staleSameCast)
                {
                    suppressCastUntilReset = true;
                    suppressedCastActionId = sample.CastingActionId;
                    suppressedCastFraction = SanitizeFraction(sample.CastFraction);
                }
                else
                {
                    suppressCastUntilReset = false;
                    suppressedCastActionId = 0;
                    suppressedCastFraction = 0f;
                }
                castPendingElapsed = 0f;
                ResolveSkillRelease(family, sample, settings, shoulder, softnessScale,
                    fromCast: !sample.CastingActive || staleSameCast);
                break;
            }

            case BlmActionEventKind.InstantCast:
                if (HasResolvedSkillSequence(ev.Sequence))
                    return;
                RecordResolvedSkillSequence(ev.Sequence);
                castPendingElapsed = 0f;
                // Instant casts skip cast charge; if a prior charge was lingering, cancel it smoothly.
                if (chargeActive)
                    BeginChargeDecay(GetCancelDuration(shoulder, softnessScale));
                ResolveSkillRelease(family, sample, settings, shoulder, softnessScale, fromCast: false);
                break;

            case BlmActionEventKind.CastCancel:
            {
                if (HasResolvedSkillSequence(ev.Sequence))
                    return;
                RecordResolvedSkillSequence(ev.Sequence);
                var staleSameCast = IsStaleCancelledCast(sample, ev, lastCastFraction);
                if (staleSameCast)
                {
                    suppressCastUntilReset = true;
                    suppressedCastActionId = sample.CastingActionId;
                    suppressedCastFraction = SanitizeFraction(sample.CastFraction);
                }
                else
                {
                    suppressCastUntilReset = false;
                    suppressedCastActionId = 0;
                    suppressedCastFraction = 0f;
                }
                castPendingElapsed = 0f;
                if (!sample.CastingActive || staleSameCast)
                    BeginChargeDecay(GetCancelDuration(shoulder, softnessScale));
                break;
            }
        }
    }

    private void BeginCastCharge(BlmSkillFamily family)
    {
        if (!BlmCatalog.TryGetFamilyParams(family, out var fp) || fp.ChargeMm <= 0f)
            return;
        chargeCarryStart = chargeValue;
        chargeCarryElapsed = 0f;
        chargeFamily = family;
        chargeActive = true;
        chargeReleasing = false;
    }

    private void BeginChargeDecay(float duration)
    {
        chargeActive = false;
        chargeCarryStart = 0f;
        if (chargeValue <= ZeroSnapEpsilon)
        {
            chargeValue = 0f;
            chargeReleasing = false;
            return;
        }
        chargeReleaseStartValue = chargeValue;
        chargeReleaseElapsed = 0f;
        chargeReleaseDuration = MathF.Max(0.02f, duration);
        chargeReleasing = true;
    }

    private void ResolveSkillRelease(
        BlmSkillFamily family,
        BlmMotionSample sample,
        BlmMotionSettings settings,
        bool shoulder,
        float softnessScale,
        bool fromCast)
    {
        if (family == BlmSkillFamily.Warp)
        {
            if (chargeActive)
                BeginChargeDecay(GetCancelDuration(shoulder, softnessScale));
            warpActive = true;
            warpMoveSeen = false;
            warpStartPos = lastLogicalRoot;
            warpElapsed = 0f;
            warpTotalDistance = Vector3.Distance(sample.LogicalRoot, lastLogicalRoot);
            warpPeakSpeed = 0f;
            warpSlowElapsed = 0f;
            if (warpTotalDistance > 0.35f)
                warpMoveSeen = true;
            return;
        }

        if (!BlmCatalog.TryGetFamilyParams(family, out var fp))
            return;

        ComputeSkillTiming(family, fp, settings.JobStyleModifier && sample.IsBlackMage, shoulder, softnessScale,
            out var peak, out _, out _, out _, out _);

        if (fromCast && (chargeActive || chargeValue > ZeroSnapEpsilon))
            BeginChargeDecay(peak);

        StartSkillEnvelope(family, powerScale: 1f, handoffDuration: MathF.Max(0.055f, peak));
    }

    private void StartSkillEnvelope(BlmSkillFamily family, float powerScale, float handoffDuration)
    {
        skillCarryStart = lastSkillReleaseOffset;
        skillCarryDuration = skillCarryStart != Vector3.Zero ? MathF.Max(0.055f, handoffDuration) : 0f;
        skillReleaseFamily = family;
        skillReleasePowerScale = powerScale;
        skillReleaseElapsed = 0f;
        skillReleaseActive = true;
        SkillReleaseCount++;
    }

    private void UpdateWarpTracking(
        BlmMotionSample sample,
        BlmMotionSettings settings,
        bool blmSkillsEnabled,
        bool shoulder,
        float softnessScale,
        Vector3 localHead,
        float stepSpeed,
        float dt)
    {
        if (!warpActive)
            return;

        if (!blmSkillsEnabled)
        {
            warpActive = false;
            return;
        }

        warpElapsed += dt;
        var netDist = Vector3.Distance(sample.LogicalRoot, warpStartPos);
        if (netDist > warpTotalDistance)
            warpTotalDistance = netDist;
        if (stepSpeed > warpPeakSpeed)
            warpPeakSpeed = stepSpeed;

        if (netDist > 0.35f || stepSpeed > 10f)
            warpMoveSeen = true;

        var arrived = false;
        if (warpMoveSeen)
        {
            if (stepSpeed < 0.85f)
            {
                arrived = true;
            }
            else if (warpPeakSpeed > 10f && stepSpeed < 0.35f * warpPeakSpeed && stepSpeed <= 8.5f)
            {
                warpSlowElapsed += dt;
                if (warpSlowElapsed >= 0.035f)
                    arrived = true;
            }
            else
            {
                warpSlowElapsed = 0f;
            }
        }

        if (!arrived && warpElapsed >= WarpMaxDurationSeconds)
            arrived = true;

        if (!arrived)
            return;

        warpActive = false;
        // Sync locomotion trackers on arrival so base motion does not trigger a false braking shock.
        worldVelFast = Vector2.Zero;
        worldVelSlow = Vector2.Zero;
        smoothLocalVel = Vector3.Zero;
        gaitCenter = localHead;

        var distanceScale = MathF.Tanh(warpTotalDistance / 4f);
        if (distanceScale > 0.02f && BlmCatalog.TryGetFamilyParams(BlmSkillFamily.Warp, out var fp))
        {
            ComputeSkillTiming(BlmSkillFamily.Warp, fp, settings.JobStyleModifier && sample.IsBlackMage, shoulder, softnessScale,
                out var peak, out _, out _, out _, out _);
            StartSkillEnvelope(BlmSkillFamily.Warp, distanceScale, MathF.Max(0.03f, peak));
        }
    }

    private Vector3 UpdateSkillChannel(
        BlmMotionSample sample,
        BlmMotionSettings settings,
        bool shoulder,
        float softnessScale,
        float dt)
    {
        if (sample.CastingActive || chargeActive || suppressCastUntilReset)
        {
            var castFamily = ResolveSkillFamily(sample.CastingFamily, sample.CastingActionId);
            var castFrac = float.IsFinite(sample.CastFraction) ? Math.Clamp(sample.CastFraction, 0f, 1f) : 0f;

            // Release post-event suppression once native IsCasting clears or a fresh cast starts.
            if (suppressCastUntilReset)
            {
                var actionChanged = sample.CastingActionId != 0 && sample.CastingActionId != suppressedCastActionId;
                var fracRestarted = castFrac + 0.15f < suppressedCastFraction ||
                                    castFrac + 0.15f < lastCastFraction;
                if (!sample.CastingActive || actionChanged || fracRestarted)
                {
                    suppressCastUntilReset = false;
                    suppressedCastActionId = 0;
                    suppressedCastFraction = 0f;
                }
            }

            if (!suppressCastUntilReset && sample.CastingActive && castFamily != BlmSkillFamily.None &&
                BlmCatalog.TryGetFamilyParams(castFamily, out var fp) && fp.ChargeMm > 0f)
            {
                if (!chargeActive || chargeFamily != castFamily)
                    BeginCastCharge(castFamily);

                castPendingElapsed = 0f;

                ComputeSkillTiming(castFamily, fp, settings.JobStyleModifier && sample.IsBlackMage, shoulder, softnessScale,
                    out _, out _, out _, out _, out var chargeMeters);

                chargeCarryElapsed += dt;
                var carry = chargeCarryStart > 0f
                    ? chargeCarryStart * (1f - SmoothStep5(chargeCarryElapsed / ChargeCarryDecaySeconds))
                    : 0f;
                if (chargeCarryElapsed >= ChargeCarryDecaySeconds)
                    chargeCarryStart = 0f;

                chargeValue = carry + chargeMeters * SmoothStep5(castFrac);
            }
            else if (chargeActive)
            {
                // Slidecast grace window: hold charge briefly while awaiting CastSuccess / CastCancel.
                castPendingElapsed += dt;
                if (castPendingElapsed >= SlidecastGraceSeconds)
                {
                    castPendingElapsed = 0f;
                    BeginChargeDecay(GetCancelDuration(shoulder, softnessScale));
                }
            }
        }

        // Advance charge release/cancel decay.
        if (chargeReleasing)
        {
            chargeReleaseElapsed += dt;
            var ratio = 1f - SmoothStep5(chargeReleaseElapsed / chargeReleaseDuration);
            chargeValue = chargeReleaseStartValue * ratio;
            if (chargeReleaseElapsed >= chargeReleaseDuration || chargeValue <= ZeroSnapEpsilon)
            {
                chargeValue = 0f;
                chargeReleasing = false;
            }
        }

        // Advance skill release envelope with convex smooth carry-over.
        var releaseVec = Vector3.Zero;
        if (skillReleaseActive && BlmCatalog.TryGetFamilyParams(skillReleaseFamily, out var relParams))
        {
            skillReleaseElapsed += dt;
            ComputeSkillTiming(skillReleaseFamily, relParams, settings.JobStyleModifier && sample.IsBlackMage, shoulder, softnessScale,
                out var peak, out var stay, out var tail, out var power, out _);

            var scaledPower = power * skillReleasePowerScale;
            var arc = scaledPower * ImpulseEnvelope(skillReleaseElapsed, peak, stay, tail);
            var kick = scaledPower * ImpulseEnvelope(skillReleaseElapsed, peak * 0.84f, stay * 0.5f, tail * 0.88f);

            var xFactor = skillReleaseFamily switch
            {
                BlmSkillFamily.Quick => 0.15f,
                BlmSkillFamily.Warp => 0f,
                BlmSkillFamily.Heal => 0f,
                BlmSkillFamily.MeleeCombo => shoulder ? 0.18f : 0.28f,
                BlmSkillFamily.MeleeAoe => shoulder ? 0.22f : 0.34f,
                _ => shoulder ? 0.035f : 0.075f,
            };
            var ySign = skillReleaseFamily is BlmSkillFamily.Buff or BlmSkillFamily.Heal ? 1f : -1f;
            var zViewFactor = shoulder ? 0.74f : 1f;

            var envelopeVec = new Vector3(
                arc * xFactor,
                arc * ySign,
                -zViewFactor * relParams.RecoilRatio * kick);

            var carryWeight = skillCarryDuration > 0f
                ? 1f - SmoothStep5(skillReleaseElapsed / skillCarryDuration)
                : 0f;
            releaseVec = skillCarryStart * carryWeight + envelopeVec;

            var totalDuration = MathF.Max(peak + stay + tail, skillCarryDuration);
            if (skillReleaseElapsed >= totalDuration)
            {
                skillReleaseActive = false;
                skillCarryStart = Vector3.Zero;
                releaseVec = Vector3.Zero;
            }
        }

        lastSkillReleaseOffset = releaseVec;
        return ChargeOffset + releaseVec;
    }

    private Vector3 UpdateStrikeChannel(bool shoulder, float softnessScale, float dt)
    {
        if (!strikePulseActive)
        {
            lastStrikeOffset = Vector3.Zero;
            return Vector3.Zero;
        }

        strikePulseElapsed += dt;
        var p = BlmCatalog.StrikeParams;
        var power = (p.PowerMm * 0.001f) * (shoulder ? BlmCatalog.ShoulderPowerScale : 1f);
        var peak = (p.PeakMs * 0.001f) * (shoulder ? BlmCatalog.ShoulderPeakScale : 1f) * softnessScale;
        var stay = (p.HoldMs * 0.001f) * (shoulder ? BlmCatalog.ShoulderHoldScale : 1f);
        var tail = (p.TailMs * 0.001f) * (shoulder ? BlmCatalog.ShoulderTailScale : 1f) * softnessScale;

        var arc = power * ImpulseEnvelope(strikePulseElapsed, peak, stay, tail);
        var kick = power * ImpulseEnvelope(strikePulseElapsed, peak * 0.84f, stay * 0.5f, tail * 0.88f);
        var envVec = new Vector3(
            arc * 0.40f,
            -arc,
            -(shoulder ? 0.74f : 1f) * 0.23f * kick);

        var handoff = MathF.Max(0.03f, peak);
        var carryWeight = 1f - SmoothStep5(strikePulseElapsed / handoff);
        var result = strikeCarryStart * carryWeight + envVec;

        if (strikePulseElapsed >= peak + stay + tail)
        {
            strikePulseActive = false;
            strikeCarryStart = Vector3.Zero;
            result = Vector3.Zero;
        }

        lastStrikeOffset = result;
        return result;
    }

    private Vector3 UpdateJumpChannel(
        BlmMotionSample sample,
        float verticalVel,
        bool shoulder,
        float softnessScale,
        float dt)
    {
        if (landingRefractory > 0f)
            landingRefractory = MathF.Max(0f, landingRefractory - dt);

        var p = BlmCatalog.JumpParams;
        var power = (p.PowerMm * 0.001f) * (shoulder ? BlmCatalog.ShoulderPowerScale : 1f);
        var peak = (p.PeakMs * 0.001f) * (shoulder ? BlmCatalog.ShoulderPeakScale : 1f) * softnessScale;
        var stay = (p.HoldMs * 0.001f) * (shoulder ? BlmCatalog.ShoulderHoldScale : 1f);
        var tail = (p.TailMs * 0.001f) * (shoulder ? BlmCatalog.ShoulderTailScale : 1f) * softnessScale;

        // Rising edge: takeoff lag (only when jumping up/flat, not stepping off a drop).
        if (!wasJumping && sample.IsJumping)
        {
            peakAirY = MathF.Max(lastLogicalRoot.Y, sample.LogicalRoot.Y);
            freeFalling = false;
            freeFallElapsed = 0f;
            if (verticalVel >= -0.5f)
            {
                takeoffPulseActive = true;
                takeoffPulseElapsed = 0f;
            }
        }
        else if (sample.IsJumping)
        {
            if (sample.LogicalRoot.Y > peakAirY)
                peakAirY = sample.LogicalRoot.Y;
            freeFalling = false;
            freeFallElapsed = 0f;
        }
        else if (wasJumping && !sample.IsJumping)
        {
            // Falling edge: trigger single landing buffer pulse scaled by drop height.
            var dropHeight = MathF.Max(0f, peakAirY - sample.LogicalRoot.Y);
            TriggerLandingBuffer(dropHeight);
            freeFalling = false;
            freeFallElapsed = 0f;
        }
        else if (!warpActive)
        {
            // Fallback high-ledge drop detection when ConditionFlag.Jumping is not raised.
            if (!freeFalling)
            {
                if (verticalVel < FreeFallTriggerSpeed)
                {
                    freeFalling = true;
                    freeFallElapsed = dt;
                    peakAirY = lastLogicalRoot.Y;
                }
            }
            else
            {
                freeFallElapsed += dt;
                if (sample.LogicalRoot.Y > peakAirY)
                    peakAirY = sample.LogicalRoot.Y;
                if (verticalVel > FreeFallArrestSpeed)
                {
                    var dropHeight = MathF.Max(0f, peakAirY - sample.LogicalRoot.Y);
                    if (freeFallElapsed >= FreeFallMinDuration && dropHeight >= FreeFallMinDropMeters)
                        TriggerLandingBuffer(dropHeight);
                    freeFalling = false;
                    freeFallElapsed = 0f;
                }
            }
        }
        else
        {
            freeFalling = false;
            freeFallElapsed = 0f;
        }

        var takeoffVec = Vector3.Zero;
        if (takeoffPulseActive)
        {
            takeoffPulseElapsed += dt;
            var takeoffTail = tail * 0.65f;
            var env = ImpulseEnvelope(takeoffPulseElapsed, peak, stay, takeoffTail);
            takeoffVec = new Vector3(0f, -0.24f * power * env, 0f);
            if (takeoffPulseElapsed >= peak + stay + takeoffTail)
                takeoffPulseActive = false;
        }

        var landingVec = Vector3.Zero;
        if (landingPulseActive)
        {
            landingPulseElapsed += dt;
            var buffer = power * landingDropScale * ImpulseEnvelope(landingPulseElapsed, peak, stay, tail);
            var envVec = new Vector3(0f, -buffer, 0.14f * buffer);
            var carryWeight = 1f - SmoothStep5(landingPulseElapsed / MathF.Max(0.03f, peak));
            landingVec = landingCarryStart * carryWeight + envVec;
            if (landingPulseElapsed >= peak + stay + tail)
            {
                landingPulseActive = false;
                landingCarryStart = Vector3.Zero;
                landingVec = Vector3.Zero;
            }
        }

        lastLandingOffset = landingVec;
        return takeoffVec + landingVec;
    }

    private void TriggerLandingBuffer(float dropHeight)
    {
        if (landingRefractory > 0f)
            return;

        landingRefractory = LandingRefractorySeconds;
        var dropFraction = SmoothStep5((dropHeight - HighDropReferenceHeightMeters) / HighDropFullHeightSpanMeters);
        landingDropScale = 1f + HighDropMaxExtraGain * dropFraction;
        landingCarryStart = lastLandingOffset;
        landingPulseActive = true;
        landingPulseElapsed = 0f;
        LandingPulseCount++;
    }

    private void UpdateBaselines(
        Vector3 localHead,
        Vector3 localHeadDelta,
        float horizSpeed,
        float moveBlend,
        float smoothedMoveBlend,
        float velChangeMag,
        bool impactBusy,
        bool inPlaceTurning,
        float dt)
    {
        if (!impactBusy)
        {
            // Keep slow 0.34s gait center during steady running so 2.5-3Hz step bob passes cleanly,
            // while tracking faster during stationary / start-stop speed transitions so stand<->run
            // forward-lean posture shifts do not leak into gait as single-frame jolts.
            var transitionFactor = MathF.Max(1f - smoothedMoveBlend, SmoothStep5((velChangeMag - 0.25f) / 1.40f));
            var gaitTau = float.Lerp(GaitCenterTauSeconds, GaitCenterTransitionTauSeconds, transitionFactor);
            var gaitAlpha = 1f - MathF.Exp(-dt / gaitTau);
            gaitCenter = Vector3.Lerp(gaitCenter, localHead, gaitAlpha);
        }

        if (moveBlend > PostMoveMoveBlendThreshold)
        {
            // Preserve pre-run standing neutral; never drag neutralBaseline into forward-leaning running gaitCenter.
            wasMoving = true;
            postMoveSettleRemaining = 0f;
            return;
        }

        if (wasMoving)
        {
            wasMoving = false;
            postMoveSettleRemaining = PostMoveSettleDurationSeconds;
        }

        if (horizSpeed < StationarySpeedThreshold && !impactBusy && !inPlaceTurning)
        {
            if (postMoveSettleRemaining > 0f)
            {
                postMoveSettleRemaining = MathF.Max(0f, postMoveSettleRemaining - dt);
                var settleAlpha = 1f - MathF.Exp(-dt / NeutralSettleTauSeconds);
                neutralBaseline = Vector3.Lerp(neutralBaseline, localHead, settleAlpha);
                return;
            }

            // Freeze neutral baseline only during clear downward lean/crouch hold so standing back up
            // never causes reverse rebound, while ordinary idle/weapon stance changes settle smoothly to zero.
            var offsetFromNeutral = localHead - neutralBaseline;
            var headSpeed = localHeadDelta.Length() / dt;
            var isDeepDownwardHold = offsetFromNeutral.Y < -DeepCrouchDropThresholdMeters;
            if (!isDeepDownwardHold && headSpeed < StableHeadSpeedThreshold)
            {
                var stableAlpha = 1f - MathF.Exp(-dt / NeutralStableTauSeconds);
                neutralBaseline = Vector3.Lerp(neutralBaseline, localHead, stableAlpha);
            }
        }
    }

    private Vector3 UpdateBreatheChannel(
        BlmMotionSample sample,
        Vector3 localHead,
        float moveBlend,
        float groundFactor,
        float turnLateralSuppress,
        bool shoulder,
        float softnessScale,
        float dt)
    {
        var p = BlmCatalog.BreatheParams;
        var viewGain = shoulder ? BlmCatalog.ShoulderPowerScale : 1f;
        var followT95 = (p.PeakMs * 0.001f) * (shoulder ? BlmCatalog.ShoulderPeakScale : 1f) * softnessScale;
        var returnT95 = (p.TailMs * 0.001f) * (shoulder ? BlmCatalog.ShoulderTailScale : 1f) * softnessScale;

        // Weapon draw / sheathe edge detection.
        if (sample.IsWeaponDrawn != lastWeaponDrawn)
        {
            drawCarryStart = lastDrawOffset;
            drawCarryDuration = MathF.Max(0.04f, followT95);
            drawPulseSign = sample.IsWeaponDrawn ? 1f : -1f;
            drawPulseActive = true;
            drawPulseElapsed = 0f;
        }

        var drawVec = Vector3.Zero;
        if (drawPulseActive)
        {
            drawPulseElapsed += dt;
            var drawPower = (p.PowerMm * 0.001f) * viewGain;
            var env = ImpulseEnvelope(drawPulseElapsed, followT95, 0f, returnT95);
            var envVec = drawPulseSign > 0f
                ? new Vector3(0.55f * drawPower * env, 1.00f * drawPower * env, -0.33f * drawPower * env)
                : new Vector3(-0.45f * drawPower * env, -0.75f * drawPower * env, 0.25f * drawPower * env);
            var carryWeight = drawCarryDuration > 0f
                ? 1f - SmoothStep5(drawPulseElapsed / drawCarryDuration)
                : 0f;
            drawVec = drawCarryStart * carryWeight + envVec;
            if (drawPulseElapsed >= followT95 + returnT95)
            {
                drawPulseActive = false;
                drawCarryStart = Vector3.Zero;
                drawVec = Vector3.Zero;
            }
        }
        lastDrawOffset = drawVec;

        // Stationary breathing & sustained-hold posture bias (monotone concave curve -> zero stand-up rebound).
        var stationaryWeight = (1f - moveBlend) * groundFactor;
        var delta = localHead - neutralBaseline;
        var rawPosture = new Vector3(
            ShapePostureAxis(delta.X, HoldOffsetThresholdMeters, 0.14f, 0.025f) * turnLateralSuppress,
            ShapePostureAxis(delta.Y, HoldOffsetThresholdMeters, 0.16f, 0.068f),
            ShapePostureAxis(delta.Z, HoldOffsetThresholdMeters, 0.10f, 0.018f) * turnLateralSuppress);

        var postureCap = shoulder ? 0.009f : 0.016f;
        var postureTarget = SoftCap(rawPosture * viewGain, postureCap) * stationaryWeight;
        ImmersiveCameraMotion.AdvanceCriticallyDamped(
            ref breatheOut, ref breatheMid, postureTarget, dt, followT95, returnT95);

        return breatheOut + drawVec;
    }

    private void UpdateGaitAngles(Vector3 gait, float weight, float yaw, float cameraYaw,
        bool shoulder, float softnessScale, float dt)
    {
        // Follow the measured head motion, not a clock. The eye's vertical motion
        // drives pitch; only the screen-right component of side sway drives roll.
        // Use the unzoomed gait signal so scrolling never amplifies a rotation.
        var facing = float.IsFinite(cameraYaw) ? MathF.Cos(yaw - cameraYaw) : 0f;
        var pitch = gait.Y * (shoulder ? 0.32f : 0.25f) * weight;
        var roll = gait.X * facing * (shoulder ? 1.85f : 1.40f) * weight;
        var target = new Vector2(PitchLimit * MathF.Tanh(pitch / PitchLimit),
            RollLimit * MathF.Tanh(roll / RollLimit));
        var alpha = 1f - MathF.Exp(-dt / (0.024f * softnessScale));
        var angles = Vector2.Lerp(GaitAngles, target, alpha);
        GaitAngles = float.IsFinite(angles.LengthSquared()) && angles.LengthSquared() > 1e-12f
            ? angles : Vector2.Zero;
    }

    private Vector3 UpdateGaitChannel(
        Vector3 localHead,
        float horizSpeed,
        float moveBlend,
        float groundFactor,
        float turnLateralSuppress,
        bool shoulder,
        float softnessScale,
        float dt)
    {
        var p = BlmCatalog.GaitParams;
        // Symmetric low-lag critically damped T95: 66 ms (3P) / ~45 ms (Shoulder).
        var gaitT95 = (p.PeakMs * 0.001f) * (shoulder ? BlmCatalog.ShoulderPeakScale : 1f) * softnessScale;

        var gaitWeight = moveBlend * groundFactor;
        Vector3 gaitTarget;
        if (gaitWeight <= 0f)
        {
            gaitTarget = Vector3.Zero;
        }
        else
        {
            var residual = localHead - gaitCenter;
            var speedSafe = MathF.Max(horizSpeed, 0.001f);
            var fwdRatio = Math.Clamp(smoothLocalVel.Z / speedSafe, -1f, 1f);
            var latRatio = Math.Clamp(MathF.Abs(smoothLocalVel.X) / speedSafe, 0f, 1f);
            var backFraction = MathF.Max(0f, -fwdRatio);
            var strafeFraction = latRatio * latRatio;

            // Smooth speed tier: slow walk (~2.35) < run (~6.0) < sprint (~8.2).
            var walkToRun = SmoothStep5((horizSpeed - 2.35f) / (5.60f - 2.35f));
            var runToSprint = SmoothStep5((horizSpeed - 6.20f) / (8.00f - 6.20f));
            var speedTier = 0.78f + 0.22f * walkToRun + 0.12f * runToSprint;

            var baseX = shoulder ? 0.10f : 0.15f;
            var baseY = shoulder ? 0.26f : 0.36f;
            var baseZ = shoulder ? 0.08f : 0.12f;

            var dirScale = 1f - 0.26f * backFraction - 0.30f * strafeFraction;
            var wx = baseX * speedTier * (1f + 0.45f * strafeFraction - 0.26f * backFraction) * turnLateralSuppress;
            var wy = baseY * speedTier * dirScale;
            var wz = baseZ * speedTier * (1f - 0.55f * strafeFraction - 0.30f * backFraction) * turnLateralSuppress;

            gaitTarget = new Vector3(residual.X * wx, residual.Y * wy, residual.Z * wz) * gaitWeight;
        }

        ImmersiveCameraMotion.AdvanceCriticallyDamped(
            ref gaitOut, ref gaitMid, gaitTarget, dt, gaitT95, gaitT95);
        return gaitOut;
    }

    private Vector3 UpdateChangeChannel(
        float yaw,
        float groundFactor,
        float turnLateralSuppress,
        bool shoulder,
        float softnessScale,
        float dt)
    {
        var p = BlmCatalog.ChangeParams;
        var power = (p.PowerMm * 0.001f) * (shoulder ? BlmCatalog.ShoulderPowerScale : 1f);
        var followT95 = (p.PeakMs * 0.001f) * (shoulder ? BlmCatalog.ShoulderPeakScale : 1f) * softnessScale;
        var returnT95 = (p.TailMs * 0.001f) * (shoulder ? BlmCatalog.ShoulderTailScale : 1f) * softnessScale;

        var changeTarget = Vector3.Zero;
        if (groundFactor > 0f)
        {
            var inertiaWorld2 = -(worldVelFast - worldVelSlow);
            var deltaMag = inertiaWorld2.Length();
            var active = SmoothStep5((deltaMag - 0.70f) / 1.40f);
            if (active > 0f)
            {
                var localInertia = ImmersiveCameraMotion.ToCharacterLocal(
                    new Vector3(inertiaWorld2.X, 0f, inertiaWorld2.Y), yaw);
                var localLen = MathF.Sqrt(localInertia.X * localInertia.X + localInertia.Z * localInertia.Z);
                if (localLen > 1e-5f)
                {
                    var dirX = localInertia.X / localLen;
                    var dirZ = localInertia.Z / localLen;
                    var fastSpeed = worldVelFast.Length();
                    var slowSpeed = worldVelSlow.Length();
                    var reversing = fastSpeed > 1.2f && slowSpeed > 1.2f && Vector2.Dot(worldVelFast, worldVelSlow) < 0f;
                    var decelerating = slowSpeed > fastSpeed + 0.5f;

                    var normMag = MathF.Tanh(deltaMag / 5.5f) * active;
                    var axisGain = reversing ? 0.62f : decelerating ? 0.42f : 0.32f;
                    var dipGain = reversing ? 0.34f : decelerating ? 0.24f : 0f;
                    var shoulderZScale = shoulder ? 0.38f : 1f;

                    changeTarget = new Vector3(
                        dirX * power * axisGain * 0.48f * normMag * turnLateralSuppress,
                        -power * dipGain * normMag,
                        dirZ * power * axisGain * shoulderZScale * normMag * turnLateralSuppress) * groundFactor;
                }
            }
        }

        ImmersiveCameraMotion.AdvanceCriticallyDamped(
            ref changeOut, ref changeMid, changeTarget, dt, followT95, returnT95);
        return changeOut;
    }

    private static void ComputeSkillTiming(
        BlmSkillFamily family,
        BlmFamilyParams fp,
        bool jobStyleModifier,
        bool shoulder,
        float softnessScale,
        out float peak,
        out float stay,
        out float tail,
        out float power,
        out float charge)
    {
        var isHeavyCastWide = family is BlmSkillFamily.Heavy or BlmSkillFamily.Cast or BlmSkillFamily.Wide;
        peak = (fp.PeakMs * 0.001f) * (shoulder ? BlmCatalog.ShoulderPeakScale : 1f) * softnessScale;
        stay = (fp.HoldMs * 0.001f) * (shoulder ? BlmCatalog.ShoulderHoldScale : 1f);
        tail = (fp.TailMs * 0.001f)
             * (shoulder ? BlmCatalog.ShoulderTailScale : 1f)
             * (jobStyleModifier && isHeavyCastWide ? BlmCatalog.JobHeavyCastWideTailScale : 1f)
             * softnessScale;
        power = (fp.PowerMm * 0.001f)
              * (shoulder ? BlmCatalog.ShoulderPowerScale : 1f)
              * (jobStyleModifier ? fp.JobGain : 1f);
        charge = (fp.ChargeMm * 0.001f)
               * (shoulder ? BlmCatalog.ShoulderChargeScale : 1f)
               * (jobStyleModifier ? BlmCatalog.JobChargeScale : 1f);
    }

    private static float GetCancelDuration(bool shoulder, float softnessScale) =>
        ((shoulder ? BlmCatalog.CancelReleaseShoulderMs : BlmCatalog.CancelReleaseThirdPersonMs) * 0.001f) * softnessScale;

    private static BlmSkillFamily ResolveSkillFamily(BlmSkillFamily explicitFamily, uint actionId) =>
        explicitFamily != BlmSkillFamily.None
            ? explicitFamily
            : JobSkillClassifier.TryGetExactSkillFamily(actionId, out var exact)
                ? exact
                : BlmSkillFamily.None;

    private static float ResolveYaw(float modelYaw, float characterYaw) =>
        float.IsFinite(modelYaw) ? modelYaw : characterYaw;

    private static float ShapePostureAxis(float delta, float knee, float smallGain, float holdGain)
    {
        var abs = MathF.Abs(delta);
        if (abs <= knee)
            return delta * smallGain;
        return MathF.CopySign(knee * smallGain + (abs - knee) * holdGain, delta);
    }

    private static Vector3 ApplyCameraDepthAttenuation(Vector3 world, float cameraYaw, float depthFactor)
    {
        if (depthFactor >= 1f - 1e-6f || !float.IsFinite(cameraYaw))
            return world;

        var (sin, cos) = MathF.SinCos(cameraYaw);
        var depthComp = world.X * sin + world.Z * cos;
        var suppress = depthComp * (1f - depthFactor);
        return new Vector3(
            world.X - suppress * sin,
            world.Y,
            world.Z - suppress * cos);
    }

    private static float SanitizeFraction(float value) =>
        float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : 0f;

    private static bool IsStaleConfirmedCast(BlmMotionSample sample, BlmActionEvent ev, float lastCastFraction)
    {
        if (!sample.CastingActive)
            return false;
        if (sample.CastingActionId != 0 && ev.ActionId != 0 && sample.CastingActionId != ev.ActionId)
            return false;
        var castFrac = SanitizeFraction(sample.CastFraction);
        if (castFrac < 0.45f)
        {
            var evFrac = ev.TotalCastSeconds > 0.001f
                ? SanitizeFraction(ev.ElapsedSeconds / ev.TotalCastSeconds)
                : 1f;
            if (evFrac >= 0.45f || lastCastFraction > castFrac + 0.15f)
                return false;
        }
        return true;
    }

    private static bool IsStaleCancelledCast(BlmMotionSample sample, BlmActionEvent ev, float lastCastFraction)
    {
        if (!sample.CastingActive)
            return false;
        if (sample.CastingActionId != 0 && ev.ActionId != 0 && sample.CastingActionId != ev.ActionId)
            return false;
        var castFrac = SanitizeFraction(sample.CastFraction);
        if (ev.TotalCastSeconds > 0.001f)
        {
            var evFrac = SanitizeFraction(ev.ElapsedSeconds / ev.TotalCastSeconds);
            if (evFrac > castFrac + 0.15f)
                return false;
        }
        if (lastCastFraction > castFrac + 0.15f)
            return false;
        return true;
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
