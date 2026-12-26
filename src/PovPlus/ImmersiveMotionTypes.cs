namespace PovPlus;

// Configuration types and defaults for all-combat-job PvE immersive camera motion.
public enum ImmersiveMotionStyle
{
    Gentle = 0,
    Natural = 1,
    Strong = 2,
}

internal readonly record struct ImmersiveMotionSettings(
    ImmersiveMotionStyle Style,
    float StrengthPercent,
    float SoftnessMs,
    bool AttenuateOnTurn,
    bool AttenuateInCombat);

internal static class ImmersiveMotionDefaults
{
    internal const float DefaultStrengthPercent = 100f;
    internal const float MinStrengthPercent = 0f;
    internal const float MaxStrengthPercent = 150f;

    internal const float DefaultSoftnessMs = 140f;
    internal const float MinSoftnessMs = 40f;
    internal const float MaxSoftnessMs = 300f;
}
