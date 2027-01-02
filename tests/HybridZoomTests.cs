using System.Numerics;
using PovPlus;

internal static partial class Program
{
    private static void TestHybridZoom()
    {
        const PovPerspective first = PovPerspective.FirstPerson, shoulder = PovPerspective.Shoulder,
            third = PovPerspective.ThirdPerson;

        TestZoomGuard();
        TestShoulderZoomStop();
        TestGamepadZoom();
        TestHybridFraming();
        TestPerspectiveIndicator();

        static HybridZoom.Switch? Step(PovPerspective view, float before, float after,
            bool include = true, bool outward = false, float? selected = null,
            float min = 1.5f, float max = 4, float nativeMin = 1.5f, float nativeMax = 20,
            float fov = .78f) =>
            new HybridZoom(view, before, .78f, selected ?? before, outward, 1)
                .Resolve(include, after, fov, nativeMin, nativeMax, ShoulderZoom.Range(min, max, true));

        Check(Step(first, 0, 0) == null, "Inward at first person stays there");
        Check(Step(first, 0, 0, outward: true) == new HybridZoom.Switch(shoulder, 1.5f),
            "First outward notch enters at the near shoulder stop even without native movement");
        Check(Step(shoulder, 1.5f, 2) == null && Step(shoulder, 3.5f, 4) == null &&
              Step(shoulder, 4, 4.5f) == new HybridZoom.Switch(third, 4.5f),
            "Shoulder owns both endpoints and passes outward overshoot to third person");
        Check(Step(third, 17, 16) == null && Step(third, 4.5f, 4) == new HybridZoom.Switch(shoulder, 4) &&
              Step(shoulder, 2, 1.5f) == null && Step(shoulder, 1.5f, 1.5f)?.To == first,
            "Reverse path from a long orbit to the first-person boundary");
        Check(Step(third, 10, 1.5f) == new HybridZoom.Switch(shoulder, 1.5f),
            "One large input uses the whole interval but cannot skip the shoulder view");
        Check(Step(third, 2.5f, 2) == new HybridZoom.Switch(shoulder, 2),
            "Starting in a close third person view still consumes the inward notch");
        Check(Step(third, 4.2f, 3.7f) == new HybridZoom.Switch(shoulder, 3.7f) &&
              Step(shoulder, 3.7f, 4.2f) == new HybridZoom.Switch(third, 4.2f),
            "Crossing and reversing the same notch keeps its full travel in both directions");
        Check(Step(third, 2, 2, fov: .72f)?.To == shoulder && Step(third, 2, 2, fov: .82f) == null,
            "Optical zoom direction at close range");
        Check(Step(third, 2.5f, 2.5f) == null && Step(shoulder, 4, 4, outward: true) == null,
            "Wheel not consumed by the native camera does not change views away from native stops");
        Check(Step(shoulder, 4, 3.75f, outward: true) == null &&
              Step(shoulder, 4, 4.2f, outward: false)?.To == third,
            "Native movement beats the physical sign for reverse zoom");
        Check(Step(shoulder, 7, 7.5f, selected: 4) == new HybridZoom.Switch(third, 7.5f)
              && Step(shoulder, 6, 6.5f, selected: 3) == null && Step(shoulder, 4.5f, 4.25f, selected: 1.5f)?.To == first,
            "Temporary pullback leaves base boundaries intact and never reverses outward zoom");
        Check(Step(shoulder, 20, 20, outward: true, max: 20) == new HybridZoom.Switch(third, 20),
            "Fixed native ceiling still allows the last view");
        Check(Step(first, 0, 0, outward: true, min: .25f, max: .25f) == new HybridZoom.Switch(shoulder, .25f)
              && Step(shoulder, .25f, .65f, min: .25f, max: .25f, nativeMin: .25f)?.To == third
              && Step(third, 1.9f, 1.5f, min: .25f, max: .25f) == new HybridZoom.Switch(shoulder, .25f),
            "Single-distance shoulder profiles below the ordinary floor are reachable both ways");
        Check(Step(third, 14, 13, max: 13) == new HybridZoom.Switch(shoulder, 13)
              && Step(third, 14, 13, max: 4) == null, "Mount-specific and walking ranges stay independent");
        Check(Step(shoulder, 1.6f, 1.2f, nativeMin: .5f)?.To == first,
            "Overshooting a custom inner bound immediately enters first person");
        Check(Step(third, float.NaN, 3) == null && Step(first, 0, 0, outward: true, nativeMax: 0) == null,
            "Invalid camera states cannot select a view");

        foreach (float max in new[] { .25f, 4, 7, 20 })
        {
            Check(Step(first, 0, 0, false, true, max: max) == new HybridZoom.Switch(third, 1.5f)
                  && Step(third, 6, 3, false, max: max) == null &&
                  Step(third, 2, 1.5f, false, max: max)?.To == first,
                "Without the shoulder cycle, hybrid mode has exactly two stops");
        }

        Check(Step(first, 0, 0, false, true, nativeMin: 0)?.Distance == .25f
              && Step(third, .25f, 0, false, nativeMin: 0) == new HybridZoom.Switch(first, .25f),
            "A zero orbit floor retains a usable two-view return distance");
        Check(Step(third, 1.5f, 1.25f, min: 3, max: 6, nativeMin: .5f) == new HybridZoom.Switch(shoulder, 3),
            "An unusually close manual orbit enters at the closest legal shoulder position");

        var zoom = new ShoulderZoom();
        zoom.Begin(9, 2.3f, boundary: 4);
        var entry = zoom.Update(9, 1.5f, 20, 1.5f, 4, 1);
        zoom.ObserveProfile(2.3f, true);
        Check(zoom.BoundaryEntry && !zoom.Scrolled && Near(entry, 4), "An entry is not a saved zoom edit");
        zoom.Update(3.75f, 1.5f, 20, 1.5f, 4, 1);
        Check(!zoom.BoundaryEntry && zoom.Scrolled && Near(zoom.Selected, 3.75f), "First in-range step resumes normal memory");
        zoom.Begin(6, 2.3f, boundary: 1.5f);
        zoom.ObserveProfile(3, true);
        Check(!zoom.BoundaryEntry, "Explicit profile edits override the boundary");
        zoom.Begin(6, 2.3f, boundary: 1.5f);
        zoom.ObserveProfile(2.3f, false);
        Check(!zoom.BoundaryEntry, "Turning off hybrid releases the boundary");

        var cycle = new ShoulderCycle();
        cycle.Configure(true, true, true);
        cycle.CompleteMountSwitch(third, 15, true);
        cycle.CompleteZoomSwitch(2, third);
        Check(!cycle.Active && !cycle.Automatic && !cycle.EntryZoom.Active && cycle.MountTarget(3, true, third) == null
              && cycle.MountTarget(4, false, third) == null, "A wheel switch cancels the automatic return for this ride");
        cycle.CompleteMovementSwitch(shoulder);
        cycle.CompleteZoomSwitch(5, third);
        cycle.CompleteZoomSwitch(6, shoulder);
        Check(cycle.Active && !cycle.MovementAutomatic && !cycle.AllowToggle(6, true) && cycle.Active,
            "Manual shoulder selection is not a movement entry or a second toggle");
        for (uint frame = 7; frame < 120; ++frame)
            Check(cycle.MovementTarget(frame, 1, Vector3.Zero, 1f / 60, false, false, false) == null,
                "Stopping does not undo the wheel selection");
        Check(cycle.AllowToggle(120, true) && !cycle.Active, "Normal key cycle is still available after the wheel");
    }

    private static void TestHybridFraming()
    {
        const float duration = 1.2f;
        var fullPan = new Vector3(.46f, .12f, 0);
        var fullSeat = new Vector3(.03f, 1.2f, -.1f);
        var framing = new HybridFramingBlend();
        Vector3 seat = default, pan = default;

        void Frame(uint tick, double now, bool shoulder, Vector3 root, float yaw = 0, nint actor = 1)
        {
            seat = shoulder ? fullSeat : default;
            pan = shoulder ? Vector3.Transform(fullPan, Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw)) : default;
            framing.Apply(tick, now, actor, root, shoulder, yaw, ref seat, ref pan);
        }

        foreach (var fps in new[] { 15, 30, 60, 120, 240 })
        foreach (var inward in new[] { false, true })
        {
            framing = default;
            Frame(0, 0, !inward, default);
            framing.Start(1, 1, default, inward, duration);
            var previous = 0f;
            var frames = (uint)Math.Round(fps * duration);
            for (uint i = 0; i <= frames; i++)
            {
                var t = (float)i / frames;
                var root = new Vector3(t * 9, t * 5, -2 * t);
                var yaw = FirstPersonMath.Wrap(3 + t * 2);
                var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw);
                var now = 100 + (double)i * duration / frames;
                Frame(i + 1, now, inward, root, yaw);
                var w = framing.Weight;
                Check(w >= previous && w <= 1 && (i != 0 || w == 0), "Smooth zoom blend is monotone and begins at the source");
                var expected = inward ? w : 1 - w;
                Check(Vector3.Distance(seat, fullSeat * expected) < .0001f &&
                      Vector3.Distance(pan, Vector3.Transform(fullPan, turn) * expected) < .0001f,
                    "Riding height follows the root while the shoulder follows a live yaw across the seam");
                if (i == 1 || i == frames)
                    Check(w - previous < 11f / (frames * frames * frames), "Framing has flat takeoff and arrival");
                if (i == frames / 2) Check(Near(w, .5f), "Both directions use the configured duration");
                var previousPan = pan;
                Frame(i + 1, now, inward, root, yaw);
                Check(pan == previousPan && w == framing.Weight, "Duplicate pivot queries are idempotent");
                previous = w;
            }
            Frame(frames + 2, 100 + duration + .001, inward, new(9, 5, -2));
            Check(!framing.Active && framing.Weight == 1 && pan == (inward ? fullPan : default),
                "The native target is fully released at the deadline");
        }

        framing = default;
        framing.Start(1, 1, default, true, 1);
        Frame(1, 0, true, default);
        Frame(2, .4999, true, default);
        var before = pan;
        Frame(3, .5, true, default);
        var visible = pan;
        var oldSeat = seat;
        framing.Start(4, 1, default, false, 1);
        Frame(4, .5, false, default);
        Check(pan == visible && seat == oldSeat, "Early reversal starts at the visible shoulder, including the mount");
        Frame(5, .5001, false, default);
        Check(Vector3.Distance((pan - visible) * 10000, (visible - before) * 10000) < .005f,
            "A reversal preserves the framing velocity, without stopping first");
        for (uint tick = 6; tick < 606; tick++)
        {
            var inward = (tick / 6) % 2 == 1;
            if (tick % 6 == 0) framing.Start(tick, 1, default, inward, duration);
            Frame(tick, 1 + tick / 60d, inward, default);
            Check(pan.X >= 0 && pan.X <= fullPan.X && seat.Y >= 0 && seat.Y <= fullSeat.Y,
                "Repeated zoom reversals do not build motion or drift outside the framing interval");
        }
        Frame(606, 12, false, new(100, 1, 1));
        Check(!framing.Active && pan == Vector3.Zero, "Teleport discards the previous pivot");
        framing.Start(607, 1, default, true, duration);
        Frame(607, 13, true, default, actor: 2);
        Check(!framing.Active && pan == fullPan, "Never inherit another actor's transition");
        framing.Start(608, 2, default, false, 0);
        Frame(608, 14, false, default, actor: 2);
        Check(!framing.Active && framing.Weight == 1 && pan == Vector3.Zero, "Zero seconds keeps immediate switching");

        framing = default;
        framing.Start(1, 1, default, true, .02f);
        Frame(1, 2, true, default);
        Frame(4, 2.01, true, default);
        Check(framing.Active && Near(framing.Weight, .5f), "Missed render callbacks use elapsed time");
        framing.Start(5, 1, default, false, 3);
        Frame(5, 2.01, false, default);
        Frame(6, 2.43, false, default);
        Check(pan.X > 0 && pan.X <= fullPan.X, "Changing duration during reversal cannot amplify momentum");

        // Rolling all the way out in one gesture must not restart the head route.
        var route = new ShoulderPerspectiveBlend();
        var fp = new Vector3(0, 1.5f, 0);
        route.Start(PovPerspective.FirstPerson, PovPerspective.Shoulder, 1, default, fp, fp + Vector3.UnitZ, 0, 1);
        Vector3 Advance(double now)
        {
            var pivot = fp;
            var eye = pivot - Vector3.UnitZ * 4;
            route.Apply(now, default, null, ref eye, ref pivot);
            return eye;
        }
        Advance(20);
        var onRoute = Advance(20.5);
        route.ContinueOrbit(PovPerspective.Shoulder, PovPerspective.ThirdPerson);
        Check(route.ActiveFor(PovPerspective.ThirdPerson) && Advance(20.5) == onRoute,
            "Entering third person partway through the first-person exit keeps the same visible pose");
        route.ContinueOrbit(PovPerspective.ThirdPerson, PovPerspective.Shoulder);
        Check(route.ActiveFor(PovPerspective.Shoulder) && Advance(21) == fp - Vector3.UnitZ * 4 && !route.Active,
            "Even two external switches during one head route keep the original deadline");

        var sample = new HybridZoom(PovPerspective.ThirdPerson, 4.04f, .78f, 0, false, 1, Gamepad: true);
        var step = sample.Resolve(true, 3.97f, .78f, 1.5f, 20, (1.5f, 4))!.Value;
        Check(Near(step.Distance, 3.97f) && Near(sample.HeldDistance(step, 1.5f, 20, 4), 4),
            "Stick input crosses with full travel but the guard still waits at the actual limit");
        var zoom = new ShoulderZoom();
        zoom.Begin(3.97f, 2.2f, boundary: step.Distance);
        Check(Near(zoom.Update(3.97f, 1.5f, 20, 1.5f, 4, 1), 3.97f) && zoom.BoundaryEntry &&
              Near(zoom.Update(3.90f, 1.5f, 20, 1.5f, 4, 1), 3.90f) && !zoom.BoundaryEntry,
            "No extra ease, swallowed stick tick or profile write on entry");
    }

    private static void TestShoulderZoomStop()
    {
        const PovPerspective first = PovPerspective.FirstPerson, shoulder = PovPerspective.Shoulder,
            third = PovPerspective.ThirdPerson;
        foreach (var pad in new[] { false, true })
        {
            var stop = new ShoulderZoomStop();
            var guard = new ZoomGuard();
            uint frame = 0;
            PovPerspective? Step(long now, float before, float after, PovPerspective from = shoulder,
                bool confirm = false, float max = 4, float offset = 0)
            {
                var input = new HybridZoom(from, before, .78f, before - offset, after > before, ++frame, pad);
                var change = input.Resolve(true, after, .78f, 1.5f, 20, (1.5f, max));
                if (stop.BlocksFirstPerson(input, change, after, 1.5f, 1.5f, now))
                {
                    guard = default;
                    return null;
                }
                if (confirm && !guard.Record(input, true, false, now, change)) return null;
                if (change?.To == shoulder && from == third) stop.Approach(pad, now);
                return change?.To;
            }

            Check(Step(0, 1.5f, 1.5f) == first, "An intentional gesture starting at the near stop is allowed");
            Check(Step(100, 16, 3.8f, third) == shoulder && Step(200, 3.8f, 1.5f) == null,
                "An inward sweep enters shoulder and reaches its minimum");
            for (int ms = 300; ms <= 2300; ms += 100)
                Check(Step(ms, 1.5f, 1.5f, confirm: true) == null, "Holding inward cannot pre-confirm first person");
            if (pad)
            {
                Check(Step(3000, 1.5f, 1.5f) == null, "Elapsed time alone does not release a held stick");
                stop.ReleasePad();
                guard.ReleasePad();
            }
            else
            {
                stop.ReleasePad();
                Check(Step(2650, 1.5f, 1.5f) == null && Step(3000, 1.5f, 1.5f) == null,
                    "Each blocked notch renews the inclusive 350 ms interval independently of the pad");
            }
            Check(Step(3351, 1.5f, 1.5f, confirm: true) == null &&
                  (!pad || Step(3501, 1.5f, 1.5f, confirm: true) == null) &&
                  Step(3651, 1.5f, 1.5f, confirm: true) == first, "Only the fresh gesture counts for confirmation");

            stop = default;
            Check(Step(4000, 18, 1.5f, third, max: 1.5f) == shoulder &&
                  Step(4100, 1.5f, 1.5f, max: 1.5f) == null && Step(4200, 1.5f, 2, max: 1.5f) == third,
                "Even fixed-distance mounts stop on entry and permit immediate outward reversal");
            stop = default;
            Check(Step(5000, 3.7f, 3, offset: 2) == null && Step(5100, 3.5f, 3, offset: 2) == null,
                "A single overshoot from inside shoulder stops at the base minimum despite temporary pullback");
            if (pad) stop.ReleasePad();
            Check(Step(5451, 3.5f, 3, offset: 2) == first, "Releasing the gesture permits first person without confirmation");
        }
    }

    private static void TestZoomGuard()
    {
        const PovPerspective first = PovPerspective.FirstPerson, shoulder = PovPerspective.Shoulder,
            third = PovPerspective.ThirdPerson;
        var guard = new ZoomGuard();
        var tick = new HybridZoom(shoulder, 1.5f, .78f, 1.5f, false, 1);
        Check(!guard.Record(tick, true, false, 100) && !guard.Record(tick, true, false, 115),
            "An isolated notch or duplicate callback is never a gesture");
        Check(!guard.Record(tick with { Frame = 2 }, true, false, 451) &&
            guard.Record(tick with { Frame = 3 }, true, false, 801), "New pair needed after 350 ms");
        Check(!guard.Record(tick with { Frame = 4, Outward = true }, true, false, 820) &&
            !guard.Record(tick with { Frame = 5 }, true, false, 840), "Reversal starts a new gesture");
        Check(!guard.Record(tick with { Frame = 6 }, true, true, 850) &&
            !guard.Record(tick with { Frame = 7 }, false, true, 860) &&
            !guard.Record(tick with { Frame = 8, From = third }, false, true, 870),
            "Changing mount, cycle or perspective cannot carry over a notch");
        guard = default;
        var normal = tick with { Before = 2, Selected = 2 };
        Check(normal.Resolve(true, 1.5f, .78f, 1.5f, 20, (1.5f, 4)) == null &&
            !guard.Record(normal, true, false, 1000) && guard.Record(tick with { Frame = 2 }, true, false, 1100),
            "Scrolling up to the near stop already counts as the first input");

        foreach (var (view, before, after, outward, include, target, held) in new[]
        {
            (first, 0f, 0f, true, true, shoulder, 0f),
            (first, 0f, 0f, true, false, third, 0f),
            (third, 5f, 3f, false, true, shoulder, 4f),
            (third, 2f, 1.5f, false, true, shoulder, 2f),
            (third, 2f, 1.5f, false, false, first, 1.5f),
            (shoulder, 1.5f, 1.5f, false, true, first, 1.5f),
            (shoulder, 4f, 4.5f, true, true, third, 4f)
        })
        {
            guard = default;
            var sample = new HybridZoom(view, before, .78f, before, outward, 12);
            var change = sample.Resolve(include, after, .78f, 1.5f, 20, (1.5f, 4));
            Check(change?.To == target && !guard.Record(sample, include, false, 2000) &&
                Near(sample.HeldDistance(change.Value, 1.5f, 20, 4), held), "Guard holds the first step at " + view);
            Check(guard.Record(sample with { Frame = 13 }, include, false, 2200), "A second step confirms " + target);
        }
    }

    private static void TestGamepadZoom()
    {
        const PovPerspective first = PovPerspective.FirstPerson, shoulder = PovPerspective.Shoulder,
            third = PovPerspective.ThirdPerson;
        Check(HybridZoom.PadDirection(false, 99) == null && HybridZoom.PadDirection(false, -99) == null,
            "Ordinary camera look cannot change the view");
        Check(HybridZoom.PadDirection(true, 0) == null && HybridZoom.PadDirection(true, 14) == null &&
            HybridZoom.PadDirection(true, -14) == null, "A centered stick or small drift never arms a switch");
        Check(HybridZoom.PadDirection(true, 15) == false && HybridZoom.PadDirection(true, -15) == true,
            "Positive mapped camera Y zooms in, negative zooms out");

        foreach (var (view, before, after, outward, include, target) in new[]
        {
            (first, 0f, 0f, true, true, shoulder),
            (first, 0f, 0f, true, false, third),
            (third, 4f, 3.93f, false, true, shoulder),
            (third, 1.5f, 1.5f, false, false, first),
            (shoulder, 1.5f, 1.5f, false, true, first),
            (shoulder, 4f, 4.07f, true, true, third)
        })
        foreach (int fps in new[] { 15, 30, 60, 90, 144, 240 })
        {
            var guard = new ZoomGuard();
            for (uint i = 0; i <= Math.Ceiling(.30 * fps); i++)
            {
                var sample = new HybridZoom(view, before, .78f, before, outward, i, Gamepad: true);
                long time = 1000L * i / fps;
                var step = sample.Resolve(include, after, .78f, 1.5f, 20, (1.5f, 4));
                Check(step?.To == target, "Controller and wheel share the same switch order");
                Check(guard.Record(sample, include, false, time, step) == (time >= 300),
                    "Boundary dwell uses elapsed time, never number of samples");
            }
        }

        var g = new ZoomGuard();
        var edge = new HybridZoom(shoulder, 4, .78f, 4, true, 1, Gamepad: true);
        var stop = edge.Resolve(true, 4, .78f, 1.5f, 20, (1.5f, 4));
        Check(stop?.To == third, "Explicit pad zoom still works when the orbit is pinned at a custom stop");
        bool Hold(uint frame, long time) => g.Record(edge with { Frame = frame }, true, false, time, stop);
        for (uint i = 0; i < 20; i++)
        {
            var normal = edge with { Before = 2, Selected = 2, Frame = i };
            var step = normal.Resolve(true, 2.05f, .78f, 1.5f, 20, (1.5f, 4));
            Check(step == null && !g.Record(normal, true, false, i * 50, step), "Ordinary zoom time cannot pre-arm a switch");
        }
        Check(!Hold(20, 1000) && !Hold(21, 1150) && !Hold(22, 1299) && Hold(23, 1300),
            "First switch waits 300 ms after reaching the stop");
        g.ReleasePad();
        Check(!Hold(24, 1320) && !Hold(25, 1480), "Release resets the hold even between consecutive frames");
        Check(!Hold(27, 1640) && !Hold(28, 1840), "Unobserved frame cancels pending dwell");
        Check(!Hold(29, 2240) && !Hold(29, 2540), "A stall and duplicate callback do not confirm the hold");
        var reverse = edge with { Outward = false, Selected = 1.5f, Frame = 30 };
        Check(!g.Record(reverse, true, false, 2390, new HybridZoom.Switch(first)) && !Hold(31, 2540),
            "Reversing the stick restarts the hold");
        Check(!Hold(32, 2700) && !g.Record(edge with { Frame = 33 }, true, true, 2850, stop),
            "Switching to the mounted range clears the hold");
        var wheel = edge with { Gamepad = false, Frame = 34 };
        Check(!g.Record(wheel, true, true, 2900, stop), "A stick cannot count as a wheel notch");
        g.ReleasePad();
        Check(g.Record(wheel with { Frame = 35 }, true, true, 3000, stop),
            "No stick activity between two wheel notches preserves the wheel gesture");
        Check(!g.Record(edge with { Frame = 36 }, true, true, 3016, stop),
            "Wheel input cannot satisfy the gamepad hold");
        Check(!g.Record(edge with { Frame = 37 }, true, true, 3190, stop) &&
            !g.Record(edge with { Frame = 38 }, false, true, 3350, stop), "Changing the cycle resets dwell");
        Check((edge with { Before = 6.4f, Selected = 4 }).Resolve(true, 6.6f, .78f, 1.5f, 20, (1.5f, 4))
            == new HybridZoom.Switch(third, 6.6f), "Gamepad retains dynamic pullback on leaving shoulder view");
    }

    private static void TestPerspectiveIndicator()
    {
        var hud = new PerspectiveIndicator();
        hud.Observe(PovPerspective.ThirdPerson, 100);
        Check(hud.Opacity(100) == 0, "Opening the HUD is silent");
        hud.Observe(PovPerspective.Shoulder, 200);
        Check(hud.View == PovPerspective.Shoulder && hud.Opacity(200) == 1, "New camera is shown immediately");
        hud.Observe(PovPerspective.Shoulder, 1650);
        Check(Near(hud.Opacity(1650), .5f) && hud.Opacity(1800) == 0, "A stable view fades without retriggering");
        hud.Observe(PovPerspective.FirstPerson, 1900);
        hud.Observe(PovPerspective.ThirdPerson, 2010);
        Check(hud.View == PovPerspective.ThirdPerson && hud.Opacity(3320) > .9f && hud.Opacity(3610) == 0,
            "A rapid switch replaces the label and starts its own timer");
        hud.Observe(PovPerspective.FirstPerson, 4000);
        hud.Observe(null, 4150);
        Check(hud.View == null && hud.Opacity(4150) == 0, "Losing the world or disabling the HUD clears the notice");
        hud.Observe(PovPerspective.ThirdPerson, 4200);
        Check(hud.Opacity(4200) == 0, "A new baseline is silent after loading");
    }
}
