using System.Numerics;

namespace PovPlus;

// Coordinates the unified base + all-combat-job skill motion engine with shared
// turn detection and post-fade dormancy reset so view/suspend recoveries never
// jump on frame 1.
internal sealed class ImmersiveMotionRouter
{
    private readonly BlmMotionEngine blm = new();
    private ImmersiveTurnDetector turn;

    internal bool BlmActive => blm.IsActive;
    internal bool IsActive => blm.IsActive;
    internal Vector2 GaitAngles { get; private set; }
    internal bool ActivelyTurningCamera => turn.IsTurning;
    internal float CurrentTurnWeight => blm.CurrentTurnWeight;

    // Normalizes BaseOnly (1) vs BasePlusBlm (2); legacy 0 or any invalid value
    // migrates cleanly to BasePlusBlm (skills enabled).
    internal static ImmersiveAlgorithmMode NormalizeMode(ImmersiveAlgorithmMode mode) =>
        mode == ImmersiveAlgorithmMode.BaseOnly
            ? ImmersiveAlgorithmMode.BaseOnly
            : ImmersiveAlgorithmMode.BasePlusBlm;

    internal void Reset()
    {
        blm.Reset();
        GaitAngles = Vector2.Zero;
        turn.Reset();
    }

    internal Vector3 UpdateBlm(
        uint frame,
        nint actorId,
        nint skeletonId,
        Vector3 drawnRoot,
        Vector3 logicalRoot,
        Vector3 headWorld,
        float characterYaw,
        float modelYaw,
        float cameraYaw,
        float cameraPitch,
        float actualZoom,
        float verticalFovRadians,
        float rigLagMeters,
        float speedZoomRate,
        bool mouseTurnDragging,
        bool valid,
        bool inCombat,
        bool isJumping,
        bool isMountedOrFlying,
        bool isSwimming,
        bool isWeaponDrawn,
        bool isCombatJobPve,
        bool isBlackMage,
        bool suspended,
        bool enabled,
        bool castingActive,
        uint castingActionId,
        BlmSkillFamily castingFamily,
        float castFraction,
        float castTotalSeconds,
        BlmActionEvent latestEvent,
        BlmMotionSettings settings,
        bool shoulder,
        float deltaTime)
    {
        var normalizedMode = NormalizeMode(settings.Mode);

        if ((!enabled || suspended) && !blm.IsActive)
        {
            Reset();
            return Vector3.Zero;
        }

        var activelyTurning = turn.Update(frame, cameraYaw, cameraPitch, deltaTime, mouseTurnDragging);
        var sample = new BlmMotionSample(
            Frame: frame,
            ActorId: actorId,
            SkeletonId: skeletonId,
            DrawnRoot: drawnRoot,
            LogicalRoot: logicalRoot,
            HeadWorld: headWorld,
            CharacterYaw: characterYaw,
            ModelYaw: modelYaw,
            CameraYaw: cameraYaw,
            CameraPitch: cameraPitch,
            ActualZoom: actualZoom,
            VerticalFovRadians: verticalFovRadians,
            RigLagMeters: rigLagMeters,
            SpeedZoomRate: speedZoomRate,
            Valid: valid,
            InCombat: inCombat,
            ActivelyTurningCamera: activelyTurning,
            IsJumping: isJumping,
            IsMountedOrFlying: isMountedOrFlying,
            IsSwimming: isSwimming,
            IsWeaponDrawn: isWeaponDrawn,
            IsCombatJobPve: isCombatJobPve,
            IsBlackMage: isBlackMage,
            Suspended: suspended,
            Enabled: enabled,
            CastingActive: castingActive,
            CastingActionId: castingActionId,
            CastingFamily: castingFamily,
            CastFraction: castFraction,
            CastTotalSeconds: castTotalSeconds,
            LatestEvent: latestEvent);
        var normalizedSettings = settings with { Mode = normalizedMode };
        var offset = blm.Update(sample, normalizedSettings, shoulder, deltaTime);
        if ((!enabled || suspended) && !blm.IsActive)
            Reset();

        // Scale both outputs together. The engine retains its unscaled gait
        // history so a zoom change cannot damp the filter again on every frame.
        var distanceWeight = shoulder ? 1f : ThirdPersonFraming.DistanceWeight(actualZoom);
        GaitAngles = blm.GaitAngles * distanceWeight;
        return offset * distanceWeight;
    }
}
