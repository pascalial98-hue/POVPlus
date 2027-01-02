using System;
using System.Numerics;

namespace PovPlus;

internal struct GlideEffects
{
    internal const float DefaultBlur = 35, DefaultVibration = 35;
    private ShoulderGlideTransition envelope;
    private double phase;
    private float speedWeight;
    internal float Blur { get; private set; }
    internal Vector3 BlurVelocity { get; private set; }
    // Screen-height fractions, independent of boom distance, resolution and glide FoV.
    internal Vector2 Vibration { get; private set; }

    internal void Update(bool airborne, bool gliding, Vector3 velocity, float dt, float blur, float vibration)
    {
        var speed = velocity.Length();
        blur = ShoulderRig.Bound(blur, 0, 100, 0) * .01f;
        vibration = ShoulderRig.Bound(vibration, 0, 100, 0) * .01f;
        if (!airborne || !float.IsFinite(speed) || !(dt >= 0 && dt <= .25f) || (blur == 0 && vibration == 0))
        {
            this = default;
            return;
        }
        if (!gliding && envelope.Weight == 0)
        {
            this = default;
            return;
        }
        envelope.Update(gliding, dt, 0, gliding ? .19f : .24f);
        var pace = CameraTravelSpeed.SmoothRamp(speed, 3, 18);
        speedWeight = float.Lerp(speedWeight, pace, 1 - MathF.Exp(-dt / .095f));
        var amount = envelope.Weight * speedWeight;
        Blur = blur * amount;
        // The motion solver can stop immediately at glide exit. Keep its last
        // heading through the tail, but never carry it into another flight.
        if (Blur <= 0) BlurVelocity = default;
        else if (speed > .5f) BlurVelocity = velocity;
        // Broad, slow sway and roll belong to the flight rig. These are short,
        // predominantly vertical ripples. Limit the highest harmonic at low FPS.
        phase += dt * (5.8 + 2.5 * speedWeight) * Math.Tau;
        var t = phase;
        float Wave(double ratio, double shift) => (float)Math.Sin(t * ratio + shift);
        var mix = 1 - CameraTravelSpeed.SmoothRamp(dt, 1f / 55, 1f / 30);
        var fade = 1 - CameraTravelSpeed.SmoothRamp(dt, 1f / 32, 1f / 17);
        var x = .38f * (.68f * Wave(.76, .4) + .32f * mix * Wave(1.17, 1.9));
        var y = .63f * Wave(1, 0) + .24f * Wave(.81, 2.2) + .13f * mix * Wave(1.38, .7);
        Vibration = new Vector2(x, y) * (.0032f * amount * vibration * fade);
    }
}
