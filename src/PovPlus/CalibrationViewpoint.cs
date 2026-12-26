using System;
using System.Numerics;
using Hypostasis.Game;
using GameObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;
using SceneObjectType = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.ObjectType;

namespace PovPlus;

internal enum HeadRootSampleStatus
{
    None = 0,
    OkModelSync = 1,
    OkLocalSync = 2,
    OkBoneFallback = 3,
    NoPlayer = 4,
    NoCharacterBase = 5,
    NoSkeleton = 6,
    NoPose = 7,
    NoHeadBone = 8,
    PoseUnsynced = 9,
    NullTransform = 10,
    NonFinite = 11,
    ActorMismatch = 12,
}

internal readonly record struct CalibrationFrame(Vector3 Position, Vector3 Right, Vector3 Up, Vector3 Forward);

internal readonly record struct HeadRootSample(
    nint ActorId,
    nint SkeletonId,
    Vector3 DrawnRoot,
    Vector3 HeadWorld,
    float CharacterYaw,
    float ModelYaw = 0f);

internal static unsafe class CalibrationViewpoint
{
    private const float MaxBoneFallbackDistanceSquared = 16f;

    internal static bool TryRead(Vector3 offset, out CalibrationFrame frame)
    {
        frame = default;
        if (!TryReadCore(offset, allowBoneFallback: false, out var sample, out var rotation, out var matrix, out _)) return false;
        var right = Vector3.TransformNormal(Vector3.Transform(Vector3.UnitZ, rotation), matrix) * 0.08f;
        var up = Vector3.TransformNormal(Vector3.Transform(Vector3.UnitY, rotation), matrix) * 0.08f;
        var forward = Vector3.TransformNormal(Vector3.Transform(Vector3.UnitX, rotation), matrix) * 0.08f;
        if (!Finite(right) || !Finite(up) || !Finite(forward)) return false;
        frame = new CalibrationFrame(sample.HeadWorld, right, up, forward);
        return true;
    }

    internal static bool TryReadHeadAndRoot(Vector3 localOffset, out HeadRootSample sample) =>
        TryReadHeadAndRoot(localOffset, out sample, out _);

    internal static bool TryReadHeadAndRoot(Vector3 localOffset, out HeadRootSample sample, out HeadRootSampleStatus status)
    {
        sample = default;
        if (!TryReadCore(localOffset, allowBoneFallback: true, out var core, out _, out _, out status)) return false;
        if (core.ActorId == 0 || core.SkeletonId == 0 || !float.IsFinite(core.CharacterYaw) || !float.IsFinite(core.ModelYaw))
        {
            status = HeadRootSampleStatus.NonFinite;
            return false;
        }
        sample = core;
        return true;
    }

    private static bool TryReadCore(
        Vector3 localOffset,
        bool allowBoneFallback,
        out HeadRootSample sample,
        out Quaternion rotation,
        out Matrix4x4 matrix,
        out HeadRootSampleStatus status)
    {
        sample = default;
        rotation = default;
        matrix = default;
        status = HeadRootSampleStatus.None;

        var player = Service.ObjectTable?.LocalPlayer;
        if (player == null || player.Address == 0 || Plugin.P == null)
        {
            status = HeadRootSampleStatus.NoPlayer;
            return false;
        }
        var model = POVCameraFunctionality.GetCharacterBase(player);
        if (model == null || model->GetObjectType() != SceneObjectType.CharacterBase)
        {
            status = HeadRootSampleStatus.NoCharacterBase;
            return false;
        }
        var skeleton = model->Skeleton;
        if (skeleton == null)
        {
            status = HeadRootSampleStatus.NoSkeleton;
            return false;
        }

        var worldRotation = (Quaternion)skeleton->Transform.Rotation;
        var drawnRoot = (Vector3)skeleton->Transform.Position;
        if (!Finite(localOffset) || !Finite(drawnRoot) || !float.IsFinite(player.Rotation) ||
            !float.IsFinite(worldRotation.LengthSquared()) || worldRotation.LengthSquared() < 0.001f)
        {
            status = HeadRootSampleStatus.NonFinite;
            return false;
        }

        var normalizedWorldRotation = Quaternion.Normalize(worldRotation);
        var modelForward = Vector3.Transform(Vector3.UnitZ, normalizedWorldRotation);
        var horizontalSq = modelForward.X * modelForward.X + modelForward.Z * modelForward.Z;
        var modelYaw = float.IsFinite(horizontalSq) && horizontalSq > 1e-6f
            ? MathF.Atan2(modelForward.X, modelForward.Z)
            : player.Rotation;
        if (!float.IsFinite(modelYaw))
        {
            status = HeadRootSampleStatus.NonFinite;
            return false;
        }

        var pose = skeleton->PartialSkeletons != null && skeleton->PartialSkeletonCount is > 0 and <= 32
            ? skeleton->PartialSkeletons[0].GetHavokPose(0)
            : null;

        HeadRootSampleStatus failureStatus;
        if (pose == null)
        {
            failureStatus = HeadRootSampleStatus.NoPose;
        }
        else if (!POVCameraFunctionality.TryFindHead(pose, out var index))
        {
            failureStatus = HeadRootSampleStatus.NoHeadBone;
        }
        else
        {
            var modelSynced = pose->ModelInSync != 0;
            var localSynced = pose->LocalInSync != 0 && pose->LocalPose.Data != null && pose->LocalPose.Length > index;
            if (pose->ModelPose.Data == null || pose->ModelPose.Length <= index || (!modelSynced && !localSynced))
            {
                failureStatus = HeadRootSampleStatus.PoseUnsynced;
            }
            else if (!Plugin.P.TryCameraHeadTransform(pose, index, out var head))
            {
                failureStatus = HeadRootSampleStatus.NullTransform;
            }
            else
            {
                var localHead = new Vector3(head.Translation.X, head.Translation.Y, head.Translation.Z);
                var rawRotation = new Quaternion(head.Rotation.X, head.Rotation.Y, head.Rotation.Z, head.Rotation.W);
                var scale = new Vector3(model->Scale.X, model->Scale.Y, model->Scale.Z) * ((float*)model)[169];
                if (!Finite(localHead) || !Finite(scale) ||
                    !float.IsFinite(rawRotation.LengthSquared()) || rawRotation.LengthSquared() < 0.001f)
                {
                    failureStatus = HeadRootSampleStatus.NonFinite;
                }
                else
                {
                    rotation = Quaternion.Normalize(rawRotation);
                    matrix = Matrix4x4.CreateScale(scale) * Matrix4x4.CreateFromQuaternion(normalizedWorldRotation) *
                        Matrix4x4.CreateTranslation(drawnRoot);
                    var headWorld = FirstPersonMath.HeadCameraPosition(localHead, rotation, matrix, localOffset);
                    if (!Finite(headWorld))
                    {
                        failureStatus = HeadRootSampleStatus.NonFinite;
                    }
                    else
                    {
                        sample = new HeadRootSample(player.Address, (nint)skeleton, drawnRoot, headWorld, player.Rotation, modelYaw);
                        status = modelSynced ? HeadRootSampleStatus.OkModelSync : HeadRootSampleStatus.OkLocalSync;
                        return true;
                    }
                }
            }
        }

        if (allowBoneFallback)
        {
            var read = Common.getWorldBonePosition.Invoke;
            var fallbackHead = Vector3.Zero;
            if (read != null &&
                read((GameObject*)player.Address, 1, &fallbackHead) &&
                Finite(fallbackHead) &&
                Vector3.DistanceSquared(fallbackHead, drawnRoot) <= MaxBoneFallbackDistanceSquared)
            {
                sample = new HeadRootSample(player.Address, (nint)skeleton, drawnRoot, fallbackHead, player.Rotation, modelYaw);
                status = HeadRootSampleStatus.OkBoneFallback;
                return true;
            }
        }

        status = failureStatus;
        return false;
    }

    private static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
