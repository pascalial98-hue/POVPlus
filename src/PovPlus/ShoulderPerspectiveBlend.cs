using System;
using System.Numerics;

namespace PovPlus;

internal sealed class ShoulderPerspectiveBlend
{
    internal const float Duration = 0.38f;
    private Vector3 initialEye, initialRoot, previousRoot;
    private Vector2 initialAim;
    private float? yawDelta;
    private float elapsed;
    private uint? lastFrame;
    private int destination = -1;

    internal bool Active => destination >= 0;
    internal bool ActiveFor(int mode) => destination == mode;

    internal void Start(int mode, Vector3 root, Vector3 eye, Vector3 lookAt)
    {
        Reset();
        if (!TryAim(lookAt - eye, out initialAim) || !float.IsFinite(root.LengthSquared())) return;
        initialEye = eye;
        initialRoot = previousRoot = root;
        destination = mode;
    }

    internal void Reset()
    {
        destination = -1;
        elapsed = 0;
        lastFrame = null;
        yawDelta = null;
    }

    internal bool Apply(uint frame, float dt, Vector3 root, ref Vector3 eye, ref Vector3 lookAt)
    {
        if (destination < 0) return false;
        var direction = lookAt - eye;
        if (!TryAim(direction, out var aim) || !float.IsFinite(root.LengthSquared()) ||
            Vector3.DistanceSquared(root, previousRoot) > 64)
        {
            Reset();
            return false;
        }
        previousRoot = root;

        if (lastFrame.HasValue && frame != lastFrame)
            elapsed += ShoulderRig.Bound(dt, 0, 0.25f, 0);
        lastFrame = frame;
        if (elapsed >= Duration)
        {
            Reset();
            return false; // Exact native destination at the end.
        }

        var t = elapsed / Duration;
        var weight = t * t * (3 - 2 * t);
        var targetDelta = aim.X - initialAim.X;
        // Pick the short arc on the first frame, then unwrap changes from the
        // last destination. Aiming across the seam mid-switch stays continuous.
        yawDelta = yawDelta.HasValue
            ? yawDelta.Value + FirstPersonMath.Wrap(targetDelta - yawDelta.Value)
            : FirstPersonMath.Wrap(targetDelta);
        var yaw = initialAim.X + yawDelta.Value * weight;
        var pitch = float.Lerp(initialAim.Y, aim.Y, weight);
        var forward = new Vector3(MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), MathF.Cos(yaw) * MathF.Cos(pitch));
        eye = Vector3.Lerp(initialEye + (root - initialRoot), eye, weight);
        lookAt = eye + forward * Math.Max(0.1f, direction.Length());
        return true;
    }

    private static bool TryAim(Vector3 direction, out Vector2 aim)
    {
        aim = default;
        var lengthSquared = direction.LengthSquared();
        if (!float.IsFinite(lengthSquared) || lengthSquared < 1e-8f) return false;
        aim = new Vector2(MathF.Atan2(direction.X, direction.Z),
            MathF.Atan2(direction.Y, new Vector2(direction.X, direction.Z).Length()));
        return true;
    }
}
