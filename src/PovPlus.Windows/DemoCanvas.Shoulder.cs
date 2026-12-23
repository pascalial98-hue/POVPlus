using System;
using System.Numerics;

namespace PovPlus.Windows;

internal readonly partial struct DemoCanvas
{
    // Keep time controls in real seconds. The holds take the spare time in a
    // normal 2.6 s cycle; intentionally long user transitions extend the cycle.
    private static float Blend(double seconds, float enter, float exit, float delayIn = 0, float delayOut = 0, bool normalized = false)
    {
        float hold = Math.Max(.25f, (2.6f - enter - exit - delayIn - delayOut) / 2);
        float period = enter + exit + delayIn + delayOut + hold * 2;
        var t = normalized ? (float)(seconds % 2.6 / 2.6) * period : (float)(seconds % period);
        t -= hold + delayIn;
        if (t < 0) return 0;
        if (t < enter) return Smooth(t / enter);
        t -= enter + hold + delayOut;
        if (t < 0) return 1;
        return exit > 0 ? 1 - Smooth(t / exit) : 0;
    }

    private void Combat(Configuration c, DemoPart focus, double seconds)
    {
        var profile = c.WalkingShoulder;
        var combat = c.CombatShoulder;
        var basis = new Vector3(profile.Side, 1.55f + profile.Height, profile.Distance);
        var delta = new Vector3(combat.Side, combat.Height, combat.Distance);
        var target = basis + delta;
        var factory = basis + new Vector3(0, ShoulderCombatSettings.DefaultHeight, ShoulderCombatSettings.DefaultDistance);
        float near = Math.Min(basis.Z, Math.Min(target.Z, factory.Z));
        float far = Math.Max(basis.Z, Math.Max(target.Z, factory.Z));
        var scene = new FramingScene(origin, size, 5 * scale, .73f, .46f,
            Math.Max(1, Math.Max(Math.Abs(target.X), Math.Abs(basis.X))),
            Math.Min(basis.Y, Math.Min(target.Y, factory.Y)), Math.Max(basis.Y, Math.Max(target.Y, factory.Y)), near, far, false);
        scene.DrawStage(draw, 1, near, far, false);
        Vector2 Project(Vector3 pos) => scene.Project(pos);
        var start = Project(basis);
        var end = Project(target);
        var guide = start;
        for (int i = 0; i < 3; i++)
        {
            var next = guide + scene.Basis(i) * delta[i];
            var axis = i == 0 ? DemoPart.X : i == 1 ? DemoPart.Y : DemoPart.Z;
            var color = Ink(FramingScene.AxisColor(i), On(focus, axis));
            draw.AddLine(guide, next, color, 2 * scale);
            if (focus == axis) draw.AddLine(guide, guide + scene.HandleDirection(i) * 15 * scale, color, 1.5f * scale);
            guide = next;
        }
        draw.AddCircle(Project(factory), 6 * scale, Ghost, 24, 1.5f * scale);
        MainWindow.DrawCombatGhost(draw, start, end, 11 * scale);
        draw.AddCircleFilled(start, 5 * scale, SettingsTheme.Navigation, 20);
        draw.AddCircle(start, 5 * scale, Camera, 20, 1.5f * scale);
        var t = Blend(seconds, combat.EnterSeconds, combat.ExitSeconds);
        var moving = Vector2.Lerp(start, end, t);
        var hold = Math.Max(.25f, (2.6f - combat.EnterSeconds - combat.ExitSeconds) / 2);
        float duration = combat.EnterSeconds + combat.ExitSeconds + 2 * hold;
        if (focus is DemoPart.Enter or DemoPart.Exit or DemoPart.All)
            Timing((float)(seconds % duration), duration, focus == DemoPart.Exit ? 2 * hold + combat.EnterSeconds : hold, focus == DemoPart.Exit ? combat.ExitSeconds : combat.EnterSeconds);
        draw.AddRectFilled(moving - new Vector2(3.6f, 2.6f) * scale, moving + new Vector2(3.6f, 2.6f) * scale, Camera, scale);
    }

    private void Timing(float time, float duration, float start, float length)
    {
        var left = new Vector2(12, 120); var right = new Vector2(212, 120);
        Line(left, right, Ghost, 1);
        var a = Vector2.Lerp(left, right, start / duration);
        var b = Vector2.Lerp(left, right, (start + length) / duration);
        Line(a, b, Z, 2);
        Dot(Vector2.Lerp(left, right, time / duration), 2.5f, Camera);
    }

    private static Vector2 Path(float progress) => new(113 + 62 * MathF.Sin(progress * MathF.Tau),
        62 - 32 * MathF.Cos(progress * MathF.Tau));
    private static Vector2 Tangent(float progress) =>
        Vector2.Normalize(new Vector2(62 * MathF.Cos(progress * MathF.Tau), 32 * MathF.Sin(progress * MathF.Tau)));

    private void Motion(Configuration c, bool riding, bool speed, DemoPart focus, double seconds)
    {
        var p = riding ? c.Mounts.Current.MountedShoulder : c.WalkingShoulder;
        var d = riding ? Defaults.MountedShoulder : Defaults.WalkingShoulder;
        var enter = speed ? p.SpeedZoomEnterSeconds : 0;
        var exit = speed ? p.SpeedZoomExitSeconds : (riding ? p.RecoverySeconds : .42f);
        var movingTime = Math.Max(1.5f, enter + .42f);
        var cycle = Math.Max(2.6f, movingTime + exit + .18f);
        var t = (float)(seconds % 2.6 / 2.6) * cycle;
        var u = Math.Clamp(t / movingTime, 0, 1);
        // One lap ends at the starting pose. Velocity falls to zero while lag settles.
        var progress = Smooth(u);
        var actor = Path(progress); var tangent = Tangent(progress);
        for (int i = 1; i <= 45; i++) Line(Path((i - 1) / 45f), Path(i / 45f), 0x906e5840, 1);
        float settling = t < movingTime ? 1 : 1 - Smooth((t - movingTime) / Math.Max(.001f, exit));
        var envelope = t < movingTime ? Smooth(t / Math.Max(.001f, enter)) : settling;
        var lagDemand = settling * Math.Min(1, t / .28f);
        Vector2 CameraAt(ShoulderProfile profile)
        {
            var lag = speed ? 0 : lagDemand * Math.Min(profile.MaxLag * 28, profile.Lag * 64);
            var inertia = riding && !speed ? profile.TurnInertiaPercent * .0017f * lagDemand : 0;
            var trailing = Tangent(progress - inertia);
            var distance = 10 + (speed ? profile.SpeedZoomDistance * 11 * envelope : 0) + lag;
            return actor - trailing * distance + new Vector2(-tangent.Y, tangent.X) * 6;
        }
        var cam = CameraAt(p);
        Circle(CameraAt(d), 5, Ghost);
        Line(actor, cam, Ink(Z, focus != DemoPart.Vertical));
        var neutral = actor - 10 * tangent + new Vector2(-tangent.Y, tangent.X) * 6;
        if (focus is DemoPart.Lag or DemoPart.Distance or DemoPart.Recovery)
        {
            Cross(neutral, Ghost, 3);
            Line(neutral, cam, Z, 2.5f);
        }
        if (focus == DemoPart.Inertia)
        {
            var from = MathF.Atan2(tangent.X, -tangent.Y) / Rad;
            var deltaAngle = p.TurnInertiaPercent * .0017f * lagDemand * 360;
            Arc(actor, 16, from - 180 - deltaAngle, from - 180, X);
            Ray(actor, from - 180, 17, Ghost);
        }
        if (focus is DemoPart.Recovery or DemoPart.Exit) Timing(t, cycle, movingTime, exit);
        if (focus == DemoPart.Enter) Timing(t, cycle, 0, enter);
        var facing = MathF.Atan2(tangent.X, -tangent.Y) / Rad;
        Cone(cam, facing, 20, 12, Ink(Camera, focus != DemoPart.Vertical));
        Dot(cam, 2.7f, Camera); Circle(actor, 5, Head); Ray(actor, facing, 9, Head);
        // Side elevation inset makes vertical lag visible even in a plan view.
        if (focus is DemoPart.All or DemoPart.Vertical)
        {
            var bottom = new Vector2(22, 111);
            var crest = 12 * MathF.Sin(progress * MathF.Tau);
            var behind = 12 * MathF.Sin((progress - .15f * lagDemand) * MathF.Tau);
            var cameraHeight = float.Lerp(crest, behind, p.VerticalLagPercent / 100 * Math.Min(1, p.Lag * 6) * Math.Min(1, p.MaxLag * 5));
            Line(bottom, bottom + new Vector2(43, 0), Ghost, 1);
            Dot(bottom + new Vector2(29, -9 - crest), 3, Head);
            Dot(bottom + new Vector2(12, -9 - cameraHeight), 3, Camera);
            Text(new(10, 91), "Y", Y);
        }
    }

    private void FlightFraming(MountProfile c, DemoPart focus, double seconds)
    {
        var duration = ShoulderRig.Bound(c.ShoulderFlightFramingSeconds, ShoulderFlightFraming.MinSeconds,
            ShoulderFlightFraming.MaxSeconds, ShoulderFlightFraming.DefaultSeconds);
        var leg = 1.8f * duration + 0.35f;
        var time = (float)(seconds % (4 * leg));
        var index = (int)(time / leg) % 4;
        var elapsed = time % leg;
        ReadOnlySpan<Vector2> path = [Vector2.UnitX, -Vector2.UnitX, -Vector2.UnitY, Vector2.UnitY];
        var from = path[(index + 3) % 4];
        var to = path[index];
        if (focus is DemoPart.X or DemoPart.Y or DemoPart.Inertia or DemoPart.Recovery)
        {
            to = (focus == DemoPart.Y ? Vector2.UnitY : Vector2.UnitX) * (index % 2 == 0 ? 1 : -1);
            from = -to;
        }
        if (focus is DemoPart.Vertical or DemoPart.Distance) from = to = Vector2.Zero;
        var center = new Vector2(112, 64);
        var size = new Vector2(178, 96);
        Frame(center, size.X, size.Y, 0, Ghost);
        var direction = Vector2.Lerp(from, to, Smooth(elapsed / (0.25f + duration * 0.25f)));
        var settings = c.FlightComposition;
        var factor = new Vector2(-size.X, size.Y);
        var pulse = Pulse(elapsed / leg);
        var rider = center + factor * ShoulderFlightFraming.Preview(from, to, settings, elapsed);
        var guide = center + factor * ShoulderFlightFraming.Preview(from, to, Defaults.Mounts.Shared.FlightComposition, elapsed);
        if (focus == DemoPart.Vertical)
        {
            rider = Vector2.Lerp(center, rider, pulse);
            Line(new(27, guide.Y), new(197, guide.Y), Ghost, 1);
        }
        if (focus is DemoPart.All or DemoPart.Inertia or DemoPart.Distance)
        {
            // The horizon moves first. The fixed center mark makes the slower
            // change of rider position and the changing scale easy to compare.
            var horizon = center + factor * direction * settings.Aim * .0015f - new Vector2(0, 10);
            var scale = 1 / (1 + settings.Pullback * pulse);
            Line(new(27, horizon.Y), new(197, horizon.Y), Ghost);
            Poly([horizon + new Vector2(-14, 0) * scale, horizon - new Vector2(0, 12) * scale,
                horizon + new Vector2(14, 0) * scale], Camera);
        }
        var radius = focus is DemoPart.Distance or DemoPart.All ? 9 / (1 + settings.Pullback * pulse) : 6;
        Circle(guide, 6, Ghost);
        Circle(rider, radius, Head);
        var bank = direction.X * pulse * 38 * Rad;
        var wings = new Vector2(MathF.Cos(bank), MathF.Sin(bank)) * (radius * 2);
        Line(rider - wings, rider + wings, Head);
        if (c.ShoulderFlightReticle != FlightReticleMode.Off)
            MainWindow.DrawBankMark(draw, P(center), scale * .43f, 1, bank);
    }

    private void ThirdPerson(Configuration c, double seconds)
    {
        var release = ShoulderRig.Bound(c.ThirdPersonReturnSeconds, ThirdPersonFraming.MinReturn,
            ThirdPersonFraming.MaxReturn, ThirdPersonFraming.DefaultReturn);
        var shift = ShoulderRig.Bound(c.ThirdPersonLeadPercent, 0, ThirdPersonFraming.MaxPercent, ThirdPersonFraming.DefaultPercent);
        var leg = 0.75f + release;
        var time = (float)(seconds % (2 * leg));
        var sign = time < leg ? 1 : -1;
        time %= leg;
        var bend = sign * Smooth(time / .32f) * (1 - Smooth((time - .55f) / .26f));
        var lead = sign * Smooth(time / .32f) * (1 - Smooth((time - .55f) / release));
        var x = 112 - 1.88f * lead * shift;
        Frame(new(112, 64), 188, 102, 0, Ghost);
        Cross(new(112, 32), Camera, 4);
        // Bend the road toward the open side of the frame while the runner
        // stays centered on the lane. The dashed marker shows neutral framing.
        for (int i = 0; i < 18; i++)
        {
            float a = i / 18f, b = (i + 1) / 18f;
            var start = new Vector2(x + bend * 54 * a * a, 110 - 68 * a);
            var end = new Vector2(x + bend * 54 * b * b, 110 - 68 * b);
            var r0 = new Vector2(64 - a * 50, 0);
            var r1 = new Vector2(64 - b * 50, 0);
            Line(start - r0, end - r1, Ghost);
            Line(start + r0, end + r1, Ghost);
            if (i % 3 == 0) Line(new(112, start.Y), new(112, end.Y), Ghost, 1);
        }
        var hip = new Vector2(x, 89);
        var neck = hip + new Vector2(bend * 3, -14);
        var stride = MathF.Sin((float)(seconds % 1) * MathF.Tau * 2) * 3;
        Dot(neck - new Vector2(0, 7), 4, Head);
        Line(neck, hip, Head, 3);
        Poly([neck + new Vector2(-8, 8 + stride), neck, neck + new Vector2(8, 8 - stride)], Head);
        Poly([hip + new Vector2(-5, 10 - stride), hip, hip + new Vector2(5, 10 + stride)], Head);
    }

    private void Flight(MountProfile c, bool glide, DemoPart focus, double seconds)
    {
        var phase = (float)(seconds % 2.6 / 2.6);
        var wave = MathF.Sin(phase * MathF.Tau);
        float boost = glide ? Blend(seconds, c.ShoulderGlideEnterSeconds, c.ShoulderGlideExitSeconds,
            c.ShoulderGlideEnterDelay, c.ShoulderGlideExitDelay, normalized: true) : 0;
        if (glide && focus is DemoPart.Enter or DemoPart.Exit or DemoPart.EnterDelay or DemoPart.ExitDelay)
        {
            float a = c.ShoulderGlideEnterDelay, b = c.ShoulderGlideEnterSeconds, d = c.ShoulderGlideExitDelay, e = c.ShoulderGlideExitSeconds;
            float hold = Math.Max(.25f, (2.6f - a - b - d - e) / 2);
            float cycle = a + b + d + e + 2 * hold;
            var (start, length) = focus switch
            {
                DemoPart.EnterDelay => (hold, a),
                DemoPart.Enter => (hold + a, b),
                DemoPart.ExitDelay => (2 * hold + a + b, d),
                _ => (2 * hold + a + b + d, e)
            };
            Timing((float)(seconds % 2.6 / 2.6) * cycle, cycle, start, length);
        }
        float bank = glide ? 0 : c.ShoulderFlightBankDegrees * Rad * wave;
        float sway = glide ? 0 : c.ShoulderFlightSwayPercent * .10f * MathF.Sin(phase * MathF.Tau * 2);
        if (!glide) sway += c.ShoulderFlightWeatherPercent * .055f * MathF.Sin(phase * MathF.Tau * 3);
        if (focus == DemoPart.Roll) sway = 0;
        if (focus is DemoPart.Weather or DemoPart.Sway) bank = 0;
        if (focus == DemoPart.Weather) sway = c.ShoulderFlightWeatherPercent * .055f * MathF.Sin(phase * MathF.Tau * 3);
        if (focus == DemoPart.Sway) sway = c.ShoulderFlightSwayPercent * .10f * MathF.Sin(phase * MathF.Tau * 2);
        var center = new Vector2(103, 62 + sway);
        var bankInk = Ink(Camera, focus != DemoPart.Sway && focus != DemoPart.Weather);
        var defaultSway = glide || focus is DemoPart.Roll or DemoPart.Weather ? 0 : Defaults.ShoulderFlightSwayPercent * .10f * MathF.Sin(phase * MathF.Tau * 2);
        var defaultBank = glide || focus is DemoPart.Sway or DemoPart.Weather ? 0 : Defaults.ShoulderFlightBankDegrees * Rad * wave;
        Frame(new(103, 62 + defaultSway), 124, 61, defaultBank, Ghost);
        Frame(center, 124, 61, bank, bankInk);
        float zoom = 1 / (1 + boost * c.ShoulderGlideFovDegrees / 65);
        Vector2 Landscape(float x, float y) => center + Rotate(new Vector2(x * zoom, y * zoom), bank);
        Poly([Landscape(-50, 9), Landscape(-32, -8), Landscape(-16, 7), Landscape(2, -16), Landscape(24, 6), Landscape(44, -3), Landscape(53, 8)], Head);
        Line(Landscape(-53, 13), Landscape(53, 13), Ink(Y, focus != DemoPart.Roll));
        Cross(center, Camera, 3);
        if (glide)
        {
            Cone(new(189, 84), 0, 15 + Defaults.ShoulderGlideFovDegrees / 2, 31, Ghost);
            Cone(new(189, 84), 0, 15 + boost * c.ShoulderGlideFovDegrees / 2, 31, Z);
        }
        else
        {
            Line(new(192, 45), new(192, 79), Ink(Y, focus != DemoPart.Roll));
            Dot(new(192, 62 + sway), 3, Ink(Camera, focus != DemoPart.Roll));
        }
    }
}
