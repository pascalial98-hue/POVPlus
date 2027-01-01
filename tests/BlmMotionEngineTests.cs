using System;
using System.Numerics;
using PovPlus;

internal static class BlmMotionEngineTests
{
    private const float RefFovRad = 54f * MathF.PI / 180f;
    private static int assertions;

    private static void Check(bool condition, string message)
    {
        assertions++;
        if (!condition)
            throw new Exception($"BlmMotionEngineTests failed: {message}");
    }

    private static bool Near(float actual, float expected, float tolerance = 1e-4f) =>
        float.IsFinite(actual) && MathF.Abs(actual - expected) <= tolerance;

    private static bool NearVec(Vector3 actual, Vector3 expected, float tolerance = 1e-4f) =>
        Near(actual.X, expected.X, tolerance) &&
        Near(actual.Y, expected.Y, tolerance) &&
        Near(actual.Z, expected.Z, tolerance);

    private static BlmMotionSettings DefaultSettings(
        ImmersiveAlgorithmMode mode = ImmersiveAlgorithmMode.BasePlusBlm,
        ImmersiveMotionStyle style = ImmersiveMotionStyle.Natural,
        float strengthPercent = ImmersiveMotionDefaults.DefaultStrengthPercent,
        float softnessMs = ImmersiveMotionDefaults.DefaultSoftnessMs,
        bool attenuateOnTurn = true,
        bool attenuateInCombat = false,
        bool jobStyleModifier = true) =>
        new(mode, style, strengthPercent, softnessMs, attenuateOnTurn, attenuateInCombat, jobStyleModifier);

    private static BlmMotionSample MakeSample(
        uint frame,
        Vector3 root,
        Vector3 localHead,
        bool shoulder = false,
        float yaw = 0f,
        float? modelYaw = null,
        float? cameraYaw = null,
        float cameraPitch = 10f * MathF.PI / 180f,
        float? actualZoom = null,
        float fovRad = RefFovRad,
        float rigLagMeters = 0f,
        float speedZoomRate = 0f,
        nint actorId = 1,
        nint skeletonId = 10,
        bool valid = true,
        bool inCombat = false,
        bool activelyTurning = false,
        bool isJumping = false,
        bool isMountedOrFlying = false,
        bool isSwimming = false,
        bool isWeaponDrawn = false,
        bool isBlackMagePve = true,
        bool? isBlackMage = null,
        bool suspended = false,
        bool enabled = true,
        bool castingActive = false,
        uint castingActionId = 0,
        BlmSkillFamily castingFamily = BlmSkillFamily.None,
        float castFraction = 0f,
        float castTotalSeconds = 0f,
        BlmActionEvent latestEvent = default,
        Vector3? logicalRoot = null)
    {
        var effModelYaw = modelYaw ?? yaw;
        var headYaw = float.IsFinite(effModelYaw) ? effModelYaw : yaw;
        var headWorld = root + ImmersiveCameraMotion.FromCharacterLocal(localHead, headYaw);
        var zoom = actualZoom ?? (shoulder ? BlmMotionEngine.ShoulderReferenceDepthMeters : BlmMotionEngine.ThirdPersonReferenceDepthMeters);
        return new BlmMotionSample(
            Frame: frame,
            ActorId: actorId,
            SkeletonId: skeletonId,
            DrawnRoot: root,
            LogicalRoot: logicalRoot ?? root,
            HeadWorld: headWorld,
            CharacterYaw: yaw,
            ModelYaw: effModelYaw,
            CameraYaw: cameraYaw ?? yaw,
            CameraPitch: cameraPitch,
            ActualZoom: zoom,
            VerticalFovRadians: fovRad,
            RigLagMeters: rigLagMeters,
            SpeedZoomRate: speedZoomRate,
            Valid: valid,
            InCombat: inCombat,
            ActivelyTurningCamera: activelyTurning,
            IsJumping: isJumping,
            IsMountedOrFlying: isMountedOrFlying,
            IsSwimming: isSwimming,
            IsWeaponDrawn: isWeaponDrawn,
            IsCombatJobPve: isBlackMagePve,
            IsBlackMage: isBlackMage ?? isBlackMagePve,
            Suspended: suspended,
            Enabled: enabled,
            CastingActive: castingActive,
            CastingActionId: castingActionId,
            CastingFamily: castingFamily,
            CastFraction: castFraction,
            CastTotalSeconds: castTotalSeconds,
            LatestEvent: latestEvent);
    }

    public static void Run()
    {
        assertions = 0;

        // Core math primitives.
        TestScreenScaleSoftCapAndEnvelopes();

        // Base movement.
        TestBaseBreatheDrawAndHoldZeroRebound();
        TestBaseGaitDirectionsSpeedTiersAnd3HzPhaseLag();
        TestWalkingGaitAnglesAndGain();
        TestThirdPersonZoomResponse();
        TestBaseChangeStartStopReversalAndInPlaceTurn();
        TestBaseJumpTakeoffMidAirWithdrawAndLandingScaling();

        // Auto-attacks and skills share the combat feedback gate.
        TestMeleeStrike();
        TestCombatFeedbackSwitch();

        // 9 Black Mage PvE skill families.
        TestBlmCastAndSlidecastLag();
        TestBlmWideSingleTrigger();
        TestBlmHeavyCastAndInstantAndJobModifier();
        TestBlmQuickAndDotSingleTrigger();
        TestBlmBuffLiftAndFieldSettle();
        TestBlmWarpSilentTransitAndDistanceScaledArrival();
        TestBlmControlCastAndInstant();
        TestBlmRapidChainingContinuityAndNoExplosion();

        // Hard constraints & robustness.
        TestSequenceDeduplication();
        TestCastCancelZeroShockSmoothReturn();
        TestNonBlmAndBaseOnlyFallback();
        TestShoulderDepthAntiDuplicationPreservesVertical();
        TestContextGatingTurnCombatAndSmoothFade();
        TestSameFrameIdempotencyAndDiscontinuityResets();
        TestModelYawPriorityAndCharacterYawFallback();
        TestGaitCenterExcludedFromImpactPollutionAndFrameRateConsistency();
        TestChainedSameCastDelayedConfirmationAndGraceTracker();
        TestRunningWarpWithOneFrameStallDoesNotFinishEarly();
        TestStyleAndStrengthScaleSoftCapLimit();
        TestTransientInvalidHeadSampleDoesNotResetActiveSkill();
        TestNewAllJobFamiliesMeleeComboMeleeAoeAndHeal();
        TestAllJobCastTrackerAndNeutralCurveVsBlmModifier();

        // Click-jump & run-stop baseline regressions (F5).
        TestRunStopSettlesToZeroBaselineOffset();
        TestBareMouseClickDoesNotTriggerTurnJump();
        TestActiveCameraTurnAttenuatesSmoothlyWithoutSnap();
        TestInstant180YawSnapDoesNotFlipWorldOffset();

        Console.WriteLine($"PASS: BlmMotionEngineTests ({assertions} assertions).");
    }

    private static void TestScreenScaleSoftCapAndEnvelopes()
    {
        // SmoothStep5 properties.
        Check(BlmMotionEngine.SmoothStep5(-0.5f) == 0f, "S(u<0) clamps to 0");
        Check(BlmMotionEngine.SmoothStep5(0f) == 0f, "S(0) == 0");
        Check(Near(BlmMotionEngine.SmoothStep5(0.5f), 0.5f, 1e-6f), "S(0.5) == 0.5");
        Check(BlmMotionEngine.SmoothStep5(1f) == 1f, "S(1) == 1");
        Check(BlmMotionEngine.SmoothStep5(2f) == 1f, "S(u>1) clamps to 1");
        Check(BlmMotionEngine.SmoothStep5(float.NaN) == 0f, "S(NaN) == 0");

        var prevS = -1f;
        for (var i = 0; i <= 100; i++)
        {
            var s = BlmMotionEngine.SmoothStep5(i / 100f);
            Check(s >= prevS && s >= 0f && s <= 1f, "SmoothStep5 is monotone in [0,1]");
            prevS = s;
        }

        // ImpulseEnvelope properties.
        Check(BlmMotionEngine.ImpulseEnvelope(0f, 0.065f, 0.032f, 0.250f) == 0f, "Impulse at t=0 is 0");
        Check(Near(BlmMotionEngine.ImpulseEnvelope(0.065f, 0.065f, 0.032f, 0.250f), 1f, 1e-6f), "Impulse hits 1.0 at peak");
        Check(Near(BlmMotionEngine.ImpulseEnvelope(0.080f, 0.065f, 0.032f, 0.250f), 1f, 1e-6f), "Impulse holds 1.0 across stay plateau");
        Check(Near(BlmMotionEngine.ImpulseEnvelope(0.097f, 0.065f, 0.032f, 0.250f), 1f, 1e-6f), "Impulse still 1.0 at peak+stay");
        var midFall = BlmMotionEngine.ImpulseEnvelope(0.097f + 0.125f, 0.065f, 0.032f, 0.250f);
        Check(Near(midFall, 0.5f, 1e-5f), "Impulse is 0.5 halfway through release");
        Check(BlmMotionEngine.ImpulseEnvelope(0.097f + 0.250f, 0.065f, 0.032f, 0.250f) == 0f, "Impulse reaches 0 at peak+stay+release");

        // ScreenScale reference points, bounds, and fallbacks.
        Check(Near(BlmMotionEngine.ScreenScale(6.0f, RefFovRad, shoulder: false), 1.0f, 1e-5f), "3P reference zoom/fov gives scale 1.0");
        Check(Near(BlmMotionEngine.ScreenScale(3.07f, RefFovRad, shoulder: true), 1.0f, 1e-5f), "Shoulder reference zoom/fov gives scale 1.0");
        Check(Near(BlmMotionEngine.ScreenScale(1.0f, RefFovRad, shoulder: false), 0.45f, 1e-5f), "ScreenScale clamps at lower bound 0.45");
        Check(Near(BlmMotionEngine.ScreenScale(15.0f, RefFovRad, shoulder: false), 2.50f, 1e-5f), "ScreenScale reaches 2.50 at 15m 3P");
        Check(Near(BlmMotionEngine.ScreenScale(20.0f, RefFovRad, shoulder: false), 2.50f, 1e-5f), "ScreenScale clamps at upper bound 2.50");
        Check(BlmMotionEngine.ScreenScale(0f, RefFovRad, false) == 1.0f, "Missing zoom falls back to scale 1.0");
        Check(BlmMotionEngine.ScreenScale(float.NaN, RefFovRad, false) == 1.0f, "NaN zoom falls back to scale 1.0");
        Check(BlmMotionEngine.ScreenScale(6.0f, 0f, false) == 1.0f, "Zero FOV falls back to scale 1.0");
        Check(BlmMotionEngine.ScreenScale(6.0f, float.NaN, true) == 1.0f, "NaN FOV falls back to scale 1.0");
        Check(BlmMotionEngine.ScreenScale(6.0f, MathF.PI, true) == 1.0f, "Degenerate PI FOV falls back to scale 1.0");

        // VisibilityGain & StyleGain calibration checks.
        Check(Near(BlmMotionEngine.VisibilityGain, 1.05f, 1e-6f), "VisibilityGain is calibrated to 1.05x");
        Check(Near(BlmMotionEngine.StyleGain(ImmersiveMotionStyle.Gentle), 0.55f, 1e-6f), "Gentle StyleGain is 0.55x");
        Check(Near(BlmMotionEngine.StyleGain(ImmersiveMotionStyle.Natural), 1.00f, 1e-6f), "Natural StyleGain is 1.00x");
        Check(Near(BlmMotionEngine.StyleGain(ImmersiveMotionStyle.Strong), 1.80f, 1e-6f), "Strong StyleGain is 1.80x");
        Check(Near(BlmMotionEngine.StyleGain((ImmersiveMotionStyle)99), 1.00f, 1e-6f), "Invalid StyleGain falls back to 1.00x");

        // SoftCapLimit checks (2-arg compatibility overload + 3-arg userGain-scaled overload).
        Check(Near(BlmMotionEngine.SoftCapLimit(1.0f, shoulder: false), 0.080f, 1e-6f), "3P L at scale 1.0 is 80mm");
        Check(Near(BlmMotionEngine.SoftCapLimit(1.0f, shoulder: true), 0.050f, 1e-6f), "Shoulder L at scale 1.0 is 50mm");
        Check(Near(BlmMotionEngine.SoftCapLimit(2.5f, shoulder: false), 0.200f, 1e-6f), "3P L at scale 2.5 / gain 1.0 is 200mm");
        Check(Near(BlmMotionEngine.SoftCapLimit(2.5f, shoulder: true), 0.125f, 1e-6f), "Shoulder L at scale 2.5 / gain 1.0 is 125mm");
        Check(Near(BlmMotionEngine.SoftCapLimit(2.5f, shoulder: false, userGain: 2.70f), 0.200f, 1e-6f), "3P L capped by 200mm hard limit");
        Check(Near(BlmMotionEngine.SoftCapLimit(2.5f, shoulder: true, userGain: 2.70f), 0.130f, 1e-6f), "Shoulder L capped by 130mm hard limit");
        Check(Near(BlmMotionEngine.SoftCapLimit(1.0f, shoulder: false, userGain: 0.55f), 0.080f, 1e-6f), "Gentle gain does not shrink L below base");
        Check(Near(BlmMotionEngine.SoftCapLimit(1.0f, shoulder: false, userGain: 1.80f), 0.144f, 1e-6f), "Strong 100% scales 3P L to 144mm");
        Check(Near(BlmMotionEngine.SoftCapLimit(1.0f, shoulder: true, userGain: 1.80f), 0.090f, 1e-6f), "Strong 100% scales Shoulder L to 90mm");
        Check(Near(BlmMotionEngine.SoftCapLimit(1.0f, shoulder: false, userGain: 2.70f), 0.200f, 1e-6f), "Strong 150% scales 3P L to 200mm hard limit");
        Check(Near(BlmMotionEngine.SoftCapLimit(1.0f, shoulder: true, userGain: 2.70f), 0.125f, 1e-6f), "Strong 150% scales Shoulder L to 125mm");

        // SoftCap monotonicity, slope-1 below knee, strict <= L bound, direction preservation, and huge-vector safety.
        foreach (var limit in new[] { 0.050f, 0.080f, 0.130f, 0.200f })
        {
            var knee = 0.56f * limit;
            var dir = Vector3.Normalize(new Vector3(0.3f, -0.8f, 0.5f));
            var prevMag = -1f;
            for (var i = 0; i <= 200; i++)
            {
                var mag = i * limit * 0.05f; // 0 .. 10*L
                var input = dir * mag;
                var output = BlmMotionEngine.SoftCap(input, limit);
                var outMag = output.Length();

                Check(outMag <= limit + 1e-7f, $"SoftCap must never exceed L ({outMag} > {limit})");
                Check(outMag >= prevMag - 1e-7f, $"SoftCap must be monotonically non-decreasing (mag={mag})");
                if (mag <= knee)
                    Check(NearVec(output, input, 1e-6f), $"SoftCap keeps exact slope=1 within knee (mag={mag})");
                else
                    Check(outMag < mag && outMag > knee - 1e-6f, $"SoftCap smoothly compresses above knee (mag={mag})");
                if (outMag > 1e-6f)
                    Check(NearVec(Vector3.Normalize(output), dir, 1e-5f), "SoftCap preserves vector direction");
                prevMag = outMag;
            }

            var huge = BlmMotionEngine.SoftCap(new Vector3(1e25f, 0f, 0f), limit);
            Check(Near(huge.X, limit, 1e-6f) && huge.Length() <= limit + 1e-7f, "SoftCap handles huge vectors without overflow");
            Check(BlmMotionEngine.SoftCap(new Vector3(float.NaN, 0f, 0f), limit) == Vector3.Zero, "SoftCap rejects NaN");
            Check(BlmMotionEngine.SoftCap(Vector3.UnitY, 0f) == Vector3.Zero, "SoftCap returns zero for non-positive limit");
        }
    }

    private static void TestBaseBreatheDrawAndHoldZeroRebound()
    {
        const float dt = 1f / 60f;
        var baseHead = new Vector3(0f, 1.60f, 0f);
        var settings = DefaultSettings(mode: ImmersiveAlgorithmMode.BaseOnly);

        // 1. Idle breathing (4.4s gentle oscillation): centered, smooth, shoulder smaller than 3P.
        float PeakBreatheY(bool shoulder)
        {
            var eng = new BlmMotionEngine();
            float maxY = 0f, minY = 0f, sumY = 0f;
            int count = 0;
            for (uint f = 1; f <= 792; f++)
            {
                var t = (f - 1) * dt;
                var breath = MathF.Sin(2f * MathF.PI * t / 4.4f);
                var head = baseHead + new Vector3(0.003f * breath, 0.012f * breath, 0f);
                var off = eng.Update(MakeSample(f, Vector3.Zero, head, shoulder: shoulder), settings, shoulder, dt);
                // Average over exactly 2 full 4.4s breathing cycles (528 frames) after 1 warm-up cycle.
                if (f > 264)
                {
                    maxY = MathF.Max(maxY, off.Y);
                    minY = MathF.Min(minY, off.Y);
                    sumY += off.Y;
                    count++;
                }
            }
            var mean = sumY / count;
            Check(maxY > 0.0005f && minY < -0.0005f, $"Idle breathe produces subtle oscillation (shoulder={shoulder}, max={maxY:F5})");
            Check(maxY < 0.005f && MathF.Abs(mean) < 0.0004f, $"Idle breathe stays mild and centered (shoulder={shoulder}, mean={mean:F5})");
            return maxY;
        }

        var breathe3P = PeakBreatheY(shoulder: false);
        var breatheSh = PeakBreatheY(shoulder: true);
        Check(breatheSh < breathe3P, $"Shoulder idle breathing ({breatheSh:F5}) is gentler than 3P ({breathe3P:F5})");

        // 2. Weapon draw & sheathe edges.
        foreach (var shoulder in new[] { false, true })
        {
            var eng = new BlmMotionEngine();
            eng.Update(MakeSample(1, Vector3.Zero, baseHead, shoulder: shoulder, isWeaponDrawn: false), settings, shoulder, dt);

            float drawPeakY = 0f;
            for (uint f = 2; f <= 45; f++)
            {
                var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead, shoulder: shoulder, isWeaponDrawn: true), settings, shoulder, dt);
                drawPeakY = MathF.Max(drawPeakY, off.Y);
            }
            var afterDraw = eng.Update(MakeSample(46, Vector3.Zero, baseHead, shoulder: shoulder, isWeaponDrawn: true), settings, shoulder, dt);
            Check(drawPeakY > (shoulder ? 0.0012f : 0.0024f), $"Weapon draw triggers upward pulse (shoulder={shoulder}, peakY={drawPeakY:F5})");
            Check(afterDraw.Length() < 0.0004f, $"Weapon draw pulse settles cleanly to zero (shoulder={shoulder})");

            float sheatheMinY = 0f;
            for (uint f = 47; f <= 90; f++)
            {
                var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead, shoulder: shoulder, isWeaponDrawn: false), settings, shoulder, dt);
                sheatheMinY = MathF.Min(sheatheMinY, off.Y);
            }
            var afterSheathe = eng.Update(MakeSample(91, Vector3.Zero, baseHead, shoulder: shoulder, isWeaponDrawn: false), settings, shoulder, dt);
            Check(sheatheMinY < -(shoulder ? 0.0009f : 0.0018f), $"Weapon sheathe triggers downward settle pulse (shoulder={shoulder}, minY={sheatheMinY:F5})");
            Check(afterSheathe.Length() < 0.0004f, $"Weapon sheathe pulse settles cleanly to zero (shoulder={shoulder})");
        }

        // 3. Sustained Hold (lean down -168mm Y, +320mm Z, hold 3 full seconds, stand up -> ZERO positive rebound!).
        foreach (var shoulder in new[] { false, true })
        {
            var eng = new BlmMotionEngine();
            eng.Update(MakeSample(1, Vector3.Zero, baseHead, shoulder: shoulder), settings, shoulder, dt);

            float holdMinY = 0f;
            float holdEndY = 0f;
            float standUpMaxY = float.NegativeInfinity;
            float standUpEndY = 0f;

            // Phase A (0..0.55s): lean down; Phase B (0.55..3.55s): hold 3s; Phase C (3.55..4.10s): stand up; Phase D (4.10..5.00s): settle.
            const int totalFrames = 300;
            for (uint f = 2; f <= totalFrames; f++)
            {
                var t = (f - 1) * dt;
                float lean;
                if (t < 0.55f)
                    lean = BlmMotionEngine.SmoothStep5(t / 0.55f);
                else if (t < 3.55f)
                    lean = 1f;
                else if (t < 4.10f)
                    lean = 1f - BlmMotionEngine.SmoothStep5((t - 3.55f) / 0.55f);
                else
                    lean = 0f;

                var head = baseHead + new Vector3(0f, -0.168f * lean, 0.320f * lean);
                var off = eng.Update(MakeSample(f, Vector3.Zero, head, shoulder: shoulder), settings, shoulder, dt);

                if (t >= 0.55f && t < 3.55f)
                {
                    holdMinY = MathF.Min(holdMinY, off.Y);
                    if (MathF.Abs(t - 3.50f) < dt)
                        holdEndY = off.Y;
                }
                if (t >= 3.55f)
                    standUpMaxY = MathF.Max(standUpMaxY, off.Y);
                if (f == totalFrames)
                    standUpEndY = off.Y;
            }

            // During 3s hold: small posture bias retained because neutral baseline is frozen.
            Check(holdMinY < -(shoulder ? 0.0055f : 0.010f) && holdMinY > -(shoulder ? 0.016f : 0.024f),
                $"Sustained hold gives bounded small posture offset (shoulder={shoulder}, holdMinY={holdMinY:F5})");
            Check(Near(holdEndY, holdMinY, 0.0030f),
                $"Neutral baseline stays frozen during 3s hold without drifting away (shoulder={shoulder}, end={holdEndY:F5}, min={holdMinY:F5})");
            // Stand-up: ZERO reverse overshoot!
            Check(standUpMaxY <= 2e-5f,
                $"Standing up after 3s hold must have ZERO positive rebound (shoulder={shoulder}, maxY={standUpMaxY:F6})");
            Check(MathF.Abs(standUpEndY) < 0.0004f,
                $"Post-stand-up smoothly returns to zero (shoulder={shoulder}, endY={standUpEndY:F6})");
        }
    }

    private static void TestBaseGaitDirectionsSpeedTiersAnd3HzPhaseLag()
    {
        const float dt = 1f / 60f;
        var baseHead = new Vector3(0f, 1.60f, 0f);
        var settings = DefaultSettings(mode: ImmersiveAlgorithmMode.BaseOnly);

        // Measure steady-state 3 Hz phase lag (degrees) and peak amplitude at walk / run / sprint in both views.
        (float phaseLagDeg, float ampY) Measure3HzGait(float speed, bool shoulder)
        {
            var eng = new BlmMotionEngine();
            var root = Vector3.Zero;
            const float freq = 3.0f;
            const float amp = 0.032f;

            double sumInSin = 0, sumInCos = 0;
            double sumOutSin = 0, sumOutCos = 0;
            float maxY = 0f;

            for (uint f = 1; f <= 300; f++)
            {
                var t = (f - 1) * dt;
                if (f > 1)
                    root += new Vector3(0f, 0f, speed * dt);
                var bob = amp * MathF.Sin(2f * MathF.PI * freq * t);
                var off = eng.Update(MakeSample(f, root, baseHead + new Vector3(0f, bob, 0f), shoulder: shoulder), settings, shoulder, dt);

                // Analyze final 2 seconds (6 complete 3 Hz cycles) after start transient settles.
                if (f > 180)
                {
                    var angle = 2.0 * Math.PI * freq * t;
                    var s = Math.Sin(angle);
                    var c = Math.Cos(angle);
                    sumInSin += bob * s;
                    sumInCos += bob * c;
                    sumOutSin += off.Y * s;
                    sumOutCos += off.Y * c;
                    maxY = MathF.Max(maxY, MathF.Abs(off.Y));
                }
            }

            var inPhase = Math.Atan2(sumInCos, sumInSin);
            var outPhase = Math.Atan2(sumOutCos, sumOutSin);
            var lagRad = inPhase - outPhase;
            while (lagRad > Math.PI) lagRad -= 2.0 * Math.PI;
            while (lagRad < -Math.PI) lagRad += 2.0 * Math.PI;
            return ((float)(lagRad * 180.0 / Math.PI), maxY);
        }

        foreach (var shoulder in new[] { false, true })
        {
            var (walkLag, walkAmp) = Measure3HzGait(2.35f, shoulder);
            var (runLag, runAmp) = Measure3HzGait(6.0f, shoulder);
            var (sprintLag, sprintAmp) = Measure3HzGait(8.2f, shoulder);

            Check(walkLag >= 0f && walkLag <= 25f, $"Walk 3Hz phase lag <= 25 deg (shoulder={shoulder}, lag={walkLag:F2})");
            Check(runLag >= 0f && runLag <= 25f, $"Run 3Hz phase lag <= 25 deg (shoulder={shoulder}, lag={runLag:F2})");
            Check(sprintLag >= 0f && sprintLag <= 25f, $"Sprint 3Hz phase lag <= 25 deg (shoulder={shoulder}, lag={sprintLag:F2})");
            Check(walkAmp > 0.0040f && walkAmp < runAmp && runAmp < sprintAmp,
                $"Speed tier amplitudes ordered walk < run < sprint (shoulder={shoulder}, walk={walkAmp:F5}, run={runAmp:F5}, sprint={sprintAmp:F5})");
        }

        // Compare directional weight redistribution: forward vs backward vs left/right strafe.
        Vector3 MeasureDirectionalAmplitudes(Vector3 vel)
        {
            var eng = new BlmMotionEngine();
            var root = Vector3.Zero;
            float maxX = 0f, maxY = 0f, maxZ = 0f;
            for (uint f = 1; f <= 240; f++)
            {
                var t = (f - 1) * dt;
                if (f > 1)
                    root += vel * dt;
                var osc = new Vector3(
                    0.025f * MathF.Sin(2f * MathF.PI * 1.5f * t),
                    0.030f * MathF.Sin(2f * MathF.PI * 2.5f * t),
                    0.020f * MathF.Sin(2f * MathF.PI * 2.5f * t));
                var off = eng.Update(MakeSample(f, root, baseHead + osc, shoulder: false), settings, shoulder: false, dt);
                if (f > 150)
                {
                    maxX = MathF.Max(maxX, MathF.Abs(off.X));
                    maxY = MathF.Max(maxY, MathF.Abs(off.Y));
                    maxZ = MathF.Max(maxZ, MathF.Abs(off.Z));
                }
            }
            return new Vector3(maxX, maxY, maxZ);
        }

        var fwd = MeasureDirectionalAmplitudes(new Vector3(0f, 0f, 2.8f));
        var back = MeasureDirectionalAmplitudes(new Vector3(0f, 0f, -2.8f));
        var strafeL = MeasureDirectionalAmplitudes(new Vector3(-2.8f, 0f, 0f));
        var strafeR = MeasureDirectionalAmplitudes(new Vector3(2.8f, 0f, 0f));

        Check(back.Y < fwd.Y * 0.85f && back.Z < fwd.Z * 0.80f,
            $"Backward locomotion attenuates relative to forward (fwd={fwd}, back={back})");
        Check(strafeL.X > fwd.X * 1.25f && strafeL.Z < fwd.Z * 0.65f,
            $"Strafing redistributes feedback toward lateral X and away from Z (fwd={fwd}, strafeL={strafeL})");
        Check(NearVec(strafeL, strafeR, 1e-4f),
            $"Left and right strafe are symmetric (L={strafeL}, R={strafeR})");
    }

    private static void TestThirdPersonZoomResponse()
    {
        const float dt = 1f / 60f;
        var settings = DefaultSettings();
        foreach (var shoulder in new[] { false, true })
        {
            var router = new ImmersiveMotionRouter();
            var reference = new BlmMotionEngine();
            uint frame = 0;
            foreach (var (zoom, gain) in new[] { (6f, 1f), (11f, .5f), (20f, 25f / 221f), (4f, 1f) })
            {
                var expected = shoulder ? 1f : gain;
                var peakAngles = Vector2.Zero;
                float peakMotion = 0;
                for (uint i = 1; i <= 120; ++i)
                {
                    ++frame;
                    var phase = frame * dt * 2 * MathF.PI;
                    var root = new Vector3(0, 0, 2.35f * frame * dt);
                    var head = new Vector3(.006f * MathF.Sin(phase), 1.6f + .01f * MathF.Sin(2 * phase), 0);
                    var ev = frame == 270
                        ? new BlmActionEvent(1, 16507, BlmSkillFamily.Heavy, BlmActionEventKind.InstantCast, 0f, 0f)
                        : BlmActionEvent.None;
                    var sample = MakeSample(frame, root, head, shoulder, actualZoom: zoom, latestEvent: ev);
                    var raw = reference.Update(sample, settings, shoulder, dt);
                    Vector3 Step() => router.UpdateBlm(frame, 1, 10, root, root, sample.HeadWorld,
                        0, 0, 0, sample.CameraPitch, sample.ActualZoom, RefFovRad, 0, 0,
                        mouseTurnDragging: false, valid: true, inCombat: false, isJumping: false,
                        isMountedOrFlying: false, isSwimming: false, isWeaponDrawn: false,
                        isCombatJobPve: true, isBlackMage: true, suspended: false, enabled: true,
                        castingActive: false, castingActionId: 0, castingFamily: default,
                        castFraction: 0, castTotalSeconds: 0, latestEvent: ev,
                        settings: settings, shoulder: shoulder, deltaTime: dt);
                    var offset = Step();
                    var angles = router.GaitAngles;
                    Check(NearVec(offset, raw * expected, 1e-7f) &&
                          Vector2.Distance(angles, reference.GaitAngles * expected) < 1e-7f,
                        $"Third-person distance scales displacement, pitch and roll once (shoulder={shoulder}, frame={frame})");
                    Check(Step() == offset && router.GaitAngles == angles, "Repeated render passes preserve the same zoom weight");
                    peakAngles = Vector2.Max(peakAngles, Vector2.Abs(angles));
                    peakMotion = Math.Max(peakMotion, offset.Length());
                }
                Check(peakAngles.X > 0 && peakAngles.Y > 0 && peakMotion > 0, "Zoom test includes real gait and movement");
            }
            router.Reset();
            Check(router.GaitAngles == Vector2.Zero, "Changing views clears the rendered gait angles");
        }
    }

    private static void TestWalkingGaitAnglesAndGain()
    {
        const float angleLimit = 0.55f * MathF.PI / 180f + 1e-7f;
        var head = new Vector3(0f, 1.60f, 0f);
        foreach (var shoulder in new[] { false, true })
        {
            (Vector2 angles, float height) Walk(int fps, float strength = 100f, bool turning = false,
                bool combat = false, bool exaggerated = false)
            {
                var engine = new BlmMotionEngine();
                var settings = DefaultSettings(ImmersiveAlgorithmMode.BaseOnly,
                    style: exaggerated ? ImmersiveMotionStyle.Strong : ImmersiveMotionStyle.Natural,
                    strengthPercent: strength, attenuateInCombat: true);
                var dt = 1f / fps;
                var root = Vector3.Zero;
                var peaks = Vector2.Zero;
                float height = 0;
                var sameFrame = true;
                uint frame = 0;
                // A small walk cycle at 2.35 m/s. Only measure after acceleration has settled.
                for (var i = 0; i < 4 * fps; ++i)
                {
                    var phase = 2f * MathF.PI * 0.9f * i * dt;
                    root.Z = 2.35f * i * dt;
                    var bob = new Vector3(0.006f * MathF.Sin(phase), 0.010f * MathF.Sin(2f * phase), 0f);
                    var sample = MakeSample(++frame, root, head + bob * (exaggerated ? 12f : 1f),
                        shoulder: shoulder, inCombat: combat, activelyTurning: turning);
                    var offset = engine.Update(sample, settings, shoulder, dt);
                    var angles = engine.GaitAngles;
                    if (i < 2 * fps) continue;
                    peaks = Vector2.Max(peaks, Vector2.Abs(angles));
                    height = MathF.Max(height, MathF.Abs(offset.Y));
                    sameFrame &= engine.Update(sample, settings, shoulder, dt) == offset && engine.GaitAngles == angles;
                }

                Check(sameFrame, $"Repeated camera evaluations preserve gait ({shoulder}, {fps} fps)");
                Check(peaks.X <= angleLimit && peaks.Y <= angleLimit, $"Pitch and roll stay bounded: {peaks}");
                if (strength == 0f)
                    Check(peaks == Vector2.Zero && height == 0f, "Zero strength suppresses all walking motion");
                else
                    Check(peaks.X > 1e-6f && peaks.Y > 1e-6f, $"Walking adds both pitch and roll: {peaks}");

                if (exaggerated)
                    engine.Reset();
                else
                    for (var i = 0; i < 2 * fps; ++i)
                        engine.Update(MakeSample(++frame, root, head, shoulder), settings, shoulder, dt);
                Check(engine.GaitAngles.LengthSquared() < 1e-12f,
                    exaggerated ? "Reset clears active gait angles" : "Stopping releases gait angles");
                return (peaks, height);
            }

            var baseline = Walk(60);
            // The earlier 10 mm walk produced ~2.7 mm / ~2.0 mm at the reference depths.
            Check(baseline.height > (shoulder ? 0.0032f : 0.0045f), $"Small walk remains visible: {baseline.height} m");
            foreach (var fps in new[] { 30, 120 })
            {
                var other = Walk(fps);
                Check(MathF.Abs(other.height / baseline.height - 1f) < 0.2f &&
                      MathF.Abs(other.angles.X / baseline.angles.X - 1f) < 0.2f &&
                      MathF.Abs(other.angles.Y / baseline.angles.Y - 1f) < 0.2f,
                    $"Walking peaks are consistent at {fps} fps ({shoulder}): {other} vs {baseline}");
            }
            Walk(60, 0f);
            Walk(60, 150f, exaggerated: true);
            foreach (var reduced in new[] { Walk(60, 50f), Walk(60, turning: true), Walk(60, combat: true) })
                Check(reduced.angles.X < baseline.angles.X && reduced.angles.Y < baseline.angles.Y,
                    $"Strength, active turning and combat attenuate pitch and roll: {reduced.angles} vs {baseline.angles}");

            var idle = new BlmMotionEngine();
            var heavy = new BlmActionEvent(1, 16507, BlmSkillFamily.Heavy, BlmActionEventKind.InstantCast, 0f, 0f);
            var skillMoved = false;
            for (uint f = 1; f <= 60; ++f)
            {
                var sample = MakeSample(f, Vector3.Zero, head, shoulder, inCombat: true,
                    latestEvent: f == 2 ? heavy : BlmActionEvent.None);
                skillMoved |= idle.Update(sample, DefaultSettings(), shoulder, 1f / 60f) != Vector3.Zero;
                Check(idle.GaitAngles == Vector2.Zero, "A stationary skill does not induce gait rotation");
            }
            Check(skillMoved, "Stationary skill test exercised actual combat displacement");
        }
    }

    private static void TestBaseChangeStartStopReversalAndInPlaceTurn()
    {
        const float dt = 1f / 60f;
        var baseHead = new Vector3(0f, 1.60f, 0f);
        var settings = DefaultSettings(mode: ImmersiveAlgorithmMode.BaseOnly);

        // 1. Start acceleration -> steady run -> hard brake stop.
        {
            var eng = new BlmMotionEngine();
            var root = Vector3.Zero;
            float onsetMinZ = 0f;
            float steadyMaxAbsZ = 0f;
            float brakeMaxZ = 0f;
            float brakeMinY = 0f;
            Vector3 postStop = Vector3.One;

            for (uint f = 1; f <= 260; f++)
            {
                var t = (f - 1) * dt;
                float vz = t < 0.15f ? 0f : t < 1.80f ? 6.5f : 0f;
                if (f > 1)
                    root += new Vector3(0f, 0f, vz * dt);
                var off = eng.Update(MakeSample(f, root, baseHead), settings, shoulder: false, dt);

                if (t >= 0.15f && t < 0.65f)
                    onsetMinZ = MathF.Min(onsetMinZ, off.Z);
                if (t >= 1.35f && t < 1.75f)
                    steadyMaxAbsZ = MathF.Max(steadyMaxAbsZ, MathF.Abs(off.Z));
                if (t >= 1.80f && t < 2.40f)
                {
                    brakeMaxZ = MathF.Max(brakeMaxZ, off.Z);
                    brakeMinY = MathF.Min(brakeMinY, off.Y);
                }
                if (f == 260)
                    postStop = off;
            }

            Check(onsetMinZ < -0.0012f, $"Start acceleration creates backward (-Z) inertial lag (onsetMinZ={onsetMinZ:F5})");
            Check(steadyMaxAbsZ < 0.0006f, $"Steady constant-speed run has zero spurious change inertia (steadyZ={steadyMaxAbsZ:F5})");
            Check(brakeMaxZ > 0.0016f && brakeMinY < -0.0010f,
                $"Hard stop creates forward (+Z) carry and slight (-Y) dip (brakeZ={brakeMaxZ:F5}, brakeY={brakeMinY:F5})");
            Check(postStop.Length() < 0.0004f, $"Brake inertia settles smoothly back to zero (postStop={postStop})");
        }

        // 2. Hard 180-degree reversal (+4.8 -> -4.8 m/s) produces stronger inertia than simple stop.
        {
            var eng = new BlmMotionEngine();
            var root = Vector3.Zero;
            float reverseMaxZ = 0f;
            float reverseMinY = 0f;
            for (uint f = 1; f <= 200; f++)
            {
                var t = (f - 1) * dt;
                float vz = t < 1.20f ? 4.8f : -4.8f;
                if (f > 1)
                    root += new Vector3(0f, 0f, vz * dt);
                var off = eng.Update(MakeSample(f, root, baseHead), settings, shoulder: false, dt);
                if (t >= 1.20f && t < 1.75f)
                {
                    reverseMaxZ = MathF.Max(reverseMaxZ, off.Z);
                    reverseMinY = MathF.Min(reverseMinY, off.Y);
                }
            }
            Check(reverseMaxZ > 0.0014f && reverseMinY < -0.0008f,
                $"180-deg reversal triggers controlled inertial carry + dip (Z={reverseMaxZ:F5}, Y={reverseMinY:F5})");
        }

        // 3. In-place turn (low displacement + high yaw rate): suppresses lateral X/Z sway even with head lateral twist!
        {
            var turnEng = new BlmMotionEngine();
            var staticEng = new BlmMotionEngine();
            float turnMaxHoriz = 0f;
            float staticMaxHoriz = 0f;
            for (uint f = 1; f <= 90; f++)
            {
                var t = (f - 1) * dt;
                var turnProgress = BlmMotionEngine.SmoothStep5(Math.Clamp((t - 0.15f) / 0.80f, 0f, 1f));
                var yaw = turnProgress * MathF.PI * 0.5f;
                var headTwist = new Vector3(0.028f * MathF.Sin(MathF.PI * turnProgress), 0f, 0.015f * MathF.Sin(MathF.PI * turnProgress));

                var offTurn = turnEng.Update(MakeSample(f, Vector3.Zero, baseHead + headTwist, yaw: yaw), settings, shoulder: false, dt);
                var offStatic = staticEng.Update(MakeSample(f, Vector3.Zero, baseHead + headTwist, yaw: 0f), settings, shoulder: false, dt);

                turnMaxHoriz = MathF.Max(turnMaxHoriz, MathF.Sqrt(offTurn.X * offTurn.X + offTurn.Z * offTurn.Z));
                staticMaxHoriz = MathF.Max(staticMaxHoriz, MathF.Sqrt(offStatic.X * offStatic.X + offStatic.Z * offStatic.Z));
            }
            Check(turnMaxHoriz < 0.0020f && turnMaxHoriz < staticMaxHoriz * 0.40f,
                $"In-place turn suppresses horizontal lateral sway (turnHoriz={turnMaxHoriz:F5}, staticHoriz={staticMaxHoriz:F5})");
        }
    }

    private static void TestBaseJumpTakeoffMidAirWithdrawAndLandingScaling()
    {
        const float dt = 1f / 60f;
        var baseHead = new Vector3(0f, 1.60f, 0f);
        var settings = DefaultSettings(mode: ImmersiveAlgorithmMode.BaseOnly);

        (float takeoffMinY, float midAirMaxAbsY, float landMinY, float landMaxZ, int landCount) RunJumpScenario(
            bool running, float startY, float apexExtraY)
        {
            var eng = new BlmMotionEngine();
            var root = new Vector3(0f, startY, 0f);
            float takeoffMinY = 0f, midAirMaxAbsY = 0f, landMinY = 0f, landMaxZ = 0f;

            // 0..0.80s: approach; 0.80..1.65s: airborne; 1.65..2.60s: landed.
            for (uint f = 1; f <= 160; f++)
            {
                var t = (f - 1) * dt;
                var jumping = t >= 0.80f && t < 1.65f;
                if (f > 1 && running)
                    root.Z += 6.0f * dt;

                if (t < 0.80f)
                {
                    root.Y = startY;
                }
                else if (jumping)
                {
                    var u = (t - 0.80f) / 0.85f;
                    // Parabolic arc from startY through startY + apexExtraY down to 0.
                    root.Y = apexExtraY > 0f
                        ? MathF.Max(0f, startY * (1f - u) + 4f * apexExtraY * u * (1f - u))
                        : MathF.Max(0f, startY * (1f - u * u));
                }
                else
                {
                    root.Y = 0f;
                }

                // Inject continuous 3Hz head bob to verify gait is withdrawn in mid-air!
                var bob = running ? 0.035f * MathF.Sin(2f * MathF.PI * 3f * t) : 0f;
                var off = eng.Update(MakeSample(f, root, baseHead + new Vector3(0f, bob, 0f), isJumping: jumping),
                    settings, shoulder: false, dt);

                if (t >= 0.80f && t < 1.05f)
                    takeoffMinY = MathF.Min(takeoffMinY, off.Y);
                if (t >= 1.15f && t < 1.62f)
                    midAirMaxAbsY = MathF.Max(midAirMaxAbsY, MathF.Abs(off.Y));
                if (t >= 1.65f && t < 2.25f)
                {
                    landMinY = MathF.Min(landMinY, off.Y);
                    landMaxZ = MathF.Max(landMaxZ, off.Z);
                }
            }

            return (takeoffMinY, midAirMaxAbsY, landMinY, landMaxZ, eng.LandingPulseCount);
        }

        // 1. In-place jump (0.88m apex).
        var normalJump = RunJumpScenario(running: false, startY: 0f, apexExtraY: 0.88f);
        Check(normalJump.takeoffMinY < -0.0022f, $"Takeoff gives mild downward lag (minY={normalJump.takeoffMinY:F5})");
        Check(normalJump.midAirMaxAbsY < 0.0010f, $"Mid-air stays calm without drift (midAirY={normalJump.midAirMaxAbsY:F5})");
        Check(normalJump.landCount == 1, $"Touchdown triggers exactly 1 landing pulse (got {normalJump.landCount})");
        Check(normalJump.landMinY < -0.012f && normalJump.landMaxZ > 0.0016f,
            $"Normal jump landing produces scaled buffer + forward Z settle (Y={normalJump.landMinY:F5}, Z={normalJump.landMaxZ:F5})");

        // 2. Running jump: mid-air withdraws running gait bob, then lands cleanly once!
        var runJump = RunJumpScenario(running: true, startY: 0f, apexExtraY: 0.88f);
        Check(runJump.midAirMaxAbsY < 0.0020f, $"Running jump smoothly withdraws gait mid-air (midAirY={runJump.midAirMaxAbsY:F5})");
        Check(runJump.landCount == 1, $"Running jump lands with exactly 1 buffer pulse (got {runJump.landCount})");

        // 3. High drop (2.85m drop) & extreme cliff drop (10m drop) scale up to ~1.38x and cap cleanly.
        var highDrop = RunJumpScenario(running: false, startY: 2.85f, apexExtraY: 0f);
        var cliffDrop = RunJumpScenario(running: false, startY: 10.0f, apexExtraY: 0f);
        Check(highDrop.landCount == 1 && cliffDrop.landCount == 1, "High drop triggers single landing buffer");
        Check(MathF.Abs(highDrop.landMinY) > MathF.Abs(normalJump.landMinY) * 1.25f,
            $"High drop landing is stronger than normal jump (high={highDrop.landMinY:F5}, normal={normalJump.landMinY:F5})");
        Check(Near(cliffDrop.landMinY, highDrop.landMinY, 0.0010f),
            $"Drop amplification caps around 1.38x (cliff={cliffDrop.landMinY:F5}, high={highDrop.landMinY:F5})");

        // 4. Ledge walk-off fallback (IsJumping=false throughout, root Y drops 2.5m and stops).
        {
            var eng = new BlmMotionEngine();
            var root = new Vector3(0f, 2.5f, 0f);
            float minY = 0f;
            for (uint f = 1; f <= 120; f++)
            {
                var t = (f - 1) * dt;
                if (t >= 0.30f && t < 0.80f)
                {
                    var u = (t - 0.30f) / 0.50f;
                    root.Y = 2.5f * (1f - u * u);
                }
                else if (t >= 0.80f)
                {
                    root.Y = 0f;
                }
                var off = eng.Update(MakeSample(f, root, baseHead, isJumping: false), settings, shoulder: false, dt);
                if (t >= 0.80f)
                    minY = MathF.Min(minY, off.Y);
            }
            Check(eng.LandingPulseCount == 1 && minY < -0.008f,
                $"Walk-off ledge drop without IsJumping still triggers single landing buffer (count={eng.LandingPulseCount}, minY={minY:F5})");
        }
    }

    private static void TestMeleeStrike()
    {
        const float dt = 1f / 60f;
        var baseHead = new Vector3(0f, 1.60f, 0f);

        // Silent when no MeleeStrike signal arrives.
        {
            var eng = new BlmMotionEngine();
            for (uint f = 1; f <= 60; f++)
            {
                var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead), DefaultSettings(mode: ImmersiveAlgorithmMode.BaseOnly), false, dt);
                Check(off == Vector3.Zero, "Without MeleeStrike event, engine never fabricates strike motion");
            }
        }

        // Auto-attacks are combat feedback. Only BasePlusBlm may play a strike.
        foreach (var mode in new[] { ImmersiveAlgorithmMode.BaseOnly, ImmersiveAlgorithmMode.BasePlusBlm })
        foreach (var shoulder in new[] { false, true })
        {
            var eng = new BlmMotionEngine();
            var settings = DefaultSettings(mode: mode);
            eng.Update(MakeSample(1, Vector3.Zero, baseHead, shoulder: shoulder), settings, shoulder, dt);

            var strikeEv = new BlmActionEvent(10, BlmCatalog.AutoAttackActionId, BlmSkillFamily.None, BlmActionEventKind.MeleeStrike, 0f, 0f);
            float maxX = 0f, minY = 0f, minZ = 0f;
            for (uint f = 2; f <= 40; f++)
            {
                // Repeat same Sequence on frames 2..5 to verify deduplication.
                var ev = f <= 5 ? strikeEv : BlmActionEvent.None;
                var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead, shoulder: shoulder, latestEvent: ev), settings, shoulder, dt);
                if (mode == ImmersiveAlgorithmMode.BaseOnly)
                    Check(off == Vector3.Zero, $"BaseOnly ignores auto-attacks (shoulder={shoulder}, frame={f})");
                maxX = MathF.Max(maxX, off.X);
                minY = MathF.Min(minY, off.Y);
                minZ = MathF.Min(minZ, off.Z);
            }
            var end = eng.Update(MakeSample(41, Vector3.Zero, baseHead, shoulder: shoulder), settings, shoulder, dt);
            if (mode == ImmersiveAlgorithmMode.BaseOnly) continue;
            var expectedY = (shoulder ? -0.0070f : -0.0130f) * BlmMotionEngine.VisibilityGain;
            Check(Near(minY, expectedY, 0.0020f), $"MeleeStrike peak Y matches visibility-scaled spec (mode={mode}, shoulder={shoulder}, minY={minY:F5})");
            Check(maxX > (shoulder ? 0.0020f : 0.0040f) && minZ < -(shoulder ? 0.0008f : 0.0020f),
                $"MeleeStrike has +X arc and -Z recoil (shoulder={shoulder}, X={maxX:F5}, Z={minZ:F5})");
            Check(end == Vector3.Zero, $"MeleeStrike finishes cleanly to exact zero (end={end})");
        }
    }

    private static void TestCombatFeedbackSwitch()
    {
        var head = new Vector3(0f, 1.6f, 0f);
        var on = DefaultSettings();
        var off = DefaultSettings(mode: ImmersiveAlgorithmMode.BaseOnly);
        var strike = new BlmActionEvent(10, BlmCatalog.AutoAttackActionId, BlmSkillFamily.None, BlmActionEventKind.MeleeStrike, 0f, 0f);
        var heavy = new BlmActionEvent(11, 16507, BlmSkillFamily.Heavy, BlmActionEventKind.InstantCast, 0f, 0f);
        foreach (var shoulder in new[] { false, true })
        foreach (var fps in new[] { 30, 60, 120 })
        foreach (var action in new[] { strike, heavy })
        {
            var dt = 1f / fps;
            var eng = new BlmMotionEngine();
            uint frame = 0;
            Vector3 Step(BlmMotionSettings settings, BlmActionEvent ev = default) =>
                eng.Update(MakeSample(++frame, Vector3.Zero, head, shoulder: shoulder, latestEvent: ev), settings, shoulder, dt);

            Step(on);
            var peak = Step(on, action);
            // Switch off about 33 ms into the rising edge, before the normal peak.
            for (var i = 1; i < fps / 30; i++) peak = Step(on, action);
            Check(peak.Length() > 0.0001f, $"Combat feedback starts before switch ({action.Kind}, fps={fps})");

            var ignored = strike with { Sequence = 12 };
            var previous = peak;
            for (var i = 0; i < MathF.Ceiling(fps * 0.13f); ++i)
            {
                var current = Step(off, ignored);
                if (i == 0) Check(current.Length() > peak.Length() * 0.5f, "Combat feedback fades without snapping");
                Check(current.Length() <= previous.Length() + 1e-6f, "Disabled combat feedback cannot build a second peak");
                previous = current;
            }
            Check(previous == Vector3.Zero, "Disabled strikes and releases settle within 130 ms");
            Check(Step(on, ignored) == Vector3.Zero, "Re-enabling cannot replay the last disabled auto-attack");
            Check(Step(on, strike with { Sequence = 13 }).Length() > 0f, "Fresh auto-attack works after re-enable");
        }
    }

    private static void TestBlmCastAndSlidecastLag()
    {
        const float dt = 1f / 60f;
        var baseHead = new Vector3(0f, 1.60f, 0f);
        var settings = DefaultSettings(mode: ImmersiveAlgorithmMode.BasePlusBlm, jobStyleModifier: true);

        foreach (var shoulder in new[] { false, true })
        {
            var eng = new BlmMotionEngine();
            eng.Update(MakeSample(1, Vector3.Zero, baseHead, shoulder: shoulder), settings, shoulder, dt);

            float maxChargeY = 0f, maxChargeZ = 0f;
            // Cast Fire IV (3577) over 2.0s (120 frames).
            for (uint f = 2; f <= 121; f++)
            {
                var frac = (f - 2) / 119f;
                var ev = f == 2
                    ? new BlmActionEvent(1, 3577, BlmSkillFamily.Cast, BlmActionEventKind.CastBegin, 0f, 2.0f)
                    : BlmActionEvent.None;
                var off = eng.Update(
                    MakeSample(f, Vector3.Zero, baseHead, shoulder: shoulder,
                        castingActive: true, castingActionId: 3577, castingFamily: BlmSkillFamily.Cast,
                        castFraction: frac, castTotalSeconds: 2.0f, latestEvent: ev),
                    settings, shoulder, dt);
                maxChargeY = MathF.Max(maxChargeY, off.Y);
                maxChargeZ = MathF.Max(maxChargeZ, off.Z);
                Check(off.Y >= -1e-6f, $"During cast, charge Y is non-negative (shoulder={shoulder}, f={f}, Y={off.Y})");
            }

            // Hold 0.15s awaiting server confirmation (lagtest/slidecast): still NO release shock!
            for (uint f = 122; f <= 130; f++)
            {
                var off = eng.Update(
                    MakeSample(f, Vector3.Zero, baseHead, shoulder: shoulder,
                        castingActive: false, castingActionId: 3577, castingFamily: BlmSkillFamily.Cast,
                        castFraction: 1f, castTotalSeconds: 2.0f),
                    settings, shoulder, dt);
                Check(off.Y > 0f && eng.SkillReleaseCount == 0,
                    $"Slidecast confirmation wait holds charge without premature release (shoulder={shoulder}, f={f})");
            }

            // Server confirms CastSuccess once (seq=2).
            float minRelY = 0f, minRelZ = 0f;
            for (uint f = 131; f <= 175; f++)
            {
                var ev = f == 131
                    ? new BlmActionEvent(2, 3577, BlmSkillFamily.Cast, BlmActionEventKind.CastSuccess, 2.0f, 2.0f)
                    : BlmActionEvent.None;
                var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead, shoulder: shoulder, latestEvent: ev), settings, shoulder, dt);
                minRelY = MathF.Min(minRelY, off.Y);
                minRelZ = MathF.Min(minRelZ, off.Z);
            }

            var expectedCharge = 0.0051f * (shoulder ? BlmCatalog.ShoulderChargeScale : 1f) * BlmCatalog.JobChargeScale * BlmMotionEngine.VisibilityGain;
            Check(Near(maxChargeY, expectedCharge, 0.0008f), $"Cast charge peak matches BlmCatalog * VisibilityGain (shoulder={shoulder}, got={maxChargeY:F5}, exp={expectedCharge:F5})");
            Check(Near(maxChargeZ, expectedCharge * 0.6f, 0.0008f), $"Cast charge Z is 0.6x charge Y (shoulder={shoulder})");
            Check(eng.SkillReleaseCount == 1, $"Cast fires release exactly once (shoulder={shoulder})");
            Check(minRelY < -(shoulder ? 0.011f : 0.021f) && minRelZ < -(shoulder ? 0.004f : 0.011f),
                $"Cast release produces crisp downward + recoil envelope (shoulder={shoulder}, minY={minRelY:F5}, minZ={minRelZ:F5})");
        }
    }

    private static void TestBlmWideSingleTrigger()
    {
        const float dt = 1f / 60f;
        var baseHead = new Vector3(0f, 1.60f, 0f);
        var settings = DefaultSettings();
        var eng = new BlmMotionEngine();
        eng.Update(MakeSample(1, Vector3.Zero, baseHead), settings, false, dt);

        // High Fire II (25794) cast then confirmed once (even if event is repeated across frames simulating multi-target packet).
        for (uint f = 2; f <= 91; f++)
        {
            eng.Update(MakeSample(f, Vector3.Zero, baseHead,
                castingActive: true, castingActionId: 25794, castingFamily: BlmSkillFamily.Wide,
                castFraction: (f - 2) / 89f, castTotalSeconds: 3.0f), settings, false, dt);
        }

        var wideSuccess = new BlmActionEvent(20, 25794, BlmSkillFamily.Wide, BlmActionEventKind.CastSuccess, 3.0f, 3.0f);
        float minY = 0f;
        for (uint f = 92; f <= 140; f++)
        {
            var ev = f <= 100 ? wideSuccess : BlmActionEvent.None; // 9 repeated copies
            var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead, latestEvent: ev), settings, false, dt);
            minY = MathF.Min(minY, off.Y);
        }

        Check(eng.SkillReleaseCount == 1, "Wide AoE triggers strictly once regardless of target count / repeated events");
        Check(minY < -0.019f && minY > -0.025f, $"Wide peak stays at single-cast visibility-scaled magnitude (~21.8mm, got {minY:F5})");
    }

    private static void TestBlmHeavyCastAndInstantAndJobModifier()
    {
        const float dt = 1f / 60f;
        var baseHead = new Vector3(0f, 1.60f, 0f);

        // 1. Cast Heavy (Flare Star 36989): job modifier ON vs OFF increases power, charge, and tail length.
        (float maxCharge, float minRelY, float tailAt280ms) RunCastHeavy(bool jobMod)
        {
            var eng = new BlmMotionEngine();
            var settings = DefaultSettings(jobStyleModifier: jobMod);
            eng.Update(MakeSample(1, Vector3.Zero, baseHead), settings, false, dt);
            float maxCharge = 0f, minRelY = 0f, at280 = 0f;
            for (uint f = 2; f <= 61; f++)
            {
                var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead,
                    castingActive: true, castingActionId: 36989, castingFamily: BlmSkillFamily.Heavy,
                    castFraction: (f - 2) / 59f, castTotalSeconds: 2.0f), settings, false, dt);
                maxCharge = MathF.Max(maxCharge, off.Y);
            }
            for (uint f = 62; f <= 110; f++)
            {
                var ev = f == 62
                    ? new BlmActionEvent(30, 36989, BlmSkillFamily.Heavy, BlmActionEventKind.CastSuccess, 2.0f, 2.0f)
                    : BlmActionEvent.None;
                var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead, latestEvent: ev), settings, false, dt);
                minRelY = MathF.Min(minRelY, off.Y);
                if (f == 62 + 17) // ~283ms after release (well into tail)
                    at280 = MathF.Abs(off.Y);
            }
            return (maxCharge, minRelY, at280);
        }

        var heavyJobOn = RunCastHeavy(jobMod: true);
        var heavyJobOff = RunCastHeavy(jobMod: false);
        Check(heavyJobOn.maxCharge > heavyJobOff.maxCharge * 1.08f, "JobStyleModifier scales Heavy charge by 1.10x");
        Check(MathF.Abs(heavyJobOn.minRelY) > MathF.Abs(heavyJobOff.minRelY) * 1.03f, "JobStyleModifier boosts Heavy release power");
        Check(heavyJobOn.tailAt280ms > heavyJobOff.tailAt280ms * 1.10f, "JobStyleModifier extends Heavy tail by 1.08x");

        // 2. Instant Heavy (Xenoglossy 16507, Foul 7422, Despair 16505): skips charge, retains heavy release & tail!
        foreach (var actionId in new uint[] { 16507, 7422, 16505 })
        {
            var eng = new BlmMotionEngine();
            var settings = DefaultSettings(jobStyleModifier: true);
            eng.Update(MakeSample(1, Vector3.Zero, baseHead), settings, false, dt);

            float maxPosY = 0f, minY = 0f, tailAt250ms = 0f;
            for (uint f = 2; f <= 45; f++)
            {
                var ev = f == 2
                    ? new BlmActionEvent(40 + actionId, actionId, BlmSkillFamily.Heavy, BlmActionEventKind.InstantCast, 0f, 0f)
                    : BlmActionEvent.None;
                var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead, latestEvent: ev), settings, false, dt);
                maxPosY = MathF.Max(maxPosY, off.Y);
                minY = MathF.Min(minY, off.Y);
                if (f == 17) // 250ms after release
                    tailAt250ms = MathF.Abs(off.Y);
            }
            Check(maxPosY <= 1e-6f, $"Instant Heavy ({actionId}) skips positive charge completely");
            Check(minY < -0.030f && tailAt250ms > 0.010f,
                $"Instant Heavy ({actionId}) retains full heavy release weight and tail (minY={minY:F5}, tail250={tailAt250ms:F5})");
        }
    }

    private static void TestBlmQuickAndDotSingleTrigger()
    {
        const float dt = 1f / 60f;
        var baseHead = new Vector3(0f, 1.60f, 0f);
        var settings = DefaultSettings();

        // Quick (Scathe 156, Paradox 25797): short crisp impulse, settles before 200ms.
        foreach (var actionId in new uint[] { 156, 25797 })
        {
            var eng = new BlmMotionEngine();
            eng.Update(MakeSample(1, Vector3.Zero, baseHead), settings, false, dt);
            float maxX = 0f, minY = 0f;
            Vector3 at200ms = Vector3.One;
            for (uint f = 2; f <= 20; f++)
            {
                var ev = f == 2
                    ? new BlmActionEvent(50, actionId, BlmSkillFamily.None, BlmActionEventKind.InstantCast, 0f, 0f)
                    : BlmActionEvent.None;
                var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead, latestEvent: ev), settings, false, dt);
                maxX = MathF.Max(maxX, off.X);
                minY = MathF.Min(minY, off.Y);
                if (f == 14) // 200ms (total duration is 36+5+125=166ms)
                    at200ms = off;
            }
            Check(minY < -0.0080f && minY > -0.0120f && maxX > 0.0010f,
                $"Quick ({actionId}) produces crisp visibility-scaled impulse with lateral X (minY={minY:F5}, maxX={maxX:F5})");
            Check(at200ms == Vector3.Zero, $"Quick ({actionId}) finishes swiftly by 200ms");
        }

        // Dot (High Thunder 36986): single short feedback on cast, zero activity during subsequent 10s of DoT ticks.
        {
            var eng = new BlmMotionEngine();
            eng.Update(MakeSample(1, Vector3.Zero, baseHead), settings, false, dt);
            float minY = 0f;
            float postDotMax = 0f;
            for (uint f = 2; f <= 240; f++)
            {
                var ev = f == 2
                    ? new BlmActionEvent(60, 36986, BlmSkillFamily.Dot, BlmActionEventKind.InstantCast, 0f, 0f)
                    : BlmActionEvent.None;
                var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead, latestEvent: ev), settings, false, dt);
                if (f <= 25)
                    minY = MathF.Min(minY, off.Y);
                else
                    postDotMax = MathF.Max(postDotMax, off.Length());
            }
            Check(eng.SkillReleaseCount == 1, "DoT cast triggers strictly once");
            Check(minY < -0.0062f && minY > -0.0095f, $"DoT cast gives short visibility-scaled feedback (minY={minY:F5})");
            Check(postDotMax == 0f, "Ongoing DoT duration produces zero camera pulses");
        }
    }

    private static void TestBlmBuffLiftAndFieldSettle()
    {
        const float dt = 1f / 60f;
        var baseHead = new Vector3(0f, 1.60f, 0f);
        var settings = DefaultSettings();

        // Buff (Triplecast 7421 / Transpose 149): gentle UPWARD lift (Y > 0), never negative impact!
        {
            var eng = new BlmMotionEngine();
            eng.Update(MakeSample(1, Vector3.Zero, baseHead), settings, false, dt);
            float maxY = 0f, minY = 0f;
            for (uint f = 2; f <= 35; f++)
            {
                var ev = f == 2
                    ? new BlmActionEvent(70, 7421, BlmSkillFamily.Buff, BlmActionEventKind.InstantCast, 0f, 0f)
                    : BlmActionEvent.None;
                var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead, latestEvent: ev), settings, false, dt);
                maxY = MathF.Max(maxY, off.Y);
                minY = MathF.Min(minY, off.Y);
            }
            Check(maxY > 0.0024f && maxY < 0.0040f, $"Buff produces gentle upward lift (~3.1mm, maxY={maxY:F5})");
            Check(minY >= -1e-6f, $"Buff never dips negative (minY={minY:F6})");
        }

        // Field (Ley Lines 3573): steady downward settle (Y < 0, Z == 0 because RecoilRatio == 0), single non-looping pulse!
        {
            var eng = new BlmMotionEngine();
            eng.Update(MakeSample(1, Vector3.Zero, baseHead), settings, false, dt);
            float minY = 0f, maxAbsZ = 0f, postFieldMax = 0f;
            for (uint f = 2; f <= 120; f++)
            {
                var ev = f == 2
                    ? new BlmActionEvent(71, 3573, BlmSkillFamily.Field, BlmActionEventKind.InstantCast, 0f, 0f)
                    : BlmActionEvent.None;
                var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead, latestEvent: ev), settings, false, dt);
                if (f <= 40)
                {
                    minY = MathF.Min(minY, off.Y);
                    maxAbsZ = MathF.Max(maxAbsZ, MathF.Abs(off.Z));
                }
                else
                {
                    postFieldMax = MathF.Max(postFieldMax, off.Length());
                }
            }
            Check(minY < -0.0055f && minY > -0.0080f, $"Field produces steady ~6.6mm downward settle (minY={minY:F5})");
            Check(maxAbsZ < 1e-6f, $"Field has zero Z recoil (maxAbsZ={maxAbsZ:F6})");
            Check(postFieldMax == 0f, "Field does not loop while standing in Ley Lines");
        }
    }

    private static void TestBlmWarpSilentTransitAndDistanceScaledArrival()
    {
        const float dt = 1f / 60f;
        var baseHead = new Vector3(0f, 1.60f, 0f);
        var settings = DefaultSettings();

        (float transitMaxLen, float arrivalMinY, float arrivalMaxAbsX, int count) RunWarp(float travelMeters, uint actionId)
        {
            var eng = new BlmMotionEngine();
            eng.Update(MakeSample(1, Vector3.Zero, baseHead), settings, false, dt);

            float transitMaxLen = 0f, arrivalMinY = 0f, arrivalMaxAbsX = 0f;
            // Frame 10: Warp event fires. Frames 11..35 (0.42s): smooth slide from 0 -> travelMeters. Frames 36..80: arrived!
            for (uint f = 2; f <= 80; f++)
            {
                float z;
                if (f < 10)
                    z = 0f;
                else if (f <= 35)
                    z = travelMeters * BlmMotionEngine.SmoothStep5((f - 10) / 25f);
                else
                    z = travelMeters;

                var ev = f == 10
                    ? new BlmActionEvent(80, actionId, BlmSkillFamily.Warp, BlmActionEventKind.InstantCast, 0f, 0f)
                    : BlmActionEvent.None;

                // Include realistic warp stride head offset during transit to verify base layer does not leak!
                var stride = (f >= 10 && f <= 35) ? MathF.Sin(MathF.PI * (f - 10) / 25f) : 0f;
                var head = baseHead + new Vector3(0f, -0.08f * stride, 0.15f * stride);
                var off = eng.Update(MakeSample(f, new Vector3(0f, 0f, z), head, latestEvent: ev), settings, false, dt);

                if (f >= 10 && f <= 33)
                    transitMaxLen = MathF.Max(transitMaxLen, off.Length());
                if (f >= 35)
                {
                    arrivalMinY = MathF.Min(arrivalMinY, off.Y);
                    arrivalMaxAbsX = MathF.Max(arrivalMaxAbsX, MathF.Abs(off.X));
                }
            }
            return (transitMaxLen, arrivalMinY, arrivalMaxAbsX, eng.SkillReleaseCount);
        }

        var w2 = RunWarp(2.0f, 155);  // Aetherial Manipulation 2m
        var w6 = RunWarp(6.0f, 7419); // Between the Lines 6m
        var w12 = RunWarp(12.0f, 155); // Aetherial Manipulation 12m

        Check(w2.transitMaxLen < 0.0010f && w6.transitMaxLen < 0.0010f && w12.transitMaxLen < 0.0010f,
            $"Warp stays silent during transit (2m={w2.transitMaxLen:F5}, 6m={w6.transitMaxLen:F5}, 12m={w12.transitMaxLen:F5})");
        Check(w2.count == 1 && w6.count == 1 && w12.count == 1, "Warp triggers arrival settle strictly once");
        Check(w6.arrivalMaxAbsX < 1e-5f, $"Warp arrival has zero lateral X (maxX={w6.arrivalMaxAbsX:F6})");

        // Monotonic tanh(travel / 4) distance scaling!
        Check(MathF.Abs(w2.arrivalMinY) < MathF.Abs(w6.arrivalMinY) && MathF.Abs(w6.arrivalMinY) < MathF.Abs(w12.arrivalMinY),
            $"Warp arrival scales monotonically with distance (2m={w2.arrivalMinY:F5}, 6m={w6.arrivalMinY:F5}, 12m={w12.arrivalMinY:F5})");
        var expectedRatio = MathF.Tanh(2.0f / 4f) / MathF.Tanh(12.0f / 4f);
        var actualRatio = MathF.Abs(w2.arrivalMinY) / MathF.Abs(w12.arrivalMinY);
        Check(Near(actualRatio, expectedRatio, 0.05f),
            $"Warp distance scaling matches tanh(d/4) (actualRatio={actualRatio:F4}, expected={expectedRatio:F4})");

        // Also test 1-frame instantaneous 15m warp leap (must NOT trigger 3m teleport reset!).
        {
            var eng = new BlmMotionEngine();
            eng.Update(MakeSample(1, Vector3.Zero, baseHead), settings, false, dt);
            var ev = new BlmActionEvent(81, 7419, BlmSkillFamily.Warp, BlmActionEventKind.InstantCast, 0f, 0f);
            var onJump = eng.Update(MakeSample(2, new Vector3(0f, 0f, 15f), baseHead, latestEvent: ev), settings, false, dt);
            Check(onJump == Vector3.Zero && eng.IsWarpTracking, "1-frame 15m warp leap is not reset as teleport and stays silent on jump frame");
            float settleMinY = 0f;
            for (uint f = 3; f <= 30; f++)
            {
                var off = eng.Update(MakeSample(f, new Vector3(0f, 0f, 15f), baseHead), settings, false, dt);
                settleMinY = MathF.Min(settleMinY, off.Y);
            }
            Check(eng.SkillReleaseCount == 1 && settleMinY < -0.006f,
                $"1-frame 15m warp fires arrival settle cleanly (count={eng.SkillReleaseCount}, minY={settleMinY:F5})");
        }
    }

    private static void TestBlmControlCastAndInstant()
    {
        const float dt = 1f / 60f;
        var baseHead = new Vector3(0f, 1.60f, 0f);
        var settings = DefaultSettings();

        // Sleep (25880): light 1.3mm charge + light 4.3mm release.
        {
            var eng = new BlmMotionEngine();
            eng.Update(MakeSample(1, Vector3.Zero, baseHead), settings, false, dt);
            float maxChargeY = 0f, minRelY = 0f;
            for (uint f = 2; f <= 61; f++)
            {
                var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead,
                    castingActive: true, castingActionId: 25880, castingFamily: BlmSkillFamily.Control,
                    castFraction: (f - 2) / 59f, castTotalSeconds: 2.5f), settings, false, dt);
                maxChargeY = MathF.Max(maxChargeY, off.Y);
            }
            for (uint f = 62; f <= 95; f++)
            {
                var ev = f == 62
                    ? new BlmActionEvent(90, 25880, BlmSkillFamily.Control, BlmActionEventKind.CastSuccess, 2.5f, 2.5f)
                    : BlmActionEvent.None;
                var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead, latestEvent: ev), settings, false, dt);
                minRelY = MathF.Min(minRelY, off.Y);
            }
            Check(maxChargeY > 0.0011f && maxChargeY < 0.0020f, $"Sleep produces light ~1.5mm charge (maxChargeY={maxChargeY:F5})");
            Check(minRelY < -0.0032f && minRelY > -0.0050f, $"Sleep produces light ~4.1mm release (minRelY={minRelY:F5})");
        }

        // Addle (7560): instant, zero charge, light release.
        {
            var eng = new BlmMotionEngine();
            eng.Update(MakeSample(1, Vector3.Zero, baseHead), settings, false, dt);
            float maxPosY = 0f, minRelY = 0f;
            for (uint f = 2; f <= 35; f++)
            {
                var ev = f == 2
                    ? new BlmActionEvent(91, 7560, BlmSkillFamily.Control, BlmActionEventKind.InstantCast, 0f, 0f)
                    : BlmActionEvent.None;
                var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead, latestEvent: ev), settings, false, dt);
                maxPosY = MathF.Max(maxPosY, off.Y);
                minRelY = MathF.Min(minRelY, off.Y);
            }
            Check(maxPosY <= 1e-6f && minRelY < -0.0032f && minRelY > -0.0050f,
                $"Addle skips charge and delivers light release (maxPosY={maxPosY:F6}, minRelY={minRelY:F5})");
        }
    }

    private static void TestBlmRapidChainingContinuityAndNoExplosion()
    {
        const float dt = 1f / 60f;
        var baseHead = new Vector3(0f, 1.60f, 0f);
        var settings = DefaultSettings();

        // Measure baseline single Heavy natural max 1-frame step and peak magnitude.
        float singleHeavyMaxStep = 0f;
        float singleHeavyPeak = 0f;
        {
            var singleEng = new BlmMotionEngine();
            singleEng.Update(MakeSample(1, Vector3.Zero, baseHead), settings, false, dt);
            var prevSingle = Vector3.Zero;
            for (uint f = 2; f <= 35; f++)
            {
                var ev = f == 2
                    ? new BlmActionEvent(99, 16507, BlmSkillFamily.Heavy, BlmActionEventKind.InstantCast, 0f, 0f)
                    : BlmActionEvent.None;
                var off = singleEng.Update(MakeSample(f, Vector3.Zero, baseHead, latestEvent: ev), settings, false, dt);
                singleHeavyMaxStep = MathF.Max(singleHeavyMaxStep, Vector3.Distance(off, prevSingle));
                singleHeavyPeak = MathF.Max(singleHeavyPeak, off.Length());
                prevSingle = off;
            }
        }

        var eng = new BlmMotionEngine();
        eng.Update(MakeSample(1, Vector3.Zero, baseHead), settings, false, dt);

        var limit = BlmMotionEngine.SoftCapLimit(1f, shoulder: false);
        var prev = Vector3.Zero;
        float maxStepJump = 0f;
        float maxHandoffStep = 0f;
        float maxMag = 0f;

        // Fire 5 rapid instant skills every 4 frames (67ms): Heavy -> Heavy -> Quick -> Buff -> Heavy.
        var chain = new (uint frame, uint seq, uint actionId)[]
        {
            (2, 100, 16507),  // Xenoglossy (Heavy)
            (6, 101, 16505),  // Despair (Heavy)
            (10, 102, 25797), // Paradox (Quick)
            (14, 103, 7421),  // Triplecast (Buff, opposite sign!)
            (18, 104, 7422),  // Foul (Heavy)
        };

        for (uint f = 2; f <= 60; f++)
        {
            var ev = BlmActionEvent.None;
            var isHandoff = false;
            foreach (var item in chain)
            {
                if (item.frame == f)
                {
                    ev = new BlmActionEvent(item.seq, item.actionId, BlmSkillFamily.None, BlmActionEventKind.InstantCast, 0f, 0f);
                    if (f > 2) isHandoff = true;
                }
            }
            var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead, latestEvent: ev), settings, false, dt);
            var step = Vector3.Distance(off, prev);
            maxStepJump = MathF.Max(maxStepJump, step);
            if (isHandoff)
                maxHandoffStep = MathF.Max(maxHandoffStep, step);
            maxMag = MathF.Max(maxMag, off.Length());
            Check(off.Length() <= limit + 1e-6f, $"Rapid skill chaining stays strictly within SoftCap L (f={f}, len={off.Length():F5})");
            prev = off;
        }

        Check(eng.SkillReleaseCount == 5, "All 5 chained distinct events registered");
        // Smooth convex handoff prevents both instant jumps (on handoff frames and overall) and linear stacking explosions.
        Check(maxHandoffStep < singleHeavyMaxStep * 0.80f,
            $"Handoff frames transition smoothly without instant snap (maxHandoffStep={maxHandoffStep:F5}, singleStep={singleHeavyMaxStep:F5})");
        Check(maxStepJump <= singleHeavyMaxStep * 1.10f,
            $"Rapid skill chain introduces no discontinuity beyond natural single-skill slope (maxStep={maxStepJump:F5}, single={singleHeavyMaxStep:F5})");
        Check(maxMag <= singleHeavyPeak * 1.05f && maxMag <= limit + 1e-6f,
            $"Rapid skill handoff never linearly explodes (maxMag={maxMag:F5}, singlePeak={singleHeavyPeak:F5})");
    }

    private static void TestSequenceDeduplication()
    {
        const float dt = 1f / 60f;
        var baseHead = new Vector3(0f, 1.60f, 0f);
        var settings = DefaultSettings();

        var engSingle = new BlmMotionEngine();
        var engDup = new BlmMotionEngine();
        engSingle.Update(MakeSample(1, Vector3.Zero, baseHead), settings, false, dt);
        engDup.Update(MakeSample(1, Vector3.Zero, baseHead), settings, false, dt);

        var ev = new BlmActionEvent(777, 3577, BlmSkillFamily.Cast, BlmActionEventKind.CastSuccess, 2.0f, 2.0f);
        for (uint f = 2; f <= 50; f++)
        {
            var singleEv = f == 2 ? ev : BlmActionEvent.None;
            // Re-deliver same Sequence on frames 2, 3, 4, and again on frame 15 after a None gap!
            var dupEv = (f is 2 or 3 or 4 or 15) ? ev : BlmActionEvent.None;
            var a = engSingle.Update(MakeSample(f, Vector3.Zero, baseHead, latestEvent: singleEv), settings, false, dt);
            var b = engDup.Update(MakeSample(f, Vector3.Zero, baseHead, latestEvent: dupEv), settings, false, dt);
            Check(NearVec(a, b, 1e-6f), $"Duplicate Sequence must produce bit-identical trajectory (f={f})");
        }
        Check(engDup.SkillReleaseCount == 1, $"Duplicate Sequence fired strictly once (count={engDup.SkillReleaseCount})");
    }

    private static void TestCastCancelZeroShockSmoothReturn()
    {
        const float dt = 1f / 60f;
        var baseHead = new Vector3(0f, 1.60f, 0f);
        var settings = DefaultSettings();

        foreach (var shoulder in new[] { false, true })
        {
            var eng = new BlmMotionEngine();
            eng.Update(MakeSample(1, Vector3.Zero, baseHead, shoulder: shoulder), settings, shoulder, dt);

            // Build charge to 65% of Flare Star (Heavy).
            float chargeAtCancel = 0f;
            for (uint f = 2; f <= 50; f++)
            {
                var frac = 0.65f * ((f - 2) / 48f);
                var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead, shoulder: shoulder,
                    castingActive: true, castingActionId: 36989, castingFamily: BlmSkillFamily.Heavy,
                    castFraction: frac, castTotalSeconds: 2.0f), settings, shoulder, dt);
                chargeAtCancel = off.Y;
            }
            Check(chargeAtCancel > (shoulder ? 0.0020f : 0.0040f), $"Pre-cancel charge built up (shoulder={shoulder}, Y={chargeAtCancel:F5})");

            // Cancel mid-cast (even with 1-frame stale CastingActive=true!).
            var cancelEv = new BlmActionEvent(200, 36989, BlmSkillFamily.Heavy, BlmActionEventKind.CastCancel, 1.3f, 2.0f);
            var prevY = chargeAtCancel;
            var expectedFrames = shoulder ? 10 : 14; // 145ms (~9 frames) / 205ms (~13 frames)
            Vector3 atEnd = Vector3.One;

            for (uint f = 51; f <= 75; f++)
            {
                var staleCast = f == 51; // simulate 1-frame polling lag on IsCasting
                var ev = f == 51 ? cancelEv : BlmActionEvent.None;
                var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead, shoulder: shoulder,
                    castingActive: staleCast, castingActionId: staleCast ? 36989u : 0u,
                    castingFamily: staleCast ? BlmSkillFamily.Heavy : BlmSkillFamily.None,
                    castFraction: staleCast ? 0.65f : 0f, latestEvent: ev), settings, shoulder, dt);

                Check(off.Y >= -1e-6f, $"CastCancel must NEVER produce negative release shock (shoulder={shoulder}, f={f}, Y={off.Y:F6})");
                Check(off.Y <= prevY + 1e-6f, $"CastCancel charge decays monotonically (shoulder={shoulder}, f={f}, prev={prevY:F5}, cur={off.Y:F5})");
                prevY = off.Y;
                if (f == 51 + (uint)expectedFrames)
                    atEnd = off;
            }

            Check(eng.SkillReleaseCount == 0, $"CastCancel produces ZERO skill releases (shoulder={shoulder})");
            Check(atEnd == Vector3.Zero, $"CastCancel returns smoothly to exact zero within cancel duration (shoulder={shoulder}, atEnd={atEnd})");
        }

        // Also verify implicit cancel (CastingActive drops without CastSuccess or CastCancel -> decays smoothly after 0.25s grace).
        {
            var eng = new BlmMotionEngine();
            eng.Update(MakeSample(1, Vector3.Zero, baseHead), settings, false, dt);
            for (uint f = 2; f <= 40; f++)
                eng.Update(MakeSample(f, Vector3.Zero, baseHead,
                    castingActive: true, castingActionId: 3577, castingFamily: BlmSkillFamily.Cast,
                    castFraction: (f - 2) / 38f, castTotalSeconds: 2.0f), settings, false, dt);

            Vector3 finalOff = Vector3.One;
            for (uint f = 41; f <= 85; f++)
            {
                var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead, castingActive: false), settings, false, dt);
                Check(off.Y >= -1e-6f, $"Implicit cancel never creates release shock (f={f}, Y={off.Y:F6})");
                finalOff = off;
            }
            Check(eng.SkillReleaseCount == 0 && finalOff == Vector3.Zero,
                "Implicit cancel decays smoothly to zero with zero release shock");
        }
    }

    private static void TestNonBlmAndBaseOnlyFallback()
    {
        const float dt = 1f / 60f;
        var baseHead = new Vector3(0f, 1.60f, 0f);

        // Compare: (A) BaseOnly + BLM, (B) BasePlusBlm + Non-BLM (e.g. PLD / PvP), (C) BaseOnly + Non-BLM.
        var engBaseOnly = new BlmMotionEngine();
        var engNonBlm = new BlmMotionEngine();
        var sBaseOnly = DefaultSettings(mode: ImmersiveAlgorithmMode.BaseOnly);
        var sPlusBlm = DefaultSettings(mode: ImmersiveAlgorithmMode.BasePlusBlm);

        var root = Vector3.Zero;
        float runningPeak = 0f;
        for (uint f = 1; f <= 120; f++)
        {
            var t = (f - 1) * dt;
            if (f > 1) root.Z += 6.0f * dt;
            var bob = 0.03f * MathF.Sin(2f * MathF.PI * 3f * t);
            var ev = f == 50
                ? new BlmActionEvent(300, 36989, BlmSkillFamily.Heavy, BlmActionEventKind.InstantCast, 0f, 0f)
                : BlmActionEvent.None;

            var a = engBaseOnly.Update(MakeSample(f, root, baseHead + new Vector3(0f, bob, 0f),
                isBlackMagePve: true, castingActive: f >= 10 && f < 50, castingActionId: 3577, castingFamily: BlmSkillFamily.Cast,
                castFraction: 0.7f, latestEvent: ev), sBaseOnly, false, dt);

            var b = engNonBlm.Update(MakeSample(f, root, baseHead + new Vector3(0f, bob, 0f),
                isBlackMagePve: false, castingActive: f >= 10 && f < 50, castingActionId: 3577, castingFamily: BlmSkillFamily.Cast,
                castFraction: 0.7f, latestEvent: ev), sPlusBlm, false, dt);

            Check(NearVec(a, b, 1e-6f), $"Non-BLM in BasePlusBlm must match BaseOnly identically (f={f})");
            runningPeak = MathF.Max(runningPeak, MathF.Abs(a.Y));
        }

        Check(engBaseOnly.SkillReleaseCount == 0 && engNonBlm.SkillReleaseCount == 0,
            "Neither BaseOnly nor non-BLM triggers any BLM skill envelope");
        Check(runningPeak > 0.005f, "BaseOnly and non-BLM fallback retain full base gait motion");
    }

    private static void TestShoulderDepthAntiDuplicationPreservesVertical()
    {
        const float dt = 1f / 60f;
        var baseHead = new Vector3(0f, 1.60f, 0f);
        var settings = DefaultSettings(mode: ImmersiveAlgorithmMode.BasePlusBlm);

        // Verify analytical target formula.
        Check(Near(BlmMotionEngine.DepthAttenuationTarget(0f, 0f), 1.0f, 1e-6f), "Zero lag/zoomRate gives depth factor 1.0");
        Check(Near(BlmMotionEngine.DepthAttenuationTarget(0.32f, 0f), 0.25f, 1e-6f), "Max lag 0.32m gives depth factor 0.25");
        Check(Near(BlmMotionEngine.DepthAttenuationTarget(0f, 0.8f), 0.25f, 1e-6f), "Max zoomRate 0.8 gives depth factor 0.25");
        Check(Near(BlmMotionEngine.DepthAttenuationTarget(-0.16f, 0.2f), 1f - 0.75f * 0.5f, 1e-5f), "Uses Max(|lag|/0.32, |zoomRate|/0.8)");
        Check(Near(BlmMotionEngine.DepthAttenuationTarget(1.0f, 2.0f), 0.25f, 1e-6f), "Clamps pressure cleanly so depth factor never drops below 0.25");

        // Compare Heavy instant skill in Shoulder view with RigLag=0 vs RigLag=0.32 vs SpeedZoomRate=0.8 at cameraYaw = 0 and PI/2.
        foreach (var camYaw in new[] { 0f, MathF.PI * 0.5f, 1.15f })
        {
            (float depthPeak, float vertPeak) MeasureSkill(float lag, float zoomRate)
            {
                var eng = new BlmMotionEngine();
                eng.Update(MakeSample(1, Vector3.Zero, baseHead, shoulder: true, yaw: camYaw, cameraYaw: camYaw,
                    rigLagMeters: lag, speedZoomRate: zoomRate), settings, shoulder: true, dt);

                var depthDir = new Vector3(MathF.Sin(camYaw), 0f, MathF.Cos(camYaw));
                float maxDepth = 0f, maxVert = 0f;
                for (uint f = 2; f <= 30; f++)
                {
                    var ev = f == 2
                        ? new BlmActionEvent(400, 16507, BlmSkillFamily.Heavy, BlmActionEventKind.InstantCast, 0f, 0f)
                        : BlmActionEvent.None;
                    var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead, shoulder: true, yaw: camYaw, cameraYaw: camYaw,
                        rigLagMeters: lag, speedZoomRate: zoomRate, latestEvent: ev), settings, shoulder: true, dt);
                    maxDepth = MathF.Max(maxDepth, MathF.Abs(Vector3.Dot(off, depthDir)));
                    maxVert = MathF.Max(maxVert, MathF.Abs(off.Y));
                }
                return (maxDepth, maxVert);
            }

            var free = MeasureSkill(0f, 0f);
            var lagged = MeasureSkill(0.32f, 0f);
            var zoomed = MeasureSkill(0f, 0.80f);

            Check(free.depthPeak > 0.004f, $"Unattenuated shoulder Heavy has measurable depth recoil (camYaw={camYaw:F2})");
            Check(lagged.depthPeak < free.depthPeak * 0.35f,
                $"RigLag=0.32m strongly suppresses depth component (camYaw={camYaw:F2}, lagged={lagged.depthPeak:F5}, free={free.depthPeak:F5})");
            Check(zoomed.depthPeak < free.depthPeak * 0.35f,
                $"SpeedZoomRate=0.8 strongly suppresses depth component (camYaw={camYaw:F2}, zoomed={zoomed.depthPeak:F5}, free={free.depthPeak:F5})");
            Check(lagged.vertPeak >= free.vertPeak * 0.95f && zoomed.vertPeak >= free.vertPeak * 0.95f,
                $"Depth attenuation preserves vertical rhythm (camYaw={camYaw:F2}, freeY={free.vertPeak:F5}, lagY={lagged.vertPeak:F5}, zoomY={zoomed.vertPeak:F5})");
        }
    }

    private static void TestContextGatingTurnCombatAndSmoothFade()
    {
        const float dt = 1f / 100f;
        var baseHead = new Vector3(0f, 1.60f, 0f);

        // 1. Active turn attenuation settles smoothly to ActiveTurnMultiplier (0.45).
        {
            var engRef = new BlmMotionEngine();
            var engTurn = new BlmMotionEngine();
            var settings = DefaultSettings(mode: ImmersiveAlgorithmMode.BaseOnly, attenuateOnTurn: true);
            var root = Vector3.Zero;
            float ratio500ms = 0f;

            for (uint f = 1; f <= 160; f++)
            {
                var t = (f - 1) * dt;
                if (f > 1) root.Z += 6.0f * dt;
                var head = baseHead + new Vector3(0f, 0.03f * MathF.Sin(2f * MathF.PI * 2f * t + 0.5f), 0f);
                var r = engRef.Update(MakeSample(f, root, head, activelyTurning: false), settings, false, dt);
                var c = engTurn.Update(MakeSample(f, root, head, activelyTurning: f > 80), settings, false, dt);
                if (f == 130 && MathF.Abs(r.Y) > 1e-4f)
                    ratio500ms = c.Y / r.Y;
            }
            Check(Near(ratio500ms, BlmMotionEngine.ActiveTurnMultiplier, 0.01f),
                $"Active camera turn settles to {BlmMotionEngine.ActiveTurnMultiplier:F2} (got {ratio500ms:F4})");
        }

        // 2. Combat attenuation: attenuates base gait moderately (~0.55 3P) while keeping skill accent crisp (~0.92).
        {
            var settings = DefaultSettings(mode: ImmersiveAlgorithmMode.BasePlusBlm, attenuateInCombat: true);
            var engNoCombatGait = new BlmMotionEngine();
            var engCombatGait = new BlmMotionEngine();
            var root = Vector3.Zero;
            float gaitRatio = 0f;
            for (uint f = 1; f <= 180; f++)
            {
                var t = (f - 1) * dt;
                if (f > 1) root.Z += 6.0f * dt;
                var head = baseHead + new Vector3(0f, 0.03f * MathF.Sin(2f * MathF.PI * 2f * t + 0.3f), 0f);
                var a = engNoCombatGait.Update(MakeSample(f, root, head, inCombat: false), settings, false, dt);
                var b = engCombatGait.Update(MakeSample(f, root, head, inCombat: true), settings, false, dt);
                if (f == 180 && MathF.Abs(a.Y) > 1e-4f)
                    gaitRatio = b.Y / a.Y;
            }
            Check(gaitRatio > 0.45f && gaitRatio < 0.65f, $"Combat attenuates 3P base gait moderately (ratio={gaitRatio:F4})");

            // Skill readability in combat stays high (> 0.85x).
            float SkillPeak(bool inCombat)
            {
                var eng = new BlmMotionEngine();
                eng.Update(MakeSample(1, Vector3.Zero, baseHead, inCombat: inCombat), settings, false, dt);
                float minY = 0f;
                for (uint f = 2; f <= 40; f++)
                {
                    var ev = f == 2
                        ? new BlmActionEvent(500, 16507, BlmSkillFamily.Heavy, BlmActionEventKind.InstantCast, 0f, 0f)
                        : BlmActionEvent.None;
                    var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead, inCombat: inCombat, latestEvent: ev), settings, false, dt);
                    minY = MathF.Min(minY, off.Y);
                }
                return MathF.Abs(minY);
            }
            var skillRatio = SkillPeak(inCombat: true) / SkillPeak(inCombat: false);
            Check(skillRatio > 0.88f, $"Combat preserves clear BLM skill accent readability (ratio={skillRatio:F4})");
        }

        // 3. Enabled=false / Suspended=true / IsMountedOrFlying=true / IsSwimming=true fade smoothly to zero.
        foreach (var reason in new[] { "disabled", "suspended", "mounted", "swimming" })
        {
            var eng = new BlmMotionEngine();
            var settings = DefaultSettings(mode: ImmersiveAlgorithmMode.BaseOnly);
            var root = Vector3.Zero;
            float beforeFade = 0f;
            float midFade = 0f;
            Vector3 afterFade = Vector3.One;

            for (uint f = 1; f <= 160; f++)
            {
                var t = (f - 1) * dt;
                if (f > 1) root.Z += 6.0f * dt;
                var head = baseHead + new Vector3(0f, 0.03f * MathF.Sin(2f * MathF.PI * 2f * t + 0.4f), 0f);
                var gateOff = f > 80;
                var off = eng.Update(MakeSample(f, root, head,
                    enabled: !(gateOff && reason == "disabled"),
                    suspended: gateOff && reason == "suspended",
                    isMountedOrFlying: gateOff && reason == "mounted",
                    isSwimming: gateOff && reason == "swimming"), settings, false, dt);
                if (f == 80) beforeFade = off.Length();
                if (f == 82) midFade = off.Length();
                if (f == 160) afterFade = off;
            }

            Check(beforeFade > 0.002f && midFade > 0f, $"Fade-out ({reason}) is smooth, not instant snap");
            Check(afterFade == Vector3.Zero && !eng.IsActive, $"Fade-out ({reason}) settles to exact zero and inactive");
        }
    }

    private static void TestSameFrameIdempotencyAndDiscontinuityResets()
    {
        const float dt = 1f / 60f;
        var baseHead = new Vector3(0f, 1.60f, 0f);
        var settings = DefaultSettings();

        BlmMotionEngine DriveActive(out Vector3 activeOffset)
        {
            var eng = new BlmMotionEngine();
            eng.Update(MakeSample(1, Vector3.Zero, baseHead), settings, false, dt);
            var ev = new BlmActionEvent(600, 16507, BlmSkillFamily.Heavy, BlmActionEventKind.InstantCast, 0f, 0f);
            activeOffset = Vector3.Zero;
            for (uint f = 2; f <= 6; f++)
                activeOffset = eng.Update(MakeSample(f, Vector3.Zero, baseHead, latestEvent: f == 2 ? ev : BlmActionEvent.None), settings, false, dt);
            Check(activeOffset.Length() > 0.015f, "Precondition: engine reached active non-zero offset");
            return eng;
        }

        // 1. Same-frame idempotency.
        {
            var m1 = DriveActive(out var a1);
            var m2 = DriveActive(out var a2);
            Check(a1 == a2, "Deterministic runs match");
            for (var i = 0; i < 6; i++)
            {
                var dup = m1.Update(MakeSample(6, Vector3.Zero, baseHead + new Vector3(0f, 0.2f * i, 0f)), settings, false, dt);
                Check(dup == a1, "Repeated same-frame query returns cached offset");
            }
            var n1 = m1.Update(MakeSample(7, Vector3.Zero, baseHead), settings, false, dt);
            var n2 = m2.Update(MakeSample(7, Vector3.Zero, baseHead), settings, false, dt);
            Check(n1 == n2, "Same-frame queries do not advance internal state");
        }

        // 2. dt <= 0 freezes state.
        {
            var m1 = DriveActive(out var a1);
            var m2 = DriveActive(out _);
            Check(m1.Update(MakeSample(7, Vector3.Zero, baseHead), settings, false, 0f) == a1, "dt == 0 freezes state");
            Check(m1.Update(MakeSample(8, Vector3.Zero, baseHead), settings, false, -0.05f) == a1, "dt < 0 freezes state");
            Check(m1.Update(MakeSample(9, Vector3.Zero, baseHead), settings, false, dt) ==
                  m2.Update(MakeSample(9, Vector3.Zero, baseHead), settings, false, dt), "dt <= 0 preserves state for next frame");
        }

        // 3. Discontinuity resets: dt > 0.25, sustained Valid=false / NaN HeadWorld (> 0.15s), NaN dt, ActorId change, SkeletonId change, non-warp teleport.
        {
            var m = DriveActive(out _);
            Check(m.Update(MakeSample(7, Vector3.Zero, baseHead), settings, false, 0.251f) == Vector3.Zero, "dt > 0.25 resets");
            Check(!m.IsActive, "dt > 0.25 clears active state");
        }
        {
            var m = DriveActive(out _);
            Vector3 last = Vector3.One;
            for (uint f = 7; f <= 16; f++)
                last = m.Update(MakeSample(f, Vector3.Zero, baseHead, valid: false), settings, false, dt);
            Check(last == Vector3.Zero && !m.IsActive, "Sustained Valid=false (> 0.15s) resets cleanly");
        }
        {
            var m = DriveActive(out _);
            Vector3 last = Vector3.One;
            for (uint f = 7; f <= 16; f++)
            {
                var bad = MakeSample(f, Vector3.Zero, baseHead) with { HeadWorld = new Vector3(float.NaN, 1.6f, 0f) };
                last = m.Update(bad, settings, false, dt);
            }
            Check(last == Vector3.Zero && !m.IsActive, "Sustained NaN HeadWorld (> 0.15s) resets cleanly");
        }
        {
            var m = DriveActive(out _);
            Check(m.Update(MakeSample(7, Vector3.Zero, baseHead), settings, false, float.NaN) == Vector3.Zero, "NaN dt resets");
        }
        {
            var m = DriveActive(out _);
            Check(m.Update(MakeSample(7, Vector3.Zero, baseHead, actorId: 2), settings, false, dt) == Vector3.Zero, "ActorId change resets");
        }
        {
            var m = DriveActive(out _);
            Check(m.Update(MakeSample(7, Vector3.Zero, baseHead, skeletonId: 99), settings, false, dt) == Vector3.Zero, "SkeletonId change resets");
        }
        {
            var m = DriveActive(out _);
            Check(m.Update(MakeSample(7, new Vector3(0f, 0f, 8f), baseHead), settings, false, dt) == Vector3.Zero, "Non-warp >3m teleport resets");
        }
        {
            // Even with a Warp event, a cross-zone 80m teleport resets cleanly.
            var m = DriveActive(out _);
            var warpEv = new BlmActionEvent(610, 155, BlmSkillFamily.Warp, BlmActionEventKind.InstantCast, 0f, 0f);
            Check(m.Update(MakeSample(7, new Vector3(0f, 0f, 80f), baseHead, latestEvent: warpEv), settings, false, dt) == Vector3.Zero,
                "Extreme >35m zone teleport resets even with warp event");
        }

        // 4. Hard ceiling check under Strong + 150% + huge excitations.
        {
            var eng = new BlmMotionEngine();
            var strongSettings = DefaultSettings(style: ImmersiveMotionStyle.Strong, strengthPercent: 150f);
            eng.Update(MakeSample(1, Vector3.Zero, baseHead), strongSettings, true, dt);
            var strongGain = BlmMotionEngine.StyleGain(ImmersiveMotionStyle.Strong) * 1.5f;
            var shLimit = BlmMotionEngine.SoftCapLimit(1f, shoulder: true, strongGain);
            for (uint f = 2; f <= 30; f++)
            {
                var ev = f == 2
                    ? new BlmActionEvent(650, 16507, BlmSkillFamily.Heavy, BlmActionEventKind.InstantCast, 0f, 0f)
                    : BlmActionEvent.None;
                var off = eng.Update(MakeSample(f, new Vector3(0f, 0f, 0.12f * f), baseHead + new Vector3(0.5f, -0.5f, 0.5f),
                    shoulder: true, latestEvent: ev), strongSettings, true, dt);
                Check(off.Length() <= shLimit + 1e-6f && off.Length() <= BlmMotionEngine.ShoulderHardLimitMeters + 1e-6f,
                    $"Strong 150% output never exceeds Shoulder L ({off.Length():F5} <= {shLimit:F5})");
            }
        }
    }

    private static void TestModelYawPriorityAndCharacterYawFallback()
    {
        const float dt = 1f / 60f;
        var baseHead = new Vector3(0f, 1.60f, 0f);
        var settings = DefaultSettings(mode: ImmersiveAlgorithmMode.BasePlusBlm);

        // When ModelYaw is finite (PI/2) and differs from CharacterYaw (0), engine uses ModelYaw.
        {
            var eng = new BlmMotionEngine();
            var modelYaw = MathF.PI * 0.5f;
            eng.Update(MakeSample(1, Vector3.Zero, baseHead, yaw: 0f, modelYaw: modelYaw, cameraYaw: modelYaw), settings, false, dt);
            var ev = new BlmActionEvent(700, 16507, BlmSkillFamily.Heavy, BlmActionEventKind.InstantCast, 0f, 0f);
            Vector3 peak = Vector3.Zero;
            for (uint f = 2; f <= 12; f++)
            {
                var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead, yaw: 0f, modelYaw: modelYaw, cameraYaw: modelYaw,
                    latestEvent: f == 2 ? ev : BlmActionEvent.None), settings, false, dt);
                if (off.Length() > peak.Length())
                    peak = off;
            }
            // Heavy recoil is along local -Z; at yaw = PI/2, local +Z = world +X, so local -Z = world -X!
            Check(peak.X < -0.020f && MathF.Abs(peak.Z) < 0.008f,
                $"ModelYaw takes priority over CharacterYaw (peak={peak})");
        }

        // When ModelYaw is NaN, engine gracefully falls back to CharacterYaw (PI/2).
        {
            var eng = new BlmMotionEngine();
            var charYaw = MathF.PI * 0.5f;
            eng.Update(MakeSample(1, Vector3.Zero, baseHead, yaw: charYaw, modelYaw: float.NaN, cameraYaw: charYaw), settings, false, dt);
            var ev = new BlmActionEvent(701, 16507, BlmSkillFamily.Heavy, BlmActionEventKind.InstantCast, 0f, 0f);
            Vector3 peak = Vector3.Zero;
            for (uint f = 2; f <= 12; f++)
            {
                var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead, yaw: charYaw, modelYaw: float.NaN, cameraYaw: charYaw,
                    latestEvent: f == 2 ? ev : BlmActionEvent.None), settings, false, dt);
                if (off.Length() > peak.Length())
                    peak = off;
            }
            Check(peak.X < -0.020f && MathF.Abs(peak.Z) < 0.008f,
                $"Missing (NaN) ModelYaw falls back cleanly to CharacterYaw (peak={peak})");
        }
    }

    private static void TestGaitCenterExcludedFromImpactPollutionAndFrameRateConsistency()
    {
        const float dt = 1f / 60f;
        var baseHead = new Vector3(0f, 1.60f, 0f);
        var settings = DefaultSettings(mode: ImmersiveAlgorithmMode.BasePlusBlm);

        // 1. Impact spike during heavy skill release must NOT pollute gaitCenter with a DC offset.
        {
            var engClean = new BlmMotionEngine();
            var engImpact = new BlmMotionEngine();
            var root = Vector3.Zero;
            float postDiffSum = 0f;
            int postCount = 0;

            for (uint f = 1; f <= 260; f++)
            {
                var t = (f - 1) * dt;
                if (f > 1) root.Z += 6.0f * dt;
                var bob = 0.030f * MathF.Sin(2f * MathF.PI * 3f * t);

                // Inject a huge head crouch dip (-0.18m) ONLY during Heavy release window (frames 100..124).
                var impactDip = (f >= 100 && f <= 124) ? -0.18f : 0f;
                var ev = f == 100
                    ? new BlmActionEvent(800, 16507, BlmSkillFamily.Heavy, BlmActionEventKind.InstantCast, 0f, 0f)
                    : BlmActionEvent.None;

                var a = engClean.Update(MakeSample(f, root, baseHead + new Vector3(0f, bob, 0f)), settings, false, dt);
                var b = engImpact.Update(MakeSample(f, root, baseHead + new Vector3(0f, bob + impactDip, 0f), latestEvent: ev), settings, false, dt);

                // Measure 180ms-850ms after the impact dip ends (where any gaitCenter pollution with tau=0.34s would remain huge).
                if (f >= 135 && f <= 175)
                {
                    postDiffSum += MathF.Abs(b.Y - a.Y);
                    postCount++;
                }
            }

            var meanDiff = postDiffSum / postCount;
            Check(meanDiff < 0.0020f,
                $"Gait cycle center stays unpolluted by skill impact dips (meanDiff={meanDiff:F5})");
        }

        // 2. Frame-rate consistency (30 / 60 / 120 fps) for skill release and style/strength scaling.
        Vector3 SampleHeavyAt100ms(int fps)
        {
            var eng = new BlmMotionEngine();
            var stepDt = 1f / fps;
            eng.Update(MakeSample(1, Vector3.Zero, baseHead), settings, false, stepDt);
            var steps = (int)MathF.Round(0.10f * fps);
            Vector3 last = Vector3.Zero;
            for (var i = 1; i <= steps; i++)
            {
                var ev = i == 1
                    ? new BlmActionEvent(850, 16507, BlmSkillFamily.Heavy, BlmActionEventKind.InstantCast, 0f, 0f)
                    : BlmActionEvent.None;
                last = eng.Update(MakeSample((uint)(i + 1), Vector3.Zero, baseHead, latestEvent: ev), settings, false, stepDt);
            }
            return last;
        }

        var v30 = SampleHeavyAt100ms(30);
        var v60 = SampleHeavyAt100ms(60);
        var v120 = SampleHeavyAt100ms(120);
        Check(NearVec(v30, v60, 0.0010f) && NearVec(v120, v60, 0.0010f),
            $"Skill envelope is frame-rate independent across 30/60/120fps ({v30.Y:F5}, {v60.Y:F5}, {v120.Y:F5})");

        // 3. Zero strength returns exact zero; Gentle < Natural < Strong.
        float PeakQuick(ImmersiveMotionStyle style, float strength)
        {
            var eng = new BlmMotionEngine();
            var st = DefaultSettings(style: style, strengthPercent: strength);
            eng.Update(MakeSample(1, Vector3.Zero, baseHead), st, false, dt);
            float maxLen = 0f;
            for (uint f = 2; f <= 20; f++)
            {
                var ev = f == 2
                    ? new BlmActionEvent(860, 25797, BlmSkillFamily.Quick, BlmActionEventKind.InstantCast, 0f, 0f)
                    : BlmActionEvent.None;
                var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead, latestEvent: ev), st, false, dt);
                maxLen = MathF.Max(maxLen, off.Length());
            }
            return maxLen;
        }

        Check(PeakQuick(ImmersiveMotionStyle.Strong, 0f) == 0f, "0% strength produces exact Vector3.Zero");
        var gentle = PeakQuick(ImmersiveMotionStyle.Gentle, 100f);
        var natural = PeakQuick(ImmersiveMotionStyle.Natural, 100f);
        var strong = PeakQuick(ImmersiveMotionStyle.Strong, 100f);
        Check(gentle < natural && natural < strong,
            $"Style gains strictly ordered Gentle < Natural < Strong (g={gentle:F5}, n={natural:F5}, s={strong:F5})");
        Check(Near(gentle, natural * 0.55f, 0.0004f) && Near(strong, natural * 1.80f, 0.0004f),
            $"Style gains scale small signals linearly 0.55x / 1.00x / 1.80x (g={gentle:F5}, n={natural:F5}, s={strong:F5})");
    }

    private static void TestChainedSameCastDelayedConfirmationAndGraceTracker()
    {
        const float dt = 1f / 60f;
        var baseHead = new Vector3(0f, 1.60f, 0f);
        var settings = DefaultSettings(jobStyleModifier: true);

        // 1. Chained High Fire II (25794) seq=100 -> immediate seq=101 -> delayed Receive(seq=100) -> later Receive(seq=101)
        //    tested end-to-end through BlmCastTracker + BlmMotionEngine in both 3P and Shoulder!
        foreach (var shoulder in new[] { false, true })
        {
            var tracker = new BlmCastTracker();
            var eng = new BlmMotionEngine();
            uint evSeq = 0;
            uint frame = 1;

            eng.Update(MakeSample(frame, Vector3.Zero, baseHead, shoulder: shoulder), settings, shoulder, dt);

            BlmActionEvent NextEvent(BlmActionEventKind kind, uint actionId, BlmSkillFamily family, float elapsed, float total)
            {
                if (kind == BlmActionEventKind.None) return BlmActionEvent.None;
                evSeq++;
                return new BlmActionEvent(evSeq, actionId, family, kind, elapsed, total);
            }

            // Cast #1: High Fire II (25794, Wide, 3.0s, seq=100) charges 0 -> 2.95s over 177 frames.
            float cast1ChargePeak = 0f;
            for (int i = 0; i < 177; i++)
            {
                frame++;
                var elapsed = (i + 1) * dt;
                tracker.Update(true, true, BlmCatalog.ActionTypeAction, 25794, 100, elapsed, 3.0f, dt,
                    out var kind, out var aid, out var fam, out var el, out var tot,
                    out var active, out var cAid, out var cFam, out var frac, out var cTot);
                Check(active && cAid == 25794 && cFam == BlmSkillFamily.Wide,
                    $"Cast #1 visible during cast (shoulder={shoulder}, i={i})");
                var ev = NextEvent(kind, aid, fam, el, tot);
                var off = eng.Update(MakeSample(frame, Vector3.Zero, baseHead, shoulder: shoulder,
                    castingActive: active, castingActionId: cAid, castingFamily: cFam,
                    castFraction: frac, castTotalSeconds: cTot, latestEvent: ev), settings, shoulder, dt);
                cast1ChargePeak = MathF.Max(cast1ChargePeak, off.Y);
            }
            var expectedChargeMin = shoulder ? 0.0018f : 0.0040f;
            Check(cast1ChargePeak > expectedChargeMin,
                $"Cast #1 builds full Wide charge (shoulder={shoulder}, peak={cast1ChargePeak:F5})");
            Check(eng.SkillReleaseCount == 0, "Cast #1 has not released before server Receive");

            // Cast #2 (25794, seq=101) starts immediately BEFORE server Receive(seq=100) arrives!
            frame++;
            tracker.Update(true, true, BlmCatalog.ActionTypeAction, 25794, 101, 0.02f, 3.0f, dt,
                out var k2, out var aid2, out var fam2, out var el2, out var tot2,
                out var active2, out var cAid2, out var cFam2, out var frac2, out var cTot2);
            Check(tracker.HasGraceCast, "Unconfirmed cast #1 moved into 1-slot grace buffer when cast #2 started");
            Check(k2 == BlmActionEventKind.CastBegin && active2 && cAid2 == 25794 && frac2 < 0.05f,
                "Cast #2 emits CastBegin and keeps CastingActive=true");
            eng.Update(MakeSample(frame, Vector3.Zero, baseHead, shoulder: shoulder,
                castingActive: active2, castingActionId: cAid2, castingFamily: cFam2,
                castFraction: frac2, castTotalSeconds: cTot2,
                latestEvent: NextEvent(k2, aid2, fam2, el2, tot2)), settings, shoulder, dt);

            // 3 frames later (~50ms RTT): delayed Receive(25794, seq=100) arrives for Cast #1!
            for (int i = 1; i <= 3; i++)
            {
                frame++;
                tracker.Update(true, true, BlmCatalog.ActionTypeAction, 25794, 101, 0.02f + i * dt, 3.0f, dt,
                    out var k, out var aid, out var fam, out var el, out var tot,
                    out var active, out var cAid, out var cFam, out var frac, out var cTot);
                eng.Update(MakeSample(frame, Vector3.Zero, baseHead, shoulder: shoulder,
                    castingActive: active, castingActionId: cAid, castingFamily: cFam,
                    castFraction: frac, castTotalSeconds: cTot,
                    latestEvent: NextEvent(k, aid, fam, el, tot)), settings, shoulder, dt);
            }

            Check(tracker.TryConfirmCast(25794, 100, out var confFam1, out var confEl1, out var confTot1),
                "Delayed Receive(25794, seq=100) matches graceCast #1");
            Check(!tracker.HasGraceCast && confFam1 == BlmSkillFamily.Wide && confTot1 == 3.0f,
                "Confirming graceCast #1 clears grace slot with Wide metadata");

            // Cast #2 MUST remain visibly active and unconfirmed!
            tracker.ReadVisibleCast(out var visAct, out var visAid, out var visFam, out var visFrac, out var visTot);
            Check(visAct && visAid == 25794 && visFam == BlmSkillFamily.Wide && visFrac < 0.10f && visTot == 3.0f,
                $"Delayed Receive(seq=100) must NOT corrupt activeCast seq=101 (shoulder={shoulder}, active={visAct}, frac={visFrac:F4})");

            // Feed Cast #1's delayed CastSuccess while Cast #2 continues charging from 0.08s -> 2.98s.
            float cast1ReleaseMinY = 0f, cast1ReleaseMinZ = 0f;
            float cast2LateChargePeak = 0f;
            for (int i = 4; i < 179; i++)
            {
                frame++;
                var elapsed = 0.02f + i * dt;
                tracker.Update(true, true, BlmCatalog.ActionTypeAction, 25794, 101, elapsed, 3.0f, dt,
                    out var k, out var aid, out var fam, out var el, out var tot,
                    out var active, out var cAid, out var cFam, out var frac, out var cTot);
                Check(active && cAid == 25794, $"Cast #2 stays CastingActive throughout entire 3.0s cast (i={i})");
                var ev = i == 4
                    ? NextEvent(BlmActionEventKind.CastSuccess, 25794, confFam1, confEl1, confTot1)
                    : NextEvent(k, aid, fam, el, tot);
                var off = eng.Update(MakeSample(frame, Vector3.Zero, baseHead, shoulder: shoulder,
                    castingActive: active, castingActionId: cAid, castingFamily: cFam,
                    castFraction: frac, castTotalSeconds: cTot, latestEvent: ev), settings, shoulder, dt);

                if (i <= 25)
                {
                    cast1ReleaseMinY = MathF.Min(cast1ReleaseMinY, off.Y);
                    cast1ReleaseMinZ = MathF.Min(cast1ReleaseMinZ, off.Z);
                }
                if (i >= 140)
                {
                    cast2LateChargePeak = MathF.Max(cast2LateChargePeak, off.Y);
                }
            }

            var expectedReleaseMinY = shoulder ? -0.008f : -0.015f;
            Check(eng.SkillReleaseCount == 1 && cast1ReleaseMinY < expectedReleaseMinY && cast1ReleaseMinZ < -0.002f,
                $"Cast #1 delayed confirmation fires full Wide release shock once (shoulder={shoulder}, count={eng.SkillReleaseCount}, minY={cast1ReleaseMinY:F5}, minZ={cast1ReleaseMinZ:F5})");
            Check(cast2LateChargePeak > expectedChargeMin,
                $"Cast #2 charge MUST NOT be locked out and reaches full Wide charge (shoulder={shoulder}, cast2Peak={cast2LateChargePeak:F5})");

            // Now Cast #2 completes and Receive(25794, seq=101) arrives!
            Check(tracker.TryConfirmCast(25794, 101, out var confFam2, out var confEl2, out var confTot2),
                "Receive(25794, seq=101) confirms activeCast #2");
            tracker.ReadVisibleCast(out var postAct, out var postAid, out _, out var postFrac, out _);
            Check(!postAct && postAid == 0 && postFrac == 0f,
                "Confirming activeCast #2 immediately clears ReadVisibleCast for same-frame refresh");

            float cast2ReleaseMinY = 0f;
            for (int i = 0; i < 30; i++)
            {
                frame++;
                tracker.Update(true, false, 0, 0, 0, 0f, 0f, dt,
                    out _, out _, out _, out _, out _,
                    out var active, out var cAid, out var cFam, out var frac, out var cTot);
                var ev = i == 0
                    ? NextEvent(BlmActionEventKind.CastSuccess, 25794, confFam2, confEl2, confTot2)
                    : BlmActionEvent.None;
                var off = eng.Update(MakeSample(frame, Vector3.Zero, baseHead, shoulder: shoulder,
                    castingActive: active, castingActionId: cAid, castingFamily: cFam,
                    castFraction: frac, castTotalSeconds: cTot, latestEvent: ev), settings, shoulder, dt);
                cast2ReleaseMinY = MathF.Min(cast2ReleaseMinY, off.Y);
            }

            Check(eng.SkillReleaseCount == 2 && cast2ReleaseMinY < expectedReleaseMinY,
                $"Cast #2 confirmation fires second full Wide release shock (shoulder={shoulder}, count={eng.SkillReleaseCount}, minY={cast2ReleaseMinY:F5})");
        }

        // 2. Chained Fire III (152) with 2 slidecast-grace frames between Cast #1 (seq=200) and Cast #2 (seq=201).
        {
            var tracker = new BlmCastTracker();
            var eng = new BlmMotionEngine();
            uint evSeq = 0;
            uint frame = 1;
            eng.Update(MakeSample(frame, Vector3.Zero, baseHead), settings, false, dt);

            for (int i = 0; i < 180; i++)
            {
                frame++;
                tracker.Update(true, true, BlmCatalog.ActionTypeAction, 152, 200, (i + 1) * dt, 3.5f, dt,
                    out var k, out var aid, out var fam, out var el, out var tot,
                    out var act, out var cAid, out var cFam, out var frac, out var cTot);
                var ev = k != BlmActionEventKind.None ? new BlmActionEvent(++evSeq, aid, fam, k, el, tot) : BlmActionEvent.None;
                eng.Update(MakeSample(frame, Vector3.Zero, baseHead, castingActive: act, castingActionId: cAid,
                    castingFamily: cFam, castFraction: frac, castTotalSeconds: cTot, latestEvent: ev), settings, false, dt);
            }
            // 2 idle/grace frames while waiting on server Receive(seq=200).
            for (int i = 0; i < 2; i++)
            {
                frame++;
                tracker.Update(true, false, 0, 0, 0, 0f, 0f, dt,
                    out _, out _, out _, out _, out _,
                    out var act, out var cAid, out var cFam, out var frac, out var cTot);
                Check(act && cAid == 152, "Cast #1 held in slidecast grace window");
                eng.Update(MakeSample(frame, Vector3.Zero, baseHead, castingActive: act, castingActionId: cAid,
                    castingFamily: cFam, castFraction: frac, castTotalSeconds: cTot), settings, false, dt);
            }
            // Cast #2 (152, seq=201) starts while Cast #1 was in grace window -> Cast #1 moves to graceCast!
            frame++;
            tracker.Update(true, true, BlmCatalog.ActionTypeAction, 152, 201, 0.02f, 3.5f, dt,
                out var k2, out var aid2, out var fam2, out var el2, out var tot2,
                out var act2, out var cAid2, out var cFam2, out var frac2, out var cTot2);
            Check(tracker.HasGraceCast && k2 == BlmActionEventKind.CastBegin && act2,
                "Cast #1 from grace window preserved in graceCast when Cast #2 starts");
            eng.Update(MakeSample(frame, Vector3.Zero, baseHead, castingActive: act2, castingActionId: cAid2,
                castingFamily: cFam2, castFraction: frac2, castTotalSeconds: cTot2,
                latestEvent: new BlmActionEvent(++evSeq, aid2, fam2, k2, el2, tot2)), settings, false, dt);

            // Delayed Receive(152, seq=200) confirms Cast #1 while Cast #2 keeps charging!
            Check(tracker.TryConfirmCast(152, 200, out var cFam1, out var cEl1, out var cTot1),
                "Delayed Receive(152, seq=200) matches graceCast #1 after grace frames");
            float cast2ChargePeak = 0f;
            for (int i = 1; i < 200; i++)
            {
                frame++;
                tracker.Update(true, true, BlmCatalog.ActionTypeAction, 152, 201, 0.02f + i * dt, 3.5f, dt,
                    out _, out _, out _, out _, out _,
                    out var act, out var cAid, out var cFam, out var frac, out var cTot);
                var ev = i == 1
                    ? new BlmActionEvent(++evSeq, 152, cFam1, BlmActionEventKind.CastSuccess, cEl1, cTot1)
                    : BlmActionEvent.None;
                var off = eng.Update(MakeSample(frame, Vector3.Zero, baseHead, castingActive: act, castingActionId: cAid,
                    castingFamily: cFam, castFraction: frac, castTotalSeconds: cTot, latestEvent: ev), settings, false, dt);
                if (i >= 150) cast2ChargePeak = MathF.Max(cast2ChargePeak, off.Y);
            }
            Check(eng.SkillReleaseCount == 1 && cast2ChargePeak > 0.0045f,
                $"Grace-window chained Fire III releases Cast #1 and preserves full Cast #2 charge (count={eng.SkillReleaseCount}, peak={cast2ChargePeak:F5})");
        }

        // 3. Sequence mismatch guard & sourceSequence==0 FIFO fallback & P2-1 zero TotalSeconds grace check.
        {
            var tracker = new BlmCastTracker();
            tracker.Update(true, true, BlmCatalog.ActionTypeAction, 3577, 101, 0.2f, 2.0f, dt,
                out _, out _, out _, out _, out _, out _, out _, out _, out _, out _);
            // Without graceCast, mismatched non-zero seq=100 MUST NOT match activeCast seq=101!
            Check(!tracker.TryConfirmCast(3577, 100, out _, out _, out _),
                "Non-zero sequence mismatch (100 vs 101) must NOT match activeCast of same ActionId");
            tracker.ReadVisibleCast(out var stillActive, out var stillAid, out _, out _, out _);
            Check(stillActive && stillAid == 3577, "ActiveCast seq=101 remains uncorrupted after mismatched seq=100");

            // sourceSequence == 0 fallback with elapsed drop -> FIFO confirms graceCast first.
            var zeroSeqTracker = new BlmCastTracker();
            zeroSeqTracker.Update(true, true, BlmCatalog.ActionTypeAction, 25794, 0, 2.8f, 3.0f, dt,
                out _, out _, out _, out _, out _, out _, out _, out _, out _, out _);
            zeroSeqTracker.Update(true, true, BlmCatalog.ActionTypeAction, 25794, 0, 0.05f, 3.0f, dt,
                out _, out _, out _, out _, out _, out _, out _, out _, out _, out _);
            Check(zeroSeqTracker.HasGraceCast, "Zero-seq chained cast detected via elapsed drop populates graceCast");
            Check(zeroSeqTracker.TryConfirmCast(25794, 0, out _, out _, out _), "Zero-seq confirmation succeeds");
            Check(!zeroSeqTracker.HasGraceCast, "Zero-seq confirmation consumes graceCast first (FIFO)");
            zeroSeqTracker.ReadVisibleCast(out var zAct, out var zAid, out _, out var zFrac, out _);
            Check(zAct && zAid == 25794 && zFrac < 0.05f, "Zero-seq cast #2 remains untouched after cast #1 confirmation");

            // P2-1: TotalSeconds <= 0.001f in grace window reports castFraction == 0f (never 1f spike).
            var zeroTotalTracker = new BlmCastTracker();
            zeroTotalTracker.Update(true, true, BlmCatalog.ActionTypeAction, 3577, 50, 0.1f, 0f, dt,
                out _, out _, out _, out _, out _, out var ztAct1, out _, out _, out var ztFrac1, out _);
            Check(ztAct1 && ztFrac1 == 0f, "Active cast with TotalSeconds=0 reports castFraction=0f");
            zeroTotalTracker.Update(true, false, 0, 0, 0, 0f, 0f, dt,
                out _, out _, out _, out _, out _, out var ztAct2, out _, out _, out var ztFrac2, out _);
            Check(ztAct2 && ztFrac2 == 0f, "Grace window with TotalSeconds<=0.001f reports castFraction=0f (no 1f spike)");
        }
    }

    private static void TestRunningWarpWithOneFrameStallDoesNotFinishEarly()
    {
        const float dt = 1f / 60f;
        var baseHead = new Vector3(0f, 1.60f, 0f);
        var settings = DefaultSettings();
        var eng = new BlmMotionEngine();
        var root = Vector3.Zero;

        // Run steadily at 6 m/s for 30 frames.
        for (uint f = 1; f <= 30; f++)
        {
            if (f > 1) root.Z += 6.0f * dt;
            eng.Update(MakeSample(f, root, baseHead), settings, false, dt);
        }

        // Frame 31: Still running at 6 m/s (+0.10m step), Aetherial Manipulation (155) Receive fires!
        root.Z += 6.0f * dt;
        var warpEv = new BlmActionEvent(901, 155, BlmSkillFamily.Warp, BlmActionEventKind.InstantCast, 0f, 0f);
        eng.Update(MakeSample(31, root, baseHead, latestEvent: warpEv), settings, false, dt);
        Check(eng.IsWarpTracking && eng.SkillReleaseCount == 0,
            "6m/s running frame at Warp Receive keeps warpActive without premature arrival");

        // Frame 32: 1-frame client stall (stepSpeed == 0) right before dash launches!
        eng.Update(MakeSample(32, root, baseHead), settings, false, dt);
        Check(eng.IsWarpTracking && eng.SkillReleaseCount == 0,
            "1-frame stall after 6m/s Warp Receive must NOT prematurely end warpActive");

        // Frames 33..45: 15m warp dash executes cleanly without teleport reset or early release.
        var dashStartZ = root.Z;
        for (uint f = 33; f <= 45; f++)
        {
            var u = (f - 32) / 13f;
            root.Z = dashStartZ + 15.0f * BlmMotionEngine.SmoothStep5(u);
            var off = eng.Update(MakeSample(f, root, baseHead), settings, false, dt);
            Check(off.Length() < 0.001f, $"Warp transit remains muted (f={f}, len={off.Length():F5})");
        }
        Check(eng.IsWarpTracking, "Warp remains tracking through the 15m dash");

        // Frames 46..70: Arrived at destination -> single crisp arrival settle!
        float arrivalMinY = 0f;
        for (uint f = 46; f <= 70; f++)
        {
            var off = eng.Update(MakeSample(f, root, baseHead), settings, false, dt);
            arrivalMinY = MathF.Min(arrivalMinY, off.Y);
        }
        Check(!eng.IsWarpTracking && eng.SkillReleaseCount == 1 && arrivalMinY < -0.006f,
            $"Running Warp with 1-frame stall completes full 15m dash and fires single arrival settle (tracking={eng.IsWarpTracking}, count={eng.SkillReleaseCount}, minY={arrivalMinY:F5})");
    }

    private static void TestStyleAndStrengthScaleSoftCapLimit()
    {
        const float dt = 1f / 60f;
        const float fov45 = 45f * MathF.PI / 180f;
        var baseHead = new Vector3(0f, 1.60f, 0f);

        static float ScreenPixels1080p(float offsetMeters, float zoomMeters) =>
            offsetMeters * 1080f / (2f * zoomMeters * MathF.Tan(fov45 * 0.5f));

        (float peakMag, float peakAbsY) MeasureSkillPeak(
            uint actionId,
            BlmSkillFamily family,
            bool shoulder,
            float zoomMeters,
            ImmersiveMotionStyle style,
            float strengthPercent)
        {
            var eng = new BlmMotionEngine();
            var st = DefaultSettings(style: style, strengthPercent: strengthPercent);
            eng.Update(MakeSample(1, Vector3.Zero, baseHead, shoulder: shoulder, actualZoom: zoomMeters, fovRad: fov45), st, shoulder, dt);

            float maxLen = 0f, maxAbsY = 0f;
            for (uint f = 2; f <= 40; f++)
            {
                var ev = f == 2
                    ? new BlmActionEvent(950 + actionId, actionId, family, BlmActionEventKind.CastSuccess, 2.0f, 2.0f)
                    : BlmActionEvent.None;
                var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead, shoulder: shoulder, actualZoom: zoomMeters, fovRad: fov45, latestEvent: ev), st, shoulder, dt);
                maxLen = MathF.Max(maxLen, off.Length());
                maxAbsY = MathF.Max(maxAbsY, MathF.Abs(off.Y));
            }
            return (maxLen, maxAbsY);
        }

        // Verify both 6m Shoulder and 12m Standard Third Person at 1080p / FOV 45 deg.
        foreach (var (shoulder, zoom, hardLimit) in new[]
        {
            (false, 12.0f, BlmMotionEngine.ThirdPersonHardLimitMeters),
            (true, 6.0f, BlmMotionEngine.ShoulderHardLimitMeters),
        })
        {
            var scale = BlmMotionEngine.ScreenScale(zoom, fov45, shoulder);
            var limitNat = BlmMotionEngine.SoftCapLimit(scale, shoulder, 1.0f);
            var limitStrong100 = BlmMotionEngine.SoftCapLimit(scale, shoulder, BlmMotionEngine.StyleGain(ImmersiveMotionStyle.Strong));
            var limitStrong150 = BlmMotionEngine.SoftCapLimit(scale, shoulder, BlmMotionEngine.StyleGain(ImmersiveMotionStyle.Strong) * 1.5f);
            Check(limitStrong100 > limitNat && limitStrong100 <= hardLimit + 1e-6f && limitStrong150 >= limitStrong100 && limitStrong150 <= hardLimit + 1e-6f,
                $"SoftCapLimit expands with Strong within hard limit (shoulder={shoulder}, nat={limitNat:F4}, strong100={limitStrong100:F4}, strong150={limitStrong150:F4}, hard={hardLimit:F4})");

            // Cast (Fire IV 3577): Gentle < Natural < Strong 100% (~1.8x Natural) < Strong 150% (<= hardLimit)
            var castGentle = MeasureSkillPeak(3577, BlmSkillFamily.Cast, shoulder, zoom, ImmersiveMotionStyle.Gentle, 100f);
            var castNat = MeasureSkillPeak(3577, BlmSkillFamily.Cast, shoulder, zoom, ImmersiveMotionStyle.Natural, 100f);
            var castStrong100 = MeasureSkillPeak(3577, BlmSkillFamily.Cast, shoulder, zoom, ImmersiveMotionStyle.Strong, 100f);
            var castStrong150 = MeasureSkillPeak(3577, BlmSkillFamily.Cast, shoulder, zoom, ImmersiveMotionStyle.Strong, 150f);

            Check(castGentle.peakMag < castNat.peakMag && castNat.peakMag < castStrong100.peakMag && castStrong100.peakMag < castStrong150.peakMag,
                $"Fire IV scales strictly Gentle < Natural < Strong 100% < Strong 150% (shoulder={shoulder}, g={castGentle.peakMag:F4}, n={castNat.peakMag:F4}, s100={castStrong100.peakMag:F4}, s150={castStrong150.peakMag:F4})");
            Check(Near(castStrong100.peakMag / castNat.peakMag, 1.80f, 0.08f),
                $"Strong 100% Fire IV is ~1.8x Natural 100% (shoulder={shoulder}, ratio={castStrong100.peakMag / castNat.peakMag:F3})");
            Check(castStrong150.peakMag > castStrong100.peakMag * 1.30f && castStrong150.peakMag <= hardLimit + 1e-6f,
                $"Strong 150% Fire IV stays stronger than Strong 100% while respecting hard limit (shoulder={shoulder}, s100={castStrong100.peakMag:F4}, s150={castStrong150.peakMag:F4}, hard={hardLimit:F4})");

            var castGentlePx = ScreenPixels1080p(castGentle.peakAbsY, zoom);
            var castNatPx = ScreenPixels1080p(castNat.peakAbsY, zoom);
            var castStrong100Px = ScreenPixels1080p(castStrong100.peakAbsY, zoom);
            var castStrong150Px = ScreenPixels1080p(castStrong150.peakAbsY, zoom);
            Check(castGentlePx >= 1.8f && castGentlePx <= 3.8f,
                $"Gentle 100% Fire IV gives extra-soft subtle feel (shoulder={shoulder}, px={castGentlePx:F2})");
            Check(castNatPx >= 3.5f && castNatPx <= 6.5f,
                $"Natural 100% Fire IV sits in clear natural range (~4.5-4.8px, shoulder={shoulder}, px={castNatPx:F2})");
            Check(castStrong100Px >= 6.8f && castStrong100Px <= 10.5f,
                $"Strong 100% Fire IV delivers strong feel (~8.1-8.6px, shoulder={shoulder}, px={castStrong100Px:F2})");
            Check(castStrong150Px >= 10.0f && castStrong150Px <= 16.0f,
                $"Strong 150% Fire IV stays punchy yet controlled (~12-13px, shoulder={shoulder}, px={castStrong150Px:F2})");

            // Heavy (Flare Star 36989): Natural -> Strong 100% (~1.8x) -> Strong 150% (<= hardLimit 200mm / 130mm)
            var heavyGentle = MeasureSkillPeak(36989, BlmSkillFamily.Heavy, shoulder, zoom, ImmersiveMotionStyle.Gentle, 100f);
            var heavyNat = MeasureSkillPeak(36989, BlmSkillFamily.Heavy, shoulder, zoom, ImmersiveMotionStyle.Natural, 100f);
            var heavyStrong100 = MeasureSkillPeak(36989, BlmSkillFamily.Heavy, shoulder, zoom, ImmersiveMotionStyle.Strong, 100f);
            var heavyStrong150 = MeasureSkillPeak(36989, BlmSkillFamily.Heavy, shoulder, zoom, ImmersiveMotionStyle.Strong, 150f);
            Check(heavyGentle.peakMag < heavyNat.peakMag && heavyNat.peakMag < heavyStrong100.peakMag && heavyStrong100.peakMag < heavyStrong150.peakMag,
                $"Flare Star scales strictly Gentle < Natural < Strong 100% < Strong 150% (shoulder={shoulder}, g={heavyGentle.peakMag:F4}, n={heavyNat.peakMag:F4}, s100={heavyStrong100.peakMag:F4}, s150={heavyStrong150.peakMag:F4})");
            Check(Near(heavyStrong100.peakMag / heavyNat.peakMag, 1.80f, 0.12f),
                $"Strong 100% Flare Star is ~1.8x Natural 100% (shoulder={shoulder}, ratio={heavyStrong100.peakMag / heavyNat.peakMag:F3})");
            Check(heavyStrong150.peakMag <= hardLimit + 1e-6f,
                $"Strong 150% Flare Star respects new hard limit (shoulder={shoulder}, s150={heavyStrong150.peakMag:F4}, hard={hardLimit:F4})");

            var heavyNatPx = ScreenPixels1080p(heavyNat.peakAbsY, zoom);
            var heavyStrong100Px = ScreenPixels1080p(heavyStrong100.peakAbsY, zoom);
            var heavyStrong150Px = ScreenPixels1080p(heavyStrong150.peakAbsY, zoom);
            Check(heavyNatPx >= 5.0f && heavyNatPx <= 8.5f,
                $"Natural 100% Flare Star sits in clear natural range (~6.5-6.8px, shoulder={shoulder}, px={heavyNatPx:F2})");
            Check(heavyStrong100Px >= 9.5f && heavyStrong100Px <= 15.0f,
                $"Strong 100% Flare Star delivers strong punch (~11.6-12.3px, shoulder={shoulder}, px={heavyStrong100Px:F2})");
            Check(heavyStrong150Px >= 13.0f && heavyStrong150Px <= 22.0f,
                $"Strong 150% Flare Star delivers controlled max punch (~16-18px, shoulder={shoulder}, px={heavyStrong150Px:F2})");
        }
    }

    private static void TestTransientInvalidHeadSampleDoesNotResetActiveSkill()
    {
        const float dt = 1f / 60f;
        var baseHead = new Vector3(0f, 1.60f, 0f);
        var settings = DefaultSettings(mode: ImmersiveAlgorithmMode.BasePlusBlm);

        // 1. Mid-release 2-frame Valid=false dropout (33ms <= 0.15s) with SkeletonId=0 and Yaw=0 (as sent by ShoulderView)
        //    must NOT zero out the active release envelope or flip orientation; recovery resets invalidHeadElapsed.
        foreach (var shoulder in new[] { false, true })
        {
            var yaw = MathF.PI * 0.5f;
            var refEng = new BlmMotionEngine();
            var dropEng = new BlmMotionEngine();

            refEng.Update(MakeSample(1, Vector3.Zero, baseHead, shoulder: shoulder, yaw: yaw, cameraYaw: yaw), settings, shoulder, dt);
            dropEng.Update(MakeSample(1, Vector3.Zero, baseHead, shoulder: shoulder, yaw: yaw, cameraYaw: yaw), settings, shoulder, dt);

            var heavyEv = new BlmActionEvent(980, 16507, BlmSkillFamily.Heavy, BlmActionEventKind.InstantCast, 0f, 0f);

            for (uint f = 2; f <= 30; f++)
            {
                var ev = f == 2 ? heavyEv : BlmActionEvent.None;
                var validSample = MakeSample(f, Vector3.Zero, baseHead, shoulder: shoulder, yaw: yaw, cameraYaw: yaw, latestEvent: ev);

                // Inject two separate 2-frame dropouts (frames 4-5 near peak, and frames 12-13 during tail)
                // to verify both transient survival and invalidHeadElapsed reset on recovery.
                var dropFrame = f is 4 or 5 or 12 or 13;
                var dropSample = dropFrame
                    ? validSample with
                    {
                        Valid = false,
                        SkeletonId = 0,
                        DrawnRoot = Vector3.Zero,
                        HeadWorld = Vector3.Zero,
                        CharacterYaw = 0f,
                        ModelYaw = 0f,
                    }
                    : validSample;

                var refOff = refEng.Update(validSample, settings, shoulder, dt);
                var dropOff = dropEng.Update(dropSample, settings, shoulder, dt);

                if (f <= 15)
                {
                    Check(dropOff != Vector3.Zero, $"Transient invalid head sample must not zero active skill (shoulder={shoulder}, f={f})");
                    Check(NearVec(dropOff, refOff, 1e-4f),
                        $"Transient invalid head sample preserves skill trajectory and yaw (shoulder={shoulder}, f={f}, ref={refOff}, drop={dropOff})");
                }
            }

            Check(dropEng.SkillReleaseCount == 1, $"Transient dropouts keep active SkillReleaseCount intact (shoulder={shoulder})");
        }

        // 2. Sustained Valid=false exceeding 0.15s safely calls Reset() and outputs Vector3.Zero.
        {
            var eng = new BlmMotionEngine();
            eng.Update(MakeSample(1, Vector3.Zero, baseHead), settings, false, dt);
            var ev = new BlmActionEvent(981, 16507, BlmSkillFamily.Heavy, BlmActionEventKind.InstantCast, 0f, 0f);
            eng.Update(MakeSample(2, Vector3.Zero, baseHead, latestEvent: ev), settings, false, dt);
            eng.Update(MakeSample(3, Vector3.Zero, baseHead), settings, false, dt);

            // 9 frames at 60fps = 0.150s -> still within tolerance!
            for (uint i = 1; i <= 9; i++)
            {
                var off = eng.Update(MakeSample(3 + i, Vector3.Zero, baseHead, valid: false, skeletonId: 0), settings, false, dt);
                Check(off != Vector3.Zero && eng.IsActive, $"Invalid head duration <= 0.15s survives without reset (step={i}, off={off})");
            }

            // 10th frame = 0.167s > 0.15s -> safely resets to exact Vector3.Zero!
            var resetOff = eng.Update(MakeSample(13, Vector3.Zero, baseHead, valid: false, skeletonId: 0), settings, false, dt);
            Check(resetOff == Vector3.Zero && !eng.IsActive && eng.SkillReleaseCount == 0,
                $"Sustained invalid head > 0.15s safely resets engine (off={resetOff}, active={eng.IsActive}, count={eng.SkillReleaseCount})");
        }
    }

    private static void TestNewAllJobFamiliesMeleeComboMeleeAoeAndHeal()
    {
        const float dt = 1f / 60f;
        var baseHead = new Vector3(0f, 1.60f, 0f);
        var settings = DefaultSettings(mode: ImmersiveAlgorithmMode.BasePlusBlm, jobStyleModifier: true);

        // 1. MeleeCombo (12mm, 44/8/135ms, xFactor 0.28 3P / 0.18 Shoulder, ySign=-1) + rapid 1-2-3 combo stability.
        foreach (var shoulder in new[] { false, true })
        {
            var eng = new BlmMotionEngine();
            eng.Update(MakeSample(1, Vector3.Zero, baseHead, shoulder: shoulder, isBlackMagePve: true, isBlackMage: false), settings, shoulder, dt);

            float maxX = 0f, minY = 0f, minZ = 0f;
            Vector3 at220ms = Vector3.One;
            for (uint f = 2; f <= 20; f++)
            {
                var ev = f == 2
                    ? new BlmActionEvent(1100, 9, BlmSkillFamily.MeleeCombo, BlmActionEventKind.InstantCast, 0f, 0f)
                    : BlmActionEvent.None;
                var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead, shoulder: shoulder, isBlackMagePve: true, isBlackMage: false, latestEvent: ev), settings, shoulder, dt);
                maxX = MathF.Max(maxX, off.X);
                minY = MathF.Min(minY, off.Y);
                minZ = MathF.Min(minZ, off.Z);
                if (f == 15) // ~217ms (total duration is 44+8+135=187ms 3P, shorter in shoulder)
                    at220ms = off;
            }
            var expectedRatioX = shoulder ? 0.18f : 0.28f;
            Check(minY < -(shoulder ? 0.0055f : 0.010f), $"MeleeCombo dips cleanly downward (shoulder={shoulder}, minY={minY:F5})");
            Check(Near(maxX / MathF.Abs(minY), expectedRatioX, 0.03f),
                $"MeleeCombo lateral X/Y ratio matches spec (shoulder={shoulder}, ratio={maxX / MathF.Abs(minY):F3}, exp={expectedRatioX:F3})");
            Check(minZ < -(shoulder ? 0.0008f : 0.0020f), $"MeleeCombo has mild recoil (shoulder={shoulder}, minZ={minZ:F5})");
            Check(at220ms == Vector3.Zero, $"MeleeCombo finishes cleanly by 220ms (shoulder={shoulder}, at220ms={at220ms})");
        }

        // 2. MeleeAoe (15mm, 58/14/175ms, xFactor 0.34 3P / 0.22 Shoulder, ySign=-1) single trigger regardless of target count.
        foreach (var shoulder in new[] { false, true })
        {
            var eng = new BlmMotionEngine();
            eng.Update(MakeSample(1, Vector3.Zero, baseHead, shoulder: shoulder, isBlackMagePve: true, isBlackMage: false), settings, shoulder, dt);
            var aoeEv = new BlmActionEvent(1110, 41, BlmSkillFamily.MeleeAoe, BlmActionEventKind.InstantCast, 0f, 0f);
            float maxX = 0f, minY = 0f;
            for (uint f = 2; f <= 30; f++)
            {
                var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead, shoulder: shoulder, isBlackMagePve: true, isBlackMage: false,
                    latestEvent: f <= 8 ? aoeEv : BlmActionEvent.None), settings, shoulder, dt);
                maxX = MathF.Max(maxX, off.X);
                minY = MathF.Min(minY, off.Y);
            }
            var expectedRatioX = shoulder ? 0.22f : 0.34f;
            Check(eng.SkillReleaseCount == 1, $"MeleeAoe fires strictly once (shoulder={shoulder})");
            Check(minY < -(shoulder ? 0.0070f : 0.0130f), $"MeleeAoe has stronger sweep than MeleeCombo (shoulder={shoulder}, minY={minY:F5})");
            Check(Near(maxX / MathF.Abs(minY), expectedRatioX, 0.03f),
                $"MeleeAoe lateral X/Y ratio matches spec (shoulder={shoulder}, ratio={maxX / MathF.Abs(minY):F3}, exp={expectedRatioX:F3})");
        }

        // 3. Heal (8.5mm, 96/20/210ms, charge 2.6mm, xFactor=0, ySign=+1 positive upward lift!).
        // 3A. Castable Heal (Cure II 135): gentle positive cast charge -> gentle positive upward lift on CastSuccess!
        foreach (var shoulder in new[] { false, true })
        {
            var eng = new BlmMotionEngine();
            eng.Update(MakeSample(1, Vector3.Zero, baseHead, shoulder: shoulder, isBlackMagePve: true, isBlackMage: false), settings, shoulder, dt);

            float maxChargeY = 0f, maxLiftY = 0f, minY = 0f, maxAbsX = 0f;
            for (uint f = 2; f <= 61; f++)
            {
                var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead, shoulder: shoulder, isBlackMagePve: true, isBlackMage: false,
                    castingActive: true, castingActionId: 135, castingFamily: BlmSkillFamily.Heal,
                    castFraction: (f - 2) / 59f, castTotalSeconds: 2.0f), settings, shoulder, dt);
                maxChargeY = MathF.Max(maxChargeY, off.Y);
                minY = MathF.Min(minY, off.Y);
            }
            for (uint f = 62; f <= 100; f++)
            {
                var ev = f == 62
                    ? new BlmActionEvent(1120, 135, BlmSkillFamily.Heal, BlmActionEventKind.CastSuccess, 2.0f, 2.0f)
                    : BlmActionEvent.None;
                var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead, shoulder: shoulder, isBlackMagePve: true, isBlackMage: false,
                    latestEvent: ev), settings, shoulder, dt);
                maxLiftY = MathF.Max(maxLiftY, off.Y);
                minY = MathF.Min(minY, off.Y);
                maxAbsX = MathF.Max(maxAbsX, MathF.Abs(off.X));
            }
            Check(maxChargeY > (shoulder ? 0.0010f : 0.0022f), $"Castable Heal builds gentle positive charge (shoulder={shoulder}, maxChargeY={maxChargeY:F5})");
            Check(maxLiftY > (shoulder ? 0.0040f : 0.0075f), $"Castable Heal lifts positively upward on release (shoulder={shoulder}, maxLiftY={maxLiftY:F5})");
            Check(minY >= -1e-6f, $"Heal NEVER dips negative like damage skills (shoulder={shoulder}, minY={minY:F6})");
            Check(maxAbsX < 1e-6f, $"Heal has zero lateral X deflection (shoulder={shoulder}, maxAbsX={maxAbsX:F6})");
        }

        // 3B. Instant Heal (Benediction 140): skips charge and lifts positively directly.
        {
            var eng = new BlmMotionEngine();
            eng.Update(MakeSample(1, Vector3.Zero, baseHead, isBlackMagePve: true, isBlackMage: false), settings, false, dt);
            float maxY = 0f, minY = 0f, maxAbsX = 0f;
            for (uint f = 2; f <= 35; f++)
            {
                var ev = f == 2
                    ? new BlmActionEvent(1121, 140, BlmSkillFamily.Heal, BlmActionEventKind.InstantCast, 0f, 0f)
                    : BlmActionEvent.None;
                var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead, isBlackMagePve: true, isBlackMage: false, latestEvent: ev), settings, false, dt);
                maxY = MathF.Max(maxY, off.Y);
                minY = MathF.Min(minY, off.Y);
                maxAbsX = MathF.Max(maxAbsX, MathF.Abs(off.X));
            }
            Check(maxY > 0.0075f && maxY < 0.0105f && minY >= -1e-6f && maxAbsX < 1e-6f,
                $"Instant Heal delivers clean positive ~8.9mm lift with zero negative dip or X sway (maxY={maxY:F5}, minY={minY:F6})");
        }

        // 3C. Non-BLM Warp (e.g., DRK Shadowstride 36926 / WAR Primal Rend 25753 / PCT Smudge 34684): silent transit + distance-scaled arrival!
        {
            var eng = new BlmMotionEngine();
            eng.Update(MakeSample(1, Vector3.Zero, baseHead, isBlackMagePve: true, isBlackMage: false), settings, false, dt);
            float transitMax = 0f, arrivalMinY = 0f;
            for (uint f = 2; f <= 70; f++)
            {
                float z = f < 10 ? 0f : f <= 28 ? 10f * BlmMotionEngine.SmoothStep5((f - 10) / 18f) : 10f;
                var ev = f == 10
                    ? new BlmActionEvent(1130, 36926, BlmSkillFamily.Warp, BlmActionEventKind.InstantCast, 0f, 0f)
                    : BlmActionEvent.None;
                var off = eng.Update(MakeSample(f, new Vector3(0f, 0f, z), baseHead, isBlackMagePve: true, isBlackMage: false, latestEvent: ev), settings, false, dt);
                if (f >= 10 && f <= 26) transitMax = MathF.Max(transitMax, off.Length());
                if (f >= 28) arrivalMinY = MathF.Min(arrivalMinY, off.Y);
            }
            Check(transitMax < 0.001f && eng.SkillReleaseCount == 1 && arrivalMinY < -0.0065f,
                $"All-job Warp stays silent in transit and triggers single arrival settle (transitMax={transitMax:F5}, count={eng.SkillReleaseCount}, minY={arrivalMinY:F5})");
        }
    }

    private static void TestAllJobCastTrackerAndNeutralCurveVsBlmModifier()
    {
        const float dt = 1f / 60f;
        var baseHead = new Vector3(0f, 1.60f, 0f);
        var settings = DefaultSettings(mode: ImmersiveAlgorithmMode.BasePlusBlm, jobStyleModifier: true);

        // 1. Non-BLM combat job uses neutral 1.0x curve multiplier (NOT BLM 1.09x JobGain / 1.10x Charge / 1.08x Tail),
        //    while BLM with identical settings automatically enables BLM job style shaping.
        float MeasureHeavyChargeAndPeak(bool isBlackMage, out float chargePeak)
        {
            var eng = new BlmMotionEngine();
            eng.Update(MakeSample(1, Vector3.Zero, baseHead, isBlackMagePve: true, isBlackMage: isBlackMage), settings, false, dt);
            chargePeak = 0f;
            for (uint f = 2; f <= 61; f++)
            {
                var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead, isBlackMagePve: true, isBlackMage: isBlackMage,
                    castingActive: true, castingActionId: 7487, castingFamily: BlmSkillFamily.Heavy,
                    castFraction: (f - 2) / 59f, castTotalSeconds: 1.8f), settings, false, dt);
                chargePeak = MathF.Max(chargePeak, off.Y);
            }
            float minY = 0f;
            for (uint f = 62; f <= 95; f++)
            {
                var ev = f == 62
                    ? new BlmActionEvent(1200, 7487, BlmSkillFamily.Heavy, BlmActionEventKind.CastSuccess, 1.8f, 1.8f)
                    : BlmActionEvent.None;
                var off = eng.Update(MakeSample(f, Vector3.Zero, baseHead, isBlackMagePve: true, isBlackMage: isBlackMage, latestEvent: ev), settings, false, dt);
                minY = MathF.Min(minY, off.Y);
            }
            return MathF.Abs(minY);
        }

        var blmPeak = MeasureHeavyChargeAndPeak(isBlackMage: true, out var blmCharge);
        var samPeak = MeasureHeavyChargeAndPeak(isBlackMage: false, out var samCharge);
        Check(blmCharge > samCharge * 1.08f && blmPeak > samPeak * 1.03f,
            $"BLM automatically applies JobStyleModifier while non-BLM uses neutral 1.0x curve (blmCharge={blmCharge:F5}, samCharge={samCharge:F5}, blmPeak={blmPeak:F5}, samPeak={samPeak:F5})");

        // 2. BlmCastTracker with custom all-job resolver callback supports SAM Midare (7487), WHM Cure II (135), and PCT Pom Motif (34664)
        //    including cast start, confirmation, slidecast grace, and cancel zero-shock!
        BlmSkillFamily AllJobResolver(uint id) => id switch
        {
            7487 => BlmSkillFamily.Heavy,
            135 => BlmSkillFamily.Heal,
            34664 => BlmSkillFamily.Heal,
            _ => BlmCatalog.GetSkillFamily(id),
        };

        // 2A. SAM Midare (7487) cast -> confirmed release.
        {
            var tracker = new BlmCastTracker();
            tracker.Update(true, true, BlmCatalog.ActionTypeAction, 7487, 301, 0.1f, 1.8f, dt,
                out var k1, out var aid1, out var fam1, out _, out _,
                out var act1, out var cAid1, out var cFam1, out _, out _, AllJobResolver);
            Check(k1 == BlmActionEventKind.CastBegin && aid1 == 7487 && fam1 == BlmSkillFamily.Heavy && act1 && cAid1 == 7487 && cFam1 == BlmSkillFamily.Heavy,
                "BlmCastTracker tracks non-BLM cast (SAM Midare Setsugekka) via resolver callback");
            Check(tracker.TryConfirmCast(7487, 301, out var confFam, out _, out var confTot) && confFam == BlmSkillFamily.Heavy && Near(confTot, 1.8f),
                "BlmCastTracker confirms SAM Midare Setsugekka cast cleanly");
        }

        // 2B. PCT Pom Motif (34664) mid-cast cancel emits CastCancel and produces ZERO negative shock in BlmMotionEngine!
        {
            var tracker = new BlmCastTracker();
            var eng = new BlmMotionEngine();
            uint evSeq = 0;
            uint frame = 1;
            eng.Update(MakeSample(frame, Vector3.Zero, baseHead, isBlackMagePve: true, isBlackMage: false), settings, false, dt);

            float maxCharge = 0f;
            for (int i = 0; i < 60; i++)
            {
                frame++;
                tracker.Update(true, true, BlmCatalog.ActionTypeAction, 34664, 401, (i + 1) * dt, 3.0f, dt,
                    out var k, out var aid, out var fam, out var el, out var tot,
                    out var act, out var cAid, out var cFam, out var frac, out var cTot, AllJobResolver);
                var ev = k != BlmActionEventKind.None ? new BlmActionEvent(++evSeq, aid, fam, k, el, tot) : BlmActionEvent.None;
                var off = eng.Update(MakeSample(frame, Vector3.Zero, baseHead, isBlackMagePve: true, isBlackMage: false,
                    castingActive: act, castingActionId: cAid, castingFamily: cFam, castFraction: frac, castTotalSeconds: cTot, latestEvent: ev), settings, false, dt);
                maxCharge = MathF.Max(maxCharge, off.Y);
            }
            Check(maxCharge > 0.0005f, $"PCT Pom Motif builds smooth cast charge (maxCharge={maxCharge:F5})");

            Check(tracker.OnCastCancelled(BlmCatalog.ActionTypeAction, 34664, 1.0f, 3.0f,
                out var cancelAid, out var cancelFam, out var cancelEl, out var cancelTot, AllJobResolver),
                "BlmCastTracker.OnCastCancelled resolves non-BLM PCT Motif cast");
            Check(cancelAid == 34664 && cancelFam == BlmSkillFamily.Heal, "Cancelled PCT Motif carries Heal family");

            Vector3 endOff = Vector3.One;
            for (int i = 0; i < 25; i++)
            {
                frame++;
                tracker.Update(true, false, 0, 0, 0, 0f, 0f, dt,
                    out _, out _, out _, out _, out _,
                    out var act, out var cAid, out var cFam, out var frac, out var cTot, AllJobResolver);
                var ev = i == 0 ? new BlmActionEvent(++evSeq, cancelAid, cancelFam, BlmActionEventKind.CastCancel, cancelEl, cancelTot) : BlmActionEvent.None;
                endOff = eng.Update(MakeSample(frame, Vector3.Zero, baseHead, isBlackMagePve: true, isBlackMage: false,
                    castingActive: act, castingActionId: cAid, castingFamily: cFam, castFraction: frac, castTotalSeconds: cTot, latestEvent: ev), settings, false, dt);
                Check(endOff.Y >= -1e-6f, $"Cancelled PCT Motif never dips negative (i={i}, Y={endOff.Y:F6})");
            }
            Check(eng.SkillReleaseCount == 0 && endOff == Vector3.Zero,
                "Cancelled PCT Motif triggers zero skill releases and returns smoothly to exact zero");
        }
    }

    private static void TestRunStopSettlesToZeroBaselineOffset()
    {
        const float dt = 1f / 60f;
        var baseHead = new Vector3(0f, 1.60f, 0f);
        var runLean = new Vector3(0f, -0.060f, 0.120f); // -60mm Y drop, +120mm Z forward lean
        var settings = DefaultSettings(mode: ImmersiveAlgorithmMode.BaseOnly);

        foreach (var shoulder in new[] { false, true })
        {
            // A. Standing (0..0.5s) -> Run 2.0s (0.5..2.5s) -> Stop & stand straight (2.5..4.0s).
            {
                var eng = new BlmMotionEngine();
                var root = Vector3.Zero;
                var prev = Vector3.Zero;
                float maxFrameStep = 0f;
                uint maxStepFrame = 0;
                float runPeakLen = 0f;
                float postStopEndLen = float.MaxValue;

                const uint totalFrames = 240; // 4.0s
                for (uint f = 1; f <= totalFrames; f++)
                {
                    var t = (f - 1) * dt;
                    float speed;
                    float leanBlend;
                    float bobScale;

                    if (t < 0.50f)
                    {
                        speed = 0f;
                        leanBlend = 0f;
                        bobScale = 0f;
                    }
                    else if (t < 2.50f)
                    {
                        speed = 6.0f * BlmMotionEngine.SmoothStep5(Math.Clamp((t - 0.50f) / 0.18f, 0f, 1f));
                        leanBlend = BlmMotionEngine.SmoothStep5(Math.Clamp((t - 0.50f) / 0.18f, 0f, 1f));
                        bobScale = leanBlend;
                    }
                    else
                    {
                        var stopU = Math.Clamp((t - 2.50f) / 0.18f, 0f, 1f);
                        speed = 6.0f * (1f - BlmMotionEngine.SmoothStep5(stopU));
                        leanBlend = 1f - BlmMotionEngine.SmoothStep5(stopU);
                        bobScale = leanBlend;
                    }

                    if (f > 1)
                        root.Z += speed * dt;

                    var gaitOsc = new Vector3(
                        0.008f * MathF.Sin(2f * MathF.PI * 1.4f * t),
                        0.018f * MathF.Sin(2f * MathF.PI * 2.8f * t),
                        0.006f * MathF.Cos(2f * MathF.PI * 2.8f * t)) * bobScale;
                    var localHead = baseHead + runLean * leanBlend + gaitOsc;

                    var off = eng.Update(MakeSample(f, root, localHead, shoulder: shoulder), settings, shoulder, dt);
                    if (f > 1)
                    {
                        var step = Vector3.Distance(off, prev);
                        if (step > maxFrameStep)
                        {
                            maxFrameStep = step;
                            maxStepFrame = f;
                        }
                    }
                    if (t >= 0.80f && t < 2.40f)
                        runPeakLen = MathF.Max(runPeakLen, off.Length());
                    if (f == totalFrames)
                        postStopEndLen = off.Length();
                    prev = off;
                }

                Check(runPeakLen > (shoulder ? 0.0025f : 0.0045f),
                    $"Running preserves clear gait feedback (shoulder={shoulder}, runPeak={runPeakLen:F5})");
                Check(postStopEndLen < 0.0010f,
                    $"Stopped posture settles within 1.5s to <1.0mm residual (shoulder={shoulder}, endLen={postStopEndLen:F6})");
                Check(maxFrameStep < 0.0050f,
                    $"Stand->run->stop trajectory stays smooth (<5.0mm single-frame jump, shoulder={shoulder}, maxStep={maxFrameStep:F5}, frame={maxStepFrame})");
            }

            // B. Worst case: engine initialized mid-run (neutralBaseline starts at forward-leaning run pose),
            //    then runs 2.0s and stops straight -> post-move settle window converges residual to <1.0mm within 1.5s.
            {
                var eng = new BlmMotionEngine();
                var root = Vector3.Zero;
                Vector3 endOff = Vector3.One;
                const uint totalFrames = 211; // 2.0s run + 1.5s stop
                for (uint f = 1; f <= totalFrames; f++)
                {
                    var t = (f - 1) * dt;
                    var running = t < 2.0f;
                    if (f > 1 && running)
                        root.Z += 6.0f * dt;
                    var leanBlend = running ? 1f : 1f - BlmMotionEngine.SmoothStep5(Math.Clamp((t - 2.0f) / 0.15f, 0f, 1f));
                    var bob = running ? 0.018f * MathF.Sin(2f * MathF.PI * 2.8f * t) : 0f;
                    var localHead = baseHead + runLean * leanBlend + new Vector3(0f, bob, 0f);
                    endOff = eng.Update(MakeSample(f, root, localHead, shoulder: shoulder), settings, shoulder, dt);
                }

                Check(endOff.Length() < 0.0010f,
                    $"Mid-run initialized engine still converges to <1.0mm within 1.5s after stopping (shoulder={shoulder}, endLen={endOff.Length():F6})");
            }

            // C. Stationary idle / weapon-drawn stance shift (non-deep crouch, -25mm Y / +45mm Z):
            //    must NOT lock permanently above 15mm, and smoothly settles back toward zero.
            {
                var eng = new BlmMotionEngine();
                eng.Update(MakeSample(1, Vector3.Zero, baseHead, shoulder: shoulder), settings, shoulder, dt);
                var shiftedStance = baseHead + new Vector3(0.015f, -0.025f, 0.045f);
                Vector3 settled = Vector3.One;
                for (uint f = 2; f <= 360; f++) // 6.0s at tau=1.4s (>4*tau)
                {
                    var u = BlmMotionEngine.SmoothStep5(Math.Clamp(((f - 1) * dt) / 0.25f, 0f, 1f));
                    var head = Vector3.Lerp(baseHead, shiftedStance, u);
                    settled = eng.Update(MakeSample(f, Vector3.Zero, head, shoulder: shoulder, isWeaponDrawn: true), settings, shoulder, dt);
                }
                Check(settled.Length() < 0.0010f,
                    $"Stationary stance change settles to <1.0mm without permanent baseline lock (shoulder={shoulder}, settled={settled.Length():F6})");
            }
        }
    }

    private static void TestBareMouseClickDoesNotTriggerTurnJump()
    {
        const float dt = 1f / 60f;
        var baseHead = new Vector3(0f, 1.60f, 0f);
        var settings = DefaultSettings(mode: ImmersiveAlgorithmMode.BasePlusBlm, attenuateOnTurn: true);

        foreach (var shoulder in new[] { false, true })
        {
            var zoom = shoulder ? BlmMotionEngine.ShoulderReferenceDepthMeters : BlmMotionEngine.ThirdPersonReferenceDepthMeters;
            var routerBase = new ImmersiveMotionRouter();
            var routerClick = new ImmersiveMotionRouter();
            var root = Vector3.Zero;
            uint frame = 0;
            const float fixedCamYaw = 0.45f;
            const float fixedCamPitch = 0.18f;

            void StepAndVerify(Vector3 localHead, bool clickActive, bool castingActive, uint castAid,
                BlmSkillFamily castFam, float castFrac, float castTot, BlmActionEvent ev, string phaseLabel)
            {
                frame++;
                var offBase = routerBase.UpdateBlm(
                    frame, 1, 10, root, root, root + localHead,
                    0f, 0f, fixedCamYaw, fixedCamPitch, zoom, RefFovRad, 0f, 0f,
                    mouseTurnDragging: false, valid: true, inCombat: false,
                    isJumping: false, isMountedOrFlying: false, isSwimming: false, isWeaponDrawn: castingActive,
                    isCombatJobPve: true, isBlackMage: true, suspended: false, enabled: true,
                    castingActive: castingActive, castingActionId: castAid, castingFamily: castFam,
                    castFraction: castFrac, castTotalSeconds: castTot, latestEvent: ev,
                    settings: settings, shoulder: shoulder, deltaTime: dt);

                var offClick = routerClick.UpdateBlm(
                    frame, 1, 10, root, root, root + localHead,
                    0f, 0f, fixedCamYaw, fixedCamPitch, zoom, RefFovRad, 0f, 0f,
                    mouseTurnDragging: clickActive, valid: true, inCombat: false,
                    isJumping: false, isMountedOrFlying: false, isSwimming: false, isWeaponDrawn: castingActive,
                    isCombatJobPve: true, isBlackMage: true, suspended: false, enabled: true,
                    castingActive: castingActive, castingActionId: castAid, castingFamily: castFam,
                    castFraction: castFrac, castTotalSeconds: castTot, latestEvent: ev,
                    settings: settings, shoulder: shoulder, deltaTime: dt);

                Check(!routerClick.ActivelyTurningCamera,
                    $"Bare mouse click must keep ActivelyTurningCamera==false ({phaseLabel}, shoulder={shoulder}, f={frame})");
                Check(Near(routerClick.CurrentTurnWeight, 1f, 1e-6f),
                    $"Bare mouse click must keep turnWeight==1.0 ({phaseLabel}, shoulder={shoulder}, f={frame}, w={routerClick.CurrentTurnWeight:F5})");
                Check(NearVec(offClick, offBase, 1e-6f),
                    $"Bare mouse click produces zero offset jump vs baseline ({phaseLabel}, shoulder={shoulder}, f={frame}, click={offClick}, base={offBase})");
            }

            // State 1: Standing with subtle breathing + slight posture offset and repeated bare clicks.
            for (int i = 0; i < 90; i++)
            {
                var t = i * dt;
                var head = baseHead + new Vector3(0f, 0.012f * MathF.Sin(2f * MathF.PI * t / 4.4f) - 0.025f * (i > 10 ? 1f : 0f), 0f);
                var click = i is 20 or 21 or 40 or 41 or 42 or 43 or (>= 60 and <= 72);
                StepAndVerify(head, click, false, 0, BlmSkillFamily.None, 0f, 0f, BlmActionEvent.None, "standing");
            }

            // State 2: Running at 6 m/s with active gait bob and repeated bare clicks.
            for (int i = 0; i < 90; i++)
            {
                var t = i * dt;
                root.Z += 6.0f * dt;
                var head = baseHead + new Vector3(0.010f * MathF.Sin(2f * MathF.PI * 1.5f * t),
                    -0.050f + 0.025f * MathF.Sin(2f * MathF.PI * 3.0f * t), 0.100f);
                var click = i is 15 or 16 or (>= 35 and <= 42) or 65 or 66;
                StepAndVerify(head, click, false, 0, BlmSkillFamily.None, 0f, 0f, BlmActionEvent.None, "running");
            }

            // State 3: Casting Fire IV (charge + release) with repeated bare clicks mid-cast and mid-release.
            for (int i = 0; i < 90; i++)
            {
                var casting = i < 55;
                var frac = casting ? i / 54f : 0f;
                var ev = i == 0
                    ? new BlmActionEvent(1400, 3577, BlmSkillFamily.Cast, BlmActionEventKind.CastBegin, 0f, 2.0f)
                    : i == 55
                        ? new BlmActionEvent(1401, 3577, BlmSkillFamily.Cast, BlmActionEventKind.CastSuccess, 2.0f, 2.0f)
                        : BlmActionEvent.None;
                var click = i is 10 or 11 or (>= 30 and <= 36) or 56 or 57 or 58 or 64;
                StepAndVerify(baseHead, click, casting, casting ? 3577u : 0u,
                    casting ? BlmSkillFamily.Cast : BlmSkillFamily.None, frac, casting ? 2.0f : 0f, ev, "casting");
            }
        }
    }

    private static void TestActiveCameraTurnAttenuatesSmoothlyWithoutSnap()
    {
        const float dt = 1f / 60f;
        var baseHead = new Vector3(0f, 1.60f, 0f);
        var settings = DefaultSettings(mode: ImmersiveAlgorithmMode.BaseOnly, attenuateOnTurn: true);

        var routerRef = new ImmersiveMotionRouter();
        var routerTurn = new ImmersiveMotionRouter();
        var root = Vector3.Zero;
        float camYaw = 0f;

        // Warm up steady running gait for 60 frames so offset is actively oscillating.
        Vector3 prevRefOff = Vector3.Zero;
        Vector3 prevTurnOff = Vector3.Zero;
        for (uint f = 1; f <= 60; f++)
        {
            var t = (f - 1) * dt;
            if (f > 1) root.Z += 6.0f * dt;
            var head = baseHead + new Vector3(0f, 0.025f * MathF.Sin(2f * MathF.PI * 2.0f * t + 0.6f), 0f);
            prevRefOff = routerRef.UpdateBlm(f, 1, 10, root, root, root + head, 0f, 0f, 0f, 0f,
                BlmMotionEngine.ThirdPersonReferenceDepthMeters, RefFovRad, 0f, 0f,
                false, true, false, false, false, false, false, true, true, false, true,
                false, 0, BlmSkillFamily.None, 0f, 0f, BlmActionEvent.None, settings, false, dt);
            prevTurnOff = routerTurn.UpdateBlm(f, 1, 10, root, root, root + head, 0f, 0f, 0f, 0f,
                BlmMotionEngine.ThirdPersonReferenceDepthMeters, RefFovRad, 0f, 0f,
                false, true, false, false, false, false, false, true, true, false, true,
                false, 0, BlmSkillFamily.None, 0f, 0f, BlmActionEvent.None, settings, false, dt);
        }

        // Actively rotate camera continuously for 45 frames (750ms), including a 1-frame mouse polling gap on frame 75.
        float prevWeight = routerTurn.CurrentTurnWeight;
        float maxSingleFrameWeightDrop = 0f;
        float weightAt33ms = 0f;
        float weightAt500ms = 0f;
        float maxTurnOnsetDeltaDiff = 0f;

        for (uint f = 61; f <= 105; f++)
        {
            var t = (f - 1) * dt;
            root.Z += 6.0f * dt;
            var head = baseHead + new Vector3(0f, 0.025f * MathF.Sin(2f * MathF.PI * 2.0f * t + 0.6f), 0f);
            // Frame 75 simulates a 1-frame mouse report gap while drag stays held (< 0.08s hold window).
            if (f != 75)
                camYaw = FirstPersonMath.Wrap(camYaw + 2.4f * dt);

            var r = routerRef.UpdateBlm(f, 1, 10, root, root, root + head, 0f, 0f, 0f, 0f,
                BlmMotionEngine.ThirdPersonReferenceDepthMeters, RefFovRad, 0f, 0f,
                false, true, false, false, false, false, false, true, true, false, true,
                false, 0, BlmSkillFamily.None, 0f, 0f, BlmActionEvent.None, settings, false, dt);
            var c = routerTurn.UpdateBlm(f, 1, 10, root, root, root + head, 0f, 0f, camYaw, 0f,
                BlmMotionEngine.ThirdPersonReferenceDepthMeters, RefFovRad, 0f, 0f,
                mouseTurnDragging: true, valid: true, inCombat: false,
                false, false, false, false, true, true, false, true,
                false, 0, BlmSkillFamily.None, 0f, 0f, BlmActionEvent.None, settings, false, dt);

            Check(routerTurn.ActivelyTurningCamera, $"Active camera pan (including 1-frame drag gap) keeps ActivelyTurningCamera==true (f={f})");

            var w = routerTurn.CurrentTurnWeight;
            maxSingleFrameWeightDrop = MathF.Max(maxSingleFrameWeightDrop, prevWeight - w);
            if (f == 62) weightAt33ms = w;
            if (f == 90) weightAt500ms = w;
            if (f <= 66)
                maxTurnOnsetDeltaDiff = MathF.Max(maxTurnOnsetDeltaDiff,
                    MathF.Abs(Vector3.Distance(c, prevTurnOff) - Vector3.Distance(r, prevRefOff)));

            prevWeight = w;
            prevRefOff = r;
            prevTurnOff = c;
        }

        // Smooth 110ms attenuation: at 33ms weight is still ~0.86 (NOT plunged to ~0.56 like legacy 33ms tau!).
        Check(weightAt33ms > 0.80f && weightAt33ms < 0.94f,
            $"Turn attenuation at 33ms is smooth without 33ms cliff (w33={weightAt33ms:F4})");
        Check(maxSingleFrameWeightDrop < 0.085f,
            $"Single-frame turnWeight step is gentle (maxDrop={maxSingleFrameWeightDrop:F4})");
        Check(Near(weightAt500ms, BlmMotionEngine.ActiveTurnMultiplier, 0.015f),
            $"Sustained real turn settles smoothly to {BlmMotionEngine.ActiveTurnMultiplier:F2} (w500={weightAt500ms:F4})");
        Check(maxTurnOnsetDeltaDiff < 0.0020f,
            $"Turn onset does not induce a jarring single-frame offset snap (diff={maxTurnOnsetDeltaDiff:F5})");

        // Release drag & stop rotating -> exits turning immediately and recovers smoothly with 180ms tau.
        float recoverAt100ms = 0f;
        float recoverAt900ms = 0f;
        for (uint f = 106; f <= 165; f++)
        {
            var t = (f - 1) * dt;
            root.Z += 6.0f * dt;
            var head = baseHead + new Vector3(0f, 0.025f * MathF.Sin(2f * MathF.PI * 2.0f * t + 0.6f), 0f);
            routerTurn.UpdateBlm(f, 1, 10, root, root, root + head, 0f, 0f, camYaw, 0f,
                BlmMotionEngine.ThirdPersonReferenceDepthMeters, RefFovRad, 0f, 0f,
                mouseTurnDragging: false, valid: true, inCombat: false,
                false, false, false, false, true, true, false, true,
                false, 0, BlmSkillFamily.None, 0f, 0f, BlmActionEvent.None, settings, false, dt);

            Check(!routerTurn.ActivelyTurningCamera, $"Stopping rotation and releasing mouse clears turning immediately (f={f})");
            if (f == 111) recoverAt100ms = routerTurn.CurrentTurnWeight;
            if (f == 165) recoverAt900ms = routerTurn.CurrentTurnWeight;
        }

        Check(recoverAt100ms > 0.58f && recoverAt100ms < 0.78f,
            $"Turn recovery at 100ms eases smoothly with 180ms tau (w100={recoverAt100ms:F4})");
        Check(recoverAt900ms > 0.98f,
            $"Turn weight recovers fully after turning ends (w900={recoverAt900ms:F4})");
    }

    private static void TestInstant180YawSnapDoesNotFlipWorldOffset()
    {
        const float dt = 1f / 60f;
        var baseHead = new Vector3(0f, 1.60f, 0f);
        var settings = DefaultSettings(mode: ImmersiveAlgorithmMode.BasePlusBlm);

        foreach (var shoulder in new[] { false, true })
        {
            // A. Active horizontal offset (Heavy skill recoil) + 1-frame 180-degree character yaw snap (0 -> PI).
            {
                var eng = new BlmMotionEngine();
                eng.Update(MakeSample(1, Vector3.Zero, baseHead, shoulder: shoulder, yaw: 0f), settings, shoulder, dt);

                var heavyEv = new BlmActionEvent(1500, 16507, BlmSkillFamily.Heavy, BlmActionEventKind.InstantCast, 0f, 0f);
                Vector3 preSnap = Vector3.Zero;
                for (uint f = 2; f <= 6; f++)
                {
                    preSnap = eng.Update(MakeSample(f, Vector3.Zero, baseHead, shoulder: shoulder, yaw: 0f,
                        latestEvent: f == 2 ? heavyEv : BlmActionEvent.None), settings, shoulder, dt);
                }

                var preHoriz = new Vector2(preSnap.X, preSnap.Z);
                Check(preHoriz.Length() > (shoulder ? 0.006f : 0.015f),
                    $"Precondition: strong non-zero horizontal offset exists before 180-deg snap (shoulder={shoulder}, preHoriz={preHoriz})");

                // Frame 7: character snaps 180 degrees in a single frame (e.g., right-click / target face).
                var onSnap = eng.Update(MakeSample(7, Vector3.Zero, baseHead, shoulder: shoulder, yaw: MathF.PI), settings, shoulder, dt);
                var snapHoriz = new Vector2(onSnap.X, onSnap.Z);
                var horizDot = Vector2.Dot(preHoriz, snapHoriz);
                var horizJump = Vector2.Distance(preHoriz, snapHoriz);

                Check(horizDot > 0f,
                    $"1-frame 180-deg yaw snap must NOT flip world horizontal offset opposite (shoulder={shoulder}, pre={preHoriz}, snap={snapHoriz}, dot={horizDot:F6})");
                Check(horizJump < preHoriz.Length() * 0.45f,
                    $"1-frame 180-deg yaw snap avoids single-frame horizontal fling (shoulder={shoulder}, jump={horizJump:F5}, preLen={preHoriz.Length():F5})");

                // Subsequent frames stay smooth with no reverse spike while converging cleanly to zero.
                var prev = onSnap;
                for (uint f = 8; f <= 50; f++)
                {
                    var cur = eng.Update(MakeSample(f, Vector3.Zero, baseHead, shoulder: shoulder, yaw: MathF.PI), settings, shoulder, dt);
                    var prevH = new Vector2(prev.X, prev.Z);
                    var curH = new Vector2(cur.X, cur.Z);
                    if (prevH.Length() > 0.002f && curH.Length() > 0.002f)
                    {
                        Check(Vector2.Dot(prevH, curH) > 0f,
                            $"Adjacent frames during yaw-snap settle never flip direction (shoulder={shoulder}, f={f}, prevH={prevH}, curH={curH})");
                    }
                    prev = cur;
                }
            }

            // B. Braking inertia (+Z) + 1-frame 180-degree yaw snap right on stop frame.
            {
                var eng = new BlmMotionEngine();
                var baseOnly = DefaultSettings(mode: ImmersiveAlgorithmMode.BaseOnly);
                var root = Vector3.Zero;
                for (uint f = 1; f <= 60; f++)
                {
                    if (f > 1) root.Z += 6.0f * dt;
                    eng.Update(MakeSample(f, root, baseHead, shoulder: shoulder, yaw: 0f), baseOnly, shoulder, dt);
                }

                // Stop for 6 frames (~100ms, near peak braking inertia) to build positive +Z carry, then snap yaw 180 degrees.
                Vector3 preSnap = Vector3.Zero;
                for (uint f = 61; f <= 66; f++)
                    preSnap = eng.Update(MakeSample(f, root, baseHead, shoulder: shoulder, yaw: 0f), baseOnly, shoulder, dt);

                var preHoriz = new Vector2(preSnap.X, preSnap.Z);
                Check(preHoriz.Length() > (shoulder ? 0.0004f : 0.0012f),
                    $"Precondition: braking inertia is non-zero before yaw snap (shoulder={shoulder}, preHoriz={preHoriz})");

                var onSnap = eng.Update(MakeSample(67, root, baseHead, shoulder: shoulder, yaw: MathF.PI), baseOnly, shoulder, dt);
                var snapHoriz = new Vector2(onSnap.X, onSnap.Z);
                Check(Vector2.Dot(preHoriz, snapHoriz) > 0f,
                    $"Braking inertia does not flip opposite on 1-frame 180-deg yaw snap (shoulder={shoulder}, pre={preHoriz}, snap={snapHoriz})");
                Check(Vector3.Distance(onSnap, preSnap) < 0.0050f,
                    $"Braking + 180-deg yaw snap stays smooth on snap frame (shoulder={shoulder}, step={Vector3.Distance(onSnap, preSnap):F5})");
            }
        }
    }
}
