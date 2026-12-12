using System;
using System.Numerics;
using FFXIVClientStructs.Havok.Animation.Rig;

namespace PovPlus;

public enum FlightReticleMode { Always, MovingOnly, Off }

internal struct FlightReticle
{
    private bool moving;
    private float fade;
    private bool tracking;
    private float missing;
    internal float Bank { get; private set; }
    internal readonly float Opacity => fade * fade * (3 - 2 * fade);

    // Rider attachment and root pose are successive transforms, not two bank
    // readings to add. Use the rendered pose after native or assisted animation.
    internal static unsafe float? ModelBank(Quaternion world, hkaPose* pose, float yaw)
    {
        if (!BodyPoseMath.TryNormalize(world, out world)) return null;
        if (pose != null && pose->Skeleton != null && pose->Skeleton->ParentIndices.Data != null &&
            pose->Skeleton->ParentIndices.Length > 0 && pose->Skeleton->ParentIndices[0] == -1 &&
            BodyPoseReference.TryModelReference(pose->Skeleton, 0, out var bind))
        {
            // For the root, local and model space coincide. Never force a pose sync.
            var root = pose->ModelInSync != 0 ? pose->ModelPose : pose->LocalInSync != 0 ? pose->LocalPose : default;
            if (root.Data != null && root.Length == pose->Skeleton->ReferencePose.Length)
            {
                var r = root[0].Rotation;
                if (BodyPoseMath.TryNormalize(new(r.X, r.Y, r.Z, r.W), out var current))
                    world *= BodyPoseMath.ModelDelta(current, bind);
            }
        }

        // Local +Z is forward. Seen from behind, positive roll puts the
        // right wing down. Camera sway, FOV and free look never enter this basis.
        var inverse = Quaternion.Conjugate(world);
        var up = Vector3.Transform(Vector3.UnitY, inverse);
        if (up.X * up.X + up.Y * up.Y > .0025f) return MathF.Atan2(up.X, up.Y);
        // Near a vertical climb world up has no useful transverse projection.
        if (!float.IsFinite(yaw)) return null;
        var across = Vector3.Transform(new Vector3(MathF.Cos(yaw), 0, -MathF.Sin(yaw)), inverse);
        return MathF.Atan2(-across.Y, across.X);
    }

    internal void TrackBank(float? sample, float dt)
    {
        if (fade <= 0 || !float.IsFinite(dt) || dt < 0 || dt > .25f)
        {
            tracking = false;
            Bank = missing = 0;
            return;
        }
        var target = sample.GetValueOrDefault();
        var valid = sample.HasValue && float.IsFinite(target);
        if (valid) missing = 0;
        else
        {
            missing += dt;
            if (missing <= .08f) return;
            target = 0;
        }
        // A line has the same orientation after half a turn. Take the short
        // path at both wrap points, with almost no delay during a fast roll.
        var delta = MathF.IEEERemainder(target - Bank, MathF.PI);
        var tau = valid ? .010f : .08f;
        Bank = tracking ? FirstPersonMath.Wrap(Bank + delta * (1 - MathF.Exp(-dt / tau))) : target;
        tracking = true;
    }

    // Use the same filtered 3D travel as the camera. Separate start/stop
    // thresholds keep the marker steady during slow flight and short pauses.
    internal void Update(bool cinematicFlight, FlightReticleMode mode, float speedSquared, float dt)
    {
        if (!cinematicFlight || mode == FlightReticleMode.Off) { this = default; return; }
        moving = float.IsFinite(speedSquared) && speedSquared >= (moving ? .35f * .35f : .75f * .75f);
        if (mode != FlightReticleMode.MovingOnly) { fade = 1; return; }
        if (!float.IsFinite(dt) || dt < 0 || dt > .25f) { this = default; return; }
        fade = Math.Clamp(fade + dt / (moving ? .10f : -.16f), 0, 1);
    }
}
