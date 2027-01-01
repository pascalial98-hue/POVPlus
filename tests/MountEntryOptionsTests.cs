using PovPlus;

internal static partial class Program
{
    private static void TestRideReturn()
    {
        const PovPerspective first = PovPerspective.FirstPerson, third = PovPerspective.ThirdPerson, shoulder = PovPerspective.Shoulder;
        const uint field = 150, duty = 350;
        var cycle = new ShoulderCycle();
        var zoom = new ShoulderZoom();
        void Start(PovPerspective from = third, bool inherit = false)
        {
            cycle.Reset();
            cycle.Configure(true, true);
            cycle.MountTarget(1, false, from, territory: field);
            Check(cycle.MountTarget(2, true, from, territory: field, mountId: 23) == shoulder, "New ride requests shoulder");
            cycle.CompleteMountSwitch(from, 15f, inherit, field, 23);
        }

        void Scroll()
        {
            // 7m at the far end of the mount wheel range, 2m temporary pullback.
            zoom.Begin(15, 7, true);
            var orbit = zoom.Update(15, 1, 20, 1, 7, 1, 2);
            cycle.RecordRideScroll(zoom);
            Check(!zoom.Scrolled && cycle.ReturnDistance(true) == null, "Entry clamping is not a wheel edit");
            zoom.Update(orbit + 1, 1, 20, 1, 7, 1, 2);
            cycle.RecordRideScroll(zoom);
            Check(!zoom.Scrolled && cycle.ReturnDistance(true) == null, "A blocked wheel step never moves the return orbit");
            orbit = zoom.Update(orbit - 2, 1, 20, 1, 7, 1, 2);
            cycle.RecordRideScroll(zoom);
            Check(zoom.Scrolled && Near(orbit, 7) && Near(zoom.Selected, 5), "Only the unshifted wheel choice counts");
            zoom.Update(orbit, 1, 20, 1, 7, 1, 0);
            cycle.RecordRideScroll(zoom);
            Check(!zoom.Scrolled, "Losing the speed offset is not wheel input");
        }

        foreach (var inherit in new[] { false, true })
        {
            Start(inherit: inherit);
            Scroll();
            Check(cycle.MountTarget(3, false, shoulder, territory: field) == third &&
                cycle.ReturnDistance(false) == null && cycle.ReturnDistance(true) == 5,
                "Optional wheel return is independent of entry inheritance and ignores temporary offsets");
            cycle.CompleteMountSwitch(shoulder);
            Check(cycle.ReturnDistance(true) == null, "No wheel distance leaks to later rides");
        }
        Start(first);
        Scroll();
        Check(cycle.ReturnDistance(true) == null, "First person owns its original return");
        Start();
        Scroll();
        cycle.AllowToggle(3, true);
        Check(cycle.ReturnDistance(true) == null, "A manual view change cancels the wheel return");
        Start();
        Scroll();
        cycle.SuspendMountDetection();
        cycle.MountTarget(3, true, shoulder, territory: field, mountId: 0);
        Check(cycle.ReturnDistance(true) == 5, "Pending identification does not clear a wheel edit");
        cycle.MountTarget(4, true, shoulder, territory: field, mountId: 42);
        Check(cycle.ReturnDistance(true) == null, "Changing mount clears the old ride's wheel edit");

        void EnterDuty(PovPerspective from)
        {
            Start(from);
            cycle.SuspendMountDetection();
            Check(cycle.MountTarget(3, false, shoulder, territory: duty, inDuty: true) == from, "Dismount normally inside duty");
            cycle.CompleteMountSwitch(shoulder);
            cycle.MountTarget(4, false, from, territory: duty, inDuty: true);
        }
        foreach (var from in new[] { first, third })
        {
            EnterDuty(from);
            cycle.SuspendMountDetection();
            cycle.SuspendMountDetection();
            Check(cycle.MountTarget(5, true, from, territory: field) == shoulder &&
                cycle.MountTarget(6, true, from, territory: field) == shoulder,
                "Mount restored before the first world frame still requests shoulder and waits for permission");
            cycle.CompleteMountSwitch(from, territory: field);
            Check(cycle.MountTarget(7, true, shoulder, territory: field) == null &&
                cycle.MountTarget(8, false, shoulder, territory: field) == from, "Return owns only the restored ride");
            EnterDuty(from);
            cycle.SuspendMountDetection();
            Check(cycle.MountTarget(5, false, from, territory: field) == null &&
                cycle.MountTarget(6, true, from, territory: field) == shoulder, "Late remount still follows the normal edge");
        }
        EnterDuty(first);
        cycle.SuspendMountDetection();
        Check(cycle.MountTarget(5, true, first, true, field) == null, "Resume respects third-person-only setting");
        EnterDuty(third);
        cycle.AllowToggle(5, true, false);
        cycle.SuspendMountDetection();
        Check(cycle.MountTarget(6, true, first, territory: field) == null, "Manual toggle in duty wins");
        EnterDuty(third);
        cycle.Configure(true, false);
        cycle.Configure(true, true);
        cycle.SuspendMountDetection();
        Check(cycle.MountTarget(6, true, third, territory: field) == null, "Disabling auto-switch cancels resume");
        EnterDuty(third);
        cycle.Reset();
        Check(cycle.MountTarget(5, true, third, territory: field) == null, "Login has no duty-return state");
        EnterDuty(third);
        cycle.SuspendMountDetection();
        Check(cycle.MountTarget(5, true, third, territory: 410) == null, "Unrelated territory cannot claim the mount");
        cycle.SuspendMountDetection();
        Check(cycle.MountTarget(6, true, third, territory: field) == null, "A detour consumes a pending duty return");
        EnterDuty(third);
        cycle.SuspendMountDetection();
        Check(cycle.MountTarget(5, true, third, territory: field) == shoulder && cycle.AllowToggle(5, true, false) &&
            cycle.MountTarget(6, true, first, territory: field) == null,
            "A manual change beats the pending return even when the automatic request ran first");
        foreach (var delayedDutyFlag in new[] { false, true })
        {
            Start();
            cycle.SuspendMountDetection();
            cycle.MountTarget(3, false, shoulder, territory: duty);
            cycle.CompleteMountSwitch(shoulder);
            cycle.MountTarget(4, false, third, territory: duty, inDuty: delayedDutyFlag);
            cycle.SuspendMountDetection();
            Check((cycle.MountTarget(5, true, third, territory: field) == shoulder) == delayedDutyFlag,
                "Late duty flag is honored without claiming an ordinary round trip");
        }
    }

    private static void TestMountEntryOptions()
    {
        TestRideReturn();
        const PovPerspective first = PovPerspective.FirstPerson, third = PovPerspective.ThirdPerson, shoulder = PovPerspective.Shoulder;
        var cycle = new ShoulderCycle();
        cycle.Configure(false, true);
        Check(cycle.MountTarget(1, false, first, true) == null &&
            cycle.MountTarget(2, true, first, true) == null, "First-person mount can opt out of auto-switch");
        Check(cycle.MountTarget(3, true, third, true) == null &&
            cycle.MountTarget(4, true, third, false) == null && !cycle.Automatic,
            "A skipped mount is consumed even if the user switches later");
        Check(cycle.MountTarget(5, false, third, true) == null &&
            cycle.MountTarget(6, true, third, true) == shoulder &&
            cycle.MountTarget(7, true, third, true) == shoulder,
            "A later third-person mount waits for switch permission as usual");
        cycle.CompleteMountSwitch(third, 16f, inheritDistance: true);
        var mounts = new MountProfiles();
        mounts.Select(true, 0);
        Check(cycle.EntryZoom.Active &&
            Near(cycle.EntryZoom.Resolve(mounts.Current.MountedShoulder, mounts.Id, false), 7f),
            "Temporary zoom honors shared bounds pending the mount ID");
        var dedicated = new MountProfile();
        dedicated.MountedShoulder.MaxDistance = 18;
        mounts.Saved[15] = dedicated;
        mounts.Select(true, 15);
        var profile = mounts.Current.MountedShoulder;
        Check(Near(cycle.EntryZoom.Resolve(profile, mounts.Id, false), 16f),
            "A late mount ID restores the original request inside the dedicated limits");
        var zoom = new ShoulderZoom();
        var target = cycle.EntryZoom.Resolve(profile, mounts.Id, false);
        zoom.Begin(16f, target, true);
        var native = zoom.Update(16, 1, 20, profile.MinDistance, profile.MaxDistance, 1, 1);
        Check(Near(native, 17f) && Near(zoom.Selected, 16f), "Speed offset does not pollute inherited base");
        zoom.Update(native - 3, 1, 20, profile.MinDistance, profile.MaxDistance, 1, 1);
        cycle.EntryZoom.Scroll(zoom.Selected);
        cycle.SuspendMountDetection();
        Check(Near(cycle.EntryZoom.Resolve(profile, 15, false), 13f) &&
            Near(profile.Distance, 3.5f) && Near(mounts.Shared.MountedShoulder.Distance, 3.5f),
            "Wheel adjustments survive suspension but never overwrite saved distances");
        Check(cycle.MountTarget(8, false, shoulder, true) == third,
            "Only automatic shoulder entries restore third person");
        cycle.CompleteMountSwitch(shoulder);
        Check(!cycle.EntryZoom.Active && Near(cycle.EntryZoom.Resolve(profile, 15, false), 3.5f),
            "Dismount releases temporary zoom");
        cycle.CompleteMountSwitch(first, .1f, inheritDistance: true);
        Check(!cycle.EntryZoom.Active, "Never inherit a first-person zoom");
        cycle.CompleteMountSwitch(third, 9);
        Check(!cycle.EntryZoom.Active, "Default still uses the profile");
        cycle.CompleteMountSwitch(third, 9, true);
        cycle.AllowToggle(9, true);
        Check(!cycle.EntryZoom.Active && !cycle.Automatic, "Manual perspective change drops both overrides");
        cycle.CompleteMountSwitch(third, 10, true);
        cycle.Configure(true, false);
        Check(!cycle.EntryZoom.Active, "Disabling mount auto-switch clears the temporary distance");
        var temp = new MountEntryZoom(.25f);
        Check(Near(temp.Resolve(profile, 15, false), 1.5f), "Close native distance respects the nearest stop");
        profile.Distance = 6f;
        Check(Near(temp.Resolve(profile, 15, false), 6f) && !temp.Active, "A manual Z edit wins");
        temp = new MountEntryZoom(8f);
        temp.Resolve(profile, 15, false);
        Check(Near(temp.Resolve(profile, 16, false), 6f) && !temp.Active, "Do not carry zoom into another mount");
        temp = new MountEntryZoom(8f);
        mounts.SetEditingShared(true);
        Check(Near(temp.Resolve(mounts.Current.MountedShoulder, mounts.Id, mounts.EditingShared), 3.5f) &&
            !temp.Active, "Selecting shared shows the actual shared distance");
        foreach (var bad in new[] { 0, -1f, float.NaN, float.PositiveInfinity })
            Check(!new MountEntryZoom(bad).Active, "Invalid zoom cannot start an override");
    }
}
