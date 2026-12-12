using System.Numerics;
using FFXIVClientStructs.Havok.Animation.Rig;
using FFXIVClientStructs.Havok.Common.Base.Math.QsTransform;
using PovPlus;

internal static partial class Program
{
    private static unsafe void TestFlightBankIndicator()
    {
        const float degree = MathF.PI / 180;
        static float LineError(float actual, float expected) =>
            Math.Abs(MathF.IEEERemainder(actual - expected, MathF.PI));
        static hkQsTransformf Bone(Quaternion q)
        {
            hkQsTransformf result = default;
            result.Rotation.X = q.X;
            result.Rotation.Y = q.Y;
            result.Rotation.Z = q.Z;
            result.Rotation.W = q.W;
            return result;
        }

        // The bank can already be in the rider attachment or in the evaluated
        // animation root. A nontrivial reference pose must not add a fixed tilt.
        short parent = -1;
        var bind = Quaternion.CreateFromYawPitchRoll(.55f, -.22f, .8f);
        var rest = Bone(bind);
        var root = rest;
        hkaSkeleton skeleton = default;
        skeleton.ParentIndices.Data = &parent;
        skeleton.ParentIndices.Length = 1;
        skeleton.ReferencePose.Data = &rest;
        skeleton.ReferencePose.Length = 1;
        var pose = new hkaPose { Skeleton = &skeleton, ModelInSync = 1 };
        pose.ModelPose.Data = &root;
        pose.ModelPose.Length = 1;
        foreach (var yaw in new[] { -179, -60, 0, 115, 179 })
        foreach (var pitch in new[] { -90, -89, -60, 0, 35, 78, 90 })
        foreach (var bank in new[] { -150, -85, -30, 0, 45, 90, 125, 180, 260, 355 })
        {
            float y = yaw * degree, x = pitch * degree, z = bank * degree;
            var plain = Quaternion.CreateFromYawPitchRoll(y, x, z);
            var native = FlightReticle.ModelBank(plain, null, y);
            Check(native.HasValue && LineError(native.Value, z) < .0001f, "Isolate rider roll from yaw and pitch, including vertical travel");
            root = Bone(Quaternion.CreateFromAxisAngle(Vector3.UnitZ, z * .7f) * bind);
            var combined = FlightReticle.ModelBank(-Quaternion.CreateFromYawPitchRoll(y, x, z * .3f), &pose, y);
            Check(combined.HasValue && LineError(combined.Value, z) < .0001f, "Combine attachment and animation bank once, independent of bind and quaternion sign");
        }
        pose.ModelInSync = 0;
        Check(FlightReticle.ModelBank(Quaternion.Identity, &pose, 0) == 0, "Ignore a stale pose");
        pose.LocalPose = pose.ModelPose;
        pose.LocalInSync = 1;
        root = Bone(Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 45 * degree) * bind);
        Check(Near(FlightReticle.ModelBank(Quaternion.Identity, &pose, 0) ?? 0, 45 * degree),
            "Right bank points down-right when only the local root is ready");
        Check(FlightReticle.ModelBank(default, &pose, 0) == null &&
            FlightReticle.ModelBank(new Quaternion(float.NaN, 0, 0, 1), null, 0) == null, "Reject invalid model transforms");

        foreach (var fps in new[] { 30, 60, 144 })
        {
            var marker = new FlightReticle();
            var dt = 1f / fps;
            marker.Update(true, FlightReticleMode.Always, 0, dt);
            for (int i = 0; i <= fps * 2; i++)
            {
                var roll = (i * 480f / fps - 35) * degree;
                var rotation = Quaternion.CreateFromYawPitchRoll(-1.1f, .67f, roll);
                marker.TrackBank(FlightReticle.ModelBank(rotation, null, -1.1f), dt);
                Check(LineError(marker.Bank, roll) < 4 * degree, "Line follows continuous rolls through vertical and winding boundaries");
            }
            var last = marker.Bank;
            marker.TrackBank(null, dt);
            Check(marker.Bank == last, "One missing sample does not level the indicator");
            for (int i = 0; i < fps; i++) marker.TrackBank(float.NaN, dt);
            Check(LineError(marker.Bank, 0) < .001f, "Pose loss returns smoothly to level");
            marker.TrackBank(.6f, dt);
            marker.Update(false, FlightReticleMode.Always, 0, dt);
            Check(marker.Bank == 0 && marker.Opacity == 0, "Leaving flight clears bank and opacity");
        }
    }
}
