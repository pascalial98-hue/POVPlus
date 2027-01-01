using System;
using System.Numerics;

namespace PovPlus;

// Shared pure-math helpers, camera turn detector, and gating policy for
// all-combat-job PvE immersive camera motion in third-person and shoulder views.
internal static class ImmersiveCameraMotion
{
    internal const float MaxDeltaTimeSeconds = 0.25f;
    internal const float TeleportMinDistanceMeters = 3f;
    internal const float TeleportSpeedMetersPerSecond = 40f;
    internal const float CriticallyDampedT95Factor = 4.7438645f;

    // First-order exponential time constants (T95 = -ln(0.05) * tau ~= 3 * tau).
    internal const float CombatTransitionTauSeconds = 0.20f / 3f; // ~200ms T95
    internal const float EnableFadeInTauSeconds = 0.12f / 3f;  // ~120ms T95
    internal const float EnableFadeOutTauSeconds = 0.10f / 3f; // ~100ms T95

    private const float ZeroSnapEpsilon = 1e-6f;
    private const float WeightSnapEpsilon = 1e-5f;

    // Matches FFXIV player.Rotation convention used in LookDownLean, BodyPoseMath, and ShoulderRig:
    // local +Z = forward (sin(yaw), 0, cos(yaw)), local +X = lateral (cos(yaw), 0, -sin(yaw)), local +Y = up (0, 1, 0).
    public static Vector3 ToCharacterLocal(Vector3 world, float characterYaw)
    {
        if (!IsFinite(world) || !float.IsFinite(characterYaw))
            return Vector3.Zero;
        var (sin, cos) = MathF.SinCos(characterYaw);
        return new Vector3(
            world.X * cos - world.Z * sin,
            world.Y,
            world.X * sin + world.Z * cos);
    }

    public static Vector3 FromCharacterLocal(Vector3 local, float characterYaw)
    {
        if (!IsFinite(local) || !float.IsFinite(characterYaw))
            return Vector3.Zero;
        var (sin, cos) = MathF.SinCos(characterYaw);
        return new Vector3(
            local.X * cos + local.Z * sin,
            local.Y,
            -local.X * sin + local.Z * cos);
    }

    public static Vector3 ClampLength(Vector3 value, float maxLength)
    {
        if (!IsFinite(value) || !float.IsFinite(maxLength) || maxLength <= 0f)
            return Vector3.Zero;

        var lengthSquared = value.LengthSquared();
        if (!float.IsFinite(lengthSquared))
        {
            var maxComponent = MathF.Max(MathF.Abs(value.X), MathF.Max(MathF.Abs(value.Y), MathF.Abs(value.Z)));
            if (maxComponent <= 0f || !float.IsFinite(maxComponent))
                return Vector3.Zero;
            var scaled = value / maxComponent;
            var scaledLength = scaled.Length();
            return scaledLength > 0f ? scaled * (maxLength / scaledLength) : Vector3.Zero;
        }

        var maxSquared = maxLength * maxLength;
        if (lengthSquared <= maxSquared)
            return value;

        var length = MathF.Sqrt(lengthSquared);
        return length > 0f ? value * (maxLength / length) : Vector3.Zero;
    }

    public static float ScaleTimeSeconds(float baseSeconds, float softnessMs)
    {
        if (!float.IsFinite(baseSeconds) || baseSeconds <= 0f)
            return 0f;
        if (!float.IsFinite(softnessMs))
            softnessMs = ImmersiveMotionDefaults.DefaultSoftnessMs;
        if (softnessMs <= 0f)
            return 0f;

        var clampedMs = Math.Clamp(softnessMs, ImmersiveMotionDefaults.MinSoftnessMs, ImmersiveMotionDefaults.MaxSoftnessMs);
        return baseSeconds * (clampedMs / ImmersiveMotionDefaults.DefaultSoftnessMs);
    }

    public static void AdvanceCriticallyDamped(
        ref Vector3 output,
        ref Vector3 intermediate,
        Vector3 target,
        float dt,
        float followT95,
        float returnT95)
    {
        AdvanceCriticallyDamped(ref output.X, ref intermediate.X, target.X, dt, followT95, returnT95);
        AdvanceCriticallyDamped(ref output.Y, ref intermediate.Y, target.Y, dt, followT95, returnT95);
        AdvanceCriticallyDamped(ref output.Z, ref intermediate.Z, target.Z, dt, followT95, returnT95);
    }

    public static void AdvanceCriticallyDamped(
        ref float output,
        ref float intermediate,
        float target,
        float dt,
        float followT95,
        float returnT95)
    {
        if (!float.IsFinite(target) || !float.IsFinite(dt) || dt <= 0f)
            return;

        if (!float.IsFinite(output))
            output = 0f;
        if (!float.IsFinite(intermediate))
            intermediate = 0f;

        var returning = target == 0f || (intermediate * target >= 0f && MathF.Abs(target) < MathF.Abs(intermediate));
        var t95 = returning ? returnT95 : followT95;
        if (!float.IsFinite(t95) || t95 <= 0f)
        {
            intermediate = target;
            output = target;
            return;
        }

        var s = CriticallyDampedT95Factor * dt / t95;
        var e = MathF.Exp(-s);
        var nextOutput = target + ((output - target) + s * (intermediate - target)) * e;
        var nextIntermediate = target + (intermediate - target) * e;
        output = nextOutput;
        intermediate = nextIntermediate;

        if (target == 0f && MathF.Abs(output) + MathF.Abs(intermediate) < ZeroSnapEpsilon)
        {
            output = 0f;
            intermediate = 0f;
        }
    }

    public static float ApproachExponential(float current, float target, float dt, float tauSeconds)
    {
        if (!float.IsFinite(current))
            current = 0f;
        if (!float.IsFinite(target) || !float.IsFinite(dt) || dt <= 0f)
            return current;
        if (!float.IsFinite(tauSeconds) || tauSeconds <= 0f)
            return target;

        var alpha = 1f - MathF.Exp(-dt / tauSeconds);
        var next = current + (target - current) * alpha;
        if (MathF.Abs(next - target) < WeightSnapEpsilon)
            return target;
        return next;
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}

internal struct ImmersiveTurnDetector
{
    internal const float MinTurnDeltaRadians = 0.0005f;
    internal const float MinTurnRateRadiansPerSecond = 0.15f;
    internal const float DragHoldSeconds = 0.08f;

    private bool initialized;
    private uint lastFrame;
    private float lastYaw;
    private float lastPitch;
    private bool lastTurning;
    private float dragHoldRemaining;

    internal bool IsTurning => lastTurning;

    public void Reset()
    {
        initialized = false;
        lastFrame = 0;
        lastYaw = 0f;
        lastPitch = 0f;
        lastTurning = false;
        dragHoldRemaining = 0f;
    }

    public bool Update(uint frame, float hRotation, float vRotation, float deltaTime, bool mouseTurnDragging)
    {
        if (!float.IsFinite(hRotation) || !float.IsFinite(vRotation) || !float.IsFinite(deltaTime))
        {
            Reset();
            return false;
        }

        if (initialized && frame == lastFrame)
            return lastTurning;

        if (!initialized || deltaTime > ImmersiveCameraMotion.MaxDeltaTimeSeconds)
        {
            initialized = true;
            lastFrame = frame;
            lastYaw = hRotation;
            lastPitch = vRotation;
            lastTurning = false;
            dragHoldRemaining = 0f;
            return false;
        }

        if (deltaTime <= 0f)
            return lastTurning;

        var dYaw = FirstPersonMath.Wrap(hRotation - lastYaw);
        var dPitch = vRotation - lastPitch;
        var delta = MathF.Sqrt(dYaw * dYaw + dPitch * dPitch);
        var rotationTurning = delta >= MinTurnDeltaRadians &&
                              (delta / deltaTime) >= MinTurnRateRadiansPerSecond;

        if (rotationTurning)
        {
            dragHoldRemaining = mouseTurnDragging ? DragHoldSeconds : 0f;
            lastTurning = true;
        }
        else if (mouseTurnDragging && dragHoldRemaining > 0f)
        {
            dragHoldRemaining = MathF.Max(0f, dragHoldRemaining - deltaTime);
            lastTurning = dragHoldRemaining > 0f;
        }
        else
        {
            dragHoldRemaining = 0f;
            lastTurning = false;
        }

        lastFrame = frame;
        lastYaw = hRotation;
        lastPitch = vRotation;
        return lastTurning;
    }
}

internal static class ImmersiveCameraPolicy
{
    internal static bool IsMouseTurnDrag(int buttons, bool dragging, int turnButtonMask) =>
        dragging && (buttons & turnButtonMask) != 0;

    internal static bool IsMouseTurnDrag(int buttons, bool dragging, int turnButtonMask, int dragDeltaX, int dragDeltaY) =>
        IsMouseTurnDrag(buttons, dragging, turnButtonMask) && (dragDeltaX != 0 || dragDeltaY != 0);

    internal static bool ShouldResetForLegacyThirdPerson(bool shoulderActive, bool settingFirstPersonOnly) =>
        !shoulderActive && settingFirstPersonOnly;

    internal static bool ShouldRunThirdPerson(
        bool settingFirstPersonOnly,
        bool cycleActive,
        bool immersiveThirdPersonEnabled,
        bool motionActive) =>
        !cycleActive && !settingFirstPersonOnly && (immersiveThirdPersonEnabled || motionActive);

    internal static bool ShouldRunShoulder(
        bool shoulderActive,
        bool immersiveShoulderEnabled,
        bool motionActive) =>
        shoulderActive && (immersiveShoulderEnabled || motionActive);

    internal static bool ShouldSuspend(
        bool compareBypass,
        bool calibrationActive,
        bool isGPosing,
        bool riding,
        bool inFlight,
        bool jumping,
        bool swimming,
        bool diving) =>
        compareBypass || calibrationActive || isGPosing || riding || inFlight || swimming || diving;

    internal static bool ShouldSuspendForMode(
        ImmersiveAlgorithmMode mode,
        bool compareBypass,
        bool calibrationActive,
        bool isGPosing,
        bool riding,
        bool inFlight,
        bool jumping,
        bool swimming,
        bool diving) =>
        ShouldSuspend(
            compareBypass,
            calibrationActive,
            isGPosing,
            riding,
            inFlight,
            jumping: false,
            swimming,
            diving);

    internal static bool ShouldWatchWorldReadiness(
        bool cycleActive,
        bool shoulderOnMount,
        bool shoulderOnMove,
        bool thirdPersonFramingEnabled,
        bool immersiveThirdPersonEnabled,
        bool immersiveShoulderEnabled,
        bool motionActive) =>
        cycleActive || shoulderOnMount || shoulderOnMove || thirdPersonFramingEnabled ||
        immersiveThirdPersonEnabled || immersiveShoulderEnabled || motionActive;
}
