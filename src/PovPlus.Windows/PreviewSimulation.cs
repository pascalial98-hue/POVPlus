using System;
using System.Collections.Generic;
using System.Numerics;

namespace PovPlus.Windows;

internal readonly record struct PreviewFrame(Vector3 Eye, Vector3 Target, Vector3 Up, Quaternion Rotation,
    float Fov, float Aspect, float Stride, Vector3 Travel, float Speed, float Glide, float Blur, float Bank, float Reticle = 0, float ReticleBank = 0,
    Vector3 BlurFlow = default);

// Only the route and the actor are scripted. Run the shoulder solvers in world metres,
// then subtract the actor origin for both projections. No live camera or plugin handles.
internal sealed class PreviewSimulation
{
    private const int Hz = 60, Last = 12 * Hz;
    private const float Dt = 1f / Hz;
    private readonly Dictionary<string, Clip> clips = new(StringComparer.Ordinal);

    internal PreviewFrame At(Configuration cfg, string scene, float seconds, float baseFov, float aspect,
        float pitch = 0, float thirdDistance = 5)
    {
        if (!clips.TryGetValue(scene, out var clip)) clips.Add(scene, clip = new Clip(scene));
        return clip.Read(cfg, float.IsFinite(seconds) ? Math.Max(0, seconds) % 12 : 0,
            new Lens(ShoulderRig.Bound(baseFov, .1f, 2.96f, .78f), ShoulderRig.Bound(aspect, .1f, 8, 16f / 9),
                ShoulderRig.Bound(pitch, -1.5707f, 1.5707f, 0), ShoulderRig.Bound(thirdDistance, .25f, 200, 5)));
    }

    private readonly record struct Lens(float Fov, float Aspect, float Pitch, float Third);
    private readonly record struct Combat(bool Enabled, float Side, float Height, float Distance, float Enter, float Exit);
    private readonly record struct Third(bool Enabled, float Lead, float Return);

    private static PreviewFrame Between(PreviewFrame a, PreviewFrame b, float t) => new(
        Vector3.Lerp(a.Eye, b.Eye, t), Vector3.Lerp(a.Target, b.Target, t),
        Vector3.Normalize(Vector3.Lerp(a.Up, b.Up, t)), Quaternion.Slerp(a.Rotation, b.Rotation, t),
        float.Lerp(a.Fov, b.Fov, t), a.Aspect, float.Lerp(a.Stride, b.Stride, t),
        Vector3.Lerp(a.Travel, b.Travel, t), float.Lerp(a.Speed, b.Speed, t),
        float.Lerp(a.Glide, b.Glide, t), float.Lerp(a.Blur, b.Blur, t), float.Lerp(a.Bank, b.Bank, t),
        float.Lerp(a.Reticle,b.Reticle,t), float.Lerp(a.ReticleBank,b.ReticleBank,t),
        Vector3.Lerp(a.BlurFlow, b.BlurFlow, t));

    // A thumbnail, the main monitor, and arbitrary past/future samples of a rig trail
    // can share the same session. Only calculate missing ticks, never rewind the filters.
    private sealed class Clip
    {
        private readonly string scene;
        private readonly bool mounted, air, stationary;
        private readonly PreviewFrame[] frames;
        private readonly ShoulderRig rig = new();
        private readonly ShoulderMountAnchor? rider;
        private readonly ShoulderSpeedZoom speedZoom = new();
        private readonly ShoulderFlightMotion motion = new();
        private readonly ShoulderFlightFraming framing = new();
        private readonly ThirdPersonFraming third = new();
        private ShoulderGlideTransition glideFov, glide;
        private GlideEffects effects;
        private FlightReticle reticle;
        private Vector3 travel;
        private float walked, combatPhase, bank, lastHeading;
        private int count;
        private Lens lens;
        private Third thirdKey;
        private Combat combatKey;
        private MountProfile? mountKey;
        private ShoulderProfile? walkKey;

        internal Clip(string scene)
        {
            this.scene = scene;
            air = scene is "film" or "bank" or "glide";
            mounted = air || scene is "rideMotion" or "mounted";
            if (scene == "rideMotion") rider = new ShoulderMountAnchor();
            stationary = scene is "walk" or "mounted";
            frames = new PreviewFrame[stationary ? 1 : Last + 1];
        }

        internal PreviewFrame Read(Configuration cfg, float time, Lens optics)
        {
            var mount = cfg.Mounts.Current;
            var profile = mounted ? mount.MountedShoulder : cfg.WalkingShoulder;
            var combat = cfg.CombatShoulder;
            var fight = new Combat(combat.Enabled, combat.Side, combat.Height, combat.Distance,
                combat.EnterSeconds, combat.ExitSeconds);
            var normal = new Third(cfg.ThirdPersonFramingEnabled, cfg.ThirdPersonLeadPercent, cfg.ThirdPersonReturnSeconds);
            // Record value equality includes nested ShoulderProfile fields. Keep a separate
            // copy so an in-place UI drag invalidates only its own trajectory.
            if (count == 0 || optics != lens || (mounted && mountKey != mount) ||
                (!mounted && scene != "third" && walkKey != profile) ||
                (scene == "combat" && fight != combatKey) || (scene == "third" && normal != thirdKey))
            {
                lens = optics;
                thirdKey = normal;
                combatKey = fight;
                if (mounted) mountKey = mount.Copy();
                else if (scene != "third") walkKey = profile with { };
                count = 0;
                travel = default;
                walked = combatPhase = bank = lastHeading = 0;
                glide = glideFov = default;
                effects = default;
                reticle = default;
                rig.Reset();
                rider?.Reset();
                speedZoom.Reset();
                motion.Reset();
                framing.Reset();
                third.Reset();
            }
            float at = stationary ? 0 : Math.Min(Last, time * Hz);
            int before = (int)at, after = (int)MathF.Ceiling(at);
            while (count <= after)
            {
                frames[count] = Tick(count / (float)Hz, profile, mount, combat);
                ++count;
            }
            return before == after ? frames[before] : Between(frames[before], frames[after], at - before);
        }

        private static float Ramp(float t, float a, float b) => CameraTravelSpeed.SmoothRamp(t, a, b);
        private static float Pulse(float t, float a, float b, float c, float d) =>
            Ramp(t, a, b) * (1 - Ramp(t, c, d));

        // Route input in m/s and radians. A level approach precedes the S turn;
        // the ground circuit includes a brief change of grade and a complete stop.
        private void Route(float t, out float speed, out float heading, out float climb)
        {
            float pace = Pulse(t, .22f, 1.15f, 8.15f, 9.05f);
            float boost = Pulse(t, 1, 1.65f, 6, 6.8f);
            speed = pace * (air ? 14 + (scene == "glide" ? 9 * boost : 0)
                : mounted ? 9.5f + 8.5f * boost : 6 + 4 * boost);
            heading = .88f * (Pulse(t, 1.55f, 2.7f, 3.15f, 4.35f) - Pulse(t, 4.35f, 5.65f, 6.1f, 7.55f));
            climb = (air ? .64f : .16f) * (Pulse(t, 2.6f, 3.6f, 4.05f, 4.95f)
                - Pulse(t, 5.65f, 6.55f, 7.05f, 7.95f));
            if (stationary || scene == "combat") heading = speed = climb = 0;
        }

        private PreviewFrame Tick(float t, ShoulderProfile profile, MountProfile m, ShoulderCombatSettings combat)
        {
            Route(t, out float speed, out float heading, out float climb);
            var direction = Quaternion.CreateFromYawPitchRoll(-heading, climb, 0);
            travel += Vector3.Transform(-Vector3.UnitZ, direction) * (speed * Dt);
            walked += speed * Dt;
            // The paper model banks independently of the optical roll.
            var turn = (heading - lastHeading) * Hz;
            lastHeading = heading;
            float desired = mounted ? Math.Clamp(.5f * MathF.Atan2(turn * speed, 9.81f), -.58f, .58f) : 0;
            bank = float.Lerp(bank, desired, 1 - MathF.Exp(-Dt / .18f));
            var model = Quaternion.CreateFromYawPitchRoll(-heading, air ? climb : 0, -bank);
            var stride = mounted ? 0 : MathF.Sin(walked * 1.43f) * Ramp(speed, 0, 4);
            float normalizedSpeed = Math.Clamp(speed / (mounted ? 18 : 10), 0, 1);

            // The native orbit tracks most, but not all, of the change in heading.
            float yaw = -(air ? .69f : .88f) * heading;
            var orbit = Quaternion.CreateFromYawPitchRoll(yaw, lens.Pitch, 0);
            var front = Vector3.Transform(-Vector3.UnitZ, orbit);
            var up = Vector3.Transform(Vector3.UnitY, orbit);
            var target = Vector3.UnitY * (mounted ? 2.12f : 1.55f);
            if (rider != null)
            {
                // One left/right cycle spans two steps. The seat moves in the
                // rider's axes, not the orbit's, while the route stays intact.
                var pace = Ramp(speed, 0, 12);
                var phase = walked * (MathF.Tau / 8.5f);
                var bob = .16f * pace * MathF.Sin(phase);
                var sway = .12f * pace * MathF.Sin(phase * .5f);
                var lateral = Vector3.Transform(Vector3.UnitX, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -heading));
                var pivot = travel + target;
                var head = pivot + Vector3.UnitY * (.12f + bob) + lateral * sway;
                target = rider.Resolve((uint)count, Dt, 1, true, travel, head, pivot,
                    profile.RiderStabilityPercent, profile.RiderLateralStabilityPercent, -heading) - travel;
            }
            float fov = lens.Fov;
            if (scene == "third")
            {
                if (thirdKey.Enabled)
                {
                    // The third-person estimator needs a stable nonzero actor identity only.
                    third.Update(1, travel, false, yaw, Dt, false, thirdKey.Lead, thirdKey.Return);
                    target += third.Offset(1, yaw, lens.Third, fov, lens.Aspect);
                }
                return new(target - front * lens.Third, target, up, model, fov, lens.Aspect, stride,
                    travel, normalizedSpeed, 0, 0, 0);
            }

            var shift = scene == "combat" ? combat.Advance(ref combatPhase, t >= 1 && t < 6, Dt, false) : Vector3.Zero;
            rig.Follow(travel, Dt, profile.Lag, profile.MaxLag, yaw, profile.VerticalLagPercent,
                mounted ? 1 : 0, profile.RecoverySeconds, profile.TurnInertiaPercent);
            speedZoom.Update(travel, Dt, mounted, profile);
            if (air)
            {
                bool film = m.ShoulderFlightFramingEnabled;
                bool moving = m.ShoulderFlightMotionEnabled;
                // A deterministic storm sample exercises the configured weather response.
                float weather = moving ? ShoulderFlightMotion.WeatherSeverity(23) *
                    ShoulderRig.Bound(m.ShoulderFlightWeatherPercent, 0, 100, 0) * .01f : 0;
                motion.Update(travel, Dt, true, moving ? m.ShoulderFlightSwayPercent : 0,
                    moving ? m.ShoulderFlightBankDegrees : 0, weather, film);
                if (film) framing.Update(motion.Travel, motion.Turn, yaw, Dt, true, false, m.FlightComposition);
                bool fast = scene == "glide" && t >= 1 && t < 6;
                reticle.Update(film,m.ShoulderFlightReticle,motion.Travel.LengthSquared(),Dt);
                reticle.TrackBank(bank,Dt);
                glide.Update(fast, Dt, 0, fast ? .19f : .24f);
                effects.Update(true, fast, motion.Travel, Dt, m.ShoulderGlideBlurPercent, m.ShoulderGlideVibrationPercent);
                if (m.ShoulderGlideFovEnabled)
                {
                    glideFov.Update(fast, Dt, fast ? m.ShoulderGlideEnterDelay : m.ShoulderGlideExitDelay,
                        fast ? m.ShoulderGlideEnterSeconds : m.ShoulderGlideExitSeconds);
                    fov = ShoulderLens.Widen(fov, glideFov.Weight, m.ShoulderGlideFovDegrees);
                }
            }

            var range = ShoulderZoom.Range(profile.MinDistance, profile.MaxDistance, mounted);
            var selected = ShoulderRig.Bound(profile.Distance, range.Min, range.Max,
                Math.Clamp(mounted ? 3.5f : 2.2f, range.Min, range.Max));
            var distance = ShoulderZoom.PhysicalDistance(selected, shift.Z + speedZoom.Offset + framing.DistanceOffset);
            var offset = rig.Offset(yaw, profile.Side, profile.Height, new(shift.X, shift.Y), mounted);
            if (framing.Active)
                offset = framing.Apply(offset, yaw, front, distance, fov, lens.Aspect, rig.Offset(yaw, 0, 0));
            else if (motion.Sway != Vector2.Zero)
                offset += Vector3.Transform(new Vector3(motion.Sway, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw));
            target += offset;
            var eye = target - front * distance;

            if (air)
            {
                if (framing.Active)
                {
                    if (framing.TryOrbit(eye, target, 1, out var corrected)) eye = corrected;
                    var pan = ShoulderFlightFraming.Translation(motion.Sway, target - eye, lens.Fov, fov);
                    eye += pan;
                    target += pan;
                }
                // Equivalent to BodyViewScope in an unobstructed scene. Vibration
                // moves only the look target. Roll rotates up about the optical axis.
                front = Vector3.Normalize(target - eye);
                var right = Vector3.Normalize(Vector3.Cross(front, up));
                float roll = Vector3.Dot(motion.Bank, right);
                var jitter = effects.Vibration;
                var height = 2 * distance * MathF.Tan(.5f * fov);
                target += height * (right * jitter.X + Vector3.Cross(right, front) * jitter.Y);
                up = Vector3.Transform(up, Quaternion.CreateFromAxisAngle(front, roll));
            }
            var flow = effects.Blur > 0
                ? GlideBlurFlow.Project(effects.BlurVelocity, Matrix4x4.CreateLookAt(eye, target, up)
                    * Matrix4x4.CreatePerspectiveFieldOfView(fov, lens.Aspect, .01f, 1000))
                : Vector3.UnitZ;
            return new(eye, target, up, model, fov, lens.Aspect, stride, travel, normalizedSpeed,
                glide.Weight, effects.Blur, bank, reticle.Opacity, reticle.Bank, flow);
        }
    }
}
