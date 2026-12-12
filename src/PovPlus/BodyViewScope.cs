using System;
using System.Numerics;
using SceneCamera = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.Camera;
using NativeVector = FFXIVClientStructs.FFXIV.Common.Math.Vector3;

namespace PovPlus;

// Scoped inputs to Scene.Camera.UpdateRender, which builds and uploads both
// view matrices. Restore the inputs afterwards, leaving native input, movement,
// and auto-return in their original logical frame. No projection matrix edits.
internal readonly unsafe struct BodyViewScope
{
    private readonly bool active;
    private readonly NativeVector originalLook, originalUp, appliedLook, appliedUp;
    private readonly bool movedEye;
    private readonly NativeVector originalEye, appliedEye;

    internal BodyViewScope(SceneCamera* camera, float yaw, Quaternion delta)
    {
        if (camera == null || (camera->Flags & 1) == 0 ||
            !BodyPoseMath.TryView(camera->Position, camera->LookAtVector, yaw, delta, out var look, out var up)) return;
        originalLook = camera->LookAtVector;
        originalUp = camera->Vector_1;
        appliedLook = look;
        appliedUp = up;
        camera->LookAtVector = appliedLook;
        camera->Vector_1 = appliedUp;
        active = true;
    }

    internal BodyViewScope(SceneCamera* camera, Vector3 flightBank, Vector3 orbitOffset = default)
    {
        if ((flightBank == Vector3.Zero && orbitOffset == Vector3.Zero) || camera == null || (camera->Flags & 1) == 0) return;
        var eye = (Vector3)camera->Position + orbitOffset;
        var forward = (Vector3)camera->LookAtVector - eye;
        var up = (Vector3)camera->Vector_1;
        var right = Vector3.Cross(forward, up);
        if (!float.IsFinite(right.LengthSquared()) || right.LengthSquared() < 1e-8f || forward.LengthSquared() < 1e-8f) return;
        var angle = Vector3.Dot(flightBank, Vector3.Normalize(right));
        if (!float.IsFinite(angle) || (MathF.Abs(angle) < 1e-5f && orbitOffset == Vector3.Zero)) return;
        // The flight arc is purely visual. Never leave its yaw or pitch in
        // the logical camera used by movement and the next update.
        originalEye = camera->Position;
        appliedEye = eye;
        movedEye = orbitOffset != Vector3.Zero;
        originalLook = appliedLook = camera->LookAtVector;
        originalUp = camera->Vector_1;
        appliedUp = MathF.Abs(angle) < 1e-5f ? originalUp
            : Vector3.Transform(up, Quaternion.CreateFromAxisAngle(Vector3.Normalize(forward), angle));
        if (movedEye) camera->Position = appliedEye;
        camera->Vector_1 = appliedUp;
        active = true;
    }

    internal void Restore(SceneCamera* camera)
    {
        if (!active || camera == null) return;
        if (movedEye && camera->Position.Equals(appliedEye)) camera->Position = originalEye;
        if (camera->LookAtVector.Equals(appliedLook)) camera->LookAtVector = originalLook;
        if (camera->Vector_1.Equals(appliedUp)) camera->Vector_1 = originalUp;
    }
}
