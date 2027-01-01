using System;
using System.Numerics;
using PovPlus;

internal static class ImmersiveMotionRouterTests
{
    private static int assertions;

    private static void Check(bool condition, string message)
    {
        assertions++;
        if (!condition)
            throw new Exception($"ImmersiveMotionRouterTests failed: {message}");
    }

    private static BlmMotionSettings BlmSettings(
        ImmersiveAlgorithmMode mode = ImmersiveAlgorithmMode.BasePlusBlm,
        ImmersiveMotionStyle style = ImmersiveMotionStyle.Natural,
        float strength = 100f,
        float softnessMs = 140f,
        bool turn = true,
        bool combat = true,
        bool jobStyle = true) =>
        new(mode, style, strength, softnessMs, turn, combat, jobStyle);

    public static void Run()
    {
        assertions = 0;
        TestShouldSuspendAndModeNormalizationPolicy();
        TestBaseOnlyAndSkillsModeSwitchingIsSmoothWithZeroReplay();
        TestAllCombatJobsActiveWhileNonCombatFallsBackToBase();
        TestJumpingPassesThroughInAllModes();
        TestSuspendedDormancyResetPreventsMountJumps();
        TestViewSwitchingFadeOutAndLegacyMutualExclusion();
        TestShoulderRigLagAndSpeedZoomAntiDuplicationPlumbing();
        Console.WriteLine($"PASS: ImmersiveMotionRouterTests ({assertions} assertions).");
    }

    private static void TestShouldSuspendAndModeNormalizationPolicy()
    {
        // Legacy 0 and undefined values normalize safely to BasePlusBlm; BaseOnly and BasePlusBlm stay intact.
        Check(ImmersiveMotionRouter.NormalizeMode((ImmersiveAlgorithmMode)0) == ImmersiveAlgorithmMode.BasePlusBlm,
            "Legacy 0 config normalizes safely to BasePlusBlm");
        Check(ImmersiveMotionRouter.NormalizeMode((ImmersiveAlgorithmMode)999) == ImmersiveAlgorithmMode.BasePlusBlm,
            "Undefined mode normalizes safely to BasePlusBlm");
        Check(ImmersiveMotionRouter.NormalizeMode(ImmersiveAlgorithmMode.BaseOnly) == ImmersiveAlgorithmMode.BaseOnly,
            "BaseOnly stays BaseOnly");
        Check(ImmersiveMotionRouter.NormalizeMode(ImmersiveAlgorithmMode.BasePlusBlm) == ImmersiveAlgorithmMode.BasePlusBlm,
            "BasePlusBlm stays BasePlusBlm");

        // Both BaseOnly and BasePlusBlm allow Jumping through to BlmMotionEngine; all other suspend flags remain active.
        foreach (var mode in new[] { ImmersiveAlgorithmMode.BaseOnly, ImmersiveAlgorithmMode.BasePlusBlm })
        {
            Check(!ImmersiveCameraPolicy.ShouldSuspendForMode(mode,
                false, false, false, false, false, false, false, false), $"{mode} no flags -> active");
            Check(!ImmersiveCameraPolicy.ShouldSuspendForMode(mode,
                false, false, false, false, false, true, false, false), $"{mode} must NOT suspend on Jumping");
            Check(ImmersiveCameraPolicy.ShouldSuspendForMode(mode,
                false, true, false, false, false, false, false, false), $"{mode} suspends on calibration");
            Check(ImmersiveCameraPolicy.ShouldSuspendForMode(mode,
                false, false, true, false, false, false, false, false), $"{mode} suspends on GPose");
            Check(ImmersiveCameraPolicy.ShouldSuspendForMode(mode,
                false, false, false, true, false, false, false, false), $"{mode} suspends on riding");
            Check(ImmersiveCameraPolicy.ShouldSuspendForMode(mode,
                false, false, false, false, true, false, false, false), $"{mode} suspends on flight");
            Check(ImmersiveCameraPolicy.ShouldSuspendForMode(mode,
                false, false, false, false, false, false, true, false), $"{mode} suspends on swimming");
            Check(ImmersiveCameraPolicy.ShouldSuspendForMode(mode,
                false, false, false, false, false, false, false, true), $"{mode} suspends on diving");
        }
    }

    private static void TestBaseOnlyAndSkillsModeSwitchingIsSmoothWithZeroReplay()
    {
        const float dt = 1f / 60f;
        var router = new ImmersiveMotionRouter();
        var baseHead = new Vector3(0f, 1.60f, 0f);
        var root = Vector3.Zero;
        uint frame = 0;

        // 1. Cold start with legacy mode=0 normalizes to BasePlusBlm and seeds with exact Vector3.Zero.
        frame++;
        var blmPostureHead = baseHead + new Vector3(0f, 0.12f, 0.08f);
        var staleCast = new BlmActionEvent(5, 3577, BlmSkillFamily.Cast, BlmActionEventKind.CastSuccess, 2f, 2f);
        var first = router.UpdateBlm(
            frame, 1, 10, root, root, root + blmPostureHead,
            0f, 0f, 0f, 0f, 6f, 0.9424778f, 0f, 0f, false, true, false,
            false, false, false, true, isCombatJobPve: true, isBlackMage: true, false, true,
            false, 0, BlmSkillFamily.None, 0f, 0f, staleCast,
            BlmSettings((ImmersiveAlgorithmMode)0), shoulder: false, dt);
        Check(router.BlmActive && first == Vector3.Zero,
            "Legacy mode 0 normalizes to BasePlusBlm and seeds with exact Vector3.Zero");

        // Drive active Fire IV cast charge.
        Vector3 chargeOut = Vector3.Zero;
        for (int i = 1; i <= 30; i++)
        {
            frame++;
            chargeOut = router.UpdateBlm(
                frame, 1, 10, root, root, root + blmPostureHead,
                0f, 0f, 0f, 0f, 6f, 0.9424778f, 0f, 0f, false, true, true,
                false, false, false, true, isCombatJobPve: true, isBlackMage: true, false, true,
                true, 3577, BlmSkillFamily.Cast, i / 40f, 2.0f, staleCast,
                BlmSettings(ImmersiveAlgorithmMode.BasePlusBlm), shoulder: false, dt);
        }
        Check(chargeOut.Y > 0.002f, $"BasePlusBlm produces positive cast charge (got Y={chargeOut.Y:F5})");

        // 2. Switch BasePlusBlm -> BaseOnly mid-cast: smoothly decays charge without jumping.
        var prevY = chargeOut.Y;
        float decayedY = prevY;
        for (int i = 0; i < 20; i++)
        {
            frame++;
            var off = router.UpdateBlm(
                frame, 1, 10, root, root, root + blmPostureHead,
                0f, 0f, 0f, 0f, 6f, 0.9424778f, 0f, 0f, false, true, true,
                false, false, false, true, isCombatJobPve: true, isBlackMage: true, false, true,
                true, 3577, BlmSkillFamily.Cast, 0.8f, 2.0f,
                new BlmActionEvent(6, 16507, BlmSkillFamily.Heavy, BlmActionEventKind.InstantCast, 0f, 0f),
                BlmSettings(ImmersiveAlgorithmMode.BaseOnly), shoulder: false, dt);
            Check(off.Y <= prevY + 1e-5f, "BasePlusBlm -> BaseOnly decays cast charge monotonically");
            prevY = off.Y;
            decayedY = off.Y;
        }
        Check(router.BlmActive && MathF.Abs(decayedY) < 0.0005f,
            $"BaseOnly smoothly decays prior cast charge to ~0 (got Y={decayedY:F5})");

        // 3. Switch BaseOnly -> BasePlusBlm: event seq 6 already seen in BaseOnly must NOT replay!
        frame++;
        var backToSkills = router.UpdateBlm(
            frame, 1, 10, root, root, root + blmPostureHead,
            0f, 0f, 0f, 0f, 6f, 0.9424778f, 0f, 0f, false, true, true,
            false, false, false, true, isCombatJobPve: true, isBlackMage: true, false, true,
            false, 0, BlmSkillFamily.None, 0f, 0f,
            new BlmActionEvent(6, 16507, BlmSkillFamily.Heavy, BlmActionEventKind.InstantCast, 0f, 0f),
            BlmSettings(ImmersiveAlgorithmMode.BasePlusBlm), shoulder: false, dt);
        Check(backToSkills.Length() < 0.001f, $"BaseOnly -> BasePlusBlm does not replay old seq 6 (got {backToSkills.Length():F5})");
    }

    private static void TestAllCombatJobsActiveWhileNonCombatFallsBackToBase()
    {
        const float dt = 1f / 60f;
        var baseHead = new Vector3(0f, 1.60f, 0f);
        var root = Vector3.Zero;

        // Non-BLM combat job (e.g., SAM/WHM/PLD): isCombatJobPve=true, isBlackMage=false triggers MeleeCombo and Heal!
        {
            var router = new ImmersiveMotionRouter();
            router.UpdateBlm(
                1, 1, 10, root, root, baseHead,
                0f, 0f, 0f, 0f, 6f, 0.9424778f, 0f, 0f, false, true, true,
                false, false, false, true, isCombatJobPve: true, isBlackMage: false, false, true,
                false, 0, BlmSkillFamily.None, 0f, 0f, BlmActionEvent.None,
                BlmSettings(ImmersiveAlgorithmMode.BasePlusBlm), shoulder: false, dt);

            float minMeleeY = 0f, maxMeleeX = 0f;
            var comboEv = new BlmActionEvent(10, 9, BlmSkillFamily.MeleeCombo, BlmActionEventKind.InstantCast, 0f, 0f);
            for (uint f = 2; f <= 20; f++)
            {
                var off = router.UpdateBlm(
                    f, 1, 10, root, root, baseHead,
                    0f, 0f, 0f, 0f, 6f, 0.9424778f, 0f, 0f, false, true, true,
                    false, false, false, true, isCombatJobPve: true, isBlackMage: false, false, true,
                    false, 0, BlmSkillFamily.None, 0f, 0f, f == 2 ? comboEv : BlmActionEvent.None,
                    BlmSettings(ImmersiveAlgorithmMode.BasePlusBlm), shoulder: false, dt);
                minMeleeY = MathF.Min(minMeleeY, off.Y);
                maxMeleeX = MathF.Max(maxMeleeX, off.X);
            }
            Check(minMeleeY < -0.009f && maxMeleeX > 0.0025f,
                $"Non-BLM combat job triggers MeleeCombo through router (minY={minMeleeY:F5}, maxX={maxMeleeX:F5})");
        }

        // Non-combat job (crafter/gatherer/PvP): isCombatJobPve=false ignores skill events.
        {
            var router = new ImmersiveMotionRouter();
            router.UpdateBlm(
                1, 1, 10, root, root, baseHead,
                0f, 0f, 0f, 0f, 6f, 0.9424778f, 0f, 0f, false, true, false,
                false, false, false, false, isCombatJobPve: false, isBlackMage: false, false, true,
                false, 0, BlmSkillFamily.None, 0f, 0f, BlmActionEvent.None,
                BlmSettings(ImmersiveAlgorithmMode.BasePlusBlm), shoulder: false, dt);
            var ev = new BlmActionEvent(11, 16507, BlmSkillFamily.Heavy, BlmActionEventKind.InstantCast, 0f, 0f);
            for (uint f = 2; f <= 15; f++)
            {
                var off = router.UpdateBlm(
                    f, 1, 10, root, root, baseHead,
                    0f, 0f, 0f, 0f, 6f, 0.9424778f, 0f, 0f, false, true, false,
                    false, false, false, false, isCombatJobPve: false, isBlackMage: false, false, true,
                    false, 0, BlmSkillFamily.None, 0f, 0f, f == 2 ? ev : BlmActionEvent.None,
                    BlmSettings(ImmersiveAlgorithmMode.BasePlusBlm), shoulder: false, dt);
                Check(off == Vector3.Zero, $"Non-combat job ignores skill events cleanly (f={f}, off={off})");
            }
        }
    }

    private static void TestJumpingPassesThroughInAllModes()
    {
        const float dt = 1f / 60f;
        var baseHead = new Vector3(0f, 1.60f, 0f);

        foreach (var mode in new[] { ImmersiveAlgorithmMode.BaseOnly, ImmersiveAlgorithmMode.BasePlusBlm })
        {
            var router = new ImmersiveMotionRouter();
            var root = Vector3.Zero;
            float takeoffMinY = 0f, midAirMaxY = 0f, landMinY = 0f;

            for (uint f = 1; f <= 160; f++)
            {
                var t = (f - 1) * dt;
                var jumping = t >= 0.60f && t < 1.40f;
                if (f > 1) root.Z += 6.0f * dt;
                if (jumping)
                {
                    var u = (t - 0.60f) / 0.80f;
                    root.Y = 4f * 0.90f * u * (1f - u);
                }
                else
                {
                    root.Y = 0f;
                }

                var suspended = ImmersiveCameraPolicy.ShouldSuspendForMode(
                    mode, false, false, false, false, false, jumping, false, false);
                Check(!suspended, $"{mode} must not suspend while jumping");

                var bob = 0.035f * MathF.Sin(2f * MathF.PI * 3f * t);
                var off = router.UpdateBlm(
                    f, 1, 10, root, root, root + baseHead + new Vector3(0f, bob, 0f),
                    0f, 0f, 0f, 0f, 6f, 0.9424778f, 0f, 0f, false, true, false,
                    jumping, false, false, false, isCombatJobPve: true, isBlackMage: true, suspended, true,
                    false, 0, BlmSkillFamily.None, 0f, 0f, BlmActionEvent.None,
                    BlmSettings(mode), shoulder: false, dt);

                if (t >= 0.60f && t < 0.78f) takeoffMinY = MathF.Min(takeoffMinY, off.Y);
                if (t >= 0.95f && t < 1.35f) midAirMaxY = MathF.Max(midAirMaxY, MathF.Abs(off.Y));
                if (t >= 1.40f && t < 1.65f) landMinY = MathF.Min(landMinY, off.Y);
            }

            Check(takeoffMinY < -0.0015f, $"{mode} jump takeoff produces mild lag (minY={takeoffMinY:F5})");
            Check(midAirMaxY < 0.0015f, $"{mode} jump withdraws running gait mid-air (midAirMaxY={midAirMaxY:F5})");
            Check(landMinY < -0.010f, $"{mode} jump landing produces clear downward buffer (landMinY={landMinY:F5})");
        }
    }

    private static void TestSuspendedDormancyResetPreventsMountJumps()
    {
        const float dt = 1f / 60f;
        var baseHead = new Vector3(0f, 1.60f, 0f);

        // Case 1: Active running -> mount/flight at 15m/s & +10m altitude -> dismount at new posture & camera yaw -> zero jump & zero fake landing/braking shock.
        {
            var router = new ImmersiveMotionRouter();
            var root = Vector3.Zero;
            uint frame = 0;

            for (int i = 0; i < 40; i++)
            {
                frame++;
                root.Z += 6.0f * dt;
                var bob = 0.03f * MathF.Sin(2f * MathF.PI * 2.5f * frame * dt);
                router.UpdateBlm(
                    frame, 1, 10, root, root, root + baseHead + new Vector3(0f, bob, 0f),
                    0f, 0f, 0f, 0f, 6f, 0.9424778f, 0f, 0f, false, true, false,
                    false, false, false, false, isCombatJobPve: true, isBlackMage: true, false, true,
                    false, 0, BlmSkillFamily.None, 0f, 0f, BlmActionEvent.None,
                    BlmSettings(), shoulder: false, dt);
            }
            Check(router.BlmActive, "Precondition: engine active while running");

            bool sawFadingOut = false;
            for (int i = 0; i < 60; i++)
            {
                frame++;
                root.Z += 15.0f * dt;
                root.Y = i < 30 ? i * 0.35f : MathF.Max(0f, (60 - i) * 0.35f);
                var suspended = ImmersiveCameraPolicy.ShouldSuspendForMode(
                    ImmersiveAlgorithmMode.BasePlusBlm, false, false, false, riding: true, inFlight: true, false, false, false);
                var off = router.UpdateBlm(
                    frame, 1, 10, root, root, root + new Vector3(0f, 2.35f, 0.15f),
                    0f, 0f, 0f, 0f, 6f, 0.9424778f, 0f, 0f, false, true, false,
                    false, true, false, false, isCombatJobPve: true, isBlackMage: true, suspended, true,
                    false, 0, BlmSkillFamily.None, 0f, 0f, BlmActionEvent.None,
                    BlmSettings(), shoulder: false, dt);
                if (i < 5 && off.Length() > 1e-4f) sawFadingOut = true;
            }
            Check(sawFadingOut, "Mounting smoothly fades out instead of snapping");
            Check(!router.BlmActive, "Mounted dormancy resets engine once fade-out completes");

            root.Y = 0f;
            var dismountHead = new Vector3(0.05f, 1.35f, 0.12f);
            frame++;
            var firstOnFoot = router.UpdateBlm(
                frame, 1, 10, root, root, root + dismountHead,
                0f, 0f, 1.5f, -0.3f, 6f, 0.9424778f, 0f, 0f, false, true, false,
                false, false, false, false, isCombatJobPve: true, isBlackMage: true, false, true,
                false, 0, BlmSkillFamily.None, 0f, 0f, BlmActionEvent.None,
                BlmSettings(), shoulder: false, dt);
            frame++;
            var secondOnFoot = router.UpdateBlm(
                frame, 1, 10, root, root, root + dismountHead,
                0f, 0f, 1.5f, -0.3f, 6f, 0.9424778f, 0f, 0f, false, true, false,
                false, false, false, false, isCombatJobPve: true, isBlackMage: true, false, true,
                false, 0, BlmSkillFamily.None, 0f, 0f, BlmActionEvent.None,
                BlmSettings(), shoulder: false, dt);
            Check(firstOnFoot == Vector3.Zero && secondOnFoot == Vector3.Zero,
                $"Resuming on foot after mount dormancy must have zero jump/braking/landing shock (first={firstOnFoot}, second={secondOnFoot})");
        }

        // Case 2: Cold start while already mounted stays dormant until dismount.
        {
            var router = new ImmersiveMotionRouter();
            var root = Vector3.Zero;
            for (uint f = 1; f <= 20; f++)
            {
                root.Z += 12f * dt;
                var off = router.UpdateBlm(
                    f, 1, 10, root, root, root + baseHead,
                    0f, 0f, 0f, 0f, 6f, 0.9424778f, 0f, 0f, false, true, false,
                    false, true, false, false, isCombatJobPve: true, isBlackMage: true, suspended: true, enabled: true,
                    false, 0, BlmSkillFamily.None, 0f, 0f, BlmActionEvent.None,
                    BlmSettings(), shoulder: false, dt);
                Check(off == Vector3.Zero && !router.BlmActive, "Cold start while mounted stays dormant");
            }
        }
    }

    private static void TestViewSwitchingFadeOutAndLegacyMutualExclusion()
    {
        const float dt = 1f / 100f;
        var router = new ImmersiveMotionRouter();
        var root = Vector3.Zero;
        var baseHead = new Vector3(0f, 1.60f, 0f);
        uint frame = 0;

        for (int i = 0; i < 40; i++)
        {
            frame++;
            root.Z += 6f * dt;
            var bob = 0.035f * MathF.Sin(2f * MathF.PI * 2.5f * frame * dt);
            router.UpdateBlm(
                frame, 1, 10, root, root, root + baseHead + new Vector3(0f, bob, 0f),
                0f, 0f, 0f, 0f, 6f, 0.9424778f, 0f, 0f, false, true, false,
                false, false, false, false, isCombatJobPve: true, isBlackMage: true, false, true,
                false, 0, BlmSkillFamily.None, 0f, 0f, BlmActionEvent.None,
                BlmSettings(), shoulder: false, dt);
        }
        Check(router.BlmActive, "3P engine active before entering disabled shoulder");

        bool sawFade = false;
        for (int i = 0; i < 80 && ImmersiveCameraPolicy.ShouldRunShoulder(true, false, router.IsActive); i++)
        {
            frame++;
            root.Z += 6f * dt;
            var bob = 0.035f * MathF.Sin(2f * MathF.PI * 2.5f * frame * dt);
            var off = router.UpdateBlm(
                frame, 1, 10, root, root, root + baseHead + new Vector3(0f, bob, 0f),
                0f, 0f, 0f, 0f, 2.2f, 0.9424778f, 0f, 0f, false, true, false,
                false, false, false, false, isCombatJobPve: true, isBlackMage: true, false, enabled: false,
                false, 0, BlmSkillFamily.None, 0f, 0f, BlmActionEvent.None,
                BlmSettings(), shoulder: true, dt);
            if (off.Length() > 1e-4f) sawFade = true;
        }
        Check(sawFade && !router.IsActive, "Switching to disabled shoulder fades smoothly then clears router state");

        frame++;
        var returnFirst = router.UpdateBlm(
            frame, 1, 10, root, root, root + new Vector3(0.06f, 1.90f, -0.05f),
            0f, 0f, 1.0f, -0.2f, 6f, 0.9424778f, 0f, 0f, false, true, false,
            false, false, false, false, isCombatJobPve: true, isBlackMage: true, false, enabled: true,
            false, 0, BlmSkillFamily.None, 0f, 0f, BlmActionEvent.None,
            BlmSettings(), shoulder: false, dt);
        Check(returnFirst == Vector3.Zero, "Returning to 3P after shoulder fade-out reset seeds with zero jump");

        Check(ImmersiveCameraPolicy.ShouldResetForLegacyThirdPerson(false, true),
            "Setting_FirstPersonOnly resets ordinary 3P");
        Check(!ImmersiveCameraPolicy.ShouldRunThirdPerson(true, false, true, router.IsActive),
            "Setting_FirstPersonOnly blocks ordinary 3P immersive even when active");
    }

    private static void TestShoulderRigLagAndSpeedZoomAntiDuplicationPlumbing()
    {
        const float dt = 1f / 60f;
        var rig = new ShoulderRig();
        var speedZoom = new ShoulderSpeedZoom();
        var profile = new ShoulderProfile
        {
            SpeedZoomEnabled = true,
            SpeedZoomDistance = 0.8f,
            SpeedZoomEnterSeconds = 0.4f,
            SpeedZoomExitSeconds = 0.8f,
            Lag = 0.12f,
            MaxLag = 0.32f,
        };

        Check(rig.LagLength == 0f && speedZoom.Rate == 0f, "Rig.LagLength and SpeedZoom.Rate start at zero");

        var pos = Vector3.Zero;
        float peakLag = 0f;
        float peakRate = 0f;
        for (int i = 0; i < 30; i++)
        {
            pos.Z += 8.0f * dt;
            rig.Follow(pos, dt, profile.Lag, profile.MaxLag, 0f, 0f);
            speedZoom.Update(pos, dt, riding: false, profile);
            peakLag = MathF.Max(peakLag, rig.LagLength);
            peakRate = MathF.Max(peakRate, speedZoom.Rate);
        }
        Check(peakLag > 0.20f && peakLag <= profile.MaxLag + 1e-4f,
            $"ShoulderRig.LagLength tracks bounded movement lag (peakLag={peakLag:F4})");
        Check(peakRate > 0.40f,
            $"ShoulderSpeedZoom.Rate reports meters/second pullback rate (peakRate={peakRate:F4})");

        var routerAtten = new ImmersiveMotionRouter();
        var routerFull = new ImmersiveMotionRouter();
        var baseHead = new Vector3(0f, 1.60f, 0f);
        var ev = new BlmActionEvent(1, 36989, BlmSkillFamily.Heavy, BlmActionEventKind.InstantCast, 0f, 0f);

        for (uint f = 1; f <= 15; f++)
        {
            var e = f == 12 ? ev : BlmActionEvent.None;
            routerAtten.UpdateBlm(
                f, 1, 10, Vector3.Zero, Vector3.Zero, baseHead,
                0f, 0f, 0f, 0f, 3.07f, 0.9424778f, peakLag, peakRate, false, true, true,
                false, false, false, true, isCombatJobPve: true, isBlackMage: true, false, true,
                false, 0, BlmSkillFamily.None, 0f, 0f, e,
                BlmSettings(), shoulder: true, dt);
            routerFull.UpdateBlm(
                f, 1, 10, Vector3.Zero, Vector3.Zero, baseHead,
                0f, 0f, 0f, 0f, 3.07f, 0.9424778f, 0f, 0f, false, true, true,
                false, false, false, true, isCombatJobPve: true, isBlackMage: true, false, true,
                false, 0, BlmSkillFamily.None, 0f, 0f, e,
                BlmSettings(), shoulder: true, dt);
        }

        var offAtten = routerAtten.UpdateBlm(
            16, 1, 10, Vector3.Zero, Vector3.Zero, baseHead,
            0f, 0f, 0f, 0f, 3.07f, 0.9424778f, peakLag, peakRate, false, true, true,
            false, false, false, true, isCombatJobPve: true, isBlackMage: true, false, true,
            false, 0, BlmSkillFamily.None, 0f, 0f, BlmActionEvent.None,
            BlmSettings(), shoulder: true, dt);
        var offFull = routerFull.UpdateBlm(
            16, 1, 10, Vector3.Zero, Vector3.Zero, baseHead,
            0f, 0f, 0f, 0f, 3.07f, 0.9424778f, 0f, 0f, false, true, true,
            false, false, false, true, isCombatJobPve: true, isBlackMage: true, false, true,
            false, 0, BlmSkillFamily.None, 0f, 0f, BlmActionEvent.None,
            BlmSettings(), shoulder: true, dt);

        Check(MathF.Abs(offFull.Z) > 0.004f && MathF.Abs(offAtten.Z) < MathF.Abs(offFull.Z) * 0.55f,
            $"Live rig lag / speedZoom rate attenuates camera-depth recoil (attenZ={offAtten.Z:F5}, fullZ={offFull.Z:F5})");
        Check(MathF.Abs(offAtten.Y) >= MathF.Abs(offFull.Y) * 0.90f,
            $"Depth anti-duplication preserves vertical feel (attenY={offAtten.Y:F5}, fullY={offFull.Y:F5})");

        float minRate = 0f;
        for (int i = 0; i < 30; i++)
        {
            speedZoom.Update(pos, dt, riding: false, profile);
            minRate = MathF.Min(minRate, speedZoom.Rate);
        }
        Check(minRate < -0.05f, $"Stopping produces negative SpeedZoom.Rate during pullback return (minRate={minRate:F4})");

        rig.Reset();
        speedZoom.Reset();
        Check(rig.LagLength == 0f && speedZoom.Rate == 0f, "Reset clears Rig.LagLength and SpeedZoom.Rate");
    }
}
