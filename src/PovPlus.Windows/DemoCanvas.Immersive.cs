using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace PovPlus.Windows;

internal readonly partial struct DemoCanvas
{
    private const float ImmersiveOverviewPeriod = 2.8f;
    private const float ImmersiveJumpStart = 1.65f;
    private const float ImmersiveJumpDuration = 0.52f;
    private const float ImmersiveLandTime = ImmersiveJumpStart + ImmersiveJumpDuration;
    private const float ImmersiveSkillReleaseTime = 1.05f;
    private const float ImmersiveShoulderFactor = 0.6f;

    private void Immersive(Configuration c, DemoPart focus, double seconds)
    {
        switch (focus)
        {
            case DemoPart.ImmersiveShoulder:
                ImmersiveShoulder(c, seconds);
                break;
            case DemoPart.ImmersiveSoftness:
                ImmersiveSoftness(c, seconds);
                break;
            case DemoPart.ImmersiveTurn:
                ImmersiveTurn(c, seconds);
                break;
            case DemoPart.ImmersiveCombat:
                ImmersiveCombat(c, seconds);
                break;
            default:
                ImmersiveOverview(c, focus, seconds);
                break;
        }
    }

    private void ImmersiveOverview(Configuration c, DemoPart focus, double seconds)
    {
        var t = WrapTime(seconds, ImmersiveOverviewPeriod);
        var style = SafeStyle(c.ImmersiveStyle);
        var styleMul = BlmMotionEngine.StyleGain(style);
        var tpStrength = SafeStrength(c.ImmersiveThirdPersonStrength);
        var shStrength = SafeStrength(c.ImmersiveShoulderStrength);
        var softnessMs = SafeSoftnessMs(c.ImmersiveSoftnessMs);
        var skillsOn = c.ImmersiveMode != ImmersiveAlgorithmMode.BaseOnly;

        var isStyleFocus = focus == DemoPart.ImmersiveStyle;
        var skillBaseStrength = focus == DemoPart.ImmersiveSkills && !c.ImmersiveThirdPersonEnabled && c.ImmersiveShoulderEnabled
            ? shStrength
            : tpStrength;
        var leftScale = isStyleFocus ? styleMul : styleMul * tpStrength;
        var rightScale = isStyleFocus ? styleMul : styleMul * skillBaseStrength;

        var leftActive = focus is DemoPart.All or DemoPart.ImmersiveThirdPerson or DemoPart.ImmersiveStyle;
        var rightActive = focus is DemoPart.All or DemoPart.ImmersiveSkills or DemoPart.ImmersiveStyle;

        Line(new(111, 10), new(111, 117), SettingsTheme.Edge, 1);
        PoseHeading(8, "步态与落地");
        PoseHeading(119, "技能反馈");

        DrawImmersiveGaitPanel(t, leftScale, softnessMs, leftActive);
        DrawImmersiveSkillPanel(t, rightScale, softnessMs, skillsOn, rightActive);

        if (focus == DemoPart.ImmersiveStyle)
        {
            SmallLabel(new(10, 113), "1.0x", Ghost, 10f);
            SmallLabel(new(34, 113), StyleMultiplierTag(style), Camera, 10f);
        }
    }

    private void DrawImmersiveGaitPanel(float t, float liveScale, float softnessMs, bool active)
    {
        var headInk = Ink(Head, active);
        var mutedInk = Ink(SettingsTheme.Muted, active);
        var edgeInk = Ink(SettingsTheme.Edge, active);
        var ghostInk = Ink(Ghost, active);
        var camInk = Ink(Camera, active);

        // Ground track with seamless scrolling speed dashes (44 px = 2 * 22 px spacing).
        const float groundY = 98f;
        Line(new(14, groundY), new(100, groundY), edgeInk, 1f);
        float dashPhase = t / ImmersiveOverviewPeriod * 44f;
        for (int i = 0; i < 4; i++)
        {
            float dx = 100f - ((dashPhase + i * 22f) % 88f);
            float endX = MathF.Max(14f, dx - 6f);
            if (dx > 16f && endX < 100f)
                Line(new(MathF.Min(100f, dx), groundY + 3f), new(endX, groundY + 3f), ScaleAlpha(edgeInk, 0.7f), 1f);
        }

        // Stick runner: brisk gait -> periodic jump arc -> cushioned landing.
        float takeoffFade = Smooth((t - (ImmersiveJumpStart - 0.14f)) / 0.14f);
        float resumeFade = Smooth((t - (ImmersiveLandTime + 0.18f)) / 0.22f);
        float runWeight = 1f - takeoffFade * (1f - resumeFade);

        float strideAngle = t * (3f * MathF.Tau / ImmersiveOverviewPeriod);
        float stride = MathF.Sin(strideAngle) * runWeight;
        float jumpU = t >= ImmersiveJumpStart && t <= ImmersiveLandTime
            ? (t - ImmersiveJumpStart) / ImmersiveJumpDuration
            : 0f;
        float jumpHeight = jumpU > 0f ? 13.5f * MathF.Sin(jumpU * MathF.PI) : 0f;
        float crouch = 4.2f * WrappedPulse(t, ImmersiveLandTime, ImmersiveOverviewPeriod, 0.10f, 95f, 0.20f);
        float charBob = 1.6f * MathF.Sin(2f * strideAngle) * runWeight;

        var hip = new Vector2(57f, 77f - jumpHeight + charBob + crouch);
        float lean = 0.20f * runWeight + 0.22f * (crouch / 4.2f);
        var shoulder = hip + new Vector2(13f * MathF.Sin(lean), -13f * MathF.Cos(lean));
        var head = shoulder + new Vector2(1.4f, -6.2f);
        float airTuck = jumpU > 0f ? 5f * MathF.Sin(jumpU * MathF.PI) : 0f;

        // Back leg, front leg, torso, arms, head.
        var backKnee = hip + new Vector2(-2.5f - 6.5f * stride, 10.5f - airTuck * 0.7f - crouch * 0.45f);
        var frontKnee = hip + new Vector2(3.0f + 6.5f * stride, 10.5f - airTuck * 0.9f - crouch * 0.45f);
        var backFoot = new Vector2(hip.X - 4f - 9.5f * stride, MathF.Min(groundY, hip.Y + 21f - airTuck - 3.5f * MathF.Max(0f, stride)));
        var frontFoot = new Vector2(hip.X + 2.5f + 9.5f * stride, MathF.Min(groundY, hip.Y + 21f - airTuck - 3.5f * MathF.Max(0f, -stride)));
        Poly([hip, backKnee, backFoot], mutedInk);
        Poly([hip, frontKnee, frontFoot], headInk);
        Line(hip, shoulder, headInk, 2.3f);

        float armLift = jumpU > 0f ? -4.5f * MathF.Sin(jumpU * MathF.PI) : 0f;
        var backHand = shoulder + new Vector2(-5.5f + 6f * stride, 8.5f + armLift);
        var frontHand = shoulder + new Vector2(5.5f - 6f * stride, 8.5f + armLift);
        Line(shoulder, backHand, mutedInk, 1.3f);
        Line(shoulder, frontHand, headInk, 1.4f);
        Circle(head, 4.3f, headInk);

        // Framing overlay: Ghost (Natural 100% / 140 ms) vs Camera gold (live Style * Strength & Softness).
        var frameBase = new Vector2(57f, 65f);
        var ghostOffset = EvaluateGaitOffset(t, 1f, ImmersiveMotionDefaults.DefaultSoftnessMs);
        var liveOffset = EvaluateGaitOffset(t, liveScale, softnessMs);

        Cross(frameBase, ScaleAlpha(ghostInk, 0.5f), 2.5f);
        ViewFrame(frameBase + ghostOffset, 82f, 64f, ghostInk, 1.25f);
        ViewFrame(frameBase + liveOffset, 74f, 56f, camInk, 1.5f, corners: true);
        Dot(frameBase + liveOffset, 1.8f, camInk);
    }

    private void DrawImmersiveSkillPanel(float t, float liveScale, float softnessMs, bool skillsOn, bool active)
    {
        var headInk = Ink(Head, active);
        var mutedInk = Ink(SettingsTheme.Muted, active);
        var edgeInk = Ink(SettingsTheme.Edge, active);
        var ghostInk = Ink(Ghost, active);
        var camInk = Ink(Camera, active);

        const float groundY = 98f;
        Line(new(122, groundY), new(210, groundY), edgeInk, 1f);

        // Skill timing: wind-up charge -> release burst -> recover.
        float chargeUp = Smooth((t - 0.12f) / 0.84f) * (1f - Smooth((t - ImmersiveSkillReleaseTime) / 0.08f));
        float sinceRelease = t - ImmersiveSkillReleaseTime;
        if (sinceRelease < 0f) sinceRelease += ImmersiveOverviewPeriod;
        float releasePose = sinceRelease < 1.15f
            ? Smooth(sinceRelease / 0.10f) * (1f - Smooth((sinceRelease - 0.65f) / 0.50f))
            : 0f;

        // Character silhouette centered in right panel.
        var hip = new Vector2(166f, 79f - 1.8f * chargeUp + 1.5f * releasePose);
        var shoulder = hip + new Vector2(1.5f * releasePose, -13.5f);
        var head = shoulder + new Vector2(0.5f * releasePose, -6.2f);

        Poly([hip, hip + new Vector2(-5f, 10f), new Vector2(159f, groundY)], mutedInk);
        Poly([hip, hip + new Vector2(5.5f, 10f), new Vector2(174f, groundY)], headInk);
        Line(hip, shoulder, headInk, 2.3f);

        var focusPoint = shoulder + new Vector2(
            10f * releasePose,
            -3f - 7.5f * chargeUp + 3.5f * releasePose);
        var leftHand = shoulder + new Vector2(-6f - 3f * releasePose, 6f - 8f * chargeUp - 3f * releasePose);
        var rightHand = focusPoint;
        Line(shoulder, leftHand, mutedInk, 1.3f);
        Line(shoulder, rightHand, headInk, 1.6f);
        Circle(head, 4.3f, headInk);

        // Wind-up gathering halo before release.
        if (chargeUp > 0.04f)
        {
            float chargeRadius = 11.5f - 6.5f * chargeUp;
            uint chargeColor = skillsOn
                ? ScaleAlpha(camInk, 0.55f * chargeUp)
                : ScaleAlpha(ghostInk, 0.42f * chargeUp);
            Circle(focusPoint, chargeRadius, chargeColor);
        }

        // Expanding release rings.
        float intensity = Math.Clamp(0.45f + 0.55f * liveScale, 0.35f, 1f);
        if (sinceRelease < 0.82f)
        {
            float u = sinceRelease / 0.82f;
            float ease = 1f - (1f - u) * (1f - u);
            float fade = (1f - u) * (1f - u);
            float r1 = skillsOn ? 5f + (22f + 5f * MathF.Min(liveScale, 1.5f)) * ease : 5f + 13f * ease;
            uint ring1 = skillsOn ? ScaleAlpha(camInk, 0.92f * intensity * fade) : ScaleAlpha(ghostInk, 0.45f * fade);
            draw.AddCircle(P(focusPoint), r1 * scale, ring1, 32, (skillsOn ? 1.8f : 1.0f) * scale);

            if (skillsOn && sinceRelease < 0.28f)
            {
                float sparkFade = 1f - sinceRelease / 0.28f;
                float s0 = 4f + 5f * (1f - sparkFade);
                float s1 = s0 + 4.5f;
                uint sparkCol = ScaleAlpha(camInk, 0.85f * sparkFade * intensity);
                for (int i = 0; i < 4; i++)
                {
                    var d = Dir(45f + i * 90f);
                    Line(focusPoint + d * s0, focusPoint + d * s1, sparkCol, 1.3f);
                }
            }
        }
        if (sinceRelease >= 0.14f && sinceRelease < 0.92f)
        {
            float u2 = (sinceRelease - 0.14f) / 0.78f;
            float ease2 = 1f - (1f - u2) * (1f - u2);
            float fade2 = (1f - u2) * (1f - u2);
            float r2 = skillsOn ? 4f + 19f * ease2 : 4f + 10f * ease2;
            uint ring2 = skillsOn ? ScaleAlpha(camInk, 0.62f * intensity * fade2) : ScaleAlpha(ghostInk, 0.30f * fade2);
            draw.AddCircle(P(focusPoint), r2 * scale, ring2, 28, 1.2f * scale);
        }

        // Framing overlay: Ghost (Natural 100% skill reference) vs Camera gold (live skillsOn + Style * Strength + Softness).
        var frameBase = new Vector2(166f, 65f);
        var ghostOffset = EvaluateSkillOffset(t, 1f, ImmersiveMotionDefaults.DefaultSoftnessMs, true);
        var liveOffset = EvaluateSkillOffset(t, liveScale, softnessMs, skillsOn);

        Cross(frameBase, ScaleAlpha(ghostInk, 0.5f), 2.5f);
        ViewFrame(frameBase + ghostOffset, 82f, 64f, ghostInk, 1.25f);
        ViewFrame(frameBase + liveOffset, 74f, 56f, camInk, 1.5f, corners: true);
        Dot(frameBase + liveOffset, 1.8f, camInk);
    }

    private void ImmersiveShoulder(Configuration c, double seconds)
    {
        const float period = 2.6f;
        var t = WrapTime(seconds, period);
        var styleMul = BlmMotionEngine.StyleGain(SafeStyle(c.ImmersiveStyle));
        var shoulderStrength = SafeStrength(c.ImmersiveShoulderStrength);
        var softnessMs = SafeSoftnessMs(c.ImmersiveSoftnessMs);

        var liveScale = styleMul * shoulderStrength * ImmersiveShoulderFactor;
        var refScale = ImmersiveShoulderFactor;

        var center = new Vector2(112f, 64f);
        var target = new Vector2(147f, 55f);

        // Subtle horizon and perspective sightlines inside the over-the-shoulder frame.
        Line(new(34, 72), new(190, 72), ScaleAlpha(SettingsTheme.Edge, 0.55f), 1f);
        Line(new(36, 104), target + new Vector2(-18f, 17f), ScaleAlpha(SettingsTheme.Edge, 0.45f), 1f);
        Line(new(188, 104), target + new Vector2(16f, 17f), ScaleAlpha(SettingsTheme.Edge, 0.45f), 1f);

        // Left-offset over-the-shoulder character silhouette with subtle stride & weight.
        float stride = MathF.Sin(t * (2f * MathF.Tau / period));
        float charBob = 2.2f * MathF.Sin(t * (4f * MathF.Tau / period));
        float charDip = 3.0f * WrappedPulse(t, 1.85f, period, 0.11f, 95f, 0.22f);
        var charShift = new Vector2(0.8f * stride, charBob + charDip);

        var headCenter = new Vector2(67f, 51f) + charShift;
        Circle(headCenter, 9.5f, Head);
        // Shoulders & upper torso seen from behind/right-shoulder framing.
        Poly(
            [
                new Vector2(45f, 101f) + new Vector2(charShift.X * 0.6f, charShift.Y * 0.4f),
                new Vector2(49f, 70f) + charShift * 0.85f,
                new Vector2(59f, 63f) + charShift,
                new Vector2(75f, 63f) + charShift,
                new Vector2(86f, 71f) + charShift * 0.85f,
                new Vector2(89f, 101f) + new Vector2(charShift.X * 0.6f, charShift.Y * 0.4f),
            ],
            Head);
        // Subtle collar/back detail so silhouette reads clearly as behind-the-shoulder.
        Line(new Vector2(58f, 68f) + charShift, new Vector2(76f, 68f) + charShift, SettingsTheme.Muted, 1f);

        // Right-side target reticle (stays steady and unobstructed).
        Circle(target, 15f, ScaleAlpha(Ghost, 0.55f));
        Circle(target, 8.5f, ScaleAlpha(X, 0.88f));
        Line(target - new Vector2(13f, 0f), target - new Vector2(5.5f, 0f), X, 1.4f);
        Line(target + new Vector2(5.5f, 0f), target + new Vector2(13f, 0f), X, 1.4f);
        Line(target - new Vector2(0f, 13f), target - new Vector2(0f, 5.5f), X, 1.4f);
        Line(target + new Vector2(0f, 5.5f), target + new Vector2(0f, 13f), X, 1.4f);
        Dot(target, 2f, SettingsTheme.Paper);

        // Restrained over-the-shoulder camera offsets (0.6x compact motion).
        var ghostOffset = EvaluateShoulderOffset(t, period, refScale, ImmersiveMotionDefaults.DefaultSoftnessMs);
        var liveOffset = EvaluateShoulderOffset(t, period, liveScale, softnessMs);

        ViewFrame(center + ghostOffset, 176f, 94f, Ghost, 1.25f);
        ViewFrame(center + liveOffset, 162f, 84f, Camera, 1.6f, corners: true);
        // Subtle aim-retention marker showing reticle stays within tight comfort zone.
        Cross(target + liveOffset * 0.35f, ScaleAlpha(Camera, 0.7f), 2.5f);
    }

    private void ImmersiveSoftness(Configuration c, double seconds)
    {
        const float period = 1.6f;
        const float pulseStart = 0.18f;
        const float pulseWidth = 0.22f;
        const float baseT95 = 0.30f;

        var t = WrapTime(seconds, period);
        var softnessMs = SafeSoftnessMs(c.ImmersiveSoftnessMs);

        float refVal = CriticallyDampedPulse(t - pulseStart, pulseWidth, ImmersiveMotionDefaults.DefaultSoftnessMs, baseT95);
        float liveVal = CriticallyDampedPulse(t - pulseStart, pulseWidth, softnessMs, baseT95);

        // Upper zone: live camera frame + center cross responding to the impulse.
        var frameOrigin = new Vector2(112f, 30f);
        var ghostCenter = frameOrigin + new Vector2(0f, 9.5f * refVal);
        var liveCenter = frameOrigin + new Vector2(0f, 9.5f * liveVal);

        Cross(frameOrigin, ScaleAlpha(Ghost, 0.55f), 3f);
        ViewFrame(ghostCenter, 88f, 34f, Ghost, 1.25f);
        Cross(ghostCenter, Ghost, 3.5f);
        ViewFrame(liveCenter, 80f, 28f, Camera, 1.6f, corners: true);
        Cross(liveCenter, Camera, 4.2f);

        // Lower zone: time-response waveform comparison (Ghost 140 ms vs Camera live SoftnessMs).
        const float leftX = 18f;
        const float rightX = 206f;
        const float widthX = rightX - leftX;
        const float baseY = 114f;
        const float ampY = 42f;
        const float topY = baseY - ampY;

        Line(new(leftX, baseY), new(rightX, baseY), SettingsTheme.Edge, 1f);

        // Faint raw impulse input rectangle.
        float pulseX0 = leftX + widthX * (pulseStart / period);
        float pulseX1 = leftX + widthX * ((pulseStart + pulseWidth) / period);
        Poly([new(pulseX0, baseY), new(pulseX0, topY), new(pulseX1, topY), new(pulseX1, baseY)], ScaleAlpha(Head, 0.34f));

        // Vertical playhead guide.
        float curX = leftX + widthX * (t / period);
        Line(new(curX, topY - 2f), new(curX, baseY), ScaleAlpha(SettingsTheme.Edge, 0.85f), 1f);

        // Ghost 140 ms baseline curve & Camera live curve (stack-only segment loop, zero allocation).
        const int steps = 56;
        var prevRef = new Vector2(leftX, baseY);
        var prevLive = new Vector2(leftX, baseY);
        for (int i = 1; i <= steps; i++)
        {
            float frac = i / (float)steps;
            float sampleT = frac * period;
            float x = leftX + widthX * frac;
            float rY = baseY - ampY * CriticallyDampedPulse(sampleT - pulseStart, pulseWidth, ImmersiveMotionDefaults.DefaultSoftnessMs, baseT95);
            float lY = baseY - ampY * CriticallyDampedPulse(sampleT - pulseStart, pulseWidth, softnessMs, baseT95);
            var nextRef = new Vector2(x, rY);
            var nextLive = new Vector2(x, lY);
            Line(prevRef, nextRef, Ghost, 1.4f);
            Line(prevLive, nextLive, Camera, 1.8f);
            prevRef = nextRef;
            prevLive = nextLive;
        }

        // Moving cursor dots on both curves.
        Dot(new(curX, baseY - ampY * refVal), 2.6f, Ghost);
        Dot(new(curX, baseY - ampY * liveVal), 3.3f, Camera);
        SmallLabel(new(166, 70), "140 ms", Ghost, 10f);
    }

    private void ImmersiveTurn(Configuration c, double seconds)
    {
        const float period = 3.0f;
        const float turnStart = 0.65f;
        const float turnEnd = 2.25f;
        var t = WrapTime(seconds, period);

        // Smooth sweeping camera turn during [turnStart, turnEnd], steady outside.
        float turnEnv = Smooth((t - turnStart) / 0.14f) * (1f - Smooth((t - (turnEnd - 0.18f)) / 0.24f));
        float yawDeg = 0f;
        if (t > turnStart && t < turnEnd)
        {
            float u = (t - turnStart) / (turnEnd - turnStart);
            yawDeg = 50f * MathF.Sin(u * MathF.Tau) * Smooth(MathF.Min(u, 1f - u) / 0.15f);
        }

        // Left/center: top-down turn arc & sweeping gold camera cone.
        var pivot = new Vector2(82f, 84f);
        Arc(pivot, 48f, -50f, 50f, Ghost);
        if (MathF.Abs(yawDeg) > 1f)
            Arc(pivot, 48f, 0f, yawDeg, ScaleAlpha(X, 0.85f * MathF.Max(0.35f, turnEnv)));
        if (turnEnv > 0.05f)
            Circle(pivot, 12.5f, ScaleAlpha(Camera, 0.45f * turnEnv));
        Circle(pivot, 7f, Head);
        Cone(pivot, yawDeg, 21f, 41f, Camera);
        Dot(pivot, 2f, Camera);

        // Turn-window timeline under the top-down view.
        var tlLeft = new Vector2(24f, 112f);
        var tlRight = new Vector2(140f, 112f);
        Line(tlLeft, tlRight, Ghost, 1f);
        Line(
            Vector2.Lerp(tlLeft, tlRight, turnStart / period),
            Vector2.Lerp(tlLeft, tlRight, turnEnd / period),
            X,
            2f);
        Dot(Vector2.Lerp(tlLeft, tlRight, t / period), 2.5f, Camera);

        // Right: vertical Y displacement ruler comparing unattenuated Ghost vs attenuated Camera (45% when enabled).
        const float barX = 180f;
        const float barCenterY = 60f;
        const float fullSpan = 35f;

        float liveGain = c.ImmersiveAttenuateOnTurn
            ? float.Lerp(1f, BlmMotionEngine.ActiveTurnMultiplier, turnEnv)
            : 1f;
        float liveSpan = fullSpan * liveGain;
        float wave = MathF.Sin(t * (3f * MathF.Tau / period));

        // Full unattenuated range (Ghost).
        Line(new(barX, barCenterY - fullSpan), new(barX, barCenterY + fullSpan), Ghost, 1.4f);
        Line(new(barX - 5f, barCenterY - fullSpan), new(barX + 5f, barCenterY - fullSpan), Ghost, 1.2f);
        Line(new(barX - 5f, barCenterY + fullSpan), new(barX + 5f, barCenterY + fullSpan), Ghost, 1.2f);
        Line(new(barX - 4f, barCenterY), new(barX + 4f, barCenterY), SettingsTheme.Edge, 1f);

        // Live active range bracket (Y axis color).
        Line(new(barX, barCenterY - liveSpan), new(barX, barCenterY + liveSpan), Y, 2.4f);
        Line(new(barX - 6f, barCenterY - liveSpan), new(barX + 6f, barCenterY - liveSpan), Y, 1.5f);
        Line(new(barX - 6f, barCenterY + liveSpan), new(barX + 6f, barCenterY + liveSpan), Y, 1.5f);

        // Moving Ghost unattenuated marker vs Camera live marker.
        float ghostY = barCenterY - fullSpan * wave;
        float liveY = barCenterY - liveSpan * wave;
        Line(new(barX - 12f, ghostY), new(barX - 3f, ghostY), ScaleAlpha(Ghost, 0.75f), 1f);
        Dot(new(barX - 12f, ghostY), 2.8f, Ghost);
        Dot(new(barX, liveY), 3.6f, Camera);

        SmallLabel(new(barX - 3.5f, 102f), "Y", Y, 11f);
        if (c.ImmersiveAttenuateOnTurn)
            SmallLabel(new(barX + 10f, barCenterY - 5.5f), "45%", ScaleAlpha(Camera, 0.45f + 0.55f * turnEnv), 10f);
    }

    private void ImmersiveCombat(Configuration c, double seconds)
    {
        const float period = 3.2f;
        const float combatStart = 0.85f;
        const float combatEnd = 2.35f;
        var t = WrapTime(seconds, period);

        float combatEnv = Smooth((t - combatStart) / 0.22f) * (1f - Smooth((t - (combatEnd - 0.10f)) / 0.28f));

        var center = new Vector2(112f, 57f);
        float wx = MathF.Sin(t * (2f * MathF.Tau / period));
        float wy = MathF.Sin(t * (4f * MathF.Tau / period));

        var refOffset = new Vector2(5.5f * wx, 8.5f * wy);
        float combatScale = c.ImmersiveAttenuateInCombat ? float.Lerp(1f, 0.42f, combatEnv) : 1f;
        var liveOffset = refOffset * combatScale;

        // Ghost out-of-combat reference frame vs Camera live frame.
        ViewFrame(center + refOffset, 136f, 70f, Ghost, 1.3f);
        ViewFrame(center + liveOffset, 124f, 60f, Camera, 1.6f, corners: true);

        // Central target-lock reticle & periodic combat pulse.
        float lockRadius = float.Lerp(17f, 11f, combatEnv);
        uint reticleColor = combatEnv > 0.15f
            ? ScaleAlpha(X, 0.45f + 0.55f * combatEnv)
            : Ghost;

        // Four target-lock corner ticks + inner ring + center lock dot.
        Circle(center, lockRadius * 0.68f, reticleColor);
        for (int i = 0; i < 4; i++)
        {
            var d = Dir(i * 90f);
            Line(center + d * (lockRadius * 0.82f), center + d * (lockRadius + 4f), reticleColor, 1.5f);
        }
        Poly(
            [
                center + new Vector2(0f, -lockRadius),
                center + new Vector2(lockRadius, 0f),
                center + new Vector2(0f, lockRadius),
                center + new Vector2(-lockRadius, 0f),
                center + new Vector2(0f, -lockRadius),
            ],
            ScaleAlpha(reticleColor, 0.55f + 0.45f * combatEnv));
        Dot(center, 2.3f, combatEnv > 0.15f ? X : Ghost);

        if (combatEnv > 0.05f && t >= combatStart)
        {
            float pulse = ((t - combatStart) % 0.75f) / 0.75f;
            float ringR = 8f + 20f * pulse;
            float ringAlpha = (1f - pulse) * (1f - pulse) * 0.78f * combatEnv;
            draw.AddCircle(P(center), ringR * scale, ScaleAlpha(X, ringAlpha), 32, 1.4f * scale);
        }

        // Bottom timeline distinguishing out-of-combat vs active combat phase.
        var tlLeft = new Vector2(24f, 114f);
        var tlRight = new Vector2(200f, 114f);
        Line(tlLeft, tlRight, Ghost, 1f);
        Line(
            Vector2.Lerp(tlLeft, tlRight, combatStart / period),
            Vector2.Lerp(tlLeft, tlRight, combatEnd / period),
            X,
            2f);
        Dot(Vector2.Lerp(tlLeft, tlRight, t / period), 2.5f, Camera);
    }

    private static Vector2 EvaluateGaitOffset(float t, float scaleFactor, float softnessMs)
    {
        float takeoffFade = Smooth((t - (ImmersiveJumpStart - 0.14f)) / 0.14f);
        float resumeFade = Smooth((t - (ImmersiveLandTime + 0.18f)) / 0.22f);
        float runWeight = 1f - takeoffFade * (1f - resumeFade);

        float strideAngle = t * (3f * MathF.Tau / ImmersiveOverviewPeriod);
        float freqRatio = 0.55f * (softnessMs / ImmersiveMotionDefaults.DefaultSoftnessMs);
        float filterGain = 1.30f / (1f + freqRatio * freqRatio);
        float phaseLag = 2f * MathF.Atan(freqRatio);

        float bob = MathF.Sin(2f * strideAngle - phaseLag) * filterGain * runWeight;
        float sway = MathF.Sin(strideAngle - phaseLag * 0.5f) * filterGain * runWeight;

        float takeoff = WrappedPulse(t, ImmersiveJumpStart, ImmersiveOverviewPeriod, 0.22f, softnessMs, 0.22f);
        float land = WrappedPulse(t, ImmersiveLandTime, ImmersiveOverviewPeriod, 0.13f, softnessMs, 0.24f);

        var raw = new Vector2(1.4f * sway, 2.3f * bob - 1.9f * takeoff + 6.4f * land) * scaleFactor;
        return SoftClampOffset(raw, 11.5f);
    }

    private static Vector2 EvaluateSkillOffset(float t, float scaleFactor, float softnessMs, bool skillsOn)
    {
        if (!skillsOn)
        {
            float idleBob = 0.65f * MathF.Sin(t * (MathF.Tau / ImmersiveOverviewPeriod));
            return new Vector2(0f, idleBob * MathF.Min(1f, scaleFactor));
        }

        float charge = Smooth((t - 0.12f) / 0.84f) * (1f - Smooth((t - ImmersiveSkillReleaseTime) / 0.08f));
        float impact = WrappedPulse(t, ImmersiveSkillReleaseTime, ImmersiveOverviewPeriod, 0.16f, softnessMs, 0.26f);
        var raw = new Vector2(-1.7f * impact, -3.0f * charge + 7.4f * impact) * scaleFactor;
        return SoftClampOffset(raw, 11.5f);
    }

    private static Vector2 EvaluateShoulderOffset(float t, float period, float scaleFactor, float softnessMs)
    {
        float strideAngle = t * (2f * MathF.Tau / period);
        float freqRatio = 0.52f * (softnessMs / ImmersiveMotionDefaults.DefaultSoftnessMs);
        float filterGain = 1.27f / (1f + freqRatio * freqRatio);
        float phaseLag = 2f * MathF.Atan(freqRatio);

        float bob = MathF.Sin(2f * strideAngle - phaseLag) * filterGain;
        float sway = MathF.Sin(strideAngle - phaseLag * 0.5f) * filterGain;
        float microLand = WrappedPulse(t, 1.85f, period, 0.12f, softnessMs, 0.22f);

        var raw = new Vector2(1.6f * sway, 2.4f * bob + 4.8f * microLand) * scaleFactor;
        return SoftClampOffset(raw, 8.5f);
    }

    private void ViewFrame(Vector2 center, float width, float height, uint color, float thickness = 1.5f, bool corners = false)
    {
        var half = new Vector2(width * 0.5f, height * 0.5f);
        var min = center - half;
        var max = center + half;
        draw.AddRect(P(min), P(max), color, 1.5f * scale, ImDrawFlags.None, thickness * scale);
        if (!corners) return;

        float leg = MathF.Min(6f, MathF.Min(width, height) * 0.22f);
        float cornerW = (thickness + 0.55f) * scale;
        draw.AddLine(P(min), P(min + new Vector2(leg, 0f)), color, cornerW);
        draw.AddLine(P(min), P(min + new Vector2(0f, leg)), color, cornerW);
        draw.AddLine(P(new(max.X, min.Y)), P(new(max.X - leg, min.Y)), color, cornerW);
        draw.AddLine(P(new(max.X, min.Y)), P(new(max.X, min.Y + leg)), color, cornerW);
        draw.AddLine(P(new(min.X, max.Y)), P(new(min.X + leg, max.Y)), color, cornerW);
        draw.AddLine(P(new(min.X, max.Y)), P(new(min.X, max.Y - leg)), color, cornerW);
        draw.AddLine(P(max), P(max - new Vector2(leg, 0f)), color, cornerW);
        draw.AddLine(P(max), P(max - new Vector2(0f, leg)), color, cornerW);
    }

    private void SmallLabel(Vector2 at, string text, uint color, float fontSize = 11f) =>
        draw.AddText(ImGui.GetFont(), MathF.Max(1f, fontSize * scale), P(at), color, text);

    private static float WrapTime(double seconds, double period)
    {
        if (!double.IsFinite(seconds) || period <= 0) return 0f;
        var wrapped = seconds % period;
        if (wrapped < 0) wrapped += period;
        return (float)wrapped;
    }

    private static ImmersiveMotionStyle SafeStyle(ImmersiveMotionStyle style) =>
        Enum.IsDefined(style) ? style : ImmersiveMotionStyle.Natural;

    private static string StyleMultiplierTag(ImmersiveMotionStyle style) => style switch
    {
        ImmersiveMotionStyle.Gentle => "0.55x",
        ImmersiveMotionStyle.Strong => "1.8x",
        _ => "1.0x",
    };

    private static float SafeStrength(float raw) =>
        float.IsFinite(raw)
            ? Math.Clamp(raw, ImmersiveMotionDefaults.MinStrengthPercent, ImmersiveMotionDefaults.MaxStrengthPercent) / 100f
            : ImmersiveMotionDefaults.DefaultStrengthPercent / 100f;

    private static float SafeSoftnessMs(float raw) =>
        float.IsFinite(raw)
            ? Math.Clamp(raw, ImmersiveMotionDefaults.MinSoftnessMs, ImmersiveMotionDefaults.MaxSoftnessMs)
            : ImmersiveMotionDefaults.DefaultSoftnessMs;

    private static float CriticallyDampedStep(float t, float t95)
    {
        if (t <= 0f) return 0f;
        if (t95 <= 0.001f) return 1f;
        float s = ImmersiveCameraMotion.CriticallyDampedT95Factor * t / t95;
        if (s > 25f) return 1f;
        return 1f - (1f + s) * MathF.Exp(-s);
    }

    private static float CriticallyDampedPulse(float t, float pulseWidth, float softnessMs, float baseT95)
    {
        float t95 = baseT95 * (SafeSoftnessMs(softnessMs) / ImmersiveMotionDefaults.DefaultSoftnessMs);
        return CriticallyDampedStep(t, t95) - CriticallyDampedStep(t - pulseWidth, t95);
    }

    private static float WrappedPulse(float t, float startTime, float period, float pulseWidth, float softnessMs, float baseT95)
    {
        float dt = t - startTime;
        if (dt < 0f) dt += period;
        return CriticallyDampedPulse(dt, pulseWidth, softnessMs, baseT95)
            + CriticallyDampedPulse(dt + period, pulseWidth, softnessMs, baseT95);
    }

    private static Vector2 SoftClampOffset(Vector2 value, float maxLength)
    {
        float len = value.Length();
        if (len <= 0.0001f || !float.IsFinite(len)) return Vector2.Zero;
        float knee = maxLength * 0.72f;
        if (len <= knee) return value;
        float span = maxLength - knee;
        float clamped = knee + span * MathF.Tanh((len - knee) / span);
        return value * (clamped / len);
    }

    private static uint ScaleAlpha(uint color, float factor)
    {
        uint baseAlpha = (color >> 24) & 0xffu;
        uint scaled = (uint)Math.Clamp((int)MathF.Round(baseAlpha * factor), 0, 255);
        return (color & 0x00ffffffu) | (scaled << 24);
    }
}
