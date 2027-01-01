using PovPlus;

internal static partial class Program
{
    private static void TestMountEntryOptions()
    {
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
