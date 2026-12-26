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

    internal BodyViewScope(SceneCamera* camera, Vector3 flightBank, Vector3 orbitOffset = default,
        Vector3 translation = default, Vector2 vibration = default)
    {
        if ((flightBank == Vector3.Zero && orbitOffset == Vector3.Zero && translation == Vector3.Zero && vibration == Vector2.Zero) ||
            camera == null || (camera->Flags & 1) == 0 || !float.IsFinite(translation.LengthSquared())) return;
        var eye = (Vector3)camera->Position + orbitOffset;
        var forward = (Vector3)camera->LookAtVector - eye;
        var up = (Vector3)camera->Vector_1;
        var right = Vector3.Cross(forward, up);
        if (!float.IsFinite(right.LengthSquared()) || right.LengthSquared() < 1e-8f || forward.LengthSquared() < 1e-8f) return;
        var angle = Vector3.Dot(flightBank, Vector3.Normalize(right));
        if (!float.IsFinite(angle) || (MathF.Abs(angle) < 1e-5f && orbitOffset == Vector3.Zero &&
            translation == Vector3.Zero && vibration == Vector2.Zero)) return;
        // Sway translates both endpoints. Glide vibration only offsets the
        // render target by a small fraction of the projected screen height.
        var tremor = Vector3.Zero;
        if (vibration != Vector2.Zero && float.IsFinite(vibration.LengthSquared()) && camera->RenderCamera != null)
        {
            var fov = ShoulderRig.Bound(camera->RenderCamera->FoV, .1f, 2.96f, .78f);
            var height = 2 * forward.Length() * MathF.Tan(fov * .5f);
            var screenRight = Vector3.Normalize(right);
            var screenUp = Vector3.Normalize(Vector3.Cross(screenRight, forward));
            tremor = height * (screenRight * vibration.X + screenUp * vibration.Y);
        }
        originalEye = camera->Position;
        appliedEye = eye + translation;
        movedEye = orbitOffset != Vector3.Zero || translation != Vector3.Zero;
        originalLook = camera->LookAtVector;
        appliedLook = (Vector3)originalLook + translation + tremor;
        originalUp = camera->Vector_1;
        appliedUp = MathF.Abs(angle) < 1e-5f ? originalUp
            : Vector3.Transform(up, Quaternion.CreateFromAxisAngle(Vector3.Normalize(forward), angle));
        if (movedEye) camera->Position = appliedEye;
        if (translation != Vector3.Zero || tremor != Vector3.Zero) camera->LookAtVector = appliedLook;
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
