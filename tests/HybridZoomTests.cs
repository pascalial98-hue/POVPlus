using System.Numerics;
using PovPlus;

internal static partial class Program
{
    private static void TestHybridZoom()
    {
        const PovPerspective first = PovPerspective.FirstPerson, shoulder = PovPerspective.Shoulder,
            third = PovPerspective.ThirdPerson;

        TestZoomGuard();
        TestGamepadZoom();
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
        Check(Step(third, 10, 1.5f) == new HybridZoom.Switch(shoulder, 4),
            "One large input cannot skip the shoulder interval");
        Check(Step(third, 2.5f, 2) == new HybridZoom.Switch(shoulder, 2.5f),
            "Starting in a close third person view never jumps outward to the far stop");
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
                Near(sample.HeldDistance(change.Value, 1.5f, 20), held), "Guard holds the first step at " + view);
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
