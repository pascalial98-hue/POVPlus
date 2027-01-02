using System.Numerics;
using System.Text.Json;
using PovPlus;

internal static partial class Program
{
    private static void TestMountProfiles()
    {
        TestSharedMountEditing();
        TestMountEditingAcrossZones();
        var profiles = new MountProfiles();
        var shared = profiles.Shared;
        shared.MountedShoulder.Side = .85f;
        shared.MountedShoulder.Distance = 1.8f;
        shared.ShoulderFlightFramingEnabled = true;
        shared.ShoulderGlideFovDegrees = 51;
        var initial = shared.Copy();
        profiles.Select(true, 0);
        profiles.Current.MountedShoulder.Distance = 5;
        profiles.RememberChanges();
        Check(profiles.Pending && profiles.Saved.Count == 0 && shared == initial, "An unavailable mount cannot change the shared profile");
        profiles.Select(true, 105);
        profiles.RememberChanges();
        Check(!profiles.Dedicated && profiles.Current == initial && profiles.Saved.Count == 0, "No copy saved simply by riding");
        var big = profiles.Current;
        var p = big.MountedShoulder;
        p.Side = -5.8f;
        p.Height = 5.4f;
        p.SetBaseDistance(17, true);
        p.SpeedZoomEnabled = true;
        p.SpeedZoomExitSeconds = 2;
        p.Lag = .8f;
        p.TurnInertiaPercent = 72;
        p.RiderStabilityPercent = 80;
        p.RiderLateralStabilityPercent = 65;
        big.ShoulderFlightFramingEnabled = false;
        big.ShoulderFlightReticle = FlightReticleMode.MovingOnly;
        big.ShoulderFlightWeatherPercent = 80;
        big.ShoulderGlideFovEnabled = true;
        big.ShoulderGlideBlurPercent = 68;
        big.ShoulderGlideVibrationPercent = 0;
        big.ShoulderGlideEnterDelay = 1.8f;
        profiles.RememberChanges();
        Check(profiles.Dedicated && shared == initial && p.MaxDistance == 17 && p.MinDistance == 1.5f,
            "First edit saves all mounted settings and explicitly extending Z grows only the far bound");
        profiles.Select(true, 105);
        Check(ReferenceEquals(big, profiles.Current), "Repeated mount reads preserve in-progress edits");
        var zoom = new ShoulderZoom();
        zoom.Begin(2, p.Distance, true);
        Check(zoom.Update(2, 1, 20, p.MinDistance, p.MaxDistance, 1) == 17, "A mounted view can remember more than 10m");
        Check(zoom.Update(18, 1, 20, p.MinDistance, p.MaxDistance, 1) == 17 && p.MaxDistance == 17, "Wheel cannot expand the range");
        p.Distance = zoom.Update(16, 1, 20, p.MinDistance, p.MaxDistance, 1);
        var bigBefore = big.Copy();
        profiles.Select(true, 7);
        Check(!profiles.Dedicated && profiles.Current == initial && p.Distance == 16, "Switching without dismount does not carry over any settings");
        Check(profiles.Current.MountedShoulder.RiderStabilityPercent == 0 &&
            profiles.Current.MountedShoulder.RiderLateralStabilityPercent == 0 &&
            profiles.Saved[105].MountedShoulder.RiderLateralStabilityPercent == 65 &&
            profiles.Saved[105].MountedShoulder.RiderStabilityPercent == 80, "Rider stabilization stays with the selected mount");
        profiles.Current.MountedShoulder.Distance = 2.25f;
        profiles.Select(false, 7);
        Check(profiles.Saved[7].MountedShoulder.Distance == 2.25f && profiles.Id == 0 && ReferenceEquals(shared, profiles.Current),
            "Dismount before wheel debounce still saves the correct mount");
        shared.MountedShoulder.Height = .66f;
        profiles.Select(true, 8);
        shared.ShoulderFlightSwayPercent = 12;
        profiles.Refresh();
        profiles.RememberChanges();
        Check(profiles.Current == shared && !profiles.Dedicated, "Unedited mounts follow shared preset changes");
        profiles.Current.ShoulderFlightSwayPercent = 55;
        profiles.RememberChanges();
        Check(profiles.Dedicated && shared.ShoulderFlightSwayPercent == 12, "Flight-only edits create a separate profile");
        profiles.Select(true, 105);
        Check(profiles.Current == bigBefore && profiles.Current != shared, "Re-summon restores framing, movement, reticle and flight");
        var options = new JsonSerializerOptions { IncludeFields = true };
        var serialized = JsonSerializer.Serialize(profiles.Saved, options);
        var restored = new MountProfiles { Saved = JsonSerializer.Deserialize<Dictionary<ushort, MountProfile>>(serialized, options)! };
        restored.Select(true, 105);
        Check(restored.Current == bigBefore, "Reopening after a save restores the entire profile");
        restored.UseShared();
        restored.RememberChanges();
        Check(!restored.Dedicated && restored.Current == restored.Shared && restored.Saved.Count == 2, "Revert only forgets the active mount");
        restored.Select(true, 7);
        Check(restored.Current.MountedShoulder.Distance == 2.25f, "Other mounts retain wheel memory after reverting a profile");
        var rig = new ShoulderRig();
        Check(rig.Offset(0, 7, 7, mounted: true) == new Vector3(6, 6, 0) &&
              rig.Offset(0, -7, -7, mounted: true) == new Vector3(-6, -4, 0), "Mounted XY limits apply to the actual rig");
        Check(rig.Offset(0, 7, 7) == new Vector3(2, 2, 0) && ShoulderZoom.Range(1, 20).Max == 10, "Walking rig and wheel limits unchanged");
        Check(ShoulderZoom.Range(30, -1, true) == (.25f, 20f), "Mounted Z interval sorted and clamped");
        p.SetBaseDistance(35, true);
        zoom.Begin(4, p.Distance, true);
        Check(zoom.Update(4, 1, 13, p.MinDistance, p.MaxDistance, 1) == 13 && zoom.Selected == 20, "Native max wins without discarding the mounted distance");
        zoom.Begin(13, 18);
        Check(zoom.Selected == 10, "Dismount clears the expanded zoom cap");
        p.MinDistance = p.MaxDistance = 5;
        p.SetBaseDistance(13, true);
        Check(p.Distance == 13 && p.MinDistance == 13 && p.MaxDistance == 13, "Moving a locked Z keeps it locked");
        p.SetBaseDistance(float.NaN, true);
        Check(p.Distance == 13, "Reject non-finite direct distance edits");
    }

    private static void TestMountEditingAcrossZones()
    {
        var profiles = new MountProfiles();
        profiles.Select(true, 105);
        var dedicated = profiles.Current;
        dedicated.MountedShoulder.Side = -1;
        profiles.SetEditingShared(true);
        profiles.Current.MountedShoulder.Side = 2;
        profiles.Current.ShoulderFlightFramingEnabled = true;
        var shared = profiles.Shared.Copy();

        profiles.Track(false, 0, suspended: true);
        profiles.Track(true, 106, suspended: true);
        profiles.Track(true, 0, suspended: false);
        Check(profiles.Pending && !profiles.EditingShared && !ReferenceEquals(profiles.Current, profiles.Shared),
            "Loading and a delayed mount ID keep the editor isolated even with a stale ID");
        profiles.Current.MountedShoulder.Side = 4;
        profiles.Current.ShoulderFlightFramingEnabled = false;
        profiles.RememberChanges();
        profiles.Track(true, 105, suspended: false);
        Check(profiles.EditingShared && ReferenceEquals(profiles.Current, profiles.Shared) &&
              profiles.Shared == shared && profiles.Saved.Count == 1 && profiles.Saved[105].MountedShoulder.Side == -1,
            "The same mount resumes shared editing without leaking pending writes to either profile");

        profiles.Select(true, 0);
        profiles.Select(true, 105);
        Check(profiles.EditingShared, "Brief mount ID loss alone also preserves the shared edit target");
        profiles.Track(false, 0, suspended: true);
        profiles.Track(true, 106, suspended: false);
        profiles.Select(true, 105);
        Check(!profiles.EditingShared && ReferenceEquals(profiles.Current, dedicated),
            "A different mount after loading cancels the previous edit target permanently");

        profiles.SetEditingShared(true);
        profiles.Track(false, 0, suspended: true);
        profiles.Track(false, 0, suspended: false);
        profiles.Select(true, 105);
        Check(!profiles.EditingShared && ReferenceEquals(profiles.Current, dedicated),
            "A confirmed dismount or logout clears a suspended shared edit target");
        profiles.Track(false, 0, suspended: true);
        profiles.Track(true, 105, suspended: false);
        Check(ReferenceEquals(profiles.Current, dedicated), "A dedicated view stays dedicated across loading");
    }

    private static void TestSharedMountEditing()
    {
        var profiles = new MountProfiles();
        profiles.SetEditingShared(true);
        Check(!profiles.EditingShared, "Dismounted editing does not opt the next mount into shared edits");
        profiles.Select(true, 0);
        profiles.SetEditingShared(true);
        Check(profiles.Pending && !profiles.EditingShared && !ReferenceEquals(profiles.Current, profiles.Shared),
            "The shared editor stays unavailable until the mount is known");
        profiles.Select(true, 105);
        profiles.SetEditingShared(true);
        Check(profiles.EditingShared && profiles.Id == 105 && profiles.EditId == 0 &&
              ReferenceEquals(profiles.Current, profiles.Shared), "A mounted shared edit retains mount identity and changes the live profile");
        profiles.Current.MountedShoulder.Distance = 4;
        profiles.Current.MountedShoulder.Lag = .35f;
        profiles.Current.ShoulderGlideBlurPercent = 61;
        profiles.RememberChanges();
        profiles.Select(true, 105);
        profiles.Refresh();
        Check(profiles.EditingShared && profiles.Saved.Count == 0 && profiles.Shared.MountedShoulder.Distance == 4 &&
              profiles.Shared.MountedShoulder.Lag == .35f && profiles.Shared.ShoulderGlideBlurPercent == 61,
            "Wheel, motion and flight edits remain shared through a refresh without pinning the current mount");
        profiles.SetEditingShared(false);
        Check(!profiles.Dedicated && profiles.EditId == 105 && profiles.Current == profiles.Shared &&
              !ReferenceEquals(profiles.Current.MountedShoulder, profiles.Shared.MountedShoulder),
            "Returning to an unedited mount uses a fresh working copy of shared settings");
        var dedicated = profiles.Current;
        dedicated.MountedShoulder.Distance = 6;
        dedicated.ShoulderFlightSwayPercent = 77;
        profiles.SetEditingShared(true);
        Check(profiles.Dedicated && ReferenceEquals(profiles.Saved[105], dedicated),
            "A pending per-mount edit is kept when switching scope before its deferred save");
        profiles.Current.MountedShoulder.Distance = 3;
        profiles.Current.ShoulderFlightSwayPercent = 13;
        profiles.UseShared();
        profiles.RememberChanges();
        profiles.SetEditingShared(false);
        Check(ReferenceEquals(profiles.Current, dedicated) && dedicated.MountedShoulder.Distance == 6 &&
              dedicated.ShoulderFlightSwayPercent == 77 && profiles.Shared.MountedShoulder.Distance == 3 &&
              profiles.Shared.ShoulderFlightSwayPercent == 13, "Shared edits cannot overwrite or remove the custom profile");
        profiles.SetEditingShared(true);
        profiles.Select(true, 106);
        Check(!profiles.EditingShared && profiles.EditId == 106 && !profiles.Dedicated && profiles.Current == profiles.Shared,
            "A direct mount switch ends shared editing");
        profiles.SetEditingShared(true);
        profiles.Select(false, 0);
        profiles.Select(true, 105);
        Check(!profiles.EditingShared && ReferenceEquals(profiles.Current, dedicated) && profiles.Saved.Count == 1,
            "Dismounting ends shared editing and re-summoning restores the custom view");
    }
}
