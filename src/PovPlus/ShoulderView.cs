using System;
using System.Diagnostics;
using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Hooking;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Graphics.Environment;
using FFXIVClientStructs.FFXIV.Client.Sound;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;
using Hypostasis.Game;
using Hypostasis.Game.Structures;
using AtkStage = FFXIVClientStructs.FFXIV.Component.GUI.AtkStage;
using NativeInputData = FFXIVClientStructs.FFXIV.Client.System.Input.InputData;
using InputId = FFXIVClientStructs.FFXIV.Client.System.Input.InputId;
using UIInputData = FFXIVClientStructs.FFXIV.Client.UI.UIInputData;
using SceneManager = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.CameraManager;
using SceneCamera = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.Camera;
using NativeCharacter = FFXIVClientStructs.FFXIV.Client.Game.Character.Character;
using GameObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;
using SceneObjectType = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.ObjectType;
using CharacterBase = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.CharacterBase;

namespace PovPlus;

internal sealed unsafe class ShoulderView : IDisposable
{
    // The CN world camera asks this virtual permission after resolving the
    // game's CAMERA_MODE binding. Zoom also asks, without this action.
    private const InputCode TogglePerspective = (InputCode)0x2e;
    // CN Camera.UpdateState checks CAMERA_ZOOMMODE after ZOOMIN/OUT,
    // then samples the mapped camera Y axis. InputCode omits that name.
    private const InputCode PadZoomMode = (InputCode)0x3c;
    private const int CameraYAxis = 6;
    private const string GateSignature = "40 53 48 83 EC 20 48 8B D9 48 8D 0D ?? ?? ?? ?? E8 ?? ?? ?? ?? 84 C0 75 ?? 38 83 ?? ?? ?? ?? 75 ?? B0 01";
    private const string MovementYawSignature = "48 63 81 84 01 00 00 83 F8 06 77 ?? 4C 8D 05 ?? ?? ?? ?? 41 8B 94 80 ?? ?? ?? ?? 49 03 D0 FF E2 F3 0F 10 81 40 01 00 00";
    private const string FinishPerspectiveSignature = "4C 8B DC 49 89 5B ?? 49 89 73 ?? 55 57 41 56 49 8D 6B ?? 48 81 EC ?? ?? ?? ?? 45 0F 29 4B ?? 48 8B 05 ?? ?? ?? ?? 48 33 C4 48 89 45 ?? F3 0F 10 81 A0 01 00 00";
    private const string PerspectiveSoundSignature = "E8 ?? ?? ?? ?? C7 87 A0 01 00 00 00 00 00 3F 85 DB";
    private const int PerspectiveSoundId = 30;
    private const int MouseTurnButtons = (int)InputManager.MouseButtonHoldState.Left | (int)InputManager.MouseButtonHoldState.Right;
    private delegate byte CanChangePerspective(GameCamera* camera);
    private delegate float ReadMovementYaw(GameCamera* camera);
    private delegate void FinishPerspective(GameCamera* camera, Vector3* lookAt, Vector3* eye, byte changed);
    private readonly Hook<CanChangePerspective> gate;
    private readonly Hook<Camera.Delegates.UpdateState> inputUpdate;
    private readonly Hook<Camera.Delegates.Update> cameraUpdate;
    private readonly Hook<ReadMovementYaw>? movementYaw;
    private readonly Hook<FinishPerspective>? finishPerspective;
    private readonly delegate* unmanaged<SoundManager*, int, byte, nint> playPerspectiveSound;
    private readonly GameCamera* owner;
    private readonly nint table;
    private readonly ShoulderCycle cycle;
    private readonly ShoulderRig rig = new();
    private readonly ShoulderZoom zoom = new();
    private readonly ShoulderSpeedZoom speedZoom = new();
    private readonly ShoulderFlightMotion flight = new();
    private readonly ShoulderFlightFraming flightFraming = new();
    private readonly ThirdPersonFraming thirdPerson = new();
    private readonly ImmersiveSignalSession actionSignals = new(
        static () => new BlmSignalCollector(),
        static ex => Service.Log.Warning(ex, "POV+ action sampling unavailable. Keeping base camera motion."));
    internal bool ActionSignalsFailed => actionSignals.Failed;
    internal bool ImmersiveMotionFailed { get; private set; }
    private readonly ImmersiveMotionRouter immersiveRouter = new();
    private bool immersiveSampled;
    private uint gaitFrame;
    private nint gaitActor;
    private bool gaitShoulder;
    private long previewRequestedUntil;
    private (float BaseFov, float Aspect, float Pitch, float ThirdDistance, float ThirdFov, bool Valid) PreviewLens;
    internal (float BaseFov, float Aspect, float Pitch, float ThirdDistance, float ThirdFov, bool Valid) ReadPreviewLens()
    {
        previewRequestedUntil = Environment.TickCount64 + 200;
        return PreviewLens;
    }
    private Vector3 flightOrbitOffset, flightTranslation;
    private bool RenderSway => flightFraming.Active && finishPerspective != null && BodyRelativeLook.RenderAvailable;
    private FlightReticle reticle;
    internal float FlightReticleOpacity => reticle.Opacity;
    internal float FlightReticleBank => reticle.Bank;
    private ShoulderGlideTransition glideFov;
    private GlideEffects glideEffects;
    internal float GlideBlur => glideEffects.Blur > 0 && Active && riding && InWorld() && owner->mode == 1
        ? glideEffects.Blur * blend * perspective.ShoulderWeight : 0;
    private bool glideProjectionUnavailable;
    internal Vector3 GlideProjection
    {
        get
        {
            if (glideProjectionUnavailable) return Vector3.UnitZ;
            try
            {
                var control = Control.Instance();
                return control == null ? Vector3.UnitZ
                    : GlideBlurFlow.Project(glideEffects.BlurVelocity, control->ViewProjectionMatrix);
            }
            catch (Exception ex)
            {
                glideProjectionUnavailable = true;
                Service.Log.Warning(ex, "POV+ flight projection unavailable. Using centered glide blur.");
                return Vector3.UnitZ;
            }
        }
    }
    private uint? glideFrame;
    private readonly ShoulderMountAnchor mountAnchor = new();
    private readonly ShoulderWalkingHeight walkingHeight = new();
    private readonly ShoulderPerspectiveBlend perspective = new();
    private HybridFramingBlend hybridFraming;
    private Vector3 departingOrbit, departingShift, departingBank;
    private float departingYaw;
    private uint? perspectiveRequestFrame;
    private nint perspectiveActor;
    private ShoulderFreeLook freeLook;
    private uint? freeLookReturnFrame;
    private CameraValueOverride orbitFloor;
    private float originalDistance, entryTime, zoomTime, blend, mountWeight;
    private float combatPhase;
    private Vector3 combatOffset;
    private bool riding, processingWheel;
    // Retain the outgoing mount during the blend back to walking.
    private MountProfile mountedSettings = new();
    private Vector2 previousMountOffset;
    private float mountChangeTime;
    private Vector2 MountOffset
    {
        get
        {
            var p = mountedSettings.MountedShoulder;
            var target = new Vector2(p.Side, p.Height);
            return mountChangeTime >= ShoulderRig.DefaultEntryTime ? target :
                Vector2.Lerp(previousMountOffset, target, ShoulderRig.EntryBlend(mountChangeTime, ShoulderRig.DefaultEntryTime));
        }
    }
    private ShoulderProfile Profile => riding ? mountedSettings.MountedShoulder : Config.WalkingShoulder;
    private long? saveDistanceAt;
    private uint? motionFrame;
    private nint actor;
    internal bool Active => cycle.Active && actor != 0 && !Failed &&
        (Config.ShoulderCycleEnabled || (Config.ShoulderOnMount && cycle.Automatic) ||
         (Config.ShoulderOnMove && cycle.MovementAutomatic));
    // UI snapshots are published on the framework thread, never read from the native camera in Draw.
    internal PovPerspective? LivePerspective { get; private set; }
    internal bool LiveMounted { get; private set; }
    internal bool Failed { get; private set; }
    internal bool FreeLookUnavailable => movementYaw == null;
    private static Configuration Config => Plugin.P.Configuration;

    internal ShoulderView(GameCamera* camera, ShoulderCycle cycle)
    {
        this.cycle = cycle;
        owner = camera;
        table = (nint)camera->vtbl;
        if (camera->vtbl[23] != Service.SigScanner.ScanText(GateSignature) ||
            InputManager.StaticAddressPointers.pInstance == null || InputManager.MemberFunctionPointers.GetInputStatus == null ||
            BGCollisionModule.MemberFunctionPointers.RaycastMaterialFilter == null)
            throw new InvalidOperationException("World camera or input/collision bindings are unavailable.");
        gate = Service.GameInteropProvider.HookFromAddress<CanChangePerspective>(camera->vtbl[23], OnPermission);
        try
        {
            inputUpdate = Service.GameInteropProvider.HookFromAddress<Camera.Delegates.UpdateState>(
                (nint)((Camera*)camera)->VirtualTable->UpdateState, UpdateCameraInput);
            cameraUpdate = Service.GameInteropProvider.HookFromAddress<Camera.Delegates.Update>(
                (nint)((Camera*)camera)->VirtualTable->Update, UpdateCamera);
            cameraUpdate.Enable();
            inputUpdate.Enable();
            gate.Enable();
        }
        catch { cameraUpdate?.Dispose(); inputUpdate?.Dispose(); gate.Dispose(); throw; }

        try
        {
            movementYaw = Service.GameInteropProvider.HookFromAddress<ReadMovementYaw>(
                Service.SigScanner.ScanText(MovementYawSignature), GetMovementYaw);
            movementYaw.Enable();
        }
        catch (Exception ex)
        {
            movementYaw?.Dispose();
            movementYaw = null;
            Service.Log.Warning(ex, "POV+ shoulder free-look movement reference unavailable.");
        }

        try
        {
            finishPerspective = Service.GameInteropProvider.HookFromAddress<FinishPerspective>(
                Service.SigScanner.ScanText(FinishPerspectiveSignature), FinishPerspectiveBlend);
            finishPerspective.Enable();
        }
        catch (Exception ex)
        {
            finishPerspective?.Dispose();
            finishPerspective = null;
            Service.Log.Warning(ex, "POV+ shoulder perspective blending unavailable.");
        }

        if (Service.SigScanner.TryScanText(PerspectiveSoundSignature, out var sound))
            playPerspectiveSound = (delegate* unmanaged<SoundManager*, int, byte, nint>)sound;
    }

    private bool SameCamera() => Common.CameraManager != null && Common.CameraManager->worldCamera == owner &&
        (nint)owner->vtbl == table;

    private static bool ChangingArea => Service.Condition[ConditionFlag.BetweenAreas] || Service.Condition[ConditionFlag.BetweenAreas51];

    private bool InWorld()
    {
        if (!Config.Setting_ModEnabled || Plugin.P.CalibrationActive ||
            !SameCamera() || owner->mode is not (0 or 1) || ((Camera*)owner)->IsEventCameraAutoControl ||
            Service.ClientState.IsGPosing || Service.ObjectTable.LocalPlayer == null) return false;
        var c = Service.Condition;
        if (ChangingArea || c[ConditionFlag.WatchingCutscene] ||
            c[ConditionFlag.WatchingCutscene78] || c[ConditionFlag.OccupiedInCutSceneEvent]) return false;
        var scene = SceneManager.Instance();
        return scene != null && scene->CurrentCamera == &((CameraBase*)owner)->SceneCamera;
    }

    // Observe the mapped controls, not residual movement (e.g. coasting or
    // landing). A new movement after releasing the controls uses the new view.
    private static bool MountedTravelHeld()
    {
        if (InputManager.MemberFunctionPointers.IsAutoRunning != null && InputManager.IsAutoRunning()) return true;
        var ui = UIInputData.Instance();
        if (ui == null) return false;
        return ui->IsInputIdDown(InputId.MOVE_FORE) || ui->IsInputIdDown(InputId.MOVE_BACK) ||
            ui->IsInputIdDown(InputId.MOVE_LEFT) || ui->IsInputIdDown(InputId.MOVE_RIGHT) ||
            ui->IsInputIdDown(InputId.MOVE_STRIFE_L) || ui->IsInputIdDown(InputId.MOVE_STRIFE_R) ||
            ui->GamepadInputs.LeftStickX is < -15 or > 15 || ui->GamepadInputs.LeftStickY is < -15 or > 15;
    }

    private bool TrackFreeLook(float? nativeYaw = null)
    {
        if (Active && owner->mode == 1 && movementYaw != null)
        {
            var input = InputManager.Instance();
            var buttons = input->MouseButtonHoldStateRaw;
            var drag = ShoulderFreeLook.LeftDrag(buttons, input->MouseDragActive);
            if ((freeLook.HasHeading || drag) &&
                MouseLookKeys.Foreground && InWorld() && Service.ObjectTable.LocalPlayer!.Address == actor)
            {
                // Capture before native rotation consumes this frame's mouse input.
                var yaw = drag && !freeLook.Active ? nativeYaw ?? movementYaw.Original(owner) : 0;
                var autoReturn = Config.MountedFreeLookAutoReturn || !IsRiding();
                freeLook.UpdateInput(buttons, input->MouseDragActive,
                    new Vector2(owner->currentHRotation, owner->currentVRotation), yaw,
                    autoReturn, !autoReturn && MountedTravelHeld());
                return freeLook.HasHeading;
            }
        }
        freeLook = default;
        return false;
    }

    internal int FreeLookRotationMode(GameCamera* camera, int nativeMode) =>
        camera == owner && TrackFreeLook() ? freeLook.RotationMode(nativeMode) : nativeMode;

    private float GetMovementYaw(GameCamera* camera)
    {
        var nativeYaw = movementYaw!.Original(camera);
        if (camera != owner) return nativeYaw;
        try { return TrackFreeLook(nativeYaw) ? freeLook.MovementYaw(nativeYaw) : nativeYaw; }
        catch (Exception ex) { Stop(ex); return nativeYaw; }
    }

    private ZoomGuard zoomGuard;
    private ShoulderZoomStop zoomStop;
    private static bool StopAtShoulder => Config.HybridWheelEnabled && Config.ShoulderCycleEnabled && Config.HybridStopAtShoulder;

    private void ResetZoomGesture()
    {
        zoomGuard = default;
        zoomStop = default;
    }

    private uint? lastZoomFrame;
    private bool readingHybridZoom;

    private HybridZoom? ReadHybridZoom(Camera* camera, out bool blockNativeSwitch)
    {
        blockNativeSwitch = false;
        if (!Config.HybridWheelEnabled) return null;
        var ui = UIInputData.Instance();
        var framework = Framework.Instance();
        if (ui == null || !ui->CursorInputs.IsGameWindowFocused || framework == null || !ValidZoomBounds())
        {
            ResetZoomGesture();
            return null;
        }
        var frame = framework->FrameCounter;
        if (lastZoomFrame == frame || perspectiveRequestFrame == frame)
        {
            blockNativeSwitch = lastZoomFrame == frame;
            return null;
        }

        var input = InputManager.Instance();
        bool outward;
        bool pad = ui->UIFilteredCursorInputs.MouseWheel == 0;
        if (pad)
        {
            bool zoomMode = input->GetInputStatus(PadZoomMode);
            int axis = !zoomMode ? 0 : NativeInputData.MemberFunctionPointers.GetAxisInput != null
                ? ui->GetAxisInput(CameraYAxis) : ui->GamepadInputs.RightStickY;
            if (HybridZoom.PadDirection(zoomMode, axis) is not { } direction)
            {
                // The game accepts any nonzero Y at the native stops. Don't
                // let drift bypass our guard via its direct first/third switch.
                blockNativeSwitch = axis != 0;
                if (Plugin.P.UiCapturesMouse || ui->CursorInputs.MouseWheel != 0) ResetZoomGesture();
                else
                {
                    zoomGuard.ReleasePad();
                    zoomStop.ReleasePad();
                }
                return null;
            }
            // Leave focused menus and Dalamud navigation in charge of the stick.
            var stage = AtkStage.Instance();
            if (Hypostasis.Dalamud.DalamudApi.GamepadState?.EnableGamepadNav == true ||
                stage == null || stage->RaptureAtkUnitManager == null ||
                stage->RaptureAtkUnitManager->FocusedAddon != null)
            {
                ResetZoomGesture();
                return null;
            }
            outward = direction;
        }
        else
        {
            // Preserve the wheel's binding and modifier handling, independent
            // of the controller. Never read an unfiltered physical stick.
            bool zoomIn = input->GetInputStatus(InputCode.CAMERA_ZOOMIN);
            bool zoomOut = input->GetInputStatus(InputCode.CAMERA_ZOOMOUT);
            if (Plugin.P.UiCapturesMouse || (zoomIn == zoomOut && MouseLookKeys.Modifiers != 0))
            {
                ResetZoomGesture();
                return null;
            }
            outward = zoomIn != zoomOut ? zoomOut : ui->UIFilteredCursorInputs.MouseWheel < 0;
        }
        if (!MouseLookKeys.Foreground)
        {
            ResetZoomGesture();
            return null;
        }
        lastZoomFrame = frame;
        blockNativeSwitch = true;
        return new HybridZoom(CurrentPerspective(), camera->Distance, camera->FoV, zoom.Selected,
            outward, frame, pad);
    }

    private bool SwitchFromZoom(Camera* camera, HybridZoom sample)
    {
        if (!InWorld() || !ValidZoomBounds()) return false;
        bool mounted = IsRiding();
        if (sample.From == PovPerspective.Shoulder && (!Active || actor != Service.ObjectTable.LocalPlayer!.Address ||
            mounted != riding || (mounted && !ReferenceEquals(Config.Mounts.Current, mountedSettings)))) return false;
        var profile = mounted ? Config.Mounts.Current.MountedShoulder : Config.WalkingShoulder;
        var range = ShoulderZoom.Range(profile.MinDistance, profile.MaxDistance, mounted);
        var change = sample.Resolve(Config.ShoulderCycleEnabled, camera->Distance, camera->FoV,
            camera->MinDistance, camera->MaxDistance, range);
        var now = Environment.TickCount64;
        if (StopAtShoulder && zoomStop.BlocksFirstPerson(sample, change, camera->Distance,
            range.Min, camera->MinDistance, now))
        {
            // Still let UpdateDistance consume the in-range part of this step.
            // Rejected input cannot pre-confirm a subsequent first-person switch.
            zoomGuard = default;
            return false;
        }
        if (change.HasValue && gate.Original(owner) == 0)
        {
            zoomGuard = default;
            return false;
        }
        bool confirmed = !Config.HybridWheelGuard ||
            zoomGuard.Record(sample, Config.ShoulderCycleEnabled, mounted, now, change);
        if (change is not { } step) return false;
        if (!confirmed)
        {
            // Return false so the shoulder path still applies in-range zoom.
            // At a native stop don't let unconfirmed input change optical zoom.
            if (sample.From != PovPerspective.Shoulder)
            {
                camera->Distance = sample.HeldDistance(step, camera->MinDistance, camera->MaxDistance, range.Max);
                if (float.IsFinite(sample.BeforeFov)) camera->FoV = sample.BeforeFov;
            }
            return false;
        }

        // The native update has consumed this input. The solved scene still
        // holds the visible source pose, even when reversing an unfinished blend.
        if (step.To != PovPerspective.FirstPerson && !CalibrationCamera.EnsureThirdPerson(camera)) return false;
        var managed = BeginPerspective(sample.Frame, sample.From, step.To, zooming: true);
        if (sample.From == PovPerspective.Shoulder)
            RestoreZoom(returnDistance: step.To == PovPerspective.ThirdPerson ? step.Distance : null);
        if (step.To == PovPerspective.FirstPerson && camera->ZoomMode != CameraZoomMode.FirstPerson)
        {
            if (camera->Distance <= 0) camera->Distance = step.Distance;
            if (!CalibrationCamera.RestoreFirstPerson(camera, 0))
            {
                perspective.Reset();
                return false;
            }
        }
        cycle.CompleteZoomSwitch(sample.Frame, step.To);
        if (step.To == PovPerspective.Shoulder)
        {
            Attach(managed, step.Distance);
            // BeginPerspective cleared the old guard. Carry only this inward
            // gesture, even if a single input spanned the whole shoulder range.
            if (StopAtShoulder && sample.From == PovPerspective.ThirdPerson)
                zoomStop.Approach(sample.Gamepad, now);
        }
        else if (step.To == PovPerspective.ThirdPerson && sample.From == PovPerspective.FirstPerson)
            camera->Distance = camera->InterpDistance = step.Distance;
        // A wheel or stick gesture is continuous zoom. The optional HUD
        // follows the new view independently, without a perspective chime.
        return true;
    }

    private void UpdateCameraInput(Camera* camera)
    {
        var scope = default(ShoulderWheelScope);
        HybridZoom? request = null;
        if ((GameCamera*)camera == owner && !Failed && (Active || Config.HybridWheelEnabled))
        {
            try
            {
                if (Active && owner->mode == 1) TrackFreeLook();
                // A real perspective toggle must see the original lens bounds
                // when the game saves the third-person view on its way out.
                if (InWorld() && !InputManager.Instance()->GetInputStatus(TogglePerspective))
                {
                    bool shoulder = Active && owner->mode == 1;
                    if (shoulder) UpdateDistance();
                    request = ReadHybridZoom(camera, out readingHybridZoom);
                    if (shoulder)
                    {
                        scope = new ShoulderWheelScope(camera);
                        processingWheel = true;
                    }
                }
                else ResetZoomGesture();
            }
            catch (Exception ex) { Stop(ex); }
        }
        try { inputUpdate.Original(camera); }
        finally
        {
            scope.Restore(camera);
            if ((GameCamera*)camera == owner)
            {
                bool shoulder = processingWheel;
                readingHybridZoom = processingWheel = false;
                try
                {
                    bool switched = !Failed && request is { } sample && SwitchFromZoom(camera, sample);
                    if (!switched && shoulder && Active && InWorld() && owner->mode == 1) UpdateDistance(wheel: true);
                }
                catch (Exception ex) { Stop(ex); }
            }
        }
    }

    private void UpdateCamera(Camera* camera)
    {
        var fov = default(CameraValueOverride);
        if ((GameCamera*)camera == owner && Active && owner->mode == 1)
        {
            try
            {
                ReturnFreeLook();
                if (InWorld() && Service.ObjectTable.LocalPlayer!.Address == actor &&
                    ShoulderLens.Valid(camera->FoV, camera->MinFoV, camera->MaxFoV))
                {
                    // Update consumes FoV as the target of the native lens
                    // interpolation. Keep the optical zoom value for UpdateState.
                    var weight = UpdateGlideWeight();
                    fov.Apply(ref camera->FoV, ShoulderLens.Widen(camera->MaxFoV, weight, mountedSettings.ShoulderGlideFovDegrees));
                }
            }
            catch (Exception ex) { Stop(ex); }
        }
        try { cameraUpdate.Original(camera); }
        finally
        {
            fov.Restore(ref camera->FoV);
            if ((GameCamera*)camera == owner && perspective.Active && !HasPerspectiveBlend(owner)) perspective.Reset();
        }
    }

    private void ReturnFreeLook()
    {
        if (!TrackFreeLook() || !freeLook.Returning) return;
        var framework = Framework.Instance();
        if (framework == null || freeLookReturnFrame == framework->FrameCounter) return;
        freeLookReturnFrame = framework->FrameCounter;
        var orbit = freeLook.AdvanceReturn(ShoulderRig.Bound(framework->FrameDeltaTime, 0, 0.25f, 0));
        owner->currentHRotation = orbit.X;
        owner->currentVRotation = owner->minVRotation <= owner->maxVRotation
            ? Math.Clamp(orbit.Y, owner->minVRotation, owner->maxVRotation) : orbit.Y;
    }

    private float UpdateGlideWeight()
    {
        if (!mountedSettings.ShoulderGlideFovEnabled || !IsRiding() || Service.Condition[ConditionFlag.Diving])
        {
            glideFov = default;
            glideFrame = null;
            return 0;
        }

        var framework = Framework.Instance();
        if (framework == null) return 0;
        if (glideFrame != framework->FrameCounter)
        {
            glideFrame = framework->FrameCounter;
            var dt = ShoulderRig.Bound(framework->FrameDeltaTime, 0, 0.25f, 0);
            var gliding = IsGliding((NativeCharacter*)actor);
            glideFov.Update(gliding, dt,
                gliding ? mountedSettings.ShoulderGlideEnterDelay : mountedSettings.ShoulderGlideExitDelay,
                gliding ? mountedSettings.ShoulderGlideEnterSeconds : mountedSettings.ShoulderGlideExitSeconds);
        }
        return glideFov.Weight;
    }

    private static bool IsGliding(NativeCharacter* rider)
    {
        if (!Service.Condition[ConditionFlag.InFlight]) return false;
        var mount = rider->Mount.MountObject;
        return ShoulderLens.IsGlideTimeline(
            mount == null ? null : mount->Timeline.TimelineSequencer.TimelineIds[ShoulderLens.MountGlideSlot],
            rider->Timeline.TimelineSequencer.TimelineIds[ShoulderLens.RiderGlideSlot]);
    }

    private byte OnPermission(GameCamera* camera)
    {
        var native = gate.Original(camera);
        if (native == 0 || Failed || camera != owner) return native;
        try
        {
            if (!InWorld()) return native;
            if (!InputManager.Instance()->GetInputStatus(TogglePerspective))
            {
                // This permission also gates zoom-to-first-person at minimum
                // distance. Ordinary orbit changes are calculated separately.
                if (readingHybridZoom && camera->mode == 0) return 0;
                return (Active || readingHybridZoom) && camera->mode == 1 &&
                    (camera->currentZoom <= camera->minZoom + 0.0001f || camera->controlType == 3) ? (byte)0 : native;
            }
            var framework = Framework.Instance();
            if (framework == null || !ValidZoomBounds()) return native;
            var from = CurrentPerspective();
            var wasActive = cycle.Active;
            var allow = cycle.AllowToggle(framework->FrameCounter, camera->mode == 1, Config.ShoulderCycleEnabled);
            var enteredShoulder = !wasActive && cycle.Active;
            var managed = false;
            if ((allow || enteredShoulder) && perspectiveRequestFrame != framework->FrameCounter)
            {
                var to = enteredShoulder ? PovPerspective.Shoulder :
                    from == PovPerspective.FirstPerson ? PovPerspective.ThirdPerson : PovPerspective.FirstPerson;
                managed = BeginPerspective(framework->FrameCounter, from, to);
            }
            if (enteredShoulder)
            {
                Attach(managed);
                PlaySwitchSound(framework);
            }
            else if (wasActive && !cycle.Active && actor != 0)
            {
                RestoreZoom();
            }
            return allow ? native : (byte)0;
        }
        catch (Exception ex) { Stop(ex); return native; }
    }

    private void PlaySwitchSound(Framework* framework)
    {
        if (!Config.HybridWheelEnabled && playPerspectiveSound != null && framework->SoundManager != null)
            playPerspectiveSound(framework->SoundManager, PerspectiveSoundId, 1);
    }

    private void UpdateMovementSwitch(float dt)
    {
        var framework = Framework.Instance();
        if (framework == null) return;
        var player = Service.ObjectTable.LocalPlayer!;
        var frame = framework->FrameCounter;
        var target = cycle.MovementTarget(frame, player.Address, player.Position, dt,
            IsRiding(), Config.ShoulderOnMount, owner->mode == 0,
            pauseForCombat: Config.PauseShoulderOnMoveInCombat && Service.Condition[ConditionFlag.InCombat]);
        if (target == null || owner->mode != 1 || perspectiveRequestFrame == frame || freeLook.Active ||
            !ValidZoomBounds() || InputManager.Instance()->GetInputStatus(TogglePerspective) ||
            gate.Original(owner) == 0) return;

        // Both views use the same native third-person camera. Blend from the
        // currently visible pose, including when a short run reverses a blend.
        var managed = BeginPerspective(frame, CurrentPerspective(), target.Value);
        cycle.CompleteMovementSwitch(target.Value);
        if (target == PovPerspective.Shoulder) Attach(managed);
        else RestoreZoom();
    }

    private void UpdateMountSwitch()
    {
        var framework = Framework.Instance();
        if (framework == null) return;
        var frame = framework->FrameCounter;
        var from = owner->mode == 0 ? PovPerspective.FirstPerson :
            cycle.Active ? PovPerspective.Shoulder : PovPerspective.ThirdPerson;
        var territory = Service.ClientState.TerritoryType;
        var condition = Service.Condition;
        var inDuty = condition[ConditionFlag.BoundByDuty] || condition[ConditionFlag.BoundByDuty56] ||
                     condition[ConditionFlag.BoundByDuty95];
        var target = cycle.MountTarget(frame, IsRiding(), from, Config.ShoulderMountThirdPersonOnly,
            territory, inDuty, Config.Mounts.Id);
        if (target == null || !ValidZoomBounds() || InputManager.Instance()->GetInputStatus(TogglePerspective) ||
            gate.Original(owner) == 0) return;

        var camera = (Camera*)owner;
        if (target == PovPerspective.Shoulder)
        {
            var distance = camera->Distance;
            if (!float.IsFinite(distance) || !CalibrationCamera.EnsureThirdPerson(camera)) return;
            // The solved scene still contains the old eye. Use it as the
            // start of one continuous route, including first person -> shoulder.
            var managed = BeginPerspective(frame, from, PovPerspective.Shoulder);
            // Distance is the requested native orbit, not the collision-shortened
            // interpolated distance or the optical zoom of a close-up.
            cycle.CompleteMountSwitch(from, distance, Config.ShoulderMountInheritDistance,
                inDuty ? 0u : territory, Config.Mounts.Id);
            Attach(managed);
        }
        else
        {
            BeginPerspective(frame, from, target.Value);
            RestoreZoom(returnDistance: cycle.ReturnDistance(Config.ShoulderMountReturnDistance));
            if (target == PovPerspective.FirstPerson &&
                !CalibrationCamera.RestoreFirstPerson(camera, cycle.FirstPersonDistance))
                perspective.Reset();
            cycle.CompleteMountSwitch(from);
        }
        PlaySwitchSound(framework);
    }

    private static double PerspectiveTime() => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    private PovPerspective CurrentPerspective() => owner->mode == 0 ? PovPerspective.FirstPerson :
        Active ? PovPerspective.Shoulder : PovPerspective.ThirdPerson;

    private bool BeginPerspective(uint frame, PovPerspective from, PovPerspective to, bool zooming = false)
    {
        ResetZoomGesture();
        perspectiveRequestFrame = frame;
        var player = Service.ObjectTable.LocalPlayer!;
        if (perspectiveActor != player.Address) perspective.Reset();
        perspectiveActor = player.Address;
        // Both external views share the native orbit unless the third-person
        // pivot is bound to the head. Keep live zoom, aim and collision. If a
        // first-person exit is in progress, finish it without a second takeoff.
        if (zooming && !Config.Setting_FirstPersonOnly &&
            from != PovPerspective.FirstPerson && to != PovPerspective.FirstPerson)
        {
            if (perspective.Active) perspective.ContinueOrbit(from, to);
            departingBank = RenderBank;
            departingOrbit = flightOrbitOffset;
            departingShift = flightTranslation;
            departingYaw = owner->currentHRotation;
            hybridFraming.Start(frame, player.Address, player.Position, to == PovPerspective.Shoulder,
                Config.PerspectiveTransitionSeconds);
            return true;
        }

        hybridFraming = default;
        if (finishPerspective == null) return false;
        var scene = &((CameraBase*)owner)->SceneCamera;
        var side = IsRiding() ? Config.Mounts.Current.MountedShoulder.Side : Config.ShoulderSide;
        var eye = (Vector3)scene->Position;
        var look = (Vector3)scene->LookAtVector;
        if (from == PovPerspective.Shoulder)
        {
            eye += (flightOrbitOffset + flightTranslation) * perspective.ShoulderWeight;
            look += flightTranslation * perspective.ShoulderWeight;
        }
        return perspective.Start(from, to, Config.PerspectiveTransitionSeconds, player.Position,
            eye, look, player.Rotation, side, BodyRelativeLook.RenderedRotation);
    }

    internal bool TryPerspectiveBodyRotation(GameCamera* camera, ref float yaw, ref Quaternion rotation)
    {
        if (camera != owner || !perspective.ActiveFor(CurrentPerspective()) ||
            !perspective.TryBlendBodyRotation(rotation, ref yaw, out var blended)) return false;
        rotation = blended;
        return true;
    }

    private bool HasPerspectiveBlend(GameCamera* camera) =>
        camera == owner && !Failed && perspective.ActiveFor(CurrentPerspective()) && InWorld() &&
        Service.ObjectTable.LocalPlayer!.Address == perspectiveActor;

    internal void PreparePerspectiveBlend(GameCamera* camera)
    {
        if (!perspective.Active) return;
        // Let the solver compute the destination orbit and collision at the
        // requested distance. The finished pose does the visible easing once.
        try
        {
            if (!HasPerspectiveBlend(camera)) return;
            camera->transition = 0;
            if (camera->mode == 1 && ValidZoomBounds()) camera->interpolatedZoom = camera->currentZoom;
        }
        catch (Exception ex) { Stop(ex); }
    }

    private void FinishPerspectiveBlend(GameCamera* camera, Vector3* lookAt, Vector3* eye, byte changed)
    {
        var applies = false;
        try
        {
            applies = HasPerspectiveBlend(camera);
            if (applies) camera->transition = 0; // The native solver may arm its rotation blend again.
        }
        catch (Exception ex) { Stop(ex); }
        finishPerspective!.Original(camera, lookAt, eye, changed);
        if (camera != owner) return;
        flightOrbitOffset = flightTranslation = Vector3.Zero;
        if (eye == null || lookAt == null) return;
        try
        {
            var enteringFlight = flightFraming.Active && Active && riding;
            var leavingFlight = hybridFraming.Active && (departingOrbit != Vector3.Zero || departingShift != Vector3.Zero) && IsRiding();
            if ((enteringFlight || leavingFlight) && camera->mode == 1 && InWorld() &&
                Service.ObjectTable.LocalPlayer!.Address == (enteringFlight ? actor : perspectiveActor))
            {
                // Blend the render-only flight lead before both collision tests,
                // including on the way back to an ordinary third-person orbit.
                var turn = leavingFlight ? Quaternion.CreateFromAxisAngle(Vector3.UnitY, camera->currentHRotation - departingYaw)
                    : Quaternion.Identity;
                var swing = enteringFlight && flightFraming.TryOrbit(*eye, *lookAt, blend, out var orbitEye)
                    ? orbitEye - *eye : Vector3.Zero;
                var source = leavingFlight ? Vector3.Transform(departingOrbit, turn) : Vector3.Zero;
                swing = ClearCameraPath(*eye, Vector3.Lerp(source, swing, hybridFraming.Weight));
                var boom = *eye + swing - *lookAt;
                var lengthToEye = boom.Length();
                if (swing != Vector3.Zero && lengthToEye > 0.1f &&
                    !BGCollisionModule.RaycastMaterialFilter(*lookAt, boom / lengthToEye, out _, lengthToEye))
                    flightOrbitOffset = swing;

                var origin = *eye + flightOrbitOffset;
                var shift = Vector3.Zero;
                if (enteringFlight && RenderSway && flight.Sway != Vector2.Zero)
                {
                    var render = ((CameraBase*)camera)->SceneCamera.RenderCamera;
                    var baseFov = ((Camera*)camera)->MaxFoV;
                    var lens = render != null && mountedSettings.ShoulderGlideFovEnabled ? render->FoV : baseFov;
                    shift = ShoulderFlightFraming.Translation(flight.Sway, *lookAt - origin, baseFov, lens) * blend;
                }
                source = leavingFlight ? Vector3.Transform(departingShift, turn) : Vector3.Zero;
                flightTranslation = ClearCameraPath(origin, Vector3.Lerp(source, shift, hybridFraming.Weight));
            }
            if (!applies) return;
            var destinationEye = *eye;
            PerspectiveHead? head = null;
            if (CurrentPerspective() != PovPerspective.Shoulder && CalibrationViewpoint.TryRead(Vector3.Zero, out var frame))
            {
                var scale = Math.Max(frame.Up.Length(), Math.Max(frame.Right.Length(), frame.Forward.Length())) / 0.08f;
                head = new PerspectiveHead(frame.Position, frame.Forward, scale);
            }
            if (!perspective.Apply(PerspectiveTime(), Service.ObjectTable.LocalPlayer!.Position, head, ref *eye, ref *lookAt)) return;
            // The native endpoint is already collision-resolved. Check the
            // intermediate path too, since the old camera can be around a corner.
            var delta = *eye - destinationEye;
            var length = delta.Length();
            if (length <= 0.08f) return;
            var direction = delta / length;
            if (!BGCollisionModule.RaycastMaterialFilter(destinationEye, direction, out var hit, length)) return;
            var distance = Math.Clamp(Vector3.Dot((Vector3)hit.Point - destinationEye, direction) - 0.08f, 0, length);
            var correction = direction * (distance - length);
            *eye += correction;
            *lookAt += correction;
        }
        catch (Exception ex) { Stop(ex); }
    }

    // Guard the additional path to the shifted pivot or eye. The native
    // camera still handles obstructions along the third-person boom.
    private static Vector3 ClearCameraPath(Vector3 origin, Vector3 displacement)
    {
        var length = displacement.Length();
        if (!float.IsFinite(length) || length < 0.0001f) return default;
        var direction = displacement / length;
        if (!BGCollisionModule.RaycastMaterialFilter(origin, direction, out var hit, length + 0.08f))
            return displacement;
        return direction * Math.Clamp(Vector3.Dot((Vector3)hit.Point - origin, direction) - 0.08f, 0, length);
    }

    private bool ValidZoomBounds() => float.IsFinite(owner->currentZoom) && float.IsFinite(owner->minZoom) &&
        float.IsFinite(owner->maxZoom) && owner->minZoom >= 0 && owner->maxZoom > 0 && owner->minZoom <= owner->maxZoom;

    private static bool IsRiding() => Service.Condition[ConditionFlag.Mounted] || Service.Condition[ConditionFlag.RidingPillion];

    private float FlightWeatherStrength(bool airborne)
    {
        var percent = ShoulderRig.Bound(mountedSettings.ShoulderFlightWeatherPercent, 0, 100, 0);
        if (!airborne || percent == 0 || EnvManager.StaticAddressPointers.ppInstance == null) return 0;
        var environment = EnvManager.Instance();
        return environment != null && environment->EnvScene != null
            ? ShoulderFlightMotion.WeatherSeverity(environment->ActiveWeather) * percent / 100 : 0;
    }

    private void Attach(bool perspectiveOwnsEntry = false, float? boundary = null)
    {
        thirdPerson.Reset();
        if (!immersiveRouter.IsActive) ResetImmersiveMotion();
        actor = Service.ObjectTable.LocalPlayer!.Address;
        riding = IsRiding();
        mountedSettings = Config.Mounts.Current;
        mountChangeTime = ShoulderRig.DefaultEntryTime;
        mountWeight = riding ? 1 : 0;
        originalDistance = owner->currentZoom;
        entryTime = zoomTime = perspectiveOwnsEntry ? ShoulderRig.DefaultEntryTime : 0;
        blend = ShoulderRig.EntryBlend(entryTime, ShoulderRig.DefaultEntryTime);
        zoom.Begin(originalDistance, EffectiveDistance(Profile), riding, boundary);
        UpdateDistance();
        rig.Reset();
    }

    internal float? InheritedDistance => Active && riding && cycle.EntryZoom.Active ? zoom.Selected : null;
    internal void UseProfileDistance() => cycle.EntryZoom = default;

    private float EffectiveDistance(ShoulderProfile profile)
    {
        if (!riding || !Config.ShoulderMountInheritDistance || !cycle.Automatic)
            UseProfileDistance();
        return cycle.EntryZoom.Resolve(profile, Config.Mounts.Id, Config.Mounts.EditingShared);
    }

    private void UpdateDistance(bool wheel = false)
    {
        if (!ValidZoomBounds()) return;
        var profile = Profile;
        var desired = EffectiveDistance(profile);
        var distanceOffset = (combatOffset.Z + speedZoom.Offset + flightFraming.DistanceOffset) * hybridFraming.Weight;
        if (!processingWheel)
        {
            var range = ShoulderZoom.Range(profile.MinDistance, profile.MaxDistance, riding);
            ShoulderZoom.ApplyFloor(ref orbitFloor, ref owner->minZoom, ShoulderZoom.PhysicalDistance(range.Min, distanceOffset));
        }
        var inputDistance = owner->currentZoom;
        if (!wheel && !processingWheel)
        {
            if (inputDistance != zoom.LastWritten)
            {
                // A new territory's preset can arrive after our first world tick.
                // Keep it for returning to third person, outside the wheel memory.
                originalDistance = inputDistance;
                inputDistance = zoom.LastWritten;
            }
            zoom.ObserveProfile(desired, Config.HybridWheelEnabled);
            if (!zoom.BoundaryEntry && desired != zoom.Selected)
            {
                zoom.Begin(owner->currentZoom, desired, riding);
                inputDistance = zoom.LastWritten;
                zoomTime = 0;
            }
        }
        owner->currentZoom = zoom.Update(inputDistance, owner->minZoom, owner->maxZoom,
            profile.MinDistance, profile.MaxDistance, ShoulderRig.EntryBlend(zoomTime, ShoulderRig.DefaultEntryTime), distanceOffset);
        if (wheel && riding && IsRiding() && ReferenceEquals(mountedSettings, Config.Mounts.Current))
            cycle.RecordRideScroll(zoom);
        if (cycle.EntryZoom.Active)
        {
            if (wheel && zoom.Scrolled) cycle.EntryZoom.Scroll(zoom.Selected);
            return;
        }
        if (zoom.BoundaryEntry || profile.Distance == zoom.Selected) return;
        // A hook may run between a native mount change and the next framework tick.
        if (riding != IsRiding() || (riding && (Config.Mounts.Id == 0 ||
            !ReferenceEquals(mountedSettings, Config.Mounts.Current)))) return;
        profile.Distance = zoom.Selected;
        if (riding) Config.Mounts.RememberChanges();
        saveDistanceAt = Environment.TickCount64 + 450;
    }

    private void SaveDistance()
    {
        if (!saveDistanceAt.HasValue) return;
        try
        {
            Config.Save();
            saveDistanceAt = null;
        }
        catch (Exception ex)
        {
            saveDistanceAt = Environment.TickCount64 + 5000;
            Service.Log.Warning(ex, "Could not save the shoulder distance.");
        }
    }

    // Framework thread only. The UI receives values, never a camera pointer. Keep the
    // last stable orbit through first person, transitions and temporary loss of the lens.
    private void CapturePreviewLens(bool worldChecked)
    {
        if (processingWheel || perspective.Active) return;
        if (!worldChecked)
        {
            // An optional preview check must not disable the camera when no rig is running.
            try { if (!InWorld()) return; }
            catch (Exception) { return; }
        }
        if (owner->mode != 1 || cycle.Active != (actor != 0)) return;
        var camera = (Camera*)owner;
        var render = ((CameraBase*)owner)->SceneCamera.RenderCamera;
        if (render == null || !ShoulderLens.Valid(camera->FoV, camera->MinFoV, camera->MaxFoV)) return;
        var aspect = render->AspectRatio;
        var pitch = owner->currentVRotation;
        if (!float.IsFinite(aspect) || aspect <= 0 || !float.IsFinite(pitch)) return;

        var distance = PreviewLens.ThirdDistance;
        var thirdFov = PreviewLens.ThirdFov;
        if (!cycle.Active)
        {
            // Same interpolated orbit and optical zoom consumed by ThirdPersonFraming.
            var zoom = owner->interpolatedZoom;
            if (float.IsFinite(zoom) && zoom > 0) distance = zoom;
            var fov = render->FoV;
            if (fov > 0 && fov < MathF.PI) thirdFov = fov;
        }
        else if (distance == 0 && float.IsFinite(originalDistance) && originalDistance > 0)
            distance = originalDistance;

        // UpdateCamera widens MaxFoV. The rendered lens may already include that boost.
        PreviewLens = (camera->MaxFoV, aspect, pitch, distance, thirdFov, true);
    }

    private void ResetImmersiveMotion()
    {
        if (!immersiveSampled) return;
        immersiveSampled = false;
        gaitActor = 0;
        immersiveRouter.Reset();
    }

    internal void StopActionSignals() => actionSignals.Stop();

    private static float ReadActualZoom(GameCamera* camera)
    {
        if (camera == null) return 0f;
        if (float.IsFinite(camera->interpolatedZoom) && camera->interpolatedZoom > 0.05f)
            return camera->interpolatedZoom;
        return float.IsFinite(camera->currentZoom) && camera->currentZoom > 0f ? camera->currentZoom : 0f;
    }

    private static bool IsMouseTurningCamera()
    {
        var input = InputManager.Instance();
        return input != null && ImmersiveCameraPolicy.IsMouseTurnDrag(
            input->MouseButtonHoldStateRaw,
            input->MouseDragActive,
            MouseTurnButtons,
            input->MouseDragDeltaX,
            input->MouseDragDeltaY);
    }

    private void UpdateActionSignals()
    {
        if (!Config.ImmersiveThirdPersonEnabled && !Config.ImmersiveShoulderEnabled)
            ImmersiveMotionFailed = false;
        var requested = !ImmersiveMotionFailed && ImmersiveSignalSession.Requested(
            Config.Setting_ModEnabled, Config.ImmersiveThirdPersonEnabled, Config.Setting_FirstPersonOnly,
            Config.ImmersiveShoulderEnabled, Config.ImmersiveMode);
        if (!requested)
        {
            actionSignals.Update(false, false);
            return;
        }
        // InWorld() has already excluded GPose, calibration, cutscenes and loading.
        var enabledHere = cycle.Active ? Config.ImmersiveShoulderEnabled
            : Config.ImmersiveThirdPersonEnabled && !Config.Setting_FirstPersonOnly;
        var c = Service.Condition;
        var visible = enabledHere && owner->mode == 1 && !IsRiding() && !c[ConditionFlag.InFlight]
            && !c[ConditionFlag.Swimming] && !c[ConditionFlag.Diving] && !Service.ClientState.IsPvP;
        actionSignals.Update(true, visible);
    }

    private Vector3 UpdateImmersiveOffset(GameCamera* camera, IPlayerCharacter player, bool shoulder)
    {
        if (ImmersiveMotionFailed) return Vector3.Zero;
        immersiveSampled = true;
        try
        {
            return CalculateImmersiveOffset(camera, player.Address, player.Position,
                player.StatusFlags.HasFlag(StatusFlags.WeaponOut), shoulder);
        }
        catch (Exception ex)
        {
            ImmersiveMotionFailed = true;
            ResetImmersiveMotion();
            Service.Log.Warning(ex, "POV+ immersive motion stopped. Other camera features remain active.");
            return Vector3.Zero;
        }
    }

    private Vector3 CalculateImmersiveOffset(
        GameCamera* camera,
        nint playerAddress,
        Vector3 logicalRoot,
        bool weaponDrawn,
        bool shoulder)
    {
        var framework = Framework.Instance();
        if (framework == null)
        {
            ResetImmersiveMotion();
            return Vector3.Zero;
        }

        var mode = ImmersiveMotionRouter.NormalizeMode(Config.ImmersiveMode);
        var enabled = shoulder ? Config.ImmersiveShoulderEnabled : Config.ImmersiveThirdPersonEnabled;
        var c = Service.Condition;
        var isRiding = (shoulder && riding) || IsRiding();
        var inFlight = c[ConditionFlag.InFlight];
        var isJumping = c[ConditionFlag.Jumping] || c[ConditionFlag.Jumping61];
        var isSwimming = c[ConditionFlag.Swimming];
        var isDiving = c[ConditionFlag.Diving];
        var suspended = ImmersiveCameraPolicy.ShouldSuspendForMode(
            mode,
            compareBypass: false,
            calibrationActive: Plugin.P.CalibrationActive,
            isGPosing: Service.ClientState.IsGPosing,
            riding: isRiding,
            inFlight: inFlight,
            jumping: isJumping,
            swimming: isSwimming,
            diving: isDiving);

        if ((!enabled || suspended) && !immersiveRouter.IsActive)
        {
            ResetImmersiveMotion();
            return Vector3.Zero;
        }

        var frame = framework->FrameCounter;
        var dt = framework->FrameDeltaTime;
        var valid = CalibrationViewpoint.TryReadHeadAndRoot(Vector3.Zero, out var headRoot);
        if (valid && headRoot.ActorId != playerAddress)
            valid = false;
        var mouseTurning = IsMouseTurningCamera();

        var signal = actionSignals.Current;
        var hasSignals = enabled && !suspended && mode == ImmersiveAlgorithmMode.BasePlusBlm &&
            signal.ActorId == playerAddress && playerAddress != 0 && unchecked(frame - signal.Frame) <= 1;

        var actualZoom = ReadActualZoom(camera);
        var render = ((CameraBase*)camera)->SceneCamera.RenderCamera;
        var verticalFov = render != null && float.IsFinite(render->FoV) && render->FoV > 0.05f
            ? render->FoV
            : ((Camera*)camera)->FoV;
        var blmSettings = Config.BuildBlmMotionSettings(shoulder);

        gaitFrame = frame;
        gaitActor = playerAddress;
        gaitShoulder = shoulder;
        return immersiveRouter.UpdateBlm(
            frame: frame,
            actorId: valid ? headRoot.ActorId : playerAddress,
            skeletonId: valid ? headRoot.SkeletonId : 0,
            drawnRoot: valid ? headRoot.DrawnRoot : Vector3.Zero,
            logicalRoot: logicalRoot,
            headWorld: valid ? headRoot.HeadWorld : Vector3.Zero,
            characterYaw: valid ? headRoot.CharacterYaw : 0f,
            modelYaw: valid ? headRoot.ModelYaw : 0f,
            cameraYaw: camera->currentHRotation,
            cameraPitch: camera->currentVRotation,
            actualZoom: actualZoom,
            verticalFovRadians: verticalFov,
            rigLagMeters: shoulder ? rig.LagLength : 0f,
            speedZoomRate: shoulder ? speedZoom.Rate : 0f,
            mouseTurnDragging: mouseTurning,
            valid: valid,
            inCombat: hasSignals ? signal.InCombat : c[ConditionFlag.InCombat],
            isJumping: isJumping,
            isMountedOrFlying: isRiding || inFlight,
            isSwimming: isSwimming || isDiving,
            isWeaponDrawn: hasSignals ? signal.IsWeaponDrawn : weaponDrawn,
            isCombatJobPve: hasSignals && signal.IsCombatJobPve,
            isBlackMage: hasSignals && signal.IsBlackMagePve,
            suspended: suspended,
            enabled: enabled,
            castingActive: hasSignals && signal.CastingActive,
            castingActionId: hasSignals ? signal.CastingActionId : 0u,
            castingFamily: hasSignals ? signal.CastingFamily : BlmSkillFamily.None,
            castFraction: hasSignals ? signal.CastFraction : 0f,
            castTotalSeconds: hasSignals ? signal.CastTotalSeconds : 0f,
            latestEvent: hasSignals ? signal.LatestEvent : BlmActionEvent.None,
            settings: blmSettings,
            shoulder: shoulder,
            deltaTime: dt);
    }

    internal void Update(bool publishView)
    {
        LivePerspective = null;
        if (!Config.HybridWheelEnabled || !Config.HybridWheelGuard) zoomGuard = default;
        if (!StopAtShoulder) zoomStop = default;
        if (saveDistanceAt <= Environment.TickCount64) SaveDistance();
        if (Failed)
        {
            actionSignals.Update(false, false);
            return;
        }
        try
        {
            if (!Config.HybridWheelEnabled || Config.Setting_FirstPersonOnly ||
                (hybridFraming.Active && (!SameCamera() || owner->mode != 1)))
                hybridFraming = default;
            bool checkWorld = ImmersiveCameraPolicy.ShouldWatchWorldReadiness(
                cycle.Active, Config.ShoulderOnMount, Config.ShoulderOnMove, Config.ThirdPersonFramingEnabled,
                Config.ImmersiveThirdPersonEnabled, Config.ImmersiveShoulderEnabled, immersiveRouter.IsActive);
            if ((checkWorld || hybridFraming.Active) && !InWorld())
            {
                // The destination can replace both the local actor and the world
                // camera. Keep only the mode selection while no player camera is ready.
                Suspend();
                return;
            }
            if (previewRequestedUntil > Environment.TickCount64) CapturePreviewLens(checkWorld);
            if (Config.ShoulderOnMount) UpdateMountSwitch();
            if (Config.ShoulderOnMove) UpdateMovementSwitch((float)Service.Framework.UpdateDelta.TotalSeconds);
            try { UpdateActionSignals(); }
            catch (Exception ex) { actionSignals.Fail(ex); }
            if (!cycle.Active)
            {
                if (actor != 0) RestoreZoom();
                if (publishView && (checkWorld || InWorld()))
                {
                    LiveMounted = IsRiding();
                    LivePerspective = CurrentPerspective();
                }
                if (!SameCamera() || owner->mode != 1 ||
                    ImmersiveCameraPolicy.ShouldResetForLegacyThirdPerson(false, Config.Setting_FirstPersonOnly) ||
                    (!Config.ImmersiveThirdPersonEnabled && !immersiveRouter.IsActive))
                {
                    ResetImmersiveMotion();
                }
                if (Config.ThirdPersonFramingEnabled && owner->mode == 1)
                {
                    var local = Service.ObjectTable.LocalPlayer!;
                    var input = InputManager.Instance();
                    var looking = input != null && ShoulderFreeLook.LeftDrag(input->MouseButtonHoldStateRaw, input->MouseDragActive);
                    thirdPerson.Update(local.Address, local.Position, IsRiding(), owner->currentHRotation,
                        (float)Service.Framework.UpdateDelta.TotalSeconds, looking,
                        Config.ThirdPersonLeadPercent, Config.ThirdPersonReturnSeconds);
                }
                else thirdPerson.Reset();
                return;
            }
            if (owner->mode != 1)
            {
                Reset();
                return;
            }
            if (!Config.ImmersiveShoulderEnabled && !immersiveRouter.IsActive)
            {
                ResetImmersiveMotion();
            }
            var player = Service.ObjectTable.LocalPlayer!;
            if (actor != player.Address)
            {
                if (actor != 0) RestoreZoom(preserveExternal: true);
                if (!ValidZoomBounds()) return;
                Attach();
            }
            var elapsed = (float)Service.Framework.UpdateDelta.TotalSeconds;
            var dt = ShoulderRig.Bound(elapsed, 0, 0.25f, 0);
            var mountedNow = IsRiding();
            if (riding != mountedNow || (mountedNow && !ReferenceEquals(mountedSettings, Config.Mounts.Current)))
            {
                walkingHeight.SuspendForAirOrMount();
                if (mountedNow)
                {
                    previousMountOffset = MountOffset;
                    mountChangeTime = mountWeight > 0 ? 0 : ShoulderRig.DefaultEntryTime;
                    mountedSettings = Config.Mounts.Current;
                    if (riding)
                    {
                        // A late mount ID, a direct swap or reverting to shared settings.
                        speedZoom.Reset();
                        rig.Reset();
                        ResetFlight();
                    }
                }
                riding = mountedNow;
                zoom.Begin(owner->currentZoom, EffectiveDistance(Profile), riding);
                zoomTime = 0;
            }
            entryTime += dt;
            zoomTime += dt;
            mountChangeTime += dt;
            blend = ShoulderRig.EntryBlend(entryTime, ShoulderRig.DefaultEntryTime);
            mountWeight = Math.Clamp(mountWeight + (riding ? dt : -dt) / 0.22f, 0, 1);
            combatOffset = Config.CombatShoulder.Advance(ref combatPhase, Service.Condition[ConditionFlag.InCombat], dt, riding);
            speedZoom.Update(player.Position, elapsed, riding, Profile);
            UpdateFlight(player.Position, elapsed);
            UpdateDistance();
            LiveMounted = riding;
            LivePerspective = CurrentPerspective();
        }
        catch (Exception ex) { Stop(ex); }
    }

    private void UpdateFlight(Vector3 position, float dt)
    {
        var motion = mountedSettings.ShoulderFlightMotionEnabled;
        var cinematic = mountedSettings.ShoulderFlightFramingEnabled;
        var mounted = riding && !Service.Condition[ConditionFlag.Diving];
        var airborne = mounted && Service.Condition[ConditionFlag.InFlight];
        var cinematicFlight = airborne && cinematic;
        var gliding = airborne && (mountedSettings.ShoulderGlideBlurPercent > 0 || mountedSettings.ShoulderGlideVibrationPercent > 0)
            && IsGliding((NativeCharacter*)actor);
        if (!mounted || (!motion && !cinematic && !gliding))
            flight.Reset();
        else if (!flight.Update(position, dt, airborne, motion ? mountedSettings.ShoulderFlightSwayPercent : 0,
                     motion ? mountedSettings.ShoulderFlightBankDegrees : 0, motion ? FlightWeatherStrength(airborne) : 0, cinematic))
            flightFraming.Reset();

        glideEffects.Update(airborne, gliding, flight.Travel, dt,
            mountedSettings.ShoulderGlideBlurPercent, mountedSettings.ShoulderGlideVibrationPercent);
        reticle.Update(cinematicFlight, mountedSettings.ShoulderFlightReticle, flight.Travel.LengthSquared(), dt);
        if (cinematicFlight && mountedSettings.ShoulderFlightReticle != FlightReticleMode.Off)
            reticle.TrackBank(reticle.Opacity > 0 ? ReadFlightBank() : null, dt);
        if (!mounted) flightFraming.Reset();
        else if (cinematicFlight || flightFraming.Active)
            flightFraming.Update(flight.Travel, flight.Turn, owner->currentHRotation, dt,
                cinematicFlight, freeLook.Active, mountedSettings.FlightComposition);
    }

    internal void OffsetPivot(GameCamera* camera, nint target, Vector3* position)
    {
        if (camera != owner || Failed || camera->mode != 1 || position == null) return;
        var active = Active;
        var thirdPersonFraming = !active && !cycle.Active && Config.ThirdPersonFramingEnabled;
        if (!active && ImmersiveCameraPolicy.ShouldResetForLegacyThirdPerson(false, Config.Setting_FirstPersonOnly))
            ResetImmersiveMotion();
        var thirdPersonImmersive = !active && ImmersiveCameraPolicy.ShouldRunThirdPerson(
            Config.Setting_FirstPersonOnly, cycle.Active, Config.ImmersiveThirdPersonEnabled, immersiveRouter.IsActive);
        if (!active && !cycle.Active && !thirdPersonImmersive)
            ResetImmersiveMotion();
        if (!active && !thirdPersonFraming && !thirdPersonImmersive && !hybridFraming.Active) return;
        try
        {
            if (!InWorld() || !float.IsFinite(position->X) || !float.IsFinite(position->Y) || !float.IsFinite(position->Z))
            {
                ResetImmersiveMotion();
                return;
            }
            var player = Service.ObjectTable.LocalPlayer!;
            if (!active)
            {
                if (target != player.Address)
                {
                    if (!IsRiding() || target == 0 || target != (nint)((NativeCharacter*)player.Address)->Mount.MountObject) return;
                }
                var totalOffset = Vector3.Zero;
                if (thirdPersonFraming)
                {
                    var lens = ((CameraBase*)camera)->SceneCamera.RenderCamera;
                    if (lens != null)
                        totalOffset += thirdPerson.Offset(player.Address, camera->currentHRotation, camera->interpolatedZoom,
                            lens->FoV, lens->AspectRatio);
                }
                if (thirdPersonImmersive)
                {
                    totalOffset += UpdateImmersiveOffset(camera, player, shoulder: false);
                }
                ApplyPivot(camera, player, position, default, totalOffset, false);
                return;
            }
            // The native camera reads its requested distance immediately after
            // this callback, including wheel input later than the framework tick.
            UpdateDistance();
            if (actor != player.Address) return;
            var mount = ((NativeCharacter*)actor)->Mount.MountObject;
            if (target != actor && !(riding && mount != null && target == (nint)mount)) return;
            var framework = Framework.Instance();
            var foot = Config.WalkingShoulder;
            var mounted = mountedSettings.MountedShoulder;
            float walkHeightCorrection = 0;
            var seat = Vector3.Zero;
            if (framework != null)
            {
                var root = player.Position;
                // Sample motion from the same camera evaluation that consumes
                // the offset. A second pivot query in this frame reuses the sample.
                if (motionFrame != framework->FrameCounter)
                {
                    motionFrame = framework->FrameCounter;
                    rig.Follow(root, framework->FrameDeltaTime,
                        float.Lerp(foot.Lag, mounted.Lag, mountWeight), float.Lerp(foot.MaxLag, mounted.MaxLag, mountWeight),
                        camera->currentHRotation, float.Lerp(foot.VerticalLagPercent, mounted.VerticalLagPercent, mountWeight),
                        mountWeight, mounted.RecoverySeconds, mounted.TurnInertiaPercent);
                }
                var head = riding ? ReadRiderHead(root) : null;
                var anchor = mountAnchor.Resolve(framework->FrameCounter, framework->FrameDeltaTime,
                    (nint)mount, riding, root, head, *position, mounted.RiderStabilityPercent,
                    mounted.RiderLateralStabilityPercent, player.Rotation);
                if (Service.Condition[ConditionFlag.Swimming] || Service.Condition[ConditionFlag.Diving])
                    walkingHeight.Reset();
                else if (riding || Service.Condition[ConditionFlag.Jumping] || Service.Condition[ConditionFlag.Jumping61])
                    walkingHeight.SuspendForAirOrMount();
                else
                {
                    var model = player.GetCharacterBase();
                    var skeleton = model != null && model->GetObjectType() == SceneObjectType.CharacterBase ? model->Skeleton : null;
                    walkHeightCorrection = walkingHeight.Update(framework->FrameCounter, framework->FrameDeltaTime,
                        (nint)skeleton, root, skeleton == null ? root : (Vector3)skeleton->Transform.Position, position->Y,
                        ((GameObject*)actor)->CameraOffset.Y);
                }
                seat = (anchor - *position) * blend;
            }
            var framing = MountOffset;
            var offset = rig.Offset(camera->currentHRotation,
                float.Lerp(Config.ShoulderSide, framing.X, mountWeight), float.Lerp(Config.ShoulderHeight, framing.Y, mountWeight),
                new Vector2(combatOffset.X, combatOffset.Y), mounted: mountWeight > 0);
            if (flightFraming.Active)
            {
                var scene = &((CameraBase*)camera)->SceneCamera;
                var render = scene->RenderCamera;
                if (render != null)
                    offset = flightFraming.Apply(offset, camera->currentHRotation,
                        (Vector3)scene->LookAtVector - (Vector3)scene->Position, camera->interpolatedZoom,
                        render->FoV, render->AspectRatio, rig.Offset(camera->currentHRotation, 0, 0));
            }
            if (flight.Sway != Vector2.Zero && !RenderSway)
                offset += Vector3.Transform(new Vector3(flight.Sway, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitY, camera->currentHRotation));
            offset.Y += (1 - mountWeight) * walkHeightCorrection;
            if (ImmersiveCameraPolicy.ShouldRunShoulder(true, Config.ImmersiveShoulderEnabled, immersiveRouter.IsActive))
            {
                offset += UpdateImmersiveOffset(camera, player, shoulder: true);
            }
            else
            {
                ResetImmersiveMotion();
            }
            ApplyPivot(camera, player, position, seat, offset * blend, true);
        }
        catch (Exception ex) { Stop(ex); }
    }

    private void ApplyPivot(GameCamera* camera, IPlayerCharacter player, Vector3* position,
        Vector3 seat, Vector3 shift, bool shoulder)
    {
        if (Config.HybridWheelEnabled && !Config.Setting_FirstPersonOnly)
        {
            var framework = Framework.Instance();
            if (framework != null)
                hybridFraming.Apply(framework->FrameCounter, hybridFraming.Active ? PerspectiveTime() : 0,
                    player.Address, player.Position, shoulder, camera->currentHRotation, ref seat, ref shift);
        }
        *position += seat;
        if (shift != Vector3.Zero) *position += ClearCameraPath(*position, shift);
    }

    private Vector3 RenderBank => hybridFraming.Active
        ? Vector3.Lerp(departingBank, flight.Bank * blend, hybridFraming.Weight) : flight.Bank * blend;

    internal BodyViewScope ThirdPersonView(GameCamera* camera, SceneCamera* scene)
    {
        // Called only around UpdateRender. Never feed a stride rotation back into
        // movement yaw, free look, collision checks, or the next frame's orbit.
        var gait = immersiveRouter.GaitAngles;
        if (gait != Vector2.Zero && camera == owner && !Failed && camera->mode == 1 &&
            gaitShoulder == Active && gaitActor != 0 && !IsRiding() && InWorld() &&
            Service.ObjectTable.LocalPlayer!.Address == gaitActor)
        {
            var frame = Framework.Instance();
            var c = Service.Condition;
            if (frame != null && unchecked(frame->FrameCounter - gaitFrame) <= 1 &&
                !c[ConditionFlag.InFlight] && !c[ConditionFlag.Swimming] && !c[ConditionFlag.Diving])
            {
                var weight = gaitShoulder ? blend * perspective.ShoulderWeight : 1f;
                return new BodyViewScope(scene, gait * weight);
            }
        }
        var orbit = hybridFraming.Active || flightFraming.Active ? flightOrbitOffset * perspective.ShoulderWeight : Vector3.Zero;
        var shift = hybridFraming.Active || RenderSway ? flightTranslation * perspective.ShoulderWeight : Vector3.Zero;
        var vibration = glideEffects.Vibration * (blend * perspective.ShoulderWeight * hybridFraming.Weight);
        var bank = RenderBank;
        if ((bank == Vector3.Zero && orbit == Vector3.Zero && shift == Vector3.Zero && vibration == Vector2.Zero) ||
            camera != owner || camera->mode != 1 || !InWorld()) return default;
        if (hybridFraming.Active)
        {
            if (!IsRiding() || Service.ObjectTable.LocalPlayer!.Address != perspectiveActor) return default;
        }
        else if (!Active || !riding || Service.ObjectTable.LocalPlayer!.Address != actor) return default;
        return new BodyViewScope(scene, bank, orbit, shift, vibration);
    }

    private float? ReadFlightBank()
    {
        static float? Read(CharacterBase* model, float yaw)
        {
            if (model == null || model->GetObjectType() != SceneObjectType.CharacterBase) return null;
            var skeleton = model->Skeleton;
            if (skeleton == null) return null;
            var pose = skeleton->PartialSkeletons != null && skeleton->PartialSkeletonCount is > 0 and <= 32
                ? skeleton->PartialSkeletons[0].GetHavokPose(0) : null;
            return FlightReticle.ModelBank(skeleton->Transform.Rotation, pose, yaw);
        }

        // Sample the local rider, including the animation applied by their seat.
        // A hidden rider may have no draw object. Use the mount in that case.
        var player = Service.ObjectTable.LocalPlayer;
        if (player == null || player.Address != actor) return null;
        var angle = Read(player.GetCharacterBase(), player.Rotation);
        if (angle.HasValue) return angle;
        var mount = ((NativeCharacter*)actor)->Mount.MountObject;
        return mount == null ? null : Read((CharacterBase*)mount->DrawObject, player.Rotation);
    }

    private Vector3? ReadRiderHead(Vector3 root)
    {
        // Attachment 1 belongs to the rider even when the native orbit targets
        // the mount. A stale attachment after a teleport cannot seed the filter.
        var read = Common.getWorldBonePosition.Invoke;
        var head = Vector3.Zero;
        if (read != null && read((GameObject*)actor, 1, &head) && Vector3.DistanceSquared(head, root) <= 32 * 32)
            return head;
        if (CalibrationViewpoint.TryRead(Vector3.Zero, out var rider) && Vector3.DistanceSquared(rider.Position, root) <= 32 * 32)
            return rider.Position;
        return null;
    }

    private void ResetFlight()
    {
        glideEffects = default;
        flight.Reset();
        flightFraming.Reset();
        flightOrbitOffset = flightTranslation = Vector3.Zero;
        reticle = default;
        glideFov = default;
        glideFrame = null;
    }

    private void RestoreZoom(bool preserveExternal = false, float? returnDistance = null)
    {
        if (actor != 0 && SameCamera())
        {
            orbitFloor.Restore(ref owner->minZoom);
            if (owner->mode == 1 && ValidZoomBounds() && (!preserveExternal || owner->currentZoom == zoom.LastWritten))
                owner->currentZoom = Math.Clamp(returnDistance ?? originalDistance, owner->minZoom, owner->maxZoom);
            else if (owner->mode == 0) ((Camera*)owner)->SavedDistance = originalDistance;
        }
        actor = 0;
        freeLook = default;
        freeLookReturnFrame = null;
        motionFrame = null;
        combatPhase = 0;
        combatOffset = Vector3.Zero;
        speedZoom.Reset();
        ResetFlight();
        orbitFloor = default;
        rig.Reset();
        mountAnchor.Reset();
        walkingHeight.Reset();
        if (!immersiveRouter.IsActive) ResetImmersiveMotion();
        // Flush on the next framework tick, outside the native permission call.
        if (saveDistanceAt.HasValue) saveDistanceAt = Environment.TickCount64;
    }

    internal void Suspend()
    {
        ResetZoomGesture();
        LivePerspective = null;
        actionSignals.Update(false, false);
        thirdPerson.Reset();
        ResetImmersiveMotion();
        cycle.SuspendMountDetection();
        hybridFraming = default;
        perspective.Reset();
        if (actor != 0) RestoreZoom(preserveExternal: true);
    }

    internal void Reset()
    {
        ResetZoomGesture();
        LivePerspective = null;
        thirdPerson.Reset();
        ResetImmersiveMotion();
        hybridFraming = default;
        perspective.Reset();
        RestoreZoom();
        cycle.Reset();
    }

    private void Stop(Exception ex)
    {
        Failed = true;
        Reset();
        Service.Log.Error(ex, "POV+ shoulder camera stopped. Native perspective controls are active.");
    }

    public void Dispose()
    {
        actionSignals.Dispose();
        finishPerspective?.Dispose();
        movementYaw?.Dispose();
        cameraUpdate.Dispose();
        inputUpdate.Dispose();
        gate.Dispose();
        ResetImmersiveMotion();
        RestoreZoom(preserveExternal: true);
        SaveDistance();
    }
}
