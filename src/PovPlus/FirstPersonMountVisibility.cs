using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Common.Math;

namespace PovPlus;

internal static unsafe class FirstPersonMountVisibility
{
    internal static bool IsMountDraw(Character* rider, GameObject* target, CameraBase* camera, Vector3* eye, Vector3* lookAt)
    {
        if (target == null || rider == null || target != (GameObject*)rider->Mount.MountObject ||
            rider->Mount.MountId == 0 || (rider->Mount.Flags & 1) != 0) return false;

        // The two object-visibility callers pass the actual scene vectors. Camera
        // placement also calls this predicate, but with a proposed eye and target.
        return camera != null && eye == &camera->SceneCamera.Position && lookAt == &camera->SceneCamera.LookAtVector;
    }
}
