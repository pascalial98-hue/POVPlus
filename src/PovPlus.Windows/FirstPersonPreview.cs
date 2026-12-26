using System;
using System.Numerics;
using static System.MathF;

namespace PovPlus.Windows;

// A seekable 12 s input sequence. No live camera, player or ImGui state is read.
internal readonly record struct FirstPersonPreview(Vector3 Eye, Vector3 Forward, Vector3 Up,
    float Fov, float Near, float Bend, bool Hide, float Approach)
{
    private const float Rad = FirstPersonMath.DegreesToRadians;

    internal static FirstPersonPreview At(Configuration cfg, string scene, float seconds, float baseFov)
    {
        var t = float.IsFinite(seconds) ? Math.Max(0, seconds) % 12 : 0;
        var phase = t * Tau / 12;
        bool pose = scene == "pose";
        var bend = pose ? (1 - Cos(phase)) * PI / 4 : 0;
        var torso = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -bend);
        var head = new Vector3(0, .92f + .77f * Cos(bend), -.77f * Sin(bend));
        var neck = pose ? Quaternion.CreateFromYawPitchRoll(47 * Rad * Sin(2 * phase),
            20 * Rad * Sin(3 * phase), 25 * Rad * Sin(4 * phase)) : Quaternion.Identity;
        // The game head uses +Z right and +X forward. Here those are +X and -Z.
        var bone = torso * neck * Quaternion.CreateFromAxisAngle(Vector3.UnitY, PI / 2);
        var offset = new Vector3(ShoulderRig.Bound(cfg.SETTINGS_CameraOffsetX, -1, 1, 0),
            .015f + ShoulderRig.Bound(cfg.SETTINGS_CameraOffsetY, -1, 1, 0),
            .10f + ShoulderRig.Bound(cfg.SETTINGS_CameraOffsetZ, -1, 1, 0));
        var eye = FirstPersonMath.HeadCameraPosition(head, bone, Matrix4x4.Identity, offset);
        var side = FirstPersonMath.Degrees(cfg.FirstPersonYawDegrees, 80, 85);
        var up = FirstPersonMath.Degrees(cfg.FirstPersonLookUpDegrees, 60, 90);
        var down = FirstPersonMath.Degrees(cfg.FirstPersonLookDownDegrees, 75, 85);
        var band = cfg.FirstPersonSoftLimits ? FirstPersonMath.Degrees(cfg.FirstPersonSoftZoneDegrees, 12, 25) : 0;
        float yaw = 0, pitch = 0, roll = 0;
        var bodyRelative = pose && cfg.FirstPersonBodyRelativeLook;
        if (scene == "turn")
        {
            int stroke = (int)(t / 3);
            var elapsed = t - 3 * stroke;
            bool lateral = stroke < 2;
            bool negative = stroke is 1 or 3;
            var lower = lateral ? -side : -down;
            var upper = lateral ? side : up;
            var amplitude = lateral ? LookDownLean.Sanitize(cfg.FirstPersonLeanSide, LookDownLean.DefaultSide)
                : LookDownLean.Sanitize(cfg.FirstPersonLeanForward, LookDownLean.DefaultForward);
            bool extend = cfg.FirstPersonLookDownLean && amplitude > 0;
            // A fixed additional mouse sweep lets sensitivity change the achieved extension.
            float direction = negative ? -1 : 1;
            float limit = negative ? -lower : upper;
            float fraction = CameraTravelSpeed.SmoothRamp(elapsed, 0, 1.35f);
            float back = CameraTravelSpeed.SmoothRamp(elapsed, 1.65f, 3);
            float angle;
            if (cfg.FirstPersonLimitLook)
            {
                var axis = new BoundaryLookAxis();
                if (lateral) axis.SetExtraSideLimit(BoundaryLookAxis.ExtraSideRange(cfg.FirstPersonLeanExtraSideDegrees));
                else axis.SetExtraDownLimit(BoundaryLookAxis.ExtraDownRange(cfg.FirstPersonLeanExtraDownDegrees, down));
                var sensitivity = BoundaryLookAxis.SanitizeSensitivity(cfg.FirstPersonLeanSensitivity);
                var travel = limit + ((lateral || negative) && extend ? 56 * Rad : Min(limit, band) * 1.02f);
                // Apply integrates SoftLookLimit.Step analytically. Reverse only the consumed
                // extension plus the base angle, just as an inward drag does at runtime.
                angle = axis.Apply(0, direction * travel * fraction, lower, upper, band, extend, lateral && extend, sensitivity);
                if (back > 0)
                {
                    var consumed = angle - axis.ExtraAngle + axis.Excess / sensitivity;
                    angle = axis.Apply(angle, -consumed * back, lower, upper, band, extend, lateral && extend, sensitivity);
                }
                var amount = axis.Excess / BoundaryLookAxis.ExtensionTravel;
                var pressure = lateral ? new Vector2(0, amount) : new Vector2(-amount, 0);
                eye += LookDownLean.ToWorld(LookDownLean.Target(pressure, cfg.FirstPersonLeanForward, cfg.FirstPersonLeanSide), PI);
            }
            else angle = direction * (lateral ? 135 : 90) * Rad * fraction * (1 - back);
            if (lateral) yaw = angle; else pitch = angle;
        }
        else if (pose)
        {
            yaw = HeadRotationWeight.Scale(47 * Rad * Follow(phase, 2, cfg.Settings_YawSmoothing),
                cfg.HeadYawWeight, cfg.YawEnabled);
            var nod = 20 * Rad * Follow(phase, 3, cfg.Settings_PitchSmoothing);
            if (!bodyRelative) nod -= PI / 4 * (1 - Follow(phase, 1, cfg.Settings_PitchSmoothing, PI / 2));
            pitch = HeadRotationWeight.Scale(nod, cfg.HeadPitchWeight, cfg.PitchEnabled);
            roll = HeadRotationWeight.Scale(25 * Rad * Follow(phase, 4, cfg.Settings_RollSmoothing),
                cfg.HeadRollWeight, cfg.RollEnabled);
            if (cfg.FirstPersonLimitLook)
            {
                yaw = FirstPersonMath.ClampYaw(yaw, 0, side);
                pitch = FirstPersonMath.ClampPitch(pitch, up, down);
            }
        }
        var tilt = ShoulderRig.Bound(cfg.CameraTiltOffset, -3, 3, 0);
        var rotation = Quaternion.CreateFromYawPitchRoll(yaw, pitch, roll - tilt);
        if (bodyRelative) rotation = torso * rotation;
        var forward = Vector3.Transform(-Vector3.UnitZ, rotation);
        var vertical = Vector3.Transform(Vector3.UnitY, rotation);
        bool hidden = false;
        float approach = 0;
        if (scene == "appearance")
        {
            var target = eye;
            var duration = ShoulderPerspectiveBlend.SanitizeDuration(cfg.PerspectiveTransitionSeconds);
            bool enter = t >= 1 && t < 7;
            var elapsed = t - (enter ? 1 : 7);
            var bounds = ShoulderZoom.Range(cfg.ShoulderMinDistance, cfg.ShoulderMaxDistance);
            var start = head + new Vector3(ShoulderRig.Bound(cfg.ShoulderSide, -1, 1, ShoulderRig.DefaultSide),
                ShoulderRig.Bound(cfg.ShoulderHeight, -.6f, .8f, ShoulderRig.DefaultHeight),
                Math.Clamp(ShoulderRig.Bound(cfg.ShoulderDistance, ShoulderZoom.SliderMin,
                    ShoulderZoom.SliderMax, ShoulderRig.DefaultDistance), bounds.Min, bounds.Max));
            eye = enter ? target : start;
            if (elapsed >= 0 && elapsed < duration)
            {
                var blend = new ShoulderPerspectiveBlend();
                var from = enter ? start : target;
                blend.Start(enter ? PovPerspective.Shoulder : PovPerspective.FirstPerson,
                    enter ? PovPerspective.FirstPerson : PovPerspective.ThirdPerson, duration,
                    Vector3.Zero, from, from + forward, PI, -1);
                var pivot = new PerspectiveHead(head, -Vector3.UnitZ, 1);
                var sample = eye;
                var aim = eye + forward;
                blend.Apply(0, Vector3.Zero, pivot, ref sample, ref aim);
                aim = eye + forward;
                blend.Apply(elapsed, Vector3.Zero, pivot, ref eye, ref aim);
            }
            approach = Vector3.Distance(eye, head);
            if (cfg.FirstPersonHideHead)
            {
                var transition = new HeadHideTransition();
                if (!enter && t >= 7)
                    transition.Update(true, false, 0, 0, cfg.FirstPersonHeadHideDistance, .18f);
                hidden = transition.Update(enter, cfg.FirstPersonDelayHeadHide, Vector3.Distance(eye, target),
                    approach, cfg.FirstPersonHeadHideDistance, .18f, cfg.FirstPersonHeadShowDistance);
            }
        }
        return new(eye, forward, vertical, Lens(cfg, baseFov, scene == "eye" ? t : 0),
            NearPlanePatch.Sanitize(cfg.CameraNearPlane), bend, hidden, approach);
    }

    // Exact steady-state response of the plugin's one-pole chaser to each harmonic
    // at a representative 60 Hz. Seeking backwards requires no simulation history.
    private static float Follow(float phase, int frequency, float smoothing, float shift = 0)
    {
        var alpha = Max(.01f, Pow(1 - ShoulderRig.Bound(smoothing, 0, 100, 60) / 100, 3));
        var (sin, cos) = SinCos(frequency * Tau / (12 * 60));
        float x = 1 - (1 - alpha) * cos, y = (1 - alpha) * sin;
        return alpha * Sin(frequency * phase + shift - Atan2(y, x)) / Sqrt(x * x + y * y);
    }

    private static float Lens(Configuration c, float baseFov, float t)
    {
        // First person starts at the optical floor. A sprint occupies seconds 2–8.
        float max = ShoulderRig.Bound(baseFov, .01f, PI - .001f, .78f);
        float min = 0, fov = 0;
        var lens = new FirstPersonFov();
        lens.Apply(ref fov, ref min, ref max, float.IsFinite(c.Setting_FOV) ? c.Setting_FOV : .75f);
        fov = Math.Clamp(fov, .001f, PI - .001f);
        float limit = FirstPersonSpeedFov.Sanitize(c.FirstPersonSpeedFovDegrees);
        if (limit == 0 || t <= 2 || t >= 10) return fov;
        var sprint = new FirstPersonSpeedFov();
        var position = Vector3.Zero;
        sprint.Update(position, .125f, false, false, limit);
        void Advance(float duration, float speed, bool boosted)
        {
            // Two seconds already covers over eight response time constants.
            for (float left = Min(duration, 2); left > .00001f; left -= .125f)
            {
                var dt = Min(.125f, left);
                position.Z -= speed * dt;
                sprint.Update(position, dt, false, boosted, limit);
            }
        }
        Advance(1, CameraTravelSpeed.NormalPace(false), false);
        Advance(t - 2, 7.8f, true);
        Advance(t - 8, CameraTravelSpeed.NormalPace(false), false);
        float added = 0;
        sprint.Apply(ref added, fov);
        return fov + added;
    }
}
