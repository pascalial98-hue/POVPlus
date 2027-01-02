using System;
using System.Numerics;

namespace PovPlus;

internal enum PovPerspective { ThirdPerson, Shoulder, FirstPerson }

internal readonly record struct PerspectiveHead(Vector3 Center, Vector3 Forward, float Scale);

internal sealed class ShoulderPerspectiveBlend
{
    internal const float DefaultDuration = 1.2f, MaxDuration = 3f;
    private const int RouteSamples = 32;
    private Vector3 initialEye, initialRoot, previousRoot;
    private Vector2 initialAim;
    private PerspectiveHead? headRelativeToRoot;
    private float? yawDelta, entryAngle;
    private double? firstPoseAt;
    private Quaternion initialBodyRotation;
    private float duration, facing, side;
    private PovPerspective source;
    private PovPerspective? destination;
    private (float Weight, float Yaw)? renderedPose;

    internal bool Active => destination.HasValue;
    internal float ShoulderWeight => destination == PovPerspective.Shoulder ? renderedPose?.Weight ?? 0f : 1f;
    internal bool ActiveFor(PovPerspective mode) => destination == mode;
    internal static float SanitizeDuration(float seconds) => ShoulderRig.Bound(seconds, 0, MaxDuration, DefaultDuration);

    internal bool Start(PovPerspective from, PovPerspective to, float seconds, Vector3 root,
        Vector3 eye, Vector3 lookAt, float playerYaw, float shoulderSide, Quaternion? bodyRotation = null)
    {
        Reset();
        if (!TryAim(lookAt - eye, out initialAim) || !float.IsFinite(root.LengthSquared())) return false;
        initialEye = eye;
        initialRoot = previousRoot = root;
        initialBodyRotation = bodyRotation ?? Quaternion.Identity;
        duration = SanitizeDuration(seconds);
        facing = float.IsFinite(playerYaw) ? playerYaw : initialAim.X;
        side = shoulderSide < 0 ? -1 : 1;
        source = from;
        destination = to;
        return true;
    }

    // One continuous zoom can clear the shoulder interval before the camera
    // has finished leaving first person. Keep the live route and its clock.
    internal void ContinueOrbit(PovPerspective from, PovPerspective to)
    {
        if (destination == from && from != PovPerspective.FirstPerson && to != PovPerspective.FirstPerson)
            destination = to;
        else Reset();
    }

    internal void Reset()
    {
        destination = null;
        yawDelta = entryAngle = null;
        headRelativeToRoot = null;
        firstPoseAt = null;
        renderedPose = null;
    }

    internal bool Apply(double now, Vector3 root, PerspectiveHead? head, ref Vector3 eye, ref Vector3 lookAt)
    {
        if (!Active) return false;
        var direction = lookAt - eye;
        if (!TryAim(direction, out var aim) || !float.IsFinite(root.LengthSquared()) ||
            Vector3.DistanceSquared(root, previousRoot) > 64)
        {
            Reset();
            return false;
        }
        previousRoot = root;

        // The full interval belongs to visible motion, starting with the first
        // camera pose processed for the selected view.
        var elapsed = Math.Max(0d, now - (firstPoseAt ??= now));
        if (elapsed >= duration)
        {
            Reset();
            return false;
        }

        var weight = TransitionWeight((float)(elapsed / duration));
        var targetDelta = aim.X - initialAim.X;
        // Pick the short arc on the first frame, then unwrap changes from the
        // last destination. Aiming across the seam mid-switch stays continuous.
        yawDelta = yawDelta.HasValue
            ? yawDelta.Value + FirstPersonMath.Wrap(targetDelta - yawDelta.Value)
            : FirstPersonMath.Wrap(targetDelta);
        var yaw = initialAim.X + yawDelta.Value * weight;
        renderedPose = (weight, yaw);
        var pitch = float.Lerp(initialAim.Y, aim.Y, weight);
        var forward = new Vector3(MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), MathF.Cos(yaw) * MathF.Cos(pitch));
        var start = initialEye + (root - initialRoot);
        if (destination == PovPerspective.FirstPerson || source == PovPerspective.FirstPerson)
        {
            if (head is { } sample && float.IsFinite(sample.Center.LengthSquared()))
                headRelativeToRoot = sample with { Center = sample.Center - root };
            var aroundHead = headRelativeToRoot is { } previous
                ? previous with { Center = previous.Center + root }
                : new PerspectiveHead(destination == PovPerspective.FirstPerson ? eye : start, FacingDirection(), 1);
            var route = destination == PovPerspective.FirstPerson ? EntryRoute(start, eye, aroundHead) : ExitRoute(start, eye, aroundHead);
            eye = AtTravelDistance(route, weight);
        }
        else eye = Vector3.Lerp(start, eye, weight);
        lookAt = eye + forward * Math.Max(0.1f, direction.Length());
        return true;
    }

    internal bool TryBlendBodyRotation(Quaternion target, ref float yaw, out Quaternion rotation)
    {
        rotation = target;
        if (renderedPose is not { } pose || initialBodyRotation == Quaternion.Identity && target == Quaternion.Identity) return false;
        yaw = pose.Yaw;
        rotation = pose.Weight == 0 ? initialBodyRotation : Quaternion.Slerp(initialBodyRotation, target, pose.Weight);
        return true;
    }

    private Vector3 FacingDirection() => new(MathF.Sin(facing), 0, MathF.Cos(facing));

    private HeadRoute EntryRoute(Vector3 start, Vector3 end, PerspectiveHead head)
    {
        var forward = new Vector3(head.Forward.X, 0, head.Forward.Z);
        forward = float.IsFinite(forward.LengthSquared()) && forward.LengthSquared() > 0.0001f
            ? Vector3.Normalize(forward) : FacingDirection();
        var right = new Vector3(forward.Z, 0, -forward.X);
        var relative = start - head.Center;
        var fromSide = Vector3.Dot(relative, right);
        var fromFront = Vector3.Dot(relative, forward);
        var startAngle = MathF.Abs(fromSide) < 0.0001f && fromFront < 0 ? side * MathF.PI : MathF.Atan2(fromSide, fromFront);
        if (entryAngle is { } previous) startAngle = previous + FirstPersonMath.Wrap(startAngle - previous);
        entryAngle = startAngle;
        var startRadius = new Vector2(fromSide, fromFront).Length();
        var clearance = ShoulderRig.Bound(0.35f * head.Scale, 0.20f, 0.80f, 0.35f);
        return new HeadRoute(start, end, head.Center, forward, right, startAngle, startRadius, clearance);
    }

    private static HeadRoute ExitRoute(Vector3 start, Vector3 end, PerspectiveHead head)
    {
        var clearance = ShoulderRig.Bound(0.48f * head.Scale, 0.25f, 1f, 0.48f);
        return new HeadRoute(start, end, head.Center, Vector3.Zero, Vector3.Zero, 0, 0,
            Math.Max(start.Y, head.Center.Y + clearance));
    }

    private static Vector3 AtTravelDistance(HeadRoute route, float weight)
    {
        if (weight <= 0) return route.Start;
        if (weight >= 1) return route.End;
        // Convert eased travel distance into a position on the curve. Each part
        // of the route gets time in proportion to the distance it covers.
        Span<float> distances = stackalloc float[RouteSamples + 1];
        distances[0] = 0;
        var previous = route.Start;
        for (var i = 1; i <= RouteSamples; i++)
        {
            var point = route.Point((float)i / RouteSamples);
            distances[i] = distances[i - 1] + Vector3.Distance(previous, point);
            previous = point;
        }
        var distance = distances[RouteSamples] * weight;
        if (distance <= 0) return route.Start;
        var sample = 1;
        while (sample < RouteSamples && distances[sample] < distance) sample++;
        var length = distances[sample] - distances[sample - 1];
        var fraction = length > 0 ? (distance - distances[sample - 1]) / length : 0;
        return route.Point((sample - 1 + fraction) / RouteSamples);
    }

    private readonly record struct HeadRoute(Vector3 Start, Vector3 End, Vector3 Center, Vector3 Forward, Vector3 Right,
        float StartAngle, float StartRadius, float Clearance)
    {
        internal Vector3 Point(float progress)
        {
            if (Forward == Vector3.Zero)
            {
                // Clear the crown before retreating to the native orbit.
                var point = Vector3.Lerp(Start, End, SmoothStep((progress - 0.24f) / 0.76f));
                point.Y = float.Lerp(float.Lerp(Start.Y, Clearance, SmoothStep(progress / 0.28f)), End.Y,
                    SmoothStep((progress - 0.57f) / 0.43f));
                return point;
            }

            // Sweep around the shoulder side and approach the eyes from the front.
            var approach = SmoothStep(progress / 0.76f);
            var theta = StartAngle * (1 - SmoothStep((progress - 0.12f) / 0.65f));
            var radius = float.Lerp(StartRadius, Clearance, approach);
            var (sin, cos) = MathF.SinCos(theta);
            var outside = Center + radius * (Forward * cos + Right * sin);
            outside.Y = float.Lerp(Start.Y, End.Y, approach);
            return Vector3.Lerp(outside, End, SmoothStep((progress - 0.72f) / 0.28f));
        }
    }

    private static float TransitionWeight(float progress)
    {
        var weight = SmoothStep(progress);
        if (progress <= 0.5f) return weight;

        // Keep the original takeoff and join its deceleration at the midpoint.
        // The remaining distance tapers to zero with zero acceleration at arrival.
        var tail = 2 * progress - 1;
        var squared = tail * tail;
        return 1 - (1 - weight) * (1 - squared * squared);
    }

    private static float SmoothStep(float value)
    {
        var t = Math.Clamp(value, 0, 1);
        return t * t * (3 - 2 * t);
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
