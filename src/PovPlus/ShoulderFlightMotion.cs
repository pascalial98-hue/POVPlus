using System;
using System.Numerics;

namespace PovPlus;

internal sealed class ShoulderFlightMotion
{
    internal const float DefaultSway = 60, DefaultBankDegrees = 5, MaxBankDegrees = 12;
    private Vector3? previous;
    private Vector3 velocity;
    private float phase, weatherPhase, weatherBlend;
    private double airTime;
    internal Vector3 Travel { get; private set; }
    internal Vector3 Turn { get; private set; }
    internal Vector2 Sway { get; private set; }
    // Horizontal vector pointing into the turn; its magnitude is the roll in radians.
    internal Vector3 Bank { get; private set; }

    internal void Reset()
    {
        previous = null;
        Travel = Turn = velocity = Bank = Vector3.Zero;
        Sway = Vector2.Zero;
        phase = weatherPhase = weatherBlend = 0;
        airTime = 0;
    }

    // IDs from the game's Weather sheet, including variants of the same weather.
    internal static float WeatherSeverity(byte weather) => weather switch
    {
        5 => 0.14f,                              // Breeze
        7 or 62 or 64 => 0.20f,                  // Rain
        15 => 0.26f,                             // Snow
        9 or 22 or 57 or 58 or 88 or 143 or 203 or 204 => 0.38f, // Thunder
        11 => 0.42f,                             // Dust storms
        6 => 0.70f,                              // Gales
        8 or 210 => 0.78f,                       // Showers
        10 or 12 or 16 => 0.90f,                 // Thunderstorms, sandstorms, blizzards
        23 or 24 or 28 or 80 or 81 or 86 or 119 => 1f, // Storms and torrential rain
        _ => 0
    };

    internal bool Update(Vector3 position, float dt, bool airborne, float swayPercent, float bankDegrees,
        float weather = 0, bool cinematic = false)
    {
        if (!float.IsFinite(position.LengthSquared()) || !float.IsFinite(dt) || dt < 0 || dt > 0.25f)
        {
            Reset();
            return false;
        }
        if (dt == 0) return true;
        if (!airborne)
        {
            previous = null;
            Travel = Turn = velocity = Vector3.Zero;
            weatherPhase = weatherBlend = 0;
            var decay = MathF.Exp(-dt / 0.12f);
            Sway *= decay;
            Bank *= decay;
            if (Sway.LengthSquared() + Bank.LengthSquared() < 1e-8f) Reset();
            return true;
        }

        var delta = position - previous.GetValueOrDefault(position);
        var maxStep = Math.Max(3, 40 * dt);
        if (delta.LengthSquared() > maxStep * maxStep)
        {
            Reset();
            previous = position;
            return false;
        }
        previous = position;
        var prior = velocity;
        var sample = delta / dt;
        // A repeated actor position followed by a catch-up sample must not
        // restart the chase shot or its acceleration pullback every other frame.
        Travel = Vector3.Lerp(Travel, sample, 1 - MathF.Exp(-dt / 0.075f));
        velocity = Vector3.Lerp(prior, sample, 1 - MathF.Exp(-dt / 0.18f));
        var speed = velocity.Length();
        var weight = Math.Clamp((speed - 0.6f) / 13, 0, 1);
        phase = (phase + MathF.Tau * (0.45f + 0.32f * weight) * dt) % MathF.Tau;
        var strength = weight * ShoulderRig.Bound(swayPercent, 0, 100, DefaultSway) / 100;
        Vector2 wave;
        if (cinematic)
        {
            airTime += dt * (0.55 + 0.45 * weight);
            // Broad lift and smaller, faster ripples. Keep both axes independent
            // of the measured turn, even when flying perfectly straight.
            wave = Airflow(airTime * 1.65, 0x317cU) * new Vector2(0.047f, 0.056f)
                 + Airflow(airTime * 3.95, 0x72aeU) * new Vector2(0.019f, 0.030f);
            wave /= MathF.Sqrt(1 + wave.LengthSquared() / (0.12f * 0.12f));
        }
        else
            wave = new Vector2(0.055f * MathF.Sin(phase), 0.05f * MathF.Sin(2 * phase + 0.5f) + 0.025f * MathF.Sin(phase));

        // Isolate acceleration across the horizontal travel direction. Looking
        // around, accelerating in a straight line and climbing cannot initiate a bank.
        var horizontal = (prior + velocity) * 0.5f;
        horizontal.Y = 0;
        var horizontalSpeed = horizontal.Length();
        var lateral = Vector3.Zero;
        var target = Vector3.Zero;
        if (horizontalSpeed > 1)
        {
            var heading = horizontal / horizontalSpeed;
            var acceleration = (velocity - prior) / dt;
            acceleration.Y = 0;
            lateral = acceleration - heading * Vector3.Dot(acceleration, heading);
            var bank = lateral;
            if (cinematic)
            {
                // Let the horizon lean into a gentle turn without making the
                // look-ahead react to tiny heading corrections on a straight.
                var rate = lateral.Length() / Math.Max(6, horizontalSpeed);
                bank *= CameraTravelSpeed.SmoothRamp(rate, 0.05f, 0.10f);
                lateral *= CameraTravelSpeed.SmoothRamp(rate, 0.07f, 0.20f);
            }
            var radians = ShoulderRig.Bound(bankDegrees, 0, MaxBankDegrees, DefaultBankDegrees) * (MathF.PI / 180);
            target = bank / Math.Max(12, bank.Length()) * weight * radians;
        }
        Turn = lateral;
        Bank = Vector3.Lerp(Bank, target, 1 - MathF.Exp(-dt / 0.2f));
        if (target == Vector3.Zero && Bank.LengthSquared() < 1e-9f) Bank = Vector3.Zero;

        var gust = WeatherSway(weather, horizontalSpeed, lateral.Length(), dt);
        Sway = Vector2.Lerp(Sway, wave * strength + gust, 1 - MathF.Exp(-dt / 0.08f));
        return true;
    }

    // Smoothly interpolate differences between fixed noise samples. The
    // differences telescope to zero over time, avoiding a persistent offset.
    // Sampling by elapsed time keeps the pattern independent of frame rate.
    private static Vector2 Airflow(double time, uint seed)
    {
        static Vector2 Sample(uint i)
        {
            uint h = unchecked((i ^ (i >> 16)) * 0x7feb352dU);
            h = unchecked((h ^ (h >> 15)) * 0x846ca68bU);
            h ^= h >> 16;
            return new Vector2(h & 65535, h >> 16) / 32767.5f - Vector2.One;
        }
        var index = (uint)time;
        var t = (float)(time - index);
        var key = seed + index;
        var middle = Sample(key + 1);
        return Vector2.Lerp(middle - Sample(key), Sample(key + 2) - middle, t * t * (3 - 2 * t));
    }

    private Vector2 WeatherSway(float weather, float horizontalSpeed, float lateralAcceleration, float dt)
    {
        weather = ShoulderRig.Bound(weather, 0, 1, 0);
        if (weather == 0 && weatherBlend == 0) return Vector2.Zero;
        // Ease changes in the weather itself. Flight direction goes through the
        // existing velocity and sway smoothing, so it needs no separate delay.
        weatherBlend = float.Lerp(weatherBlend, weather, 1 - MathF.Exp(-dt / 0.65f));
        if (weather == 0 && weatherBlend < 0.0001f) weatherBlend = 0;
        if (weatherBlend == 0) return Vector2.Zero;

        var speed = Math.Max(1, horizontalSpeed);
        var travel = CameraTravelSpeed.SmoothRamp(horizontalSpeed, 1.5f, 9);
        var turn = CameraTravelSpeed.SmoothRamp(lateralAcceleration / speed, 0.16f, 0.85f);
        var climb = CameraTravelSpeed.SmoothRamp(MathF.Abs(velocity.Y) / speed, 0.14f, 0.42f);
        var weight = weatherBlend * travel * (1 - 0.75f * turn) * (1 - 0.75f * climb);

        weatherPhase = (weatherPhase + MathF.Tau * 0.26f * dt) % MathF.Tau;
        var envelope = 0.64f + 0.36f * MathF.Sin(weatherPhase + 0.75f);
        return weight * envelope * new Vector2(
            0.088f * MathF.Sin(2 * weatherPhase) + 0.041f * MathF.Sin(5 * weatherPhase + 0.8f),
            0.040f * MathF.Sin(3 * weatherPhase + 1.6f) + 0.032f * MathF.Sin(5 * weatherPhase + 0.2f));
    }
}
