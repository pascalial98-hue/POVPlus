using System;
using System.Numerics;
using PovPlus;

internal static class ImmersiveCameraMotionTests
{
    private static int assertions;

    private static void Check(bool condition, string message)
    {
        assertions++;
        if (!condition)
            throw new Exception($"ImmersiveCameraMotionTests failed: {message}");
    }

    private static bool Near(float actual, float expected, float tolerance = 1e-4f) =>
        float.IsFinite(actual) && MathF.Abs(actual - expected) <= tolerance;

    private static bool NearVec(Vector3 actual, Vector3 expected, float tolerance = 1e-4f) =>
        Near(actual.X, expected.X, tolerance) &&
        Near(actual.Y, expected.Y, tolerance) &&
        Near(actual.Z, expected.Z, tolerance);

    public static void Run()
    {
        assertions = 0;
        TestCoordinateHelpersAndConvention();
        TestCriticallyDampedStepAndFrameRateIndependence();
        TestApproachExponential();
        TestTurnDetectorAndPolicy();
        Console.WriteLine($"PASS: ImmersiveCameraMotionTests ({assertions} assertions).");
    }

    private static void TestCoordinateHelpersAndConvention()
    {
        var testVectors = new[]
        {
            new Vector3(0.15f, 1.65f, 0.25f),
            new Vector3(-0.40f, 0.85f, -0.12f),
            new Vector3(0f, 0f, 1f),
            new Vector3(1f, 0f, 0f),
        };
        var yaws = new[] { 0f, 0.5f, MathF.PI * 0.5f, MathF.PI, -MathF.PI * 0.5f, -2.35f, 5.2f };

        foreach (var yaw in yaws)
        {
            foreach (var v in testVectors)
            {
                var world = ImmersiveCameraMotion.FromCharacterLocal(v, yaw);
                var back = ImmersiveCameraMotion.ToCharacterLocal(world, yaw);
                Check(NearVec(back, v, 1e-5f), $"Round-trip local->world->local failed for yaw={yaw}");

                // Verify 100% agreement with LookDownLean.ToWorld and Quaternion.CreateFromAxisAngle(UnitY, yaw).
                var qWorld = Vector3.Transform(v, Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw));
                Check(NearVec(world, qWorld, 1e-5f), $"FromCharacterLocal must match UnitY quaternion convention at yaw={yaw}");

                var leanWorld = LookDownLean.ToWorld(new Vector2(v.Z, v.X), yaw);
                Check(NearVec(new Vector3(world.X, 0f, world.Z), leanWorld, 1e-5f),
                    $"FromCharacterLocal horizontal plane must match LookDownLean.ToWorld at yaw={yaw}");
            }
        }

        // Guard non-finite inputs in helpers.
        Check(ImmersiveCameraMotion.ToCharacterLocal(new Vector3(float.NaN, 0, 0), 0f) == Vector3.Zero,
            "ToCharacterLocal rejects NaN vector");
        Check(ImmersiveCameraMotion.FromCharacterLocal(Vector3.UnitZ, float.PositiveInfinity) == Vector3.Zero,
            "FromCharacterLocal rejects non-finite yaw");

        // ClampLength tests.
        var inside = new Vector3(0.01f, 0.02f, 0.01f);
        Check(ImmersiveCameraMotion.ClampLength(inside, 0.05f) == inside,
            "ClampLength preserves vector within limit");
        var outside = new Vector3(3f, 4f, 0f);
        var clamped = ImmersiveCameraMotion.ClampLength(outside, 0.05f);
        Check(Near(clamped.Length(), 0.05f, 1e-6f) && NearVec(Vector3.Normalize(clamped), Vector3.Normalize(outside), 1e-5f),
            "ClampLength clamps magnitude while preserving direction");
        Check(ImmersiveCameraMotion.ClampLength(outside, 0f) == Vector3.Zero,
            "ClampLength returns zero for non-positive limit");
        Check(ImmersiveCameraMotion.ClampLength(outside, -1f) == Vector3.Zero,
            "ClampLength returns zero for negative limit");
        Check(ImmersiveCameraMotion.ClampLength(new Vector3(float.NaN, 1f, 0f), 0.1f) == Vector3.Zero,
            "ClampLength returns zero for NaN input");
        Check(ImmersiveCameraMotion.ClampLength(new Vector3(1e25f, 0f, 0f), 0.1f) == new Vector3(0.1f, 0f, 0f),
            "ClampLength handles very large finite vectors without LengthSquared overflow");

        // ScaleTimeSeconds tests.
        Check(Near(ImmersiveCameraMotion.ScaleTimeSeconds(0.16f, 140f), 0.16f, 1e-6f),
            "Default 140ms softness preserves base time");
        Check(Near(ImmersiveCameraMotion.ScaleTimeSeconds(0.16f, 40f), 0.16f * (40f / 140f), 1e-6f),
            "40ms softness scales proportionally");
        Check(Near(ImmersiveCameraMotion.ScaleTimeSeconds(0.16f, 300f), 0.16f * (300f / 140f), 1e-6f),
            "300ms softness scales proportionally");
        Check(Near(ImmersiveCameraMotion.ScaleTimeSeconds(0.16f, 10f), 0.16f * (40f / 140f), 1e-6f),
            "Positive softness below 40ms clamps to 40ms");
        Check(Near(ImmersiveCameraMotion.ScaleTimeSeconds(0.16f, 600f), 0.16f * (300f / 140f), 1e-6f),
            "Softness above 300ms clamps to 300ms");
        Check(ImmersiveCameraMotion.ScaleTimeSeconds(0.16f, 0f) == 0f,
            "Zero softness disables smoothing time");
        Check(ImmersiveCameraMotion.ScaleTimeSeconds(0.16f, -20f) == 0f,
            "Negative softness disables smoothing time");
        Check(Near(ImmersiveCameraMotion.ScaleTimeSeconds(0.16f, float.NaN), 0.16f, 1e-6f),
            "NaN softness falls back to default 140ms");
        Check(ImmersiveCameraMotion.ScaleTimeSeconds(0f, 140f) == 0f &&
              ImmersiveCameraMotion.ScaleTimeSeconds(float.NaN, 140f) == 0f,
            "Non-positive or non-finite baseSeconds returns zero");
    }

    private static void TestCriticallyDampedStepAndFrameRateIndependence()
    {
        const float followT95 = 0.16f;
        const float returnT95 = 0.22f;

        foreach (var fps in new[] { 30, 60, 120, 240 })
        {
            var dt = 1f / fps;

            // Step 0 -> 1 (follow).
            float y = 0f, u = 0f;
            float prev = 0f;
            int followSteps = (int)MathF.Round(followT95 * fps);
            for (int i = 1; i <= followSteps; i++)
            {
                ImmersiveCameraMotion.AdvanceCriticallyDamped(ref y, ref u, 1f, dt, followT95, returnT95);
                Check(y >= prev - 1e-6f && y <= 1f + 1e-6f,
                    $"Follow step must be monotonic with zero overshoot at {fps}fps (step {i}, y={y})");
                prev = y;
            }
            var followExactT = followSteps * dt;
            var expectedFollow = 1f - (1f + ImmersiveCameraMotion.CriticallyDampedT95Factor * followExactT / followT95)
                * MathF.Exp(-ImmersiveCameraMotion.CriticallyDampedT95Factor * followExactT / followT95);
            Check(Near(y, expectedFollow, 1e-4f),
                $"Follow step matches analytical curve at {fps}fps (got {y:F5}, expected {expectedFollow:F5})");

            // Step 1 -> 0 (return).
            y = 1f;
            u = 1f;
            prev = 1f;
            int returnSteps = (int)MathF.Round(returnT95 * fps);
            for (int i = 1; i <= returnSteps; i++)
            {
                ImmersiveCameraMotion.AdvanceCriticallyDamped(ref y, ref u, 0f, dt, followT95, returnT95);
                Check(y <= prev + 1e-6f && y >= 0f,
                    $"Return step must be monotonic with zero undershoot at {fps}fps (step {i}, y={y})");
                prev = y;
            }
            var returnExactT = returnSteps * dt;
            var expectedReturn = (1f + ImmersiveCameraMotion.CriticallyDampedT95Factor * returnExactT / returnT95)
                * MathF.Exp(-ImmersiveCameraMotion.CriticallyDampedT95Factor * returnExactT / returnT95);
            Check(Near(y, expectedReturn, 1e-4f),
                $"Return step matches analytical T95=5% curve at {fps}fps (got {y:F5}, expected {expectedReturn:F5})");
        }

        // At exact T95 (single analytical step vs 220 substeps), remaining error is exactly 5%.
        {
            float y = 1f, u = 1f;
            ImmersiveCameraMotion.AdvanceCriticallyDamped(ref y, ref u, 0f, returnT95, followT95, returnT95);
            Check(Near(y, 0.05f, 1e-5f), $"Exact return at t=returnT95 must leave 5% (got {y:F6})");

            float yMulti = 1f, uMulti = 1f;
            const int subSteps = 220;
            for (int i = 0; i < subSteps; i++)
                ImmersiveCameraMotion.AdvanceCriticallyDamped(ref yMulti, ref uMulti, 0f, returnT95 / subSteps, followT95, returnT95);
            Check(Near(yMulti, y, 1e-5f),
                $"Multi-step and single-step return must agree identically ({yMulti:F6} vs {y:F6})");
        }

        // Verify independent per-axis follow vs return, zero-T95 immediate snap, zero snap, and non-finite guards.
        {
            var outVec = new Vector3(0f, 1f, 1f);
            var midVec = new Vector3(0f, 1f, 1f);
            // X grows (0 -> 1, follow 0.10s), Y shrinks same sign (1 -> 0.4, return 0.40s), Z reverses sign (1 -> -0.5, follow 0.10s).
            ImmersiveCameraMotion.AdvanceCriticallyDamped(ref outVec, ref midVec, new Vector3(1f, 0.4f, -0.5f), 0.10f, 0.10f, 0.40f);
            Check(Near(outVec.X, 0.95f, 1e-4f), "X axis growing uses followT95");
            var yProgress = (1f - outVec.Y) / 0.6f;
            Check(yProgress < 0.40f, $"Y axis shrinking same-sign must use slower returnT95 (progress={yProgress:F4})");
            var zProgress = (1f - outVec.Z) / 1.5f;
            Check(Near(zProgress, 0.95f, 1e-4f), $"Z axis reversing sign must use followT95 (progress={zProgress:F4})");

            float ys = 0.2f, us = 0.2f;
            ImmersiveCameraMotion.AdvanceCriticallyDamped(ref ys, ref us, 0.75f, 0.016f, 0f, 0f);
            Check(ys == 0.75f && us == 0.75f, "T95 <= 0 immediately snaps intermediate and output to target");

            // Near-zero target snaps cleanly to exact 0.
            float yTiny = 1e-7f, uTiny = 1e-7f;
            ImmersiveCameraMotion.AdvanceCriticallyDamped(ref yTiny, ref uTiny, 0f, 0.016f, followT95, returnT95);
            Check(yTiny == 0f && uTiny == 0f, "Tiny decay toward zero snaps to exact 0");

            // Non-finite state recovers cleanly; invalid dt/target leaves state intact.
            float yNan = float.NaN, uNan = float.PositiveInfinity;
            ImmersiveCameraMotion.AdvanceCriticallyDamped(ref yNan, ref uNan, 1f, 0.10f, 0.10f, 0.10f);
            Check(Near(yNan, 0.95f, 1e-4f) && float.IsFinite(uNan), "Non-finite state recovers cleanly");

            float yKeep = 0.3f, uKeep = 0.4f;
            ImmersiveCameraMotion.AdvanceCriticallyDamped(ref yKeep, ref uKeep, float.NaN, 0.016f, followT95, returnT95);
            ImmersiveCameraMotion.AdvanceCriticallyDamped(ref yKeep, ref uKeep, 1f, 0f, followT95, returnT95);
            Check(yKeep == 0.3f && uKeep == 0.4f, "Non-finite target or non-positive dt preserves state");
        }
    }

    private static void TestApproachExponential()
    {
        // Analytical exponential convergence across 30 / 60 / 120 / 240 fps for shared time constants.
        foreach (var (tau, t95, label) in new[]
        {
            (ImmersiveCameraMotion.CombatTransitionTauSeconds, 0.20f, "CombatTransition"),
            (ImmersiveCameraMotion.EnableFadeInTauSeconds, 0.12f, "EnableFadeIn"),
            (ImmersiveCameraMotion.EnableFadeOutTauSeconds, 0.10f, "EnableFadeOut"),
        })
        {
            foreach (var fps in new[] { 30, 60, 120, 240 })
            {
                var dt = 1f / fps;
                var steps = (int)MathF.Round(t95 * fps);
                float v = 1f;
                for (int i = 0; i < steps; i++)
                    v = ImmersiveCameraMotion.ApproachExponential(v, 0f, dt, tau);
                var expected = MathF.Exp(-(steps * dt) / tau);
                Check(Near(v, expected, 1e-4f),
                    $"ApproachExponential {label} matches analytical decay at {fps}fps (got {v:F5}, expected {expected:F5})");
            }
        }

        // Exact snap once within WeightSnapEpsilon (1e-5f).
        float settled = 1f;
        for (int i = 0; i < 200; i++)
            settled = ImmersiveCameraMotion.ApproachExponential(settled, 0f, 0.01f, ImmersiveCameraMotion.EnableFadeOutTauSeconds);
        Check(settled == 0f, "ApproachExponential snaps cleanly to exact target when residual < 1e-5");

        // Edge cases: non-positive tau snaps immediately; non-positive dt preserves current; non-finite guards.
        Check(ImmersiveCameraMotion.ApproachExponential(0.2f, 0.8f, 0.016f, 0f) == 0.8f,
            "Non-positive tau snaps immediately to target");
        Check(ImmersiveCameraMotion.ApproachExponential(0.2f, 0.8f, 0f, 0.05f) == 0.2f,
            "Zero dt preserves current value");
        Check(ImmersiveCameraMotion.ApproachExponential(0.2f, float.NaN, 0.016f, 0.05f) == 0.2f,
            "NaN target preserves current value");
        Check(Near(ImmersiveCameraMotion.ApproachExponential(float.NaN, 1f, 0.05f, 0.05f), 1f - MathF.Exp(-1f), 1e-4f),
            "NaN current recovers from 0 toward target");
    }

    private static void TestTurnDetectorAndPolicy()
    {
        // 1. Mouse drag bitmask checks (Left=1, Right=2, Middle=4).
        const int left = 1;
        const int right = 2;
        const int middle = 4;
        const int mask = left | right;
        Check(ImmersiveCameraPolicy.IsMouseTurnDrag(left, true, mask), "Left mouse drag triggers turn");
        Check(ImmersiveCameraPolicy.IsMouseTurnDrag(right, true, mask), "Right mouse drag triggers turn");
        Check(ImmersiveCameraPolicy.IsMouseTurnDrag(left | right, true, mask), "Combined L+R mouse drag triggers turn");
        Check(!ImmersiveCameraPolicy.IsMouseTurnDrag(middle, true, mask), "Middle-only mouse drag does not trigger turn");
        Check(!ImmersiveCameraPolicy.IsMouseTurnDrag(left, false, mask), "Held left button without MouseDragActive does not trigger turn");
        Check(!ImmersiveCameraPolicy.IsMouseTurnDrag(right, false, mask), "Held right button without MouseDragActive does not trigger turn");
        Check(!ImmersiveCameraPolicy.IsMouseTurnDrag(left, true, mask, 0, 0), "Zero-delta mouse click does not count as mouse turn drag");
        Check(!ImmersiveCameraPolicy.IsMouseTurnDrag(right, true, mask, 0, 0), "Zero-delta right click does not count as mouse turn drag");
        Check(ImmersiveCameraPolicy.IsMouseTurnDrag(left, true, mask, 2, 0), "Non-zero horizontal drag delta counts as mouse turn drag");
        Check(ImmersiveCameraPolicy.IsMouseTurnDrag(right, true, mask, 0, -3), "Non-zero vertical drag delta counts as mouse turn drag");

        // 2. ImmersiveTurnDetector: real rotation required, bare clicks ignored, 0.08s drag hold window, wrap-around, idempotency, hitches, NaN.
        foreach (var fps in new[] { 30, 60, 120, 240 })
        {
            var dt = 1f / fps;
            var detector = new ImmersiveTurnDetector();
            Check(!detector.Update(1, 0f, 0f, dt, false), $"Cold seed without drag is false at {fps}fps");
            Check(!detector.Update(2, 0f, 0f, dt, true), $"Bare click with static angles must NOT trigger turn at {fps}fps");
            Check(!detector.Update(3, 0.0001f, 0f, dt, true), $"Tiny float jitter even with mouse drag is ignored at {fps}fps");
            Check(detector.Update(4, 0.0001f + 0.35f * dt, 0f, dt, false), $"Active horizontal turn detected at {fps}fps");
            Check(detector.Update(4, 0.0001f + 0.35f * dt, 0f, dt, false), $"Same-frame duplicate preserves turning=true at {fps}fps");
            Check(!detector.Update(5, 0.0001f + 0.35f * dt, 0f, dt, false), $"Stopping rotation clears turn on next frame at {fps}fps");
            Check(detector.Update(6, 0.0001f + 0.35f * dt, 0.35f * dt, dt, false), $"Active pitch turn detected at {fps}fps");
            Check(!detector.Update(7, 0.0001f + 0.35f * dt, 0.35f * dt, dt, true),
                $"Bare mouse click after non-mouse turn does not sustain turning at {fps}fps");
        }

        {
            var detector = new ImmersiveTurnDetector();
            var dt = 1f / 60f;
            Check(!detector.Update(1, 0f, 0f, dt, true), "Cold seed with bare mouse drag returns false");
            for (uint f = 2; f <= 10; f++)
                Check(!detector.Update(f, 0f, 0f, dt, true), $"Sustained bare click stays false (f={f})");

            Check(detector.Update(11, 0.02f, 0f, dt, true), "Real mouse drag rotation triggers turning");
            Check(detector.Update(12, 0.02f, 0f, dt, true), "1-frame polling gap (~16.7ms < 80ms) stays turning while drag held");
            Check(detector.Update(13, 0.02f, 0f, dt, true), "2-frame polling gap (~33.3ms < 80ms) stays turning while drag held");
            Check(!detector.Update(14, 0.02f, 0f, dt, false), "Releasing mouse immediately exits drag hold window");

            Check(detector.Update(15, 0.04f, 0f, dt, true), "Second real mouse drag rotation triggers turning");
            var stillHeldAfterWindow = true;
            for (uint f = 16; f <= 21; f++) // 6 frames = 100ms > 80ms hold window
                stillHeldAfterWindow = detector.Update(f, 0.04f, 0f, dt, true);
            Check(!stillHeldAfterWindow, "Static drag hold expires after DragHoldSeconds (0.08s)");

            detector.Reset();
            detector.Update(1, MathF.PI - 0.00005f, 0f, dt, false);
            Check(!detector.Update(2, -MathF.PI + 0.00005f, 0f, dt, false), "Tiny yaw wrap across +/-PI does not false-trigger");
            Check(detector.Update(3, MathF.PI - 0.02f, 0f, dt, false), "Active yaw turn across +/-PI is detected");
            Check(!detector.Update(4, 0f, 0f, 0.50f, false), "Long hitch re-seeds without false rotation spike");
            Check(!detector.Update(5, float.NaN, 0f, dt, false), "NaN rotation resets safely (no drag)");
            Check(!detector.Update(6, float.NaN, 0f, dt, true), "NaN rotation resets safely and does not false-trigger on mouse drag");
            detector.Update(7, 1.0f, 0.2f, dt, false);
            detector.Reset();
            Check(!detector.Update(8, -1.0f, -0.5f, dt, false), "Explicit Reset avoids false spike on next angle");
        }

        // 3. Policy gating & strict mutual exclusion with legacy third-person hard binding (Setting_FirstPersonOnly).
        Check(ImmersiveCameraPolicy.ShouldResetForLegacyThirdPerson(shoulderActive: false, settingFirstPersonOnly: true),
            "Ordinary 3P with Setting_FirstPersonOnly=true must reset immersive motion");
        Check(!ImmersiveCameraPolicy.ShouldResetForLegacyThirdPerson(shoulderActive: true, settingFirstPersonOnly: true),
            "Active shoulder view is not blocked by legacy Setting_FirstPersonOnly");
        Check(!ImmersiveCameraPolicy.ShouldRunThirdPerson(settingFirstPersonOnly: true, cycleActive: false, immersiveThirdPersonEnabled: true, motionActive: true),
            "Legacy hard binding strictly blocks ordinary 3P immersive motion even if enabled or fading");
        Check(!ImmersiveCameraPolicy.ShouldRunThirdPerson(settingFirstPersonOnly: false, cycleActive: true, immersiveThirdPersonEnabled: true, motionActive: true),
            "Pending shoulder cycle does not enter ordinary 3P immersive branch");
        Check(ImmersiveCameraPolicy.ShouldRunThirdPerson(settingFirstPersonOnly: false, cycleActive: false, immersiveThirdPersonEnabled: true, motionActive: false),
            "Ordinary 3P immersive runs when enabled and Setting_FirstPersonOnly=false");
        Check(ImmersiveCameraPolicy.ShouldRunThirdPerson(settingFirstPersonOnly: false, cycleActive: false, immersiveThirdPersonEnabled: false, motionActive: true),
            "Ordinary 3P immersive keeps running while fading out to zero");
        Check(!ImmersiveCameraPolicy.ShouldRunThirdPerson(settingFirstPersonOnly: false, cycleActive: false, immersiveThirdPersonEnabled: false, motionActive: false),
            "Ordinary 3P immersive stops once disabled and fully faded out");

        Check(ImmersiveCameraPolicy.ShouldRunShoulder(shoulderActive: true, immersiveShoulderEnabled: true, motionActive: false),
            "Shoulder immersive runs when shoulder active and enabled");
        Check(ImmersiveCameraPolicy.ShouldRunShoulder(shoulderActive: true, immersiveShoulderEnabled: false, motionActive: true),
            "Shoulder immersive continues during fade-out");
        Check(!ImmersiveCameraPolicy.ShouldRunShoulder(shoulderActive: true, immersiveShoulderEnabled: false, motionActive: false),
            "Shoulder immersive idle when disabled and inactive");
        Check(!ImmersiveCameraPolicy.ShouldRunShoulder(shoulderActive: false, immersiveShoulderEnabled: true, motionActive: true),
            "Shoulder immersive does not run when shoulder is inactive");

        // Suspend flags: compare/calibration/GPose/riding/inFlight/swimming/diving suspend; jumping passes through.
        Check(!ImmersiveCameraPolicy.ShouldSuspend(false, false, false, false, false, false, false, false),
            "No pause flags active -> not suspended");
        Check(ImmersiveCameraPolicy.ShouldSuspend(true, false, false, false, false, false, false, false), "Compare bypass suspends");
        Check(ImmersiveCameraPolicy.ShouldSuspend(false, true, false, false, false, false, false, false), "Calibration suspends");
        Check(ImmersiveCameraPolicy.ShouldSuspend(false, false, true, false, false, false, false, false), "GPose suspends");
        Check(ImmersiveCameraPolicy.ShouldSuspend(false, false, false, true, false, false, false, false), "Riding suspends");
        Check(ImmersiveCameraPolicy.ShouldSuspend(false, false, false, false, true, false, false, false), "InFlight suspends");
        Check(!ImmersiveCameraPolicy.ShouldSuspend(false, false, false, false, false, true, false, false), "Jumping passes through to motion engine");
        Check(ImmersiveCameraPolicy.ShouldSuspend(false, false, false, false, false, false, true, false), "Swimming suspends");
        Check(ImmersiveCameraPolicy.ShouldSuspend(false, false, false, false, false, false, false, true), "Diving suspends");

        Check(!ImmersiveCameraPolicy.ShouldSuspendForMode(ImmersiveAlgorithmMode.BaseOnly, false, false, false, false, false, true, false, false) &&
              !ImmersiveCameraPolicy.ShouldSuspendForMode(ImmersiveAlgorithmMode.BasePlusBlm, false, false, false, false, false, true, false, false),
            "Jumping passes through in both BaseOnly and BasePlusBlm modes");
        Check(ImmersiveCameraPolicy.ShouldSuspendForMode(ImmersiveAlgorithmMode.BasePlusBlm, false, false, false, true, false, false, false, false),
            "Riding suspends in BasePlusBlm mode");

        // World readiness watch covers immersive-only configurations (no shoulder cycle, no framing).
        Check(!ImmersiveCameraPolicy.ShouldWatchWorldReadiness(false, false, false, false, false, false, false),
            "World readiness watch idle when every feature is disabled");
        Check(ImmersiveCameraPolicy.ShouldWatchWorldReadiness(false, false, false, false, true, false, false),
            "World readiness watch active when only ImmersiveThirdPersonEnabled is on");
        Check(ImmersiveCameraPolicy.ShouldWatchWorldReadiness(false, false, false, false, false, true, false),
            "World readiness watch active when only ImmersiveShoulderEnabled is on");
        Check(ImmersiveCameraPolicy.ShouldWatchWorldReadiness(false, false, false, false, false, false, true),
            "World readiness watch active while immersive motion is fading out");
    }
}
