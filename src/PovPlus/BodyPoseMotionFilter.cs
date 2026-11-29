using System;
using System.Numerics;

namespace PovPlus;

// Keep the original animation response in model space. Track sustained torso
// pitch separately so correcting the running lean does not flatten the pose.
internal sealed class BodyPoseMotionFilter
{
    private const float MovingSpeed = 0.15f;
    private const float MotionHoldSeconds = 0.2f;
    private const float MovingTimeConstant = 0.22f;
    private const float PitchBiasTimeConstant = 0.38f;
    private const float AllowedDownwardPitch = 2 * MathF.PI / 180;
    private const float MaxPitchCorrection = 30 * MathF.PI / 180;
    private bool initialized;
    private Vector3 previousPosition;
    private float motionHold, movingBlend, pitchBias;
    private Quaternion bodyFast, bodyStageOne, bodyStageTwo;
    private Quaternion headStageOne, headStageTwo;
    internal readonly record struct Frame(Quaternion Body, Quaternion Head, float PitchCorrection);

    internal void Reset() => initialized = false;

    internal Frame Update(Quaternion body, Quaternion head, Vector3 position, float seconds, float torsoPitch = 0)
    {
        if (!BodyPoseMath.TryNormalize(body, out body) || !BodyPoseMath.TryNormalize(head, out head) ||
            !BodyPoseMath.Finite(position))
        {
            Reset();
            return new(Quaternion.Identity, Quaternion.Identity, 0);
        }
        if (!float.IsFinite(torsoPitch)) torsoPitch = 0;
        var distance = Vector3.Distance(position, previousPosition);
        // Do not carry a walking filter across a model change, teleport, or a
        // long sampling gap. Ordinary movement and start/stop never reseed it.
        if (!initialized || !float.IsFinite(seconds) || seconds < 0 || seconds > 0.5f || distance > 5)
        {
            initialized = true;
            previousPosition = position;
            motionHold = movingBlend = 0;
            bodyFast = bodyStageOne = bodyStageTwo = body;
            headStageOne = headStageTwo = head;
            pitchBias = torsoPitch;
            return new(body, head, 0);
        }
        // Repeated callbacks in the same instant must not consume an interval
        // or lose the displacement that belongs to the next real sample.
        if (seconds <= 0) return Current(head);
        var dt = Math.Min(seconds, 0.1f);
        // This is the actor root position, not the animated head/spine. Mouse
        // turns and stationary emotes therefore cannot activate stabilization.
        if (distance > MovingSpeed * seconds) motionHold = MotionHoldSeconds;
        else motionHold = Math.Max(0, motionHold - dt);
        previousPosition = position;
        var moving = motionHold > 0;
        var blendTime = moving ? 0.06f : 0.2f;
        movingBlend += ((moving ? 1f : 0f) - movingBlend) * (1 - MathF.Exp(-dt / blendTime));
        if (!moving && movingBlend < 0.0001f) movingBlend = 0;

        // Preserve the existing stationary and moving animation response.
        bodyFast = BodyPoseMath.Smooth(bodyFast, body, dt);
        Advance(ref bodyStageOne, ref bodyStageTwo, body, dt);
        Advance(ref headStageOne, ref headStageTwo, head, dt);
        pitchBias = float.Lerp(pitchBias, torsoPitch, 1 - MathF.Exp(-dt / PitchBiasTimeConstant));
        return Current(head);
    }

    private Frame Current(Quaternion head) => new(
        Quaternion.Normalize(Quaternion.Slerp(bodyFast, bodyStageTwo, movingBlend)),
        Quaternion.Normalize(Quaternion.Slerp(head, headStageTwo, movingBlend)),
        Math.Clamp(pitchBias - AllowedDownwardPitch, 0, MaxPitchCorrection) * movingBlend);

    private static void Advance(ref Quaternion first, ref Quaternion second, Quaternion target, float seconds)
    {
        // Exact decay/coupling for two equal time constants with a held input.
        // Both stages use the OLD first stage, avoiding callback-rate bias.
        var decay = MathF.Exp(-seconds / MovingTimeConstant);
        var coupling = seconds / MovingTimeConstant * decay;
        var total = 1 - decay;
        if (total <= 0) return;
        var intermediate = Quaternion.Slerp(target, first, Math.Clamp(coupling / total, 0, 1));
        second = Quaternion.Normalize(Quaternion.Slerp(second, intermediate, total));
        first = Quaternion.Normalize(Quaternion.Slerp(first, target, total));
    }
}
