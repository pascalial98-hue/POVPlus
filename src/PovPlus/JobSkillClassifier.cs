using System;
using System.Collections.Generic;

namespace PovPlus;

// Pure offline-testable Action metadata extracted from Lumina Action & ClassJob sheets.
// Zero Dalamud/Lumina runtime dependencies so unit tests can exercise every rule offline.
internal readonly record struct ActionMetadata(
    uint ActionId,
    byte ActionCategory,       // 1=AutoAttack, 2=Spell, 3=Weaponskill, 4=Ability
    ushort Cast100ms,
    ushort Recast100ms,
    byte CooldownGroup,        // 58 = GCD
    byte CastType,             // >=2 typically AoE/cone/line/ground
    byte EffectRange,
    sbyte Range,
    byte AttackType,           // 0 = non-attack (heal/buff/utility/control); >0 = damage (255 = weapon physical)
    sbyte DeadTargetBehaviour, // >0 = Raise/Resurrection
    bool AffectsPosition,
    bool TargetArea,
    bool CanTargetHostile,
    bool CanTargetSelf,
    bool CanTargetParty,
    bool CanTargetAlly,
    bool IsPvP,
    bool HasSelfStatus,
    byte CasterRole);          // ClassJob.Role: 1=Tank, 2=Melee, 3=Ranged/Caster, 4=Healer

// Deterministic all-combat-job PvE skill classifier mapping FFXIV actions into
// the 12 camera motion families (9 calibrated BLM curves + MeleeCombo / MeleeAoe / Heal).
// Every ActionId in CuratedOverrides was verified against local CN 7.x sqpack Action rows.
internal static class JobSkillClassifier
{
    internal const byte RoleTank = 1;
    internal const byte RoleMelee = 2;
    internal const byte RoleRangedOrCaster = 3;
    internal const byte RoleHealer = 4;

    internal const byte CategoryAutoAttack = 1;
    internal const byte CategorySpell = 2;
    internal const byte CategoryWeaponskill = 3;
    internal const byte CategoryAbility = 4;
    internal const byte CooldownGroupGcd = 58;
    internal const byte AttackTypeMagic = 5;
    internal const byte AttackTypeWeaponPhysical = 255;

    internal static bool IsCombatRole(byte role) => role is >= RoleTank and <= RoleHealer;

    // ARC(5), BRD(23), MCH(31), DNC(38) inherit 25m weapon range when Lumina Action.Range == -1.
    internal static bool IsPhysicalRangedClassJob(uint classJobId) =>
        classJobId is 5 or 23 or 31 or 38;

    internal static sbyte NormalizeWeaponRange(sbyte rawRange, uint casterClassJobId) =>
        rawRange == -1 && IsPhysicalRangedClassJob(casterClassJobId) ? (sbyte)25 : rawRange;

    internal static byte NormalizeAttackType(uint attackTypeRowId) =>
        attackTypeRowId == uint.MaxValue
            ? AttackTypeWeaponPhysical
            : (byte)Math.Min(attackTypeRowId, (uint)byte.MaxValue);

    // Verified against local CN 7.x sqpack (Action.exh, IsPvP == false).
    // Only non-warp signature finishers, DoTs, shields, heals, role controls, and
    // rhythm corrections that cannot be inferred cleanly from raw Lumina flags alone.
    // All movement/gap-closer skills (AffectsPosition == true) intentionally stay
    // on Rule 1 (BlmSkillFamily.Warp) so transit muting always protects camera motion.
    internal static readonly IReadOnlyDictionary<uint, BlmSkillFamily> CuratedOverrides =
        new Dictionary<uint, BlmSkillFamily>
        {
            // --- Heavy finishers / iconic high-impact bursts ---
            // PLD: Confiteor / Blade of Faith / Truth / Valor / Honor
            [16459] = BlmSkillFamily.Heavy,
            [25748] = BlmSkillFamily.Heavy,
            [25749] = BlmSkillFamily.Heavy,
            [25750] = BlmSkillFamily.Heavy,
            [36922] = BlmSkillFamily.Heavy,
            // WAR: Fell Cleave / Chaotic Cyclone / Inner Chaos / Primal Ruination
            // (Primal Rend 25753 has AffectsPosition=true so it stays Warp for 20m leap safety)
            [3549] = BlmSkillFamily.Heavy,
            [16463] = BlmSkillFamily.Heavy,
            [16465] = BlmSkillFamily.Heavy,
            [36925] = BlmSkillFamily.Heavy,
            // DRK: Disesteem
            [36932] = BlmSkillFamily.Heavy,
            // GNB: Double Down / Reign of Beasts / Noble Blood / Lion Heart
            [25760] = BlmSkillFamily.Heavy,
            [36937] = BlmSkillFamily.Heavy,
            [36938] = BlmSkillFamily.Heavy,
            [36939] = BlmSkillFamily.Heavy,
            // MNK: Rising Phoenix / Phantom Rush / Wind's Reply / Fire's Reply
            [25768] = BlmSkillFamily.Heavy,
            [25769] = BlmSkillFamily.Heavy,
            [36949] = BlmSkillFamily.Heavy,
            [36950] = BlmSkillFamily.Heavy,
            // DRG: Wyrmwind Thrust / Starcross
            [25773] = BlmSkillFamily.Heavy,
            [36956] = BlmSkillFamily.Heavy,
            // NIN: Goka Mekkyaku / Hyosho Ranryu / Tenri Jindo
            [16491] = BlmSkillFamily.Heavy,
            [16492] = BlmSkillFamily.Heavy,
            [36961] = BlmSkillFamily.Heavy,
            // SAM: Midare / Tenka Goken / Kaeshi Goken / Kaeshi Setsugekka / Ogi / Kaeshi Namikiri / Zanshin / Tendo + Kaeshi
            [7487] = BlmSkillFamily.Heavy,
            [7488] = BlmSkillFamily.Heavy,
            [16485] = BlmSkillFamily.Heavy,
            [16486] = BlmSkillFamily.Heavy,
            [25781] = BlmSkillFamily.Heavy,
            [25782] = BlmSkillFamily.Heavy,
            [36964] = BlmSkillFamily.Heavy,
            [36965] = BlmSkillFamily.Heavy,
            [36966] = BlmSkillFamily.Heavy,
            [36967] = BlmSkillFamily.Heavy,
            [36968] = BlmSkillFamily.Heavy,
            // RPR: Plentiful Harvest / Communio / Perfectio
            [24385] = BlmSkillFamily.Heavy,
            [24398] = BlmSkillFamily.Heavy,
            [36973] = BlmSkillFamily.Heavy,
            // VPR: Reawaken / Ouroboros
            [34626] = BlmSkillFamily.Heavy,
            [34631] = BlmSkillFamily.Heavy,
            // BRD: Apex Arrow / Blast Arrow / Radiant Encore
            [16496] = BlmSkillFamily.Heavy,
            [25784] = BlmSkillFamily.Heavy,
            [36977] = BlmSkillFamily.Heavy,
            // MCH: Drill / Bioblaster / Air Anchor / Chain Saw / Excavator / Full Metal Field
            [16498] = BlmSkillFamily.Heavy,
            [16499] = BlmSkillFamily.Heavy,
            [16500] = BlmSkillFamily.Heavy,
            [25788] = BlmSkillFamily.Heavy,
            [36981] = BlmSkillFamily.Heavy,
            [36982] = BlmSkillFamily.Heavy,
            // DNC: Standard/Technical Finish (base + 2/3/4-step executed IDs) / Tillana / Starfall / Last / Finishing / Dance of the Dawn
            [16003] = BlmSkillFamily.Heavy,
            [16004] = BlmSkillFamily.Heavy,
            [16192] = BlmSkillFamily.Heavy,
            [16195] = BlmSkillFamily.Heavy,
            [16196] = BlmSkillFamily.Heavy,
            [25790] = BlmSkillFamily.Heavy,
            [25792] = BlmSkillFamily.Heavy,
            [36983] = BlmSkillFamily.Heavy,
            [36984] = BlmSkillFamily.Heavy,
            [36985] = BlmSkillFamily.Heavy,
            // SMN: Deathflare / Sunflare
            [3582] = BlmSkillFamily.Heavy,
            [36996] = BlmSkillFamily.Heavy,
            // RDM: Verflare / Verholy / Scorch / Resolution / Grand Impact
            [7525] = BlmSkillFamily.Heavy,
            [7526] = BlmSkillFamily.Heavy,
            [16530] = BlmSkillFamily.Heavy,
            [25858] = BlmSkillFamily.Heavy,
            [37006] = BlmSkillFamily.Heavy,
            // PCT: Mog of the Ages / Retribution of the Madeen / Hammer Stamp/Brush/Polishing / Star Prism / Rainbow Drip
            [34676] = BlmSkillFamily.Heavy,
            [34677] = BlmSkillFamily.Heavy,
            [34678] = BlmSkillFamily.Heavy,
            [34679] = BlmSkillFamily.Heavy,
            [34680] = BlmSkillFamily.Heavy,
            [34681] = BlmSkillFamily.Heavy,
            [34688] = BlmSkillFamily.Heavy,
            // Healer burst finishers: WHM Afflatus Misery / SCH Baneful Impaction / AST Oracle
            [16535] = BlmSkillFamily.Heavy,
            [37012] = BlmSkillFamily.Heavy,
            [37029] = BlmSkillFamily.Heavy,

            // --- Cast / Wide rhythm tuning ---
            // SAM: Higanbana (1.8s cast 1-sen Iaijutsu -> Cast keeps genuine cast charge + clean release)
            [7489] = BlmSkillFamily.Cast,
            // RDM: Dualcasted long spells (Verthunder/Veraero I/III, Scatter, Impact) stay Cast/Wide rather than Heavy every 2 GCDs
            [7505] = BlmSkillFamily.Cast,
            [7507] = BlmSkillFamily.Cast,
            [25855] = BlmSkillFamily.Cast,
            [25856] = BlmSkillFamily.Cast,
            [7509] = BlmSkillFamily.Wide,
            [16526] = BlmSkillFamily.Wide,
            // AST: Lord of Crowns (20m damage burst card)
            [7444] = BlmSkillFamily.Wide,

            // --- DoT applications (single-trigger crisp attachment) ---
            // WHM/CNJ: Aero / Aero II / Dia
            [121] = BlmSkillFamily.Dot,
            [132] = BlmSkillFamily.Dot,
            [16532] = BlmSkillFamily.Dot,
            // SCH: Bio / Bio II / Biolysis
            [17864] = BlmSkillFamily.Dot,
            [17865] = BlmSkillFamily.Dot,
            [16540] = BlmSkillFamily.Dot,
            // AST: Combust / Combust II / Combust III
            [3599] = BlmSkillFamily.Dot,
            [3608] = BlmSkillFamily.Dot,
            [16554] = BlmSkillFamily.Dot,
            // SGE: Eukrasian Dosis I/II/III & Eukrasian Dyskrasia
            [24293] = BlmSkillFamily.Dot,
            [24308] = BlmSkillFamily.Dot,
            [24314] = BlmSkillFamily.Dot,
            [37032] = BlmSkillFamily.Dot,
            // BRD/ARC: Venomous Bite / Windbite / Caustic Bite / Stormbite / Iron Jaws
            [100] = BlmSkillFamily.Dot,
            [113] = BlmSkillFamily.Dot,
            [7406] = BlmSkillFamily.Dot,
            [7407] = BlmSkillFamily.Dot,
            [3560] = BlmSkillFamily.Dot,
            // GNB: Sonic Break
            [16153] = BlmSkillFamily.Dot,

            // --- Role & job Control / Debuff / Interrupt ---
            // Tank: Reprisal / Interject / Low Blow (Provoke 7533 already Control)
            [7535] = BlmSkillFamily.Control,
            [7538] = BlmSkillFamily.Control,
            [7540] = BlmSkillFamily.Control,
            // Melee: Feint / Leg Sweep
            [7549] = BlmSkillFamily.Control,
            [7863] = BlmSkillFamily.Control,
            // Phys Ranged: Head Graze / Foot Graze / Leg Graze
            [7551] = BlmSkillFamily.Control,
            [7553] = BlmSkillFamily.Control,
            [7554] = BlmSkillFamily.Control,
            // Healer: Repose
            [16560] = BlmSkillFamily.Control,
            // MCH: Dismantle
            [2887] = BlmSkillFamily.Control,

            // --- Field / Barriers / Ground Zones ---
            // DRK: Salted Earth / The Blackest Night / Salt and Darkness
            [3639] = BlmSkillFamily.Field,
            [7393] = BlmSkillFamily.Field,
            [25755] = BlmSkillFamily.Field,
            // NIN: Doton (normal + Ten Chi Jin)
            [2270] = BlmSkillFamily.Field,
            [18880] = BlmSkillFamily.Field,
            // PCT: Tempera Coat / Tempera Grassa
            [34685] = BlmSkillFamily.Field,
            [34686] = BlmSkillFamily.Field,
            // SMN: Radiant Aegis
            [25799] = BlmSkillFamily.Field,
            // RPR: Arcane Crest
            [24404] = BlmSkillFamily.Field,
            // RDM: Magick Barrier
            [25857] = BlmSkillFamily.Field,

            // --- Special Heals & castable PCT Motifs (gentle positive lift + cast charge) ---
            // WHM Assize / DNC Curing Waltz / SMN Rekindle & Lux Solaris / Role Second Wind / WAR Equilibrium / MNK Earth's Reply
            [3571] = BlmSkillFamily.Heal,
            [16015] = BlmSkillFamily.Heal,
            [25830] = BlmSkillFamily.Heal,
            [36997] = BlmSkillFamily.Heal,
            [7541] = BlmSkillFamily.Heal,
            [3552] = BlmSkillFamily.Heal,
            [36944] = BlmSkillFamily.Heal,
            // PCT 3.0s Motifs (Pom/Wing/Claw/Maw/Hammer/Starry + base placeholders):
            // Heal family gives smooth 2.6mm cast-bar charge, slidecast grace, cancel zero-shock, and gentle upward flourish on completion.
            [34664] = BlmSkillFamily.Heal,
            [34665] = BlmSkillFamily.Heal,
            [34666] = BlmSkillFamily.Heal,
            [34667] = BlmSkillFamily.Heal,
            [34668] = BlmSkillFamily.Heal,
            [34669] = BlmSkillFamily.Heal,
            [34689] = BlmSkillFamily.Heal,
            [34690] = BlmSkillFamily.Heal,
            [34691] = BlmSkillFamily.Heal,

            // --- Buff corrections ---
            // Tank Shirk / DNC Closed Position / AST Divination / GNB Bloodfest / MCH Wildfire
            [7537] = BlmSkillFamily.Buff,
            [16006] = BlmSkillFamily.Buff,
            [16552] = BlmSkillFamily.Buff,
            [16164] = BlmSkillFamily.Buff,
            [2878] = BlmSkillFamily.Buff,
        };

    internal static bool TryGetExactSkillFamily(uint actionId, out BlmSkillFamily family)
    {
        if (BlmCatalog.TryGetSkill(actionId, out var blmSpec))
        {
            family = blmSpec.Family;
            return true;
        }
        return CuratedOverrides.TryGetValue(actionId, out family);
    }

    internal static BlmSkillFamily ClassifyAction(ActionMetadata meta)
    {
        // Exclude PvP, invalid IDs, auto-attacks (Category 1 -> MeleeStrike), items, mounts, gathering/crafting, system actions.
        if (meta.IsPvP || meta.ActionId == 0 ||
            meta.ActionCategory is not (CategorySpell or CategoryWeaponskill or CategoryAbility))
            return BlmSkillFamily.None;

        // Priority 0: All 39 verified BLM/THM + Caster Role PvE skills keep exact calibration.
        if (BlmCatalog.TryGetSkill(meta.ActionId, out var blmSpec))
            return blmSpec.Family;

        // Rule 1: Any displacement/gap-closer/backstep/teleport skill always uses Warp transit yield & arrival settle.
        if (meta.AffectsPosition)
            return BlmSkillFamily.Warp;

        // Curated sqpack-verified overrides for signature finishers, DoTs, shields, role controls, and Motifs.
        if (CuratedOverrides.TryGetValue(meta.ActionId, out var curated))
            return curated;

        // Rule 2: Resurrection spells/abilities.
        if (meta.DeadTargetBehaviour > 0)
            return BlmSkillFamily.Heal;

        // Rule 3: Non-hostile actions (self / party / ally / ground area / self-centered AoE).
        if (!meta.CanTargetHostile)
        {
            if (meta.TargetArea)
                return BlmSkillFamily.Field;

            // Self-centered AoE attacks (e.g. Overpower, Total Eclipse, Holy, Art of War, Dyskrasia, Unleash, Windmill, Mangetsu).
            if (!meta.CanTargetParty && !meta.CanTargetAlly && meta.AttackType > 0)
            {
                if (meta.ActionCategory == CategoryWeaponskill && (meta.EffectRange >= 4 || meta.CastType >= 2))
                {
                    if (meta.Cast100ms > 0 || (meta.Recast100ms >= 150 && meta.CooldownGroup != CooldownGroupGcd))
                        return BlmSkillFamily.Heavy;
                    return BlmSkillFamily.MeleeAoe;
                }

                if (meta.ActionCategory == CategorySpell && meta.EffectRange is >= 4 and <= 10)
                {
                    if (meta.Recast100ms >= 250 || meta.Cast100ms >= 30)
                        return BlmSkillFamily.Heavy;
                    return BlmSkillFamily.Wide;
                }

                if (meta.ActionCategory == CategoryAbility && meta.EffectRange is >= 4 and <= 12)
                    return BlmSkillFamily.MeleeAoe;
            }

            // Tank / Healer raid mitigation & shield domes (e.g. Divine Veil, Passage of Arms, Shake It Off, Dark Missionary, Heart of Light, Panhaima, Holos).
            if (meta.ActionCategory == CategoryAbility &&
                meta.AttackType == 0 &&
                meta.Recast100ms >= 900 &&
                meta.CasterRole is RoleTank or RoleHealer &&
                meta.EffectRange >= 8)
            {
                return BlmSkillFamily.Field;
            }

            // Healing spells (single-target party/ally heals & self-centered AoE heals with EffectRange >= 15; note Lumina marks heal spells AttackType=5).
            if (meta.ActionCategory == CategorySpell &&
                (meta.CanTargetParty || meta.CanTargetAlly || (meta.CasterRole == RoleHealer && meta.EffectRange >= 15)))
            {
                return BlmSkillFamily.Heal;
            }

            // Instant healing / protective support abilities (AttackType == 0).
            if (meta.ActionCategory == CategoryAbility && meta.AttackType == 0)
            {
                if (meta.CasterRole == RoleHealer && meta.EffectRange >= 15 && !meta.HasSelfStatus)
                    return BlmSkillFamily.Heal;

                if (meta.CanTargetAlly ||
                    (meta.CanTargetParty && (!meta.CanTargetSelf || (meta.CasterRole == RoleHealer && meta.Recast100ms >= 150))))
                    return BlmSkillFamily.Heal;
            }

            return BlmSkillFamily.Buff;
        }

        // Rule 4: Hostile-targeted actions.
        if ((meta.AttackType == 0 && meta.ActionCategory == CategoryAbility) ||
            (meta.AttackType == 0 && meta.Cast100ms > 0))
            return BlmSkillFamily.Control;

        if (meta.ActionCategory == CategorySpell)
        {
            if (meta.Cast100ms > 0)
            {
                if (meta.Recast100ms >= 250 || meta.Cast100ms >= 30)
                    return BlmSkillFamily.Heavy;
                if (meta.EffectRange >= 5 || meta.CastType >= 2)
                    return BlmSkillFamily.Wide;
                return BlmSkillFamily.Cast;
            }

            if (meta.Recast100ms >= 250 || (meta.EffectRange >= 5 && meta.CooldownGroup != CooldownGroupGcd))
                return BlmSkillFamily.Heavy;
            if (meta.EffectRange >= 5 || meta.CastType >= 2)
                return BlmSkillFamily.Wide;
            return BlmSkillFamily.Quick;
        }

        if (meta.ActionCategory == CategoryWeaponskill)
        {
            if (meta.Cast100ms > 0 || (meta.Recast100ms >= 150 && meta.CooldownGroup != CooldownGroupGcd))
                return BlmSkillFamily.Heavy;
            if (meta.EffectRange >= 5 || meta.CastType >= 2)
                return BlmSkillFamily.MeleeAoe;
            if (meta.Range >= 15)
                return BlmSkillFamily.Quick;
            return BlmSkillFamily.MeleeCombo;
        }

        if (meta.ActionCategory == CategoryAbility && meta.AttackType > 0)
        {
            if (meta.Recast100ms >= 450)
                return BlmSkillFamily.Heavy;
            if (meta.EffectRange >= 5 || meta.CastType >= 2)
                return meta.CasterRole == RoleRangedOrCaster && meta.AttackType == AttackTypeMagic
                    ? BlmSkillFamily.Wide
                    : BlmSkillFamily.MeleeAoe;
            if (meta.Range >= 15 || meta.AttackType == AttackTypeMagic)
                return BlmSkillFamily.Quick;
            return BlmSkillFamily.MeleeCombo;
        }

        return BlmSkillFamily.None;
    }
}
