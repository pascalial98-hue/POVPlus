using System;
using System.IO;
using Dalamud.Game.Command;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Hooking;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Common.Math;
using Hypostasis.Dalamud;
using PovPlus.Windows;
using FFXIVClientStructs.Havok.Animation.Rig;
using FFXIVClientStructs.Havok.Common.Base.Math.QsTransform;

namespace PovPlus;

public class Plugin : IDalamudPlugin, IDisposable
{
	private const string CommandName = "/pov";
	private const string CommandHelpKey = "打开 POV+ Enhanced 设置；/pov toggle 切换启用状态；/pov immersive [on|off] 开关沉浸式镜头";

	internal static Plugin P;

	public readonly WindowSystem WindowSystem = new WindowSystem("PovPlus");

	private TickManager tickManager = new TickManager();
    private readonly DeferredInitialization initialization = new();
    internal ShoulderView? Shoulder { get; private set; }
    private readonly GlideEdgeBlur glideBlur = new();
    private readonly ShoulderCycle shoulderCycle = new();
    private PerspectiveIndicator perspectiveIndicator;
    private bool shoulderUnavailable;
    internal bool ShoulderUnavailable => shoulderUnavailable || Shoulder?.Failed == true;
    private FirstPersonHeadVisibility? headVisibility;
    private NearSelfVfx? selfVfx;
    private NearObjectVisibility? nearObjects;
    private bool nearObjectsUnavailable;
    private bool reportedMountVisible, reportedMountCulled;
    internal string NearObjectsStatus => nearObjectsUnavailable ? L.T("近处物体保留不可用，请查看 Dalamud 日志。") : "";
    private FirstPersonMouseLook? mouseLook;
    private StationaryCameraLook? stationaryCamera;
    private bool stationaryCameraUnavailable;
    internal string StationaryCameraStatus => stationaryCameraUnavailable || stationaryCamera?.Failed == true
        ? L.T("手柄等镜头转动的固定姿势保护不可用，请查看 Dalamud 日志。") : "";
    private bool mouseLookUnavailable, pluginTextInput;
    internal bool UiCapturesMouse { get; private set; }
    internal bool MouseLookUiPaused => MainWindow.IsOpen || CalibrationActive || pluginTextInput;
    internal bool CalibrationActive => MainWindow.CalibrationActive;
    internal bool MouseLookActive => mouseLook?.Active == true;
    internal string MouseLookStatus => mouseLookUnavailable || mouseLook?.Failed == true
        ? L.T("鼠标直控/固定姿势保护不可用，请查看 Dalamud 日志。") : MainWindow.IsOpen ? L.T("设置窗口打开时，自动释放鼠标。") : "";
    private bool vfxUnavailable;
    private bool initialized => initialization.Ready;
    internal string RuntimeStatus => initialized ? "" : initialization.HadFailure
        ? L.T("初始化暂未完成，正在自动重试；详情见 Dalamud 日志。") : L.T("等待角色与相机加载完成。");
    private bool disposed;
    private CommandInfo? povCommand;
    internal string HeadHidingStatus => headVisibility == null || headVisibility.Failed ? L.T("头部隐藏不可用，请查看 Dalamud 日志。") : "";
    internal string HeadShadowStatus => headVisibility?.ShadowStatus ?? "";
    internal string VfxStatus => vfxUnavailable || selfVfx?.Failed == true ? L.T("自身特效减弱不可用，请查看 Dalamud 日志。") : "";

	public bool tfactive = false;

	public Configuration Configuration { get; init; }

	private MainWindow MainWindow { get; init; }

	public Hook<CameraBase.Delegates.ShouldDrawGameObject>? ExecuteEmoteHook2 { get; private set; }

	public unsafe Plugin(IDalamudPluginInterface pluginInterface)
	{
		P = this;
		pluginInterface.Create<Service>(Array.Empty<object>());
		pluginInterface.Create<DalamudApi>(Array.Empty<object>());
		var savedConfiguration = Service.PluginInterface.GetPluginConfig() as Configuration;
        Configuration = savedConfiguration ?? new Configuration();
        Configuration.EnsureImmersiveStyleStrengthsInitialized();
        if (Configuration.HasSeenCalibrationGuide == null)
        {
            Configuration.HasSeenCalibrationGuide = CalibrationState.ResolveSeen(null, savedConfiguration != null);
            Configuration.Save();
        }
		MainWindow = new MainWindow(this);
		WindowSystem.AddWindow(MainWindow);
		povCommand = new CommandInfo(OnCommand)
		{
			HelpMessage = L.T(CommandHelpKey)
		};
        Service.CommandManager.AddHandler("/pov", povCommand);
        Service.PluginInterface.LanguageChanged += OnLanguageChanged;
		Service.PluginInterface.UiBuilder.Draw += DrawUi;
		Service.PluginInterface.UiBuilder.OpenConfigUi += ToggleConfigUi;
		Service.PluginInterface.UiBuilder.OpenMainUi += ToggleMainUi;
        // Do not resolve world-camera hooks at the title screen. This callback
        // remains registered even if the first initialization attempt fails.
        Service.Framework.Update += Tick;
        Service.ClientState.Logout += OnLogout;
        Service.ClientState.TerritoryChanged += OnTerritoryChanged;
	}

	public unsafe bool ShouldDrawGameObjectDetour(CameraBase* thisPtr, GameObject* gameObject, Vector3* sceneCameraPos, Vector3* lookAtVector)
	{
        if (Service.ClientState.IsGPosing)
            return (initialized && Configuration.Setting_ModEnabled && Configuration.Setting_GposeEnabled &&
                    POVCameraFunctionality.IsBoundPhotoActor((nint)thisPtr, (nint)gameObject)) ||
                ExecuteEmoteHook2!.Original(thisPtr, gameObject, sceneCameraPos, lookAtVector);
        var localPlayer = Service.ObjectTable.LocalPlayer;
        if (initialized && POVCameraFunctionality.IsEnabled && localPlayer != null)
        {
            if (gameObject == (GameObject*)localPlayer.Address) return true;
            var rider = (FFXIVClientStructs.FFXIV.Client.Game.Character.Character*)localPlayer.Address;
            if (FirstPersonMountVisibility.IsMountDraw(rider, gameObject, thisPtr, sceneCameraPos, lookAtVector) &&
                POVCameraFunctionality.FirstPersonViewActive() && thisPtr == (CameraBase*)Hypostasis.Game.Common.CameraManager->worldCamera &&
                !((Camera*)thisPtr)->IsEventCameraAutoControl)
            {
                var condition = Service.Condition;
                if (!condition[ConditionFlag.BetweenAreas] && !condition[ConditionFlag.BetweenAreas51] &&
                    !condition[ConditionFlag.WatchingCutscene] && !condition[ConditionFlag.WatchingCutscene78] &&
                    !condition[ConditionFlag.OccupiedInCutSceneEvent])
                {
                    // Record each native outcome once so field testers can distinguish
                    // camera culling from a mount hidden later in the render pipeline.
                    var visible = ExecuteEmoteHook2!.Original(thisPtr, gameObject, sceneCameraPos, lookAtVector);
                    ref var reported = ref (visible ? ref reportedMountVisible : ref reportedMountCulled);
                    if (!reported)
                    {
                        reported = true;
                        Service.Log.Information(visible ? "First-person mount: already visible to the camera."
                            : "First-person mount: restored after native camera culling.");
                    }
                    return true;
                }
            }
        }
        return nearObjects != null
            ? nearObjects.Draw(ExecuteEmoteHook2!.Original, thisPtr, gameObject, sceneCameraPos, lookAtVector)
            : ExecuteEmoteHook2!.Original(thisPtr, gameObject, sceneCameraPos, lookAtVector);
	}

	private void Tick(object framework)
	{
        if (disposed) return;
        if (!Configuration.Setting_ModEnabled) shoulderCycle.Reset();
        else shoulderCycle.Configure(Configuration.ShoulderCycleEnabled, Configuration.ShoulderOnMount, Configuration.ShoulderOnMove);
        if (initialized && !POVCameraFunctionality.RuntimeCameraMatches()) initialization.Reset(CleanupRuntime);
        if (!initialization.Ensure(Environment.TickCount64, RuntimeAvailable, Initialize, CleanupRuntime,
            ex => Service.Log.Error(ex, "POV+ runtime initialization failed; retrying after login readiness."))) return;
        headVisibility?.Restore();
        TrackMount();
        UpdateCalibration();
        UpdateShoulder();
        perspectiveIndicator.Observe(Configuration.ShowPerspectiveIndicator ? Shoulder?.LivePerspective : null,
            Environment.TickCount64);
        glideBlur.ReleaseIfIdle(Shoulder?.GlideBlur ?? 0);
		tickManager.TickUpdate();
        POVCameraFunctionality.RestoreFirstPersonEffectsIfInactive();
        POVCameraFunctionality.ResetLookDownLeanIfInactive();
        headVisibility?.UpdateState();
        if (Configuration.FirstPersonReduceSelfVfx && selfVfx == null && !vfxUnavailable)
        {
            try { selfVfx = new NearSelfVfx(); }
            catch (Exception ex) { vfxUnavailable = true; Service.Log.Error(ex, "POV+ could not initialize self VFX attenuation."); }
        }
        selfVfx?.UpdateState();
        if (Configuration.FirstPersonKeepNearObjects && nearObjects == null && !nearObjectsUnavailable)
        {
            try { nearObjects = new NearObjectVisibility(); }
            catch (Exception ex) { nearObjectsUnavailable = true; Service.Log.Error(ex, "POV+ could not initialize near-object visibility."); }
        }
        // The camera-turn decision covers gamepad input independently of the
        // optional mouse capture and its cursor interfaces.
        if (Configuration.Setting_ModEnabled && stationaryCamera == null && !stationaryCameraUnavailable)
        {
            try { stationaryCamera = new StationaryCameraLook(); }
            catch (Exception ex) { stationaryCameraUnavailable = true; Service.Log.Error(ex, "POV+ could not initialize stationary camera-turn protection."); }
        }
        // Ordinary RMB protection likewise does not require direct mouse look.
        if (Configuration.Setting_ModEnabled && mouseLook == null && !mouseLookUnavailable)
        {
            try { mouseLook = new FirstPersonMouseLook(); }
            catch (Exception ex) { mouseLookUnavailable = true; Service.Log.Error(ex, "POV+ could not initialize mouse-look."); }
        }
        mouseLook?.Update();
        if (!Configuration.Setting_ModEnabled || !Configuration.FirstPersonLimitLook) FirstPersonLimits.Reset();
	}

	public void Dispose()
	{
        disposed = true;
        Service.PluginInterface.LanguageChanged -= OnLanguageChanged;
        Service.Framework.Update -= Tick;
        Service.ClientState.Logout -= OnLogout;
        Service.ClientState.TerritoryChanged -= OnTerritoryChanged;
        shoulderCycle.Reset();
        initialization.Reset(CleanupRuntime);
		Service.PluginInterface.UiBuilder.Draw -= DrawUi;
		Service.PluginInterface.UiBuilder.OpenConfigUi -= ToggleConfigUi;
		Service.PluginInterface.UiBuilder.OpenMainUi -= ToggleMainUi;
		WindowSystem.RemoveAllWindows();
		MainWindow.Dispose();
		Service.CommandManager.RemoveHandler("/pov");
	}

    private void CleanupRuntime()
    {
        perspectiveIndicator = default;
        glideBlur.Release();
        MainWindow.EndCalibration(false);
        Shoulder?.Dispose();
        Shoulder = null;
        shoulderUnavailable = false;
        nearObjects?.Dispose();
        nearObjects = null;
        nearObjectsUnavailable = false;
        mouseLook?.Dispose();
        mouseLook = null;
        stationaryCamera?.Dispose();
        stationaryCamera = null;
        stationaryCameraUnavailable = false;
        headVisibility?.Dispose();
        headVisibility = null;
        FirstPersonLimits.Dispose();
        selfVfx?.Dispose();
        selfVfx = null;
        POVCameraFunctionality.Dispose();
		ExecuteEmoteHook2?.Disable();
		ExecuteEmoteHook2?.Dispose();
        ExecuteEmoteHook2 = null;
        mouseLookUnavailable = vfxUnavailable = false;
        tickManager = new TickManager();
    }

    private void OnLogout(int type, int code)
    {
        perspectiveIndicator = default;
        Configuration.Mounts.Select(false, 0);
        MainWindow.EndCalibration(false);
        Shoulder?.StopActionSignals();
        shoulderCycle.Reset();
    }

    private void OnTerritoryChanged(uint territory)
    {
        perspectiveIndicator = default;
        MainWindow.EndCalibration(false);
        // The camera may have been disposed during the loading screen.
        shoulderCycle.SuspendMountDetection();
        Shoulder?.Suspend();
    }

	private void OnCommand(string command, string args)
	{
		var parts = (args ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		if (parts.Length == 0)
		{
			ToggleConfigUi();
			return;
		}
		switch (parts[0].ToLowerInvariant())
		{
			case "toggle" when parts.Length == 1:
				Configuration.Setting_ModEnabled = !Configuration.Setting_ModEnabled;
				Configuration.Save();
				break;
			case "immersive":
			{
				var arg = parts.Length > 1 ? parts[1].ToLowerInvariant() : "";
				if (parts.Length > 2 || arg is not ("" or "on" or "off")) break;
				var enable = arg == "on" ||
					(arg == "" && !(Configuration.ImmersiveThirdPersonEnabled || Configuration.ImmersiveShoulderEnabled));
				Configuration.ImmersiveThirdPersonEnabled = enable;
				Configuration.ImmersiveShoulderEnabled = enable;
				Configuration.Save();
				PrintChat(enable
					? L.T("已开启沉浸式镜头（普通第三人称与越肩视角）。", inline: true)
					: L.T("已关闭沉浸式镜头（普通第三人称与越肩视角）。", inline: true));
				break;
			}
		}
	}

	private static void PrintChat(string message)
	{
		DalamudApi.ChatGui?.Print($"[POV+ Enhanced] {message}");
	}

	public void ToggleConfigUi()
	{
        if (MainWindow.IsOpen) MainWindow.EndCalibration(false, keepSettingsOpen: true);
		MainWindow.Toggle();
	}

    private void DrawUi()
    {
        var io = Dalamud.Bindings.ImGui.ImGui.GetIO();
        pluginTextInput = io.WantTextInput;
        UiCapturesMouse = io.WantCaptureMouse;
        var blur = Shoulder?.GlideBlur ?? 0;
        glideBlur.Draw(blur, blur >= .01f ? Shoulder.GlideProjection : default);
        if (Shoulder is { Active: true, FlightReticleOpacity: > 0 } shoulder)
            MainWindow.DrawFlightReticle(shoulder.FlightReticleOpacity, shoulder.FlightReticleBank);
        if (Configuration.ShowPerspectiveIndicator && perspectiveIndicator.View is { } view)
            MainWindow.DrawPerspectiveIndicator(view, perspectiveIndicator.Opacity(Environment.TickCount64));
        if (MainWindow.IsOpen && CalibrationActive) MainWindow.DrawCalibrationMarker();
        WindowSystem.Draw();
    }

    private void OnLanguageChanged(string language) => RefreshLanguage();
    internal void RefreshLanguage()
    {
        if (povCommand != null) povCommand.HelpMessage = L.T(CommandHelpKey);
    }

	public void ToggleMainUi()
	{
		ToggleConfigUi();
	}

    internal unsafe bool CalibrationEnvironmentReady
    {
        get
        {
            if (!initialized || !Configuration.Setting_ModEnabled || Service.ClientState.IsGPosing ||
                Service.ObjectTable.LocalPlayer == null) return false;
            var condition = Service.Condition;
            if (condition[ConditionFlag.InCombat] || condition[ConditionFlag.WatchingCutscene] ||
                condition[ConditionFlag.WatchingCutscene78] || condition[ConditionFlag.OccupiedInCutSceneEvent] ||
                condition[ConditionFlag.BetweenAreas] || condition[ConditionFlag.BetweenAreas51]) return false;
            var manager = Hypostasis.Game.Common.CameraManager;
            if (manager == null || manager->worldCamera == null || manager->worldCamera->mode is not (0 or 1)) return false;
            var camera = (Camera*)manager->worldCamera;
            var scene = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.CameraManager.Instance();
            return !camera->IsEventCameraAutoControl && scene != null && scene->CurrentCamera == &((CameraBase*)camera)->SceneCamera;
        }
    }

    internal bool CanStartCalibration => CalibrationEnvironmentReady && CalibrationViewpoint.TryRead(System.Numerics.Vector3.Zero, out _);

    internal unsafe bool StartCalibration()
    {
        if (CalibrationActive || !CanStartCalibration) return false;
        Shoulder?.Reset();
        var camera = Hypostasis.Game.Common.CameraManager->worldCamera;
        MainWindow.BeginCalibration(Service.ObjectTable.LocalPlayer!.Address, (nint)camera);
        POVCameraFunctionality.DisablePOVCamera();
        FirstPersonLimits.Reset();
        mouseLook?.Update();
        headVisibility?.Restore();
        headVisibility?.UpdateState();
        if (!CalibrationCamera.EnsureThirdPerson((Camera*)camera))
        {
            MainWindow.EndCalibration(false);
            return false;
        }
        MainWindow.IsOpen = true;
        Configuration.HasSeenCalibrationGuide = true;
        Configuration.Save();
        return true;
    }

    private unsafe void UpdateCalibration()
    {
        if (CalibrationActive)
        {
            if (!MainWindow.IsOpen || !CalibrationEnvironmentReady ||
                !MainWindow.CalibrationMatches(Service.ObjectTable.LocalPlayer!.Address, (nint)Hypostasis.Game.Common.CameraManager->worldCamera) ||
                !CalibrationCamera.EnsureThirdPerson((Camera*)Hypostasis.Game.Common.CameraManager->worldCamera))
                MainWindow.EndCalibration(false);
            return;
        }
        if (Configuration.HasSeenCalibrationGuide == false && CanStartCalibration) StartCalibration();
    }

    private unsafe void TrackMount()
    {
        var riding = Service.Condition[ConditionFlag.Mounted] || Service.Condition[ConditionFlag.RidingPillion];
        var player = Service.ObjectTable.LocalPlayer;
        var ready = Service.ClientState.IsLoggedIn && !Service.Condition[ConditionFlag.BetweenAreas] &&
            !Service.Condition[ConditionFlag.BetweenAreas51] && player != null && player.Address != 0;
        var id = riding && ready
            ? ((FFXIVClientStructs.FFXIV.Client.Game.Character.Character*)player!.Address)->Mount.MountId
            : (ushort)0;
        Configuration.Mounts.Track(riding, id, suspended: !ready);
    }

    private unsafe void UpdateShoulder()
    {
        if (!Configuration.Setting_ModEnabled)
        {
            Shoulder?.Dispose();
            Shoulder = null;
            shoulderUnavailable = false;
            return;
        }
        if (Shoulder == null && !shoulderUnavailable)
        {
            try { Shoulder = new ShoulderView(Hypostasis.Game.Common.CameraManager->worldCamera, shoulderCycle); }
            catch (Exception ex)
            {
                shoulderUnavailable = true;
                Service.Log.Error(ex, "POV+ could not initialize the shoulder camera.");
            }
        }
        Shoulder?.Update(MainWindow.IsOpen || Configuration.ShowPerspectiveIndicator);
    }

    private unsafe bool RuntimeAvailable()
    {
        var player = Service.ObjectTable.LocalPlayer;
        if (player == null) return false;
        var model = player.GetCharacterBase();
        // Do not wait for an evaluated pose: displaying the body may be needed
        // before its animation/skeleton finishes updating in first person.
        if (model == null) return false;
        var manager = Hypostasis.Game.Common.CameraManager;
        if (manager == null || manager->worldCamera == null || manager->worldCamera->vtbl == null ||
            manager->worldCamera->vtbl[16] == 0) return false;
        return ((CameraBase*)manager->worldCamera)->SceneCamera.RenderCamera != null;
    }

    private unsafe void Initialize()
    {
        POVCameraFunctionality.Initialize();
        FirstPersonLimits.Initialize();
        ExecuteEmoteHook2 = Service.GameInteropProvider.HookFromAddress<CameraBase.Delegates.ShouldDrawGameObject>(
            CameraBase.MemberFunctionPointers.ShouldDrawGameObject, ShouldDrawGameObjectDetour);
        try { headVisibility = new FirstPersonHeadVisibility(); }
        catch (Exception ex) { Service.Log.Error(ex, "POV+ could not initialize head hiding."); }
        Service.Log.Information("POV+ runtime initialized after player/model and world camera became ready.");
    }

    internal unsafe bool TryCameraHeadTransform(hkaPose* pose, int index, out hkQsTransformf transform)
    {
        transform = default;
        if (pose == null || index < 0) return false;
        if (headVisibility != null && headVisibility.TryGetOriginal(pose, index, out var original))
        {
            transform = original;
            return true;
        }
        var ptr = pose->AccessBoneModelSpace(index, hkaPose.PropagateOrNot.DontPropagate);
        if (ptr == null) return false;
        transform = *ptr;
        return true;
    }

    internal unsafe hkQsTransformf CameraHeadTransform(hkaPose* pose, int index)
    {
        if (headVisibility != null && headVisibility.TryGetOriginal(pose, index, out var original)) return original;
        return *pose->AccessBoneModelSpace(index, hkaPose.PropagateOrNot.DontPropagate);
    }
}
