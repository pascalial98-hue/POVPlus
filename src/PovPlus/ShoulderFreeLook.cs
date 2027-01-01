using System;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.Game.Control;

namespace PovPlus;

internal struct ShoulderFreeLook
{
    internal const float ReturnSeconds = 0.28f;
    private const int Left = (int)InputManager.MouseButtonHoldState.Left;
    private const int Right = (int)InputManager.MouseButtonHoldState.Right;

    private enum Phase { Idle, Looking, Returning, HoldingHeading }

    private Phase phase;
    private float movementYaw, returnTime;
    private Vector2 originalOrbit, releaseOrbit;
    // A released orbit no longer owns the camera. Only the current movement
    // gesture keeps its original heading, without pausing cinematic framing.
    internal readonly bool Active => phase is Phase.Looking or Phase.Returning;
    internal readonly bool HasHeading => phase != Phase.Idle;
    internal readonly bool Returning => phase == Phase.Returning;

    internal static bool LeftDrag(int buttons, bool dragging) =>
        dragging && buttons == Left;

    internal void UpdateInput(int buttons, bool dragging, Vector2 orbit, float nativeYaw,
        bool autoReturn = true, bool travelHeld = false)
    {
        if ((buttons & Right) != 0 || !float.IsFinite(orbit.X) || !float.IsFinite(orbit.Y))
        {
            this = default;
            return;
        }

        if (phase == Phase.HoldingHeading && (autoReturn || !travelHeld))
            this = default;

        if (LeftDrag(buttons, dragging))
        {
            if (!HasHeading)
            {
                if (!float.IsFinite(nativeYaw)) return;
                movementYaw = nativeYaw;
            }
            if (!Active) originalOrbit = orbit;
            phase = Phase.Looking;
        }
        else if (!autoReturn && (phase == Phase.Returning || phase == Phase.Looking && buttons != Left))
        {
            phase = travelHeld ? Phase.HoldingHeading : Phase.Idle;
        }
        else if (phase == Phase.Looking && buttons != Left)
        {
            phase = Phase.Returning;
            releaseOrbit = orbit;
            returnTime = 0;
        }
    }

    internal readonly float MovementYaw(float nativeYaw) => HasHeading ? movementYaw : nativeYaw;

    internal readonly int RotationMode(int nativeMode) => nativeMode == 0 && (Returning || phase == Phase.HoldingHeading)
        ? 3 : StationaryLook.CameraRotationMode(nativeMode, HasHeading);

    internal Vector2 AdvanceReturn(float dt)
    {
        returnTime += dt;
        if (returnTime >= ReturnSeconds)
        {
            phase = Phase.Idle;
            return originalOrbit;
        }

        var fraction = returnTime / ReturnSeconds;
        var weight = fraction * fraction * (3 - 2 * fraction);
        var delta = FirstPersonMath.Wrap(originalOrbit.X - releaseOrbit.X);
        return new Vector2(FirstPersonMath.Wrap(releaseOrbit.X + delta * weight),
            float.Lerp(releaseOrbit.Y, originalOrbit.Y, weight));
    }
}
