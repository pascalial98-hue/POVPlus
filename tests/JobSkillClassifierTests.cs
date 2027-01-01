using System;
using System.Collections.Generic;
using PovPlus;

internal static class JobSkillClassifierTests
{
    private static int assertions;

    private static void Check(bool condition, string message)
    {
        assertions++;
        if (!condition)
            throw new Exception($"JobSkillClassifierTests failed: {message}");
    }

    private static ActionMetadata Meta(
        uint actionId,
        byte category,
        ushort cast100ms = 0,
        ushort recast100ms = 25,
        byte cooldownGroup = 58,
        byte castType = 1,
        byte effectRange = 0,
        sbyte range = 25,
        byte attackType = 5,
        sbyte deadTargetBehaviour = 0,
        bool affectsPosition = false,
        bool targetArea = false,
        bool canTargetHostile = true,
        bool canTargetSelf = false,
        bool canTargetParty = false,
        bool canTargetAlly = false,
        bool isPvP = false,
        bool hasSelfStatus = false,
        byte casterRole = JobSkillClassifier.RoleRangedOrCaster) =>
        new(
            ActionId: actionId,
            ActionCategory: category,
            Cast100ms: cast100ms,
            Recast100ms: recast100ms,
            CooldownGroup: cooldownGroup,
            CastType: castType,
            EffectRange: effectRange,
            Range: range,
            AttackType: attackType,
            DeadTargetBehaviour: deadTargetBehaviour,
            AffectsPosition: affectsPosition,
            TargetArea: targetArea,
            CanTargetHostile: canTargetHostile,
            CanTargetSelf: canTargetSelf,
            CanTargetParty: canTargetParty,
            CanTargetAlly: canTargetAlly,
            IsPvP: isPvP,
            HasSelfStatus: hasSelfStatus,
            CasterRole: casterRole);

    public static void Run()
    {
        assertions = 0;
        TestTwelveFamilyCatalogIntegrity();
        TestExclusionsPvPAutoAttackAndNonCombat();
        TestAll39BlackMageExactZeroDrift();
        TestTankClassification();
        TestHealerClassification();
        TestMeleeClassification();
        TestPhysicalRangedClassification();
        TestMagicalRangedClassification();
        TestGenericMetadataFallbacksWithoutOverrides();
        Console.WriteLine($"PASS: JobSkillClassifierTests ({assertions} assertions).");
    }

    private static void TestTwelveFamilyCatalogIntegrity()
    {
        Check(BlmCatalog.FamilyParams.Count == 12, "BlmCatalog.FamilyParams exposes all 12 families");
        foreach (BlmSkillFamily fam in Enum.GetValues<BlmSkillFamily>())
        {
            if (fam == BlmSkillFamily.None) continue;
            Check(BlmCatalog.TryGetFamilyParams(fam, out var fp) && fp.PowerMm > 0f && fp.PeakMs > 0f && fp.TailMs > 0f,
                $"Family {fam} has valid positive timing and power parameters");
        }

        // Exact parameter verification for the 3 newly added families.
        Check(BlmCatalog.MeleeComboParams == new BlmFamilyParams(12f, 44f, 8f, 135f, 0f, 0.22f, 1.00f),
            "MeleeCombo params match exact spec");
        Check(BlmCatalog.MeleeAoeParams == new BlmFamilyParams(15f, 58f, 14f, 175f, 0f, 0.26f, 1.00f),
            "MeleeAoe params match exact spec");
        Check(BlmCatalog.HealParams == new BlmFamilyParams(8.5f, 96f, 20f, 210f, 2.6f, 0.05f, 1.00f),
            "Heal params match exact spec");

        // Role & weapon helpers.
        Check(!JobSkillClassifier.IsCombatRole(0), "Role 0 (DoH/DoL/ADV) is not combat");
        Check(JobSkillClassifier.IsCombatRole(1) && JobSkillClassifier.IsCombatRole(2) &&
              JobSkillClassifier.IsCombatRole(3) && JobSkillClassifier.IsCombatRole(4),
            "Roles 1..4 (Tank/Melee/Ranged+Caster/Healer) are combat");
        Check(!JobSkillClassifier.IsCombatRole(5), "Out-of-range role is not combat");
        Check(JobSkillClassifier.NormalizeWeaponRange(-1, 23) == 25 &&
              JobSkillClassifier.NormalizeWeaponRange(-1, 31) == 25 &&
              JobSkillClassifier.NormalizeWeaponRange(-1, 38) == 25 &&
              JobSkillClassifier.NormalizeWeaponRange(-1, 5) == 25,
            "Physical ranged jobs normalize weapon range -1 to 25m");
        Check(JobSkillClassifier.NormalizeWeaponRange(-1, 34) == -1 &&
              JobSkillClassifier.NormalizeWeaponRange(-1, 35) == -1 &&
              JobSkillClassifier.NormalizeWeaponRange(-1, 19) == -1,
            "Melee/Tank/RDM keep weapon range -1");
        Check(JobSkillClassifier.NormalizeAttackType(uint.MaxValue) == JobSkillClassifier.AttackTypeWeaponPhysical,
            "Lumina -1 (uint.MaxValue) AttackType normalizes to non-zero 255");
    }

    private static void TestExclusionsPvPAutoAttackAndNonCombat()
    {
        // Auto-attack (ActionId 7, Category 1) returns None -> stays on MeleeStrike base channel.
        Check(JobSkillClassifier.ClassifyAction(Meta(7, category: 1, range: -1, attackType: 255, casterRole: 2)) == BlmSkillFamily.None,
            "Auto-attack Category 1 returns None");

        // PvP actions always excluded even if matching a PvE ActionId!
        Check(JobSkillClassifier.ClassifyAction(Meta(3577, category: 2, isPvP: true)) == BlmSkillFamily.None,
            "PvP Fire IV returns None");
        Check(JobSkillClassifier.ClassifyAction(Meta(90001, category: 3, isPvP: true, casterRole: 2)) == BlmSkillFamily.None,
            "PvP weaponskill returns None");

        // Invalid ActionId == 0 excluded.
        Check(JobSkillClassifier.ClassifyAction(Meta(0, category: 2)) == BlmSkillFamily.None,
            "ActionId 0 returns None");

        // Items(5), Gathering(6), Crafting(7), System(10), Mount(12), Teleport/General excluded.
        foreach (var nonCombatCat in new byte[] { 0, 1, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14 })
        {
            Check(JobSkillClassifier.ClassifyAction(Meta(90002, category: nonCombatCat)) == BlmSkillFamily.None,
                $"Non-combat ActionCategory {nonCombatCat} returns None");
        }
    }

    private static void TestAll39BlackMageExactZeroDrift()
    {
        Check(BlmCatalog.Skills.Count == 39, "All 39 BLM/THM + Caster Role skills retained");
        foreach (var (actionId, spec) in BlmCatalog.Skills)
        {
            // Even with arbitrary non-PvP metadata flags, BLM exact table wins 100%.
            var synthetic = Meta(
                actionId: actionId,
                category: JobSkillClassifier.CategorySpell,
                cast100ms: 20,
                recast100ms: 25,
                canTargetHostile: true,
                affectsPosition: spec.Family == BlmSkillFamily.Warp,
                casterRole: JobSkillClassifier.RoleRangedOrCaster);
            var actual = JobSkillClassifier.ClassifyAction(synthetic);
            Check(actual == spec.Family, $"BLM ActionId {actionId} ({spec.Name}) keeps exact family {spec.Family}, got {actual}");
        }
    }

    private static void TestTankClassification()
    {
        const byte tank = JobSkillClassifier.RoleTank;
        const byte phys = JobSkillClassifier.AttackTypeWeaponPhysical;

        // 1-2-3 MeleeCombo: Fast Blade (9), Heavy Swing (31), Hard Slash (3617), Keen Edge (16137), Spirits Within (29)
        Check(JobSkillClassifier.ClassifyAction(Meta(9, 3, range: -1, attackType: phys, casterRole: tank)) == BlmSkillFamily.MeleeCombo, "PLD Fast Blade -> MeleeCombo");
        Check(JobSkillClassifier.ClassifyAction(Meta(31, 3, range: -1, attackType: phys, casterRole: tank)) == BlmSkillFamily.MeleeCombo, "WAR Heavy Swing -> MeleeCombo");
        Check(JobSkillClassifier.ClassifyAction(Meta(29, 4, recast100ms: 300, cooldownGroup: 8, range: -1, attackType: phys, casterRole: tank)) == BlmSkillFamily.MeleeCombo, "PLD Spirits Within -> MeleeCombo");

        // Self-centered AoE weaponskills & abilities: Overpower (41), Total Eclipse (7381), Quietus (7391), Demon Slice (16141), Circle of Scorn (23)
        Check(JobSkillClassifier.ClassifyAction(Meta(41, 3, castType: 2, effectRange: 5, range: 0, attackType: phys, canTargetHostile: false, canTargetSelf: true, casterRole: tank)) == BlmSkillFamily.MeleeAoe, "WAR Overpower -> MeleeAoe");
        Check(JobSkillClassifier.ClassifyAction(Meta(7381, 3, castType: 2, effectRange: 5, range: 0, attackType: phys, canTargetHostile: false, canTargetSelf: true, casterRole: tank)) == BlmSkillFamily.MeleeAoe, "PLD Total Eclipse -> MeleeAoe");
        Check(JobSkillClassifier.ClassifyAction(Meta(23, 4, recast100ms: 300, cooldownGroup: 7, castType: 2, effectRange: 5, range: 0, attackType: phys, canTargetHostile: false, canTargetSelf: true, casterRole: tank)) == BlmSkillFamily.MeleeAoe, "PLD Circle of Scorn -> MeleeAoe");

        // Tank ranged pulls -> Quick: Shield Lob (24), Tomahawk (46), Unmend (3624), Lightning Shot (16143)
        Check(JobSkillClassifier.ClassifyAction(Meta(24, 3, range: 20, attackType: phys, casterRole: tank)) == BlmSkillFamily.Quick, "PLD Shield Lob -> Quick");
        Check(JobSkillClassifier.ClassifyAction(Meta(3624, 2, range: 20, attackType: 5, casterRole: tank)) == BlmSkillFamily.Quick, "DRK Unmend -> Quick");

        // Tank self-centered AoE spells -> Wide: Unleash (3621), Holy Circle (16458)
        Check(JobSkillClassifier.ClassifyAction(Meta(3621, 2, castType: 2, effectRange: 5, range: 0, attackType: 5, canTargetHostile: false, canTargetSelf: true, casterRole: tank)) == BlmSkillFamily.Wide, "DRK Unleash -> Wide");
        Check(JobSkillClassifier.ClassifyAction(Meta(16458, 2, cast100ms: 15, castType: 2, effectRange: 5, range: 0, attackType: 5, canTargetHostile: false, canTargetSelf: true, casterRole: tank)) == BlmSkillFamily.Wide, "PLD Holy Circle -> Wide");

        // Tank gap-closers -> Warp: Intervene (16461), Onslaught (7386), Primal Rend (25753), Shadowstride (36926), Trajectory (36934)
        foreach (var id in new uint[] { 16461, 7386, 25753, 36926, 36934 })
        {
            Check(JobSkillClassifier.ClassifyAction(Meta(id, 4, range: 20, attackType: phys, affectsPosition: true, casterRole: tank)) == BlmSkillFamily.Warp,
                $"Tank gap-closer {id} -> Warp");
        }

        // Tank heavy bursts -> Heavy: Confiteor (16459), Inner Chaos (16465), Double Down (25760), Disesteem (36932), Shadowbringer (25757)
        Check(JobSkillClassifier.ClassifyAction(Meta(16459, 2, castType: 2, effectRange: 5, casterRole: tank)) == BlmSkillFamily.Heavy, "PLD Confiteor -> Heavy");
        Check(JobSkillClassifier.ClassifyAction(Meta(16465, 3, range: -1, attackType: phys, casterRole: tank)) == BlmSkillFamily.Heavy, "WAR Inner Chaos -> Heavy");
        Check(JobSkillClassifier.ClassifyAction(Meta(25760, 3, recast100ms: 600, cooldownGroup: 13, castType: 2, effectRange: 5, range: 0, attackType: phys, canTargetHostile: false, canTargetSelf: true, casterRole: tank)) == BlmSkillFamily.Heavy, "GNB Double Down -> Heavy");
        Check(JobSkillClassifier.ClassifyAction(Meta(36932, 3, castType: 4, effectRange: 10, range: 10, attackType: phys, casterRole: tank)) == BlmSkillFamily.Heavy, "DRK Disesteem -> Heavy");
        Check(JobSkillClassifier.ClassifyAction(Meta(25757, 4, recast100ms: 600, cooldownGroup: 23, castType: 4, effectRange: 10, range: 10, attackType: 5, casterRole: tank)) == BlmSkillFamily.Heavy, "DRK Shadowbringer -> Heavy");

        // Tank raid shields & zones -> Field: Divine Veil (3540), Passage of Arms (7385), Shake It Off (7388), Dark Missionary (16471), Heart of Light (16160), Salted Earth (3639), TBN (7393)
        Check(JobSkillClassifier.ClassifyAction(Meta(3540, 4, recast100ms: 900, cooldownGroup: 15, castType: 2, effectRange: 30, range: 0, attackType: 0, canTargetHostile: false, canTargetSelf: true, casterRole: tank)) == BlmSkillFamily.Field, "PLD Divine Veil -> Field");
        Check(JobSkillClassifier.ClassifyAction(Meta(7385, 4, recast100ms: 1200, cooldownGroup: 22, castType: 7, effectRange: 8, range: 0, attackType: 0, canTargetHostile: false, canTargetSelf: true, casterRole: tank)) == BlmSkillFamily.Field, "PLD Passage of Arms -> Field");
        Check(JobSkillClassifier.ClassifyAction(Meta(16160, 4, recast100ms: 900, cooldownGroup: 15, castType: 2, effectRange: 30, range: 0, attackType: 0, canTargetHostile: false, canTargetSelf: true, casterRole: tank)) == BlmSkillFamily.Field, "GNB Heart of Light -> Field");
        Check(JobSkillClassifier.ClassifyAction(Meta(3639, 4, recast100ms: 900, cooldownGroup: 16, castType: 2, effectRange: 5, range: 0, attackType: 5, canTargetHostile: false, canTargetSelf: true, casterRole: tank)) == BlmSkillFamily.Field, "DRK Salted Earth -> Field");
        Check(JobSkillClassifier.ClassifyAction(Meta(7393, 4, recast100ms: 150, cooldownGroup: 3, range: 30, attackType: 0, canTargetHostile: false, canTargetSelf: true, canTargetParty: true, casterRole: tank)) == BlmSkillFamily.Field, "DRK TBN -> Field");

        // Tank heals -> Heal: Clemency (3541), Aurora (16151), Equilibrium (3552)
        Check(JobSkillClassifier.ClassifyAction(Meta(3541, 2, cast100ms: 15, range: 30, attackType: 5, canTargetHostile: false, canTargetSelf: true, canTargetParty: true, canTargetAlly: true, casterRole: tank)) == BlmSkillFamily.Heal, "PLD Clemency -> Heal");
        Check(JobSkillClassifier.ClassifyAction(Meta(16151, 4, recast100ms: 600, cooldownGroup: 20, range: 30, attackType: 0, canTargetHostile: false, canTargetSelf: true, canTargetParty: true, canTargetAlly: true, casterRole: tank)) == BlmSkillFamily.Heal, "GNB Aurora -> Heal");
        Check(JobSkillClassifier.ClassifyAction(Meta(3552, 4, recast100ms: 600, cooldownGroup: 14, range: 0, attackType: 0, canTargetHostile: false, canTargetSelf: true, casterRole: tank)) == BlmSkillFamily.Heal, "WAR Equilibrium -> Heal");

        // Tank controls -> Control: Provoke (7533), Reprisal (7535), Interject (7538), Low Blow (7540)
        Check(JobSkillClassifier.ClassifyAction(Meta(7533, 4, recast100ms: 300, cooldownGroup: 43, range: 25, attackType: 0, canTargetHostile: true, casterRole: tank)) == BlmSkillFamily.Control, "Provoke -> Control");
        Check(JobSkillClassifier.ClassifyAction(Meta(7535, 4, recast100ms: 600, cooldownGroup: 45, castType: 2, effectRange: 5, range: 0, attackType: phys, canTargetHostile: false, canTargetSelf: true, casterRole: tank)) == BlmSkillFamily.Control, "Reprisal -> Control");
        Check(JobSkillClassifier.ClassifyAction(Meta(7538, 4, recast100ms: 300, cooldownGroup: 44, range: -1, attackType: phys, casterRole: tank)) == BlmSkillFamily.Control, "Interject -> Control");
        Check(JobSkillClassifier.ClassifyAction(Meta(7540, 4, recast100ms: 250, cooldownGroup: 42, range: -1, attackType: phys, casterRole: tank)) == BlmSkillFamily.Control, "Low Blow -> Control");

        // Tank buffs & DoT: Rampart (7531) -> Buff, Shirk (7537) -> Buff, Bloodfest (16164) -> Buff, Sonic Break (16153) -> Dot
        Check(JobSkillClassifier.ClassifyAction(Meta(7531, 4, recast100ms: 900, cooldownGroup: 47, range: 0, attackType: 0, canTargetHostile: false, canTargetSelf: true, casterRole: tank)) == BlmSkillFamily.Buff, "Rampart -> Buff");
        Check(JobSkillClassifier.ClassifyAction(Meta(7537, 4, recast100ms: 1200, cooldownGroup: 50, range: 25, attackType: 0, canTargetHostile: false, canTargetParty: true, casterRole: tank)) == BlmSkillFamily.Buff, "Shirk -> Buff");
        Check(JobSkillClassifier.ClassifyAction(Meta(16164, 4, recast100ms: 600, cooldownGroup: 10, range: 25, attackType: 0, canTargetHostile: true, casterRole: tank)) == BlmSkillFamily.Buff, "GNB Bloodfest -> Buff");
        Check(JobSkillClassifier.ClassifyAction(Meta(16153, 3, range: -1, attackType: phys, casterRole: tank)) == BlmSkillFamily.Dot, "GNB Sonic Break -> Dot");
    }

    private static void TestHealerClassification()
    {
        const byte heal = JobSkillClassifier.RoleHealer;

        // Castable & instant heal spells (note real Lumina has AttackType=5 on healing spells!).
        Check(JobSkillClassifier.ClassifyAction(Meta(135, 2, cast100ms: 20, range: 30, attackType: 5, canTargetHostile: false, canTargetSelf: true, canTargetParty: true, canTargetAlly: true, casterRole: heal)) == BlmSkillFamily.Heal, "WHM Cure II -> Heal");
        Check(JobSkillClassifier.ClassifyAction(Meta(133, 2, cast100ms: 20, castType: 2, effectRange: 20, range: 0, attackType: 5, canTargetHostile: false, canTargetSelf: true, casterRole: heal)) == BlmSkillFamily.Heal, "WHM Medica II -> Heal");
        Check(JobSkillClassifier.ClassifyAction(Meta(185, 2, cast100ms: 20, range: 30, attackType: 5, canTargetHostile: false, canTargetSelf: true, canTargetParty: true, canTargetAlly: true, casterRole: heal)) == BlmSkillFamily.Heal, "SCH Adloquium -> Heal");
        Check(JobSkillClassifier.ClassifyAction(Meta(3601, 2, cast100ms: 15, castType: 2, effectRange: 20, range: 0, attackType: 5, canTargetHostile: false, canTargetSelf: true, casterRole: heal)) == BlmSkillFamily.Heal, "AST Aspected Helios -> Heal");
        Check(JobSkillClassifier.ClassifyAction(Meta(24284, 2, cast100ms: 15, range: 30, attackType: 5, canTargetHostile: false, canTargetSelf: true, canTargetParty: true, canTargetAlly: true, casterRole: heal)) == BlmSkillFamily.Heal, "SGE Diagnosis -> Heal");
        Check(JobSkillClassifier.ClassifyAction(Meta(125, 2, cast100ms: 80, range: 30, attackType: 5, deadTargetBehaviour: 1, canTargetHostile: false, canTargetParty: true, canTargetAlly: true, casterRole: heal)) == BlmSkillFamily.Heal, "Raise -> Heal");

        // Instant heal abilities (single & AoE).
        Check(JobSkillClassifier.ClassifyAction(Meta(140, 4, recast100ms: 1800, cooldownGroup: 24, range: 30, attackType: 0, canTargetHostile: false, canTargetSelf: true, canTargetParty: true, canTargetAlly: true, casterRole: heal)) == BlmSkillFamily.Heal, "WHM Benediction -> Heal");
        Check(JobSkillClassifier.ClassifyAction(Meta(189, 4, recast100ms: 10, cooldownGroup: 1, range: 30, attackType: 0, canTargetHostile: false, canTargetSelf: true, canTargetParty: true, canTargetAlly: true, casterRole: heal)) == BlmSkillFamily.Heal, "SCH Lustrate -> Heal");
        Check(JobSkillClassifier.ClassifyAction(Meta(3583, 4, recast100ms: 300, cooldownGroup: 9, castType: 2, effectRange: 20, range: 0, attackType: 0, canTargetHostile: false, canTargetSelf: true, casterRole: heal)) == BlmSkillFamily.Heal, "SCH Indomitability -> Heal");
        Check(JobSkillClassifier.ClassifyAction(Meta(24296, 4, recast100ms: 10, cooldownGroup: 1, range: 30, attackType: 0, canTargetHostile: false, canTargetSelf: true, canTargetParty: true, canTargetAlly: true, casterRole: heal)) == BlmSkillFamily.Heal, "SGE Druochole -> Heal");
        Check(JobSkillClassifier.ClassifyAction(Meta(24299, 4, recast100ms: 300, cooldownGroup: 5, castType: 2, effectRange: 20, range: 0, attackType: 0, canTargetHostile: false, canTargetSelf: true, casterRole: heal)) == BlmSkillFamily.Heal, "SGE Ixochole -> Heal");
        Check(JobSkillClassifier.ClassifyAction(Meta(3571, 4, recast100ms: 400, cooldownGroup: 8, castType: 2, effectRange: 20, range: 0, attackType: 5, canTargetHostile: false, canTargetSelf: true, casterRole: heal)) == BlmSkillFamily.Heal, "WHM Assize -> Heal");

        // Ground fields & big raid domes -> Field.
        Check(JobSkillClassifier.ClassifyAction(Meta(3569, 4, recast100ms: 900, cooldownGroup: 15, castType: 7, effectRange: 15, range: 30, attackType: 0, targetArea: true, canTargetHostile: false, casterRole: heal)) == BlmSkillFamily.Field, "WHM Asylum -> Field");
        Check(JobSkillClassifier.ClassifyAction(Meta(188, 4, recast100ms: 300, cooldownGroup: 8, castType: 7, effectRange: 15, range: 30, attackType: 0, targetArea: true, canTargetHostile: false, casterRole: heal)) == BlmSkillFamily.Field, "SCH Sacred Soil -> Field");
        Check(JobSkillClassifier.ClassifyAction(Meta(7439, 4, recast100ms: 600, cooldownGroup: 13, castType: 7, effectRange: 20, range: 30, attackType: 0, targetArea: true, canTargetHostile: false, casterRole: heal)) == BlmSkillFamily.Field, "AST Earthly Star -> Field");
        Check(JobSkillClassifier.ClassifyAction(Meta(24311, 4, recast100ms: 1200, cooldownGroup: 22, castType: 2, effectRange: 30, range: 0, attackType: 0, canTargetHostile: false, canTargetSelf: true, casterRole: heal)) == BlmSkillFamily.Field, "SGE Panhaima -> Field");

        // Healer DPS spells: Cast, Wide, Dot, Heavy, Warp, Buff, Control.
        Check(JobSkillClassifier.ClassifyAction(Meta(25859, 2, cast100ms: 15, casterRole: heal)) == BlmSkillFamily.Cast, "WHM Glare III -> Cast");
        Check(JobSkillClassifier.ClassifyAction(Meta(139, 2, cast100ms: 15, castType: 2, effectRange: 8, range: 0, attackType: 5, canTargetHostile: false, canTargetSelf: true, casterRole: heal)) == BlmSkillFamily.Wide, "WHM Holy -> Wide");
        Check(JobSkillClassifier.ClassifyAction(Meta(16539, 2, castType: 2, effectRange: 5, range: 0, attackType: 5, canTargetHostile: false, canTargetSelf: true, casterRole: heal)) == BlmSkillFamily.Wide, "SCH Art of War -> Wide");
        Check(JobSkillClassifier.ClassifyAction(Meta(16532, 2, casterRole: heal)) == BlmSkillFamily.Dot, "WHM Dia -> Dot");
        Check(JobSkillClassifier.ClassifyAction(Meta(16540, 2, casterRole: heal)) == BlmSkillFamily.Dot, "SCH Biolysis -> Dot");
        Check(JobSkillClassifier.ClassifyAction(Meta(16554, 2, casterRole: heal)) == BlmSkillFamily.Dot, "AST Combust III -> Dot");
        Check(JobSkillClassifier.ClassifyAction(Meta(24314, 2, recast100ms: 15, casterRole: heal)) == BlmSkillFamily.Dot, "SGE Eukrasian Dosis III -> Dot");
        Check(JobSkillClassifier.ClassifyAction(Meta(16535, 2, castType: 2, effectRange: 5, casterRole: heal)) == BlmSkillFamily.Heavy, "WHM Afflatus Misery -> Heavy");
        Check(JobSkillClassifier.ClassifyAction(Meta(24318, 2, cast100ms: 15, recast100ms: 1200, cooldownGroup: 23, castType: 4, effectRange: 25, casterRole: heal)) == BlmSkillFamily.Heavy, "SGE Pneuma -> Heavy");
        Check(JobSkillClassifier.ClassifyAction(Meta(24295, 4, recast100ms: 450, cooldownGroup: 7, attackType: 0, affectsPosition: true, canTargetHostile: true, canTargetParty: true, casterRole: heal)) == BlmSkillFamily.Warp, "SGE Icarus -> Warp");
        Check(JobSkillClassifier.ClassifyAction(Meta(37008, 4, recast100ms: 600, cooldownGroup: 13, range: 0, attackType: 0, affectsPosition: true, canTargetHostile: false, canTargetSelf: true, casterRole: heal)) == BlmSkillFamily.Warp, "WHM Aetherial Shift -> Warp");
        Check(JobSkillClassifier.ClassifyAction(Meta(24290, 2, range: 0, attackType: 0, canTargetHostile: false, canTargetSelf: true, casterRole: heal)) == BlmSkillFamily.Buff, "SGE Eukrasia -> Buff");
        Check(JobSkillClassifier.ClassifyAction(Meta(16552, 4, recast100ms: 1200, cooldownGroup: 21, castType: 2, effectRange: 30, range: 0, attackType: 0, canTargetHostile: false, canTargetSelf: true, casterRole: heal)) == BlmSkillFamily.Buff, "AST Divination -> Buff");
        Check(JobSkillClassifier.ClassifyAction(Meta(16560, 2, cast100ms: 25, range: 30, attackType: 5, casterRole: heal)) == BlmSkillFamily.Control, "Healer Repose -> Control");
    }

    private static void TestMeleeClassification()
    {
        const byte melee = JobSkillClassifier.RoleMelee;
        const byte phys = JobSkillClassifier.AttackTypeWeaponPhysical;

        Check(JobSkillClassifier.ClassifyAction(Meta(7477, 3, range: -1, attackType: phys, casterRole: melee)) == BlmSkillFamily.MeleeCombo, "SAM Hakaze -> MeleeCombo");
        Check(JobSkillClassifier.ClassifyAction(Meta(34606, 3, range: -1, attackType: phys, casterRole: melee)) == BlmSkillFamily.MeleeCombo, "VPR Steel Fangs -> MeleeCombo");
        Check(JobSkillClassifier.ClassifyAction(Meta(7484, 3, castType: 2, effectRange: 5, range: 0, attackType: phys, canTargetHostile: false, canTargetSelf: true, casterRole: melee)) == BlmSkillFamily.MeleeAoe, "SAM Mangetsu -> MeleeAoe");
        Check(JobSkillClassifier.ClassifyAction(Meta(86, 3, castType: 4, effectRange: 10, range: 10, attackType: phys, casterRole: melee)) == BlmSkillFamily.MeleeAoe, "DRG Doom Spike -> MeleeAoe");
        Check(JobSkillClassifier.ClassifyAction(Meta(7486, 3, range: 20, attackType: phys, casterRole: melee)) == BlmSkillFamily.Quick, "SAM Enpi -> Quick");

        // SAM Iaijutsu / Kaeshi / Tendo / Higanbana.
        Check(JobSkillClassifier.ClassifyAction(Meta(7487, 3, cast100ms: 18, range: 6, attackType: phys, casterRole: melee)) == BlmSkillFamily.Heavy, "SAM Midare Setsugekka -> Heavy");
        Check(JobSkillClassifier.ClassifyAction(Meta(16486, 3, range: 6, attackType: phys, casterRole: melee)) == BlmSkillFamily.Heavy, "SAM Kaeshi: Setsugekka -> Heavy");
        Check(JobSkillClassifier.ClassifyAction(Meta(36966, 3, cast100ms: 18, range: 6, attackType: phys, casterRole: melee)) == BlmSkillFamily.Heavy, "SAM Tendo Setsugekka -> Heavy");
        Check(JobSkillClassifier.ClassifyAction(Meta(7489, 3, cast100ms: 18, range: 6, attackType: phys, casterRole: melee)) == BlmSkillFamily.Cast, "SAM Higanbana -> Cast");

        // Melee finishers, warps, fields, controls, self-heals.
        Check(JobSkillClassifier.ClassifyAction(Meta(25769, 3, castType: 2, effectRange: 5, range: -1, attackType: phys, casterRole: melee)) == BlmSkillFamily.Heavy, "MNK Phantom Rush -> Heavy");
        Check(JobSkillClassifier.ClassifyAction(Meta(16492, 4, recast100ms: 15, attackType: 5, casterRole: melee)) == BlmSkillFamily.Heavy, "NIN Hyosho Ranryu -> Heavy");
        Check(JobSkillClassifier.ClassifyAction(Meta(24398, 2, cast100ms: 13, castType: 2, effectRange: 5, attackType: 5, casterRole: melee)) == BlmSkillFamily.Heavy, "RPR Communio -> Heavy");
        Check(JobSkillClassifier.ClassifyAction(Meta(34631, 3, recast100ms: 30, castType: 2, effectRange: 5, range: -1, attackType: phys, casterRole: melee)) == BlmSkillFamily.Heavy, "VPR Ouroboros -> Heavy");
        Check(JobSkillClassifier.ClassifyAction(Meta(2262, 4, recast100ms: 600, range: 20, attackType: 0, affectsPosition: true, targetArea: true, canTargetHostile: false, casterRole: melee)) == BlmSkillFamily.Warp, "NIN Shukuchi -> Warp");
        Check(JobSkillClassifier.ClassifyAction(Meta(24401, 4, recast100ms: 200, range: 0, attackType: 0, affectsPosition: true, canTargetHostile: false, canTargetSelf: true, casterRole: melee)) == BlmSkillFamily.Warp, "RPR Hell's Ingress -> Warp");
        Check(JobSkillClassifier.ClassifyAction(Meta(2270, 4, recast100ms: 15, castType: 7, effectRange: 5, range: 0, attackType: 5, canTargetHostile: false, canTargetSelf: true, casterRole: melee)) == BlmSkillFamily.Field, "NIN Doton -> Field");
        Check(JobSkillClassifier.ClassifyAction(Meta(7549, 4, recast100ms: 900, range: 10, attackType: phys, casterRole: melee)) == BlmSkillFamily.Control, "Melee Feint -> Control");
        Check(JobSkillClassifier.ClassifyAction(Meta(7863, 4, recast100ms: 400, range: -1, attackType: phys, casterRole: melee)) == BlmSkillFamily.Control, "Melee Leg Sweep -> Control");
        Check(JobSkillClassifier.ClassifyAction(Meta(7541, 4, recast100ms: 1200, range: 0, attackType: 0, canTargetHostile: false, canTargetSelf: true, casterRole: melee)) == BlmSkillFamily.Heal, "Second Wind -> Heal");
    }

    private static void TestPhysicalRangedClassification()
    {
        const byte ranged = JobSkillClassifier.RoleRangedOrCaster;
        const byte phys = JobSkillClassifier.AttackTypeWeaponPhysical;

        // Single-target ranged shots (normalized 25m range) -> Quick.
        var brdRange = JobSkillClassifier.NormalizeWeaponRange(-1, 23);
        Check(JobSkillClassifier.ClassifyAction(Meta(16495, 3, range: brdRange, attackType: phys, casterRole: ranged)) == BlmSkillFamily.Quick, "BRD Burst Shot -> Quick");
        Check(JobSkillClassifier.ClassifyAction(Meta(7411, 3, range: JobSkillClassifier.NormalizeWeaponRange(-1, 31), attackType: phys, casterRole: ranged)) == BlmSkillFamily.Quick, "MCH Heated Split Shot -> Quick");
        Check(JobSkillClassifier.ClassifyAction(Meta(15989, 3, range: JobSkillClassifier.NormalizeWeaponRange(-1, 38), attackType: phys, casterRole: ranged)) == BlmSkillFamily.Quick, "DNC Cascade -> Quick");

        // Ranged AoE -> MeleeAoe.
        Check(JobSkillClassifier.ClassifyAction(Meta(106, 3, castType: 3, effectRange: 12, range: 12, attackType: phys, casterRole: ranged)) == BlmSkillFamily.MeleeAoe, "BRD Quick Nock -> MeleeAoe");
        Check(JobSkillClassifier.ClassifyAction(Meta(15993, 3, castType: 2, effectRange: 5, range: 0, attackType: phys, canTargetHostile: false, canTargetSelf: true, casterRole: ranged)) == BlmSkillFamily.MeleeAoe, "DNC Windmill -> MeleeAoe");

        // DoTs, Heavy finishers, Warps, Controls, Heals, Buffs.
        Check(JobSkillClassifier.ClassifyAction(Meta(7406, 3, range: brdRange, attackType: phys, casterRole: ranged)) == BlmSkillFamily.Dot, "BRD Caustic Bite -> Dot");
        Check(JobSkillClassifier.ClassifyAction(Meta(7407, 3, range: brdRange, attackType: phys, casterRole: ranged)) == BlmSkillFamily.Dot, "BRD Stormbite -> Dot");
        Check(JobSkillClassifier.ClassifyAction(Meta(16496, 3, castType: 4, effectRange: 25, range: 25, attackType: phys, casterRole: ranged)) == BlmSkillFamily.Heavy, "BRD Apex Arrow -> Heavy");
        Check(JobSkillClassifier.ClassifyAction(Meta(16498, 3, recast100ms: 200, cooldownGroup: 5, range: 25, attackType: phys, casterRole: ranged)) == BlmSkillFamily.Heavy, "MCH Drill -> Heavy");
        Check(JobSkillClassifier.ClassifyAction(Meta(25788, 3, recast100ms: 600, cooldownGroup: 12, castType: 4, effectRange: 25, range: 25, attackType: phys, casterRole: ranged)) == BlmSkillFamily.Heavy, "MCH Chain Saw -> Heavy");
        Check(JobSkillClassifier.ClassifyAction(Meta(16196, 3, castType: 2, effectRange: 15, range: 0, attackType: phys, canTargetHostile: false, canTargetSelf: true, casterRole: ranged)) == BlmSkillFamily.Heavy, "DNC Quadruple Technical Finish -> Heavy");
        Check(JobSkillClassifier.ClassifyAction(Meta(25792, 3, castType: 4, effectRange: 25, range: 25, attackType: phys, casterRole: ranged)) == BlmSkillFamily.Heavy, "DNC Starfall Dance -> Heavy");
        Check(JobSkillClassifier.ClassifyAction(Meta(16010, 4, recast100ms: 300, range: 0, attackType: 0, affectsPosition: true, canTargetHostile: false, canTargetSelf: true, casterRole: ranged)) == BlmSkillFamily.Warp, "DNC En Avant -> Warp");
        Check(JobSkillClassifier.ClassifyAction(Meta(112, 4, recast100ms: 300, range: 15, attackType: phys, affectsPosition: true, casterRole: ranged)) == BlmSkillFamily.Warp, "BRD Repelling Shot -> Warp");
        Check(JobSkillClassifier.ClassifyAction(Meta(16015, 4, recast100ms: 600, castType: 2, effectRange: 5, range: 0, attackType: 0, canTargetHostile: false, canTargetSelf: true, casterRole: ranged)) == BlmSkillFamily.Heal, "DNC Curing Waltz -> Heal");
        Check(JobSkillClassifier.ClassifyAction(Meta(7551, 4, recast100ms: 300, range: 25, attackType: phys, casterRole: ranged)) == BlmSkillFamily.Control, "Head Graze -> Control");
        Check(JobSkillClassifier.ClassifyAction(Meta(2887, 4, recast100ms: 1200, range: 25, attackType: phys, casterRole: ranged)) == BlmSkillFamily.Control, "MCH Dismantle -> Control");
    }

    private static void TestMagicalRangedClassification()
    {
        const byte caster = JobSkillClassifier.RoleRangedOrCaster;

        // SMN
        Check(JobSkillClassifier.ClassifyAction(Meta(3579, 2, cast100ms: 15, casterRole: caster)) == BlmSkillFamily.Cast, "SMN Ruin III -> Cast");
        Check(JobSkillClassifier.ClassifyAction(Meta(7426, 2, castType: 2, effectRange: 5, casterRole: caster)) == BlmSkillFamily.Wide, "SMN Ruin IV -> Wide");
        Check(JobSkillClassifier.ClassifyAction(Meta(3582, 4, recast100ms: 200, cooldownGroup: 5, castType: 2, effectRange: 5, casterRole: caster)) == BlmSkillFamily.Heavy, "SMN Deathflare -> Heavy");
        Check(JobSkillClassifier.ClassifyAction(Meta(25835, 2, castType: 2, effectRange: 5, affectsPosition: true, casterRole: caster)) == BlmSkillFamily.Warp, "SMN Crimson Cyclone -> Warp");
        Check(JobSkillClassifier.ClassifyAction(Meta(25799, 4, recast100ms: 600, range: 0, attackType: 0, canTargetHostile: false, canTargetSelf: true, casterRole: caster)) == BlmSkillFamily.Field, "SMN Radiant Aegis -> Field");
        Check(JobSkillClassifier.ClassifyAction(Meta(25830, 4, recast100ms: 200, range: 30, attackType: 0, canTargetHostile: false, canTargetSelf: true, canTargetParty: true, casterRole: caster)) == BlmSkillFamily.Heal, "SMN Rekindle -> Heal");

        // RDM
        Check(JobSkillClassifier.ClassifyAction(Meta(37004, 2, cast100ms: 20, casterRole: caster)) == BlmSkillFamily.Cast, "RDM Jolt III -> Cast");
        Check(JobSkillClassifier.ClassifyAction(Meta(25855, 2, cast100ms: 50, casterRole: caster)) == BlmSkillFamily.Cast, "RDM Verthunder III -> Cast");
        Check(JobSkillClassifier.ClassifyAction(Meta(16526, 2, cast100ms: 50, castType: 2, effectRange: 5, casterRole: caster)) == BlmSkillFamily.Wide, "RDM Impact -> Wide");
        Check(JobSkillClassifier.ClassifyAction(Meta(7525, 2, castType: 2, effectRange: 5, casterRole: caster)) == BlmSkillFamily.Heavy, "RDM Verflare -> Heavy");
        Check(JobSkillClassifier.ClassifyAction(Meta(16530, 2, castType: 2, effectRange: 5, casterRole: caster)) == BlmSkillFamily.Heavy, "RDM Scorch -> Heavy");
        Check(JobSkillClassifier.ClassifyAction(Meta(25858, 2, castType: 4, effectRange: 25, casterRole: caster)) == BlmSkillFamily.Heavy, "RDM Resolution -> Heavy");
        Check(JobSkillClassifier.ClassifyAction(Meta(7527, 3, recast100ms: 15, range: -1, attackType: 5, casterRole: caster)) == BlmSkillFamily.MeleeCombo, "RDM Enchanted Riposte -> MeleeCombo");
        Check(JobSkillClassifier.ClassifyAction(Meta(7506, 4, recast100ms: 350, affectsPosition: true, casterRole: caster)) == BlmSkillFamily.Warp, "RDM Corps-a-corps -> Warp");
        Check(JobSkillClassifier.ClassifyAction(Meta(7514, 2, cast100ms: 20, range: 30, attackType: 5, canTargetHostile: false, canTargetSelf: true, canTargetParty: true, canTargetAlly: true, casterRole: caster)) == BlmSkillFamily.Heal, "RDM Vercure -> Heal");
        Check(JobSkillClassifier.ClassifyAction(Meta(7523, 2, cast100ms: 100, range: 30, attackType: 5, deadTargetBehaviour: 1, canTargetHostile: false, canTargetParty: true, canTargetAlly: true, casterRole: caster)) == BlmSkillFamily.Heal, "RDM Verraise -> Heal");
        Check(JobSkillClassifier.ClassifyAction(Meta(25857, 4, recast100ms: 1200, castType: 2, effectRange: 30, range: 0, attackType: 0, canTargetHostile: false, canTargetSelf: true, casterRole: caster)) == BlmSkillFamily.Field, "RDM Magick Barrier -> Field");

        // PCT
        Check(JobSkillClassifier.ClassifyAction(Meta(34650, 2, cast100ms: 15, casterRole: caster)) == BlmSkillFamily.Cast, "PCT Fire in Red -> Cast");
        Check(JobSkillClassifier.ClassifyAction(Meta(34662, 2, castType: 2, effectRange: 5, casterRole: caster)) == BlmSkillFamily.Wide, "PCT Holy in White -> Wide");
        Check(JobSkillClassifier.ClassifyAction(Meta(34681, 2, castType: 2, effectRange: 5, casterRole: caster)) == BlmSkillFamily.Heavy, "PCT Star Prism -> Heavy");
        Check(JobSkillClassifier.ClassifyAction(Meta(34678, 2, castType: 2, effectRange: 5, casterRole: caster)) == BlmSkillFamily.Heavy, "PCT Hammer Stamp -> Heavy");
        Check(JobSkillClassifier.ClassifyAction(Meta(34688, 2, cast100ms: 40, recast100ms: 60, castType: 4, effectRange: 25, casterRole: caster)) == BlmSkillFamily.Heavy, "PCT Rainbow Drip -> Heavy");
        Check(JobSkillClassifier.ClassifyAction(Meta(34684, 4, recast100ms: 200, range: 0, attackType: 0, affectsPosition: true, canTargetHostile: false, canTargetSelf: true, casterRole: caster)) == BlmSkillFamily.Warp, "PCT Smudge -> Warp");
        Check(JobSkillClassifier.ClassifyAction(Meta(34675, 4, recast100ms: 1200, castType: 2, effectRange: 30, range: 0, attackType: 0, targetArea: true, canTargetHostile: false, casterRole: caster)) == BlmSkillFamily.Field, "PCT Starry Muse -> Field");
        Check(JobSkillClassifier.ClassifyAction(Meta(34664, 2, cast100ms: 30, recast100ms: 40, range: 0, attackType: 0, canTargetHostile: false, canTargetSelf: true, casterRole: caster)) == BlmSkillFamily.Heal, "PCT Pom Motif -> Heal (cast charge + gentle lift)");
    }

    private static void TestGenericMetadataFallbacksWithoutOverrides()
    {
        // Exercise purely synthetic ActionIds (99000+) to verify every generic Lumina rule works for future 8.x skills!
        Check(JobSkillClassifier.ClassifyAction(Meta(99001, 4, affectsPosition: true)) == BlmSkillFamily.Warp, "Generic Warp");
        Check(JobSkillClassifier.ClassifyAction(Meta(99002, 2, deadTargetBehaviour: 1, canTargetHostile: false, canTargetParty: true)) == BlmSkillFamily.Heal, "Generic Raise -> Heal");
        Check(JobSkillClassifier.ClassifyAction(Meta(99003, 4, targetArea: true, canTargetHostile: false, attackType: 0)) == BlmSkillFamily.Field, "Generic TargetArea -> Field");
        Check(JobSkillClassifier.ClassifyAction(Meta(99004, 4, attackType: 0, canTargetHostile: false, canTargetParty: true, canTargetSelf: false, casterRole: 4)) == BlmSkillFamily.Heal, "Generic party-only heal ability -> Heal");
        Check(JobSkillClassifier.ClassifyAction(Meta(99005, 4, attackType: 0, effectRange: 20, canTargetHostile: false, canTargetSelf: true, hasSelfStatus: false, casterRole: 4)) == BlmSkillFamily.Heal, "Generic healer AoE instant heal -> Heal");
        Check(JobSkillClassifier.ClassifyAction(Meta(99006, 4, attackType: 0, recast100ms: 900, effectRange: 15, canTargetHostile: false, canTargetSelf: true, casterRole: 1)) == BlmSkillFamily.Field, "Generic tank raid dome -> Field");
        Check(JobSkillClassifier.ClassifyAction(Meta(99007, 4, attackType: 0, canTargetHostile: false, canTargetSelf: true, casterRole: 2)) == BlmSkillFamily.Buff, "Generic self buff -> Buff");
        Check(JobSkillClassifier.ClassifyAction(Meta(99008, 4, attackType: 0, canTargetHostile: true, casterRole: 1)) == BlmSkillFamily.Control, "Generic hostile non-attack ability -> Control");
        Check(JobSkillClassifier.ClassifyAction(Meta(99009, 2, cast100ms: 20, effectRange: 0, castType: 1)) == BlmSkillFamily.Cast, "Generic single cast spell -> Cast");
        Check(JobSkillClassifier.ClassifyAction(Meta(99010, 2, cast100ms: 20, effectRange: 5, castType: 2)) == BlmSkillFamily.Wide, "Generic AoE cast spell -> Wide");
        Check(JobSkillClassifier.ClassifyAction(Meta(99011, 2, cast100ms: 35, effectRange: 0)) == BlmSkillFamily.Heavy, "Generic long cast spell -> Heavy");
        Check(JobSkillClassifier.ClassifyAction(Meta(99012, 2, cast100ms: 0, effectRange: 0)) == BlmSkillFamily.Quick, "Generic instant single spell -> Quick");
        Check(JobSkillClassifier.ClassifyAction(Meta(99013, 2, cast100ms: 0, effectRange: 5, cooldownGroup: 10)) == BlmSkillFamily.Heavy, "Generic non-GCD instant AoE spell -> Heavy");
        Check(JobSkillClassifier.ClassifyAction(Meta(99014, 3, cast100ms: 15, range: 3, attackType: 1, casterRole: 2)) == BlmSkillFamily.Heavy, "Generic cast weaponskill -> Heavy");
        Check(JobSkillClassifier.ClassifyAction(Meta(99015, 3, recast100ms: 200, cooldownGroup: 5, range: 3, attackType: 1, casterRole: 2)) == BlmSkillFamily.Heavy, "Generic CD weaponskill -> Heavy");
        Check(JobSkillClassifier.ClassifyAction(Meta(99016, 3, effectRange: 5, castType: 2, range: 3, attackType: 1, casterRole: 2)) == BlmSkillFamily.MeleeAoe, "Generic AoE weaponskill -> MeleeAoe");
        Check(JobSkillClassifier.ClassifyAction(Meta(99017, 3, range: 20, attackType: 4, casterRole: 3)) == BlmSkillFamily.Quick, "Generic ranged single weaponskill -> Quick");
        Check(JobSkillClassifier.ClassifyAction(Meta(99018, 3, range: 3, attackType: 1, casterRole: 2)) == BlmSkillFamily.MeleeCombo, "Generic melee single weaponskill -> MeleeCombo");
        Check(JobSkillClassifier.ClassifyAction(Meta(99019, 4, recast100ms: 600, attackType: 1, casterRole: 2)) == BlmSkillFamily.Heavy, "Generic 60s attack ability -> Heavy");
        Check(JobSkillClassifier.ClassifyAction(Meta(99020, 4, recast100ms: 150, effectRange: 5, attackType: 5, casterRole: 3)) == BlmSkillFamily.Wide, "Generic caster magic AoE ability -> Wide");
        Check(JobSkillClassifier.ClassifyAction(Meta(99021, 4, recast100ms: 150, effectRange: 5, attackType: 1, casterRole: 2)) == BlmSkillFamily.MeleeAoe, "Generic melee AoE ability -> MeleeAoe");
        Check(JobSkillClassifier.ClassifyAction(Meta(99022, 4, recast100ms: 150, range: 20, attackType: 4, casterRole: 3)) == BlmSkillFamily.Quick, "Generic ranged attack ability -> Quick");
        Check(JobSkillClassifier.ClassifyAction(Meta(99023, 4, recast100ms: 150, range: 3, attackType: 1, casterRole: 2)) == BlmSkillFamily.MeleeCombo, "Generic melee attack ability -> MeleeCombo");
    }
}
