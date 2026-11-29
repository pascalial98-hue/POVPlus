using System;
using System.Numerics;

namespace PovPlus;

internal sealed class CameraTravelSpeed
{
    private Vector3? previous;
    private bool wasRiding;
    internal float Speed { get; private set; }

    internal static float NormalPace(bool riding) => riding ? 9.5f : 6f;

    internal static float SmoothRamp(float speed, float start, float end)
    {
        var t = Math.Clamp((speed - start) / (end - start), 0, 1);
        return t * t * (3 - 2 * t);
    }

    internal void Reset()
    {
        previous = null;
        Speed = 0;
    }

    internal bool Sample(Vector3 position, float dt, bool riding)
    {
        if (!float.IsFinite(position.LengthSquared()) || !float.IsFinite(dt) || dt < 0 || dt > 0.25f)
        {
            Reset();
            return false;
        }
        if (dt == 0) return true;

        var delta = position - previous.GetValueOrDefault(position);
        var distance = riding ? delta.Length() : new Vector2(delta.X, delta.Z).Length();
        // Ignore large displacements and seat changes when estimating travel speed.
        Speed = riding != wasRiding || distance > Math.Max(3, 40 * dt)
            ? 0 : float.Lerp(Speed, distance / dt, 1 - MathF.Exp(-dt / 0.14f));
        wasRiding = riding;
        previous = position;
        return true;
    }
}
