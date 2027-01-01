using System;
using System.Collections.Generic;
using System.Numerics;

namespace PovPlus;

public enum ImmersiveAlgorithmMode
{
    BaseOnly = 1,
    BasePlusBlm = 2,
}

public enum BlmBaseFamily
{
    Breathe = 0,
    Gait = 1,
    Change = 2,
    Jump = 3,
    Strike = 4,
}

public enum BlmSkillFamily
{
    None = 0,
    Cast = 1,
    Wide = 2,
    Heavy = 3,
    Quick = 4,
    Dot = 5,
    Buff = 6,
    Field = 7,
    Warp = 8,
    Control = 9,
    MeleeCombo = 10,
    MeleeAoe = 11,
    Heal = 12,
}

internal enum BlmActionEventKind
{
    None = 0,
    CastBegin = 1,
    CastSuccess = 2,
    CastCancel = 3,
    InstantCast = 4,
    MeleeStrike = 5,
}

internal readonly record struct BlmSkillSpec(
    uint ActionId,
    string Name,
    BlmSkillFamily Family,
    float NominalCastSeconds,
    bool IsRoleSkill);

internal readonly record struct BlmFamilyParams(
    float PowerMm,
    float PeakMs,
    float HoldMs,
    float TailMs,
    float ChargeMm,
    float RecoilRatio,
    float JobGain);

internal readonly record struct BlmBaseParams(
    float PowerMm,
    float PeakMs,
    float HoldMs,
    float TailMs);

internal readonly record struct BlmActionEvent(
    uint Sequence,
    uint ActionId,
    BlmSkillFamily Family,
    BlmActionEventKind Kind,
    float ElapsedSeconds,
    float TotalCastSeconds)
{
    internal static BlmActionEvent None => default;
}

internal readonly record struct BlmMotionSample(
    uint Frame,
    nint ActorId,
    nint SkeletonId,
    Vector3 DrawnRoot,
    Vector3 LogicalRoot,
    Vector3 HeadWorld,
    float CharacterYaw,
    float ModelYaw,
    float CameraYaw,
    float CameraPitch,
    float ActualZoom,
    float VerticalFovRadians,
    float RigLagMeters,
    float SpeedZoomRate,
    bool Valid,
    bool InCombat,
    bool ActivelyTurningCamera,
    bool IsJumping,
    bool IsMountedOrFlying,
    bool IsSwimming,
    bool IsWeaponDrawn,
    bool IsCombatJobPve,
    bool IsBlackMage,
    bool Suspended,
    bool Enabled,
    bool CastingActive,
    uint CastingActionId,
    BlmSkillFamily CastingFamily,
    float CastFraction,
    float CastTotalSeconds,
    BlmActionEvent LatestEvent);

internal readonly record struct BlmMotionSettings(
    ImmersiveAlgorithmMode Mode,
    ImmersiveMotionStyle Style,
    float StrengthPercent,
    float SoftnessMs,
    bool AttenuateOnTurn,
    bool AttenuateInCombat,
    bool JobStyleModifier);

// Calibrated motion parameters and reference action table for all-combat-job PvE immersive camera motion.
internal static class BlmCatalog
{
    internal const uint BlackMageClassJobId = 25;
    internal const uint ThaumaturgeClassJobId = 7;
    internal const uint AutoAttackActionId = 7;
    internal const byte ActionTypeAction = 1;
    internal const int SkillCount = 39;

    // Dual-view scaling constants for standard third-person vs shoulder perspective.
    internal const float ShoulderPeakScale = 0.68f;
    internal const float ShoulderHoldScale = 0.45f;
    internal const float ShoulderTailScale = 0.68f;
    internal const float ShoulderPowerScale = 0.54f;
    internal const float ShoulderChargeScale = 0.46f;
    internal const float CancelReleaseThirdPersonMs = 205f;
    internal const float CancelReleaseShoulderMs = 145f;
    internal const float JobHeavyCastWideTailScale = 1.08f;
    internal const float JobChargeScale = 1.10f;

    // 5 base motion families (breathing, gait, turn/stop transitions, jump/landing, auto-attack strike).
    internal static readonly BlmBaseParams BreatheParams = new(3f, 195f, 0f, 240f);
    internal static readonly BlmBaseParams GaitParams = new(14f, 66f, 0f, 148f);
    internal static readonly BlmBaseParams ChangeParams = new(10f, 70f, 0f, 172f);
    internal static readonly BlmBaseParams JumpParams = new(15f, 74f, 18f, 238f);
    internal static readonly BlmBaseParams StrikeParams = new(13f, 59f, 18f, 195f);

    internal static readonly IReadOnlyDictionary<BlmBaseFamily, BlmBaseParams> BaseParams =
        new Dictionary<BlmBaseFamily, BlmBaseParams>
        {
            [BlmBaseFamily.Breathe] = BreatheParams,
            [BlmBaseFamily.Gait] = GaitParams,
            [BlmBaseFamily.Change] = ChangeParams,
            [BlmBaseFamily.Jump] = JumpParams,
            [BlmBaseFamily.Strike] = StrikeParams,
        };

    // 12 combat PvE skill motion families shared across all combat jobs.
    // [PowerMm, PeakMs, HoldMs, TailMs, ChargeMm, RecoilRatio, JobGain]
    internal static readonly BlmFamilyParams CastParams = new(23f, 65f, 32f, 250f, 5.1f, 0.54f, 1.06f);
    internal static readonly BlmFamilyParams WideParams = new(20f, 82f, 30f, 278f, 4.6f, 0.36f, 1.04f);
    internal static readonly BlmFamilyParams HeavyParams = new(32f, 72f, 48f, 320f, 6.7f, 0.65f, 1.09f);
    internal static readonly BlmFamilyParams QuickParams = new(10f, 36f, 5f, 125f, 0f, 0.35f, 0.94f);
    internal static readonly BlmFamilyParams DotParams = new(8f, 42f, 6f, 145f, 0f, 0.20f, 0.92f);
    internal static readonly BlmFamilyParams BuffParams = new(3.4f, 105f, 15f, 168f, 0f, 0.08f, 0.88f);
    internal static readonly BlmFamilyParams FieldParams = new(6.7f, 132f, 35f, 240f, 0f, 0f, 0.94f);
    internal static readonly BlmFamilyParams WarpParams = new(8f, 56f, 8f, 175f, 0f, 0.10f, 0.93f);
    internal static readonly BlmFamilyParams ControlParams = new(4.3f, 66f, 9f, 152f, 1.3f, 0.15f, 0.90f);
    internal static readonly BlmFamilyParams MeleeComboParams = new(12f, 44f, 8f, 135f, 0f, 0.22f, 1.00f);
    internal static readonly BlmFamilyParams MeleeAoeParams = new(15f, 58f, 14f, 175f, 0f, 0.26f, 1.00f);
    internal static readonly BlmFamilyParams HealParams = new(8.5f, 96f, 20f, 210f, 2.6f, 0.05f, 1.00f);

    internal static readonly IReadOnlyDictionary<BlmSkillFamily, BlmFamilyParams> FamilyParams =
        new Dictionary<BlmSkillFamily, BlmFamilyParams>
        {
            [BlmSkillFamily.Cast] = CastParams,
            [BlmSkillFamily.Wide] = WideParams,
            [BlmSkillFamily.Heavy] = HeavyParams,
            [BlmSkillFamily.Quick] = QuickParams,
            [BlmSkillFamily.Dot] = DotParams,
            [BlmSkillFamily.Buff] = BuffParams,
            [BlmSkillFamily.Field] = FieldParams,
            [BlmSkillFamily.Warp] = WarpParams,
            [BlmSkillFamily.Control] = ControlParams,
            [BlmSkillFamily.MeleeCombo] = MeleeComboParams,
            [BlmSkillFamily.MeleeAoe] = MeleeAoeParams,
            [BlmSkillFamily.Heal] = HealParams,
        };

    // All 39 verified PvE BLM/THM + Caster Role ActionIds (IsPvP == false).
    // NominalCastSeconds reflects Lumina Action.Cast100ms / 10f; live casting
    // state (including Lv80 Foul / Lv100 Despair instant traits, Swiftcast,
    // Triplecast, Firestarter, and Ley Lines haste) is always read at runtime.
    internal static readonly IReadOnlyDictionary<uint, BlmSkillSpec> Skills =
        new Dictionary<uint, BlmSkillSpec>(SkillCount)
        {
            // Cast (单体咏唱, 6)
            [3577] = new(3577, "炽炎", BlmSkillFamily.Cast, 2.0f, false),
            [3576] = new(3576, "冰澈", BlmSkillFamily.Cast, 2.0f, false),
            [141] = new(141, "火炎", BlmSkillFamily.Cast, 2.0f, false),
            [142] = new(142, "冰结", BlmSkillFamily.Cast, 2.0f, false),
            [152] = new(152, "爆炎", BlmSkillFamily.Cast, 3.5f, false),
            [154] = new(154, "冰封", BlmSkillFamily.Cast, 3.5f, false),

            // Wide (范围咏唱, 5)
            [25794] = new(25794, "高烈炎", BlmSkillFamily.Wide, 3.0f, false),
            [25795] = new(25795, "高冰冻", BlmSkillFamily.Wide, 3.0f, false),
            [147] = new(147, "烈炎", BlmSkillFamily.Wide, 3.0f, false),
            [25793] = new(25793, "冰冻", BlmSkillFamily.Wide, 3.0f, false),
            [159] = new(159, "玄冰", BlmSkillFamily.Wide, 2.0f, false),

            // Heavy (重型爆发, 5)
            [36989] = new(36989, "耀星", BlmSkillFamily.Heavy, 2.0f, false),
            [162] = new(162, "核爆", BlmSkillFamily.Heavy, 2.0f, false),
            [16507] = new(16507, "异言", BlmSkillFamily.Heavy, 0f, false),
            [7422] = new(7422, "秽浊", BlmSkillFamily.Heavy, 2.0f, false),   // Lv80 Trait 461 makes Foul instant
            [16505] = new(16505, "绝望", BlmSkillFamily.Heavy, 2.0f, false), // Lv100 Trait 616 makes Despair instant

            // Quick (轻型瞬发, 2)
            [156] = new(156, "崩溃", BlmSkillFamily.Quick, 0f, false),
            [25797] = new(25797, "悖论", BlmSkillFamily.Quick, 0f, false),   // Dynamic replacement for 141/142

            // Dot (雷系附着, 6)
            [36986] = new(36986, "高闪雷", BlmSkillFamily.Dot, 0f, false),
            [36987] = new(36987, "高震雷", BlmSkillFamily.Dot, 0f, false),
            [144] = new(144, "闪雷", BlmSkillFamily.Dot, 0f, false),
            [7447] = new(7447, "震雷", BlmSkillFamily.Dot, 0f, false),
            [153] = new(153, "暴雷", BlmSkillFamily.Dot, 0f, false),
            [7420] = new(7420, "霹雷", BlmSkillFamily.Dot, 0f, false),

            // Buff (状态与资源, 8)
            [149] = new(149, "星灵移位", BlmSkillFamily.Buff, 0f, false),
            [16506] = new(16506, "灵极魂", BlmSkillFamily.Buff, 0f, false),
            [158] = new(158, "魔泉", BlmSkillFamily.Buff, 0f, false),
            [7421] = new(7421, "三连咏唱", BlmSkillFamily.Buff, 0f, false),
            [25796] = new(25796, "详述", BlmSkillFamily.Buff, 0f, false),
            [7562] = new(7562, "醒梦", BlmSkillFamily.Buff, 0f, true),
            [7561] = new(7561, "即刻咏唱", BlmSkillFamily.Buff, 0f, true),
            [7559] = new(7559, "沉稳咏唱", BlmSkillFamily.Buff, 0f, true),

            // Field (护盾与法阵, 3)
            [157] = new(157, "魔罩", BlmSkillFamily.Field, 0f, false),
            [3573] = new(3573, "黑魔纹", BlmSkillFamily.Field, 0f, false),
            [36988] = new(36988, "魔纹重置", BlmSkillFamily.Field, 0f, false),

            // Warp (以太移动, 2)
            [155] = new(155, "以太步", BlmSkillFamily.Warp, 0f, false),
            [7419] = new(7419, "魔纹步", BlmSkillFamily.Warp, 0f, false),

            // Control (控制与减益, 2)
            [7560] = new(7560, "昏乱", BlmSkillFamily.Control, 0f, true),
            [25880] = new(25880, "催眠", BlmSkillFamily.Control, 2.5f, true),
        };

    internal static bool IsBlackMageOrThaumaturge(uint classJobId) =>
        classJobId == BlackMageClassJobId || classJobId == ThaumaturgeClassJobId;

    internal static bool IsAutoAttack(uint actionId) =>
        actionId == AutoAttackActionId;

    internal static bool TryGetSkill(uint actionId, out BlmSkillSpec spec) =>
        Skills.TryGetValue(actionId, out spec);

    internal static BlmSkillFamily GetSkillFamily(uint actionId) =>
        Skills.TryGetValue(actionId, out var spec) ? spec.Family : BlmSkillFamily.None;

    internal static bool TryGetFamilyParams(BlmSkillFamily family, out BlmFamilyParams parameters) =>
        FamilyParams.TryGetValue(family, out parameters);

    internal static BlmFamilyParams GetFamilyParams(BlmSkillFamily family) =>
        FamilyParams.TryGetValue(family, out var parameters) ? parameters : default;

    internal static BlmBaseParams GetBaseParams(BlmBaseFamily family) => family switch
    {
        BlmBaseFamily.Breathe => BreatheParams,
        BlmBaseFamily.Gait => GaitParams,
        BlmBaseFamily.Change => ChangeParams,
        BlmBaseFamily.Jump => JumpParams,
        BlmBaseFamily.Strike => StrikeParams,
        _ => default,
    };
}
