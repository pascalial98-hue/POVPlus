using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;

namespace PovPlus.Windows;

public partial class MainWindow : Window, IDisposable
{
    private readonly Plugin plugin;
    private Configuration Config => plugin.Configuration;
    private bool recordingKey, keyRecorderArmed;
    private int pendingModifier;
    private static readonly ShoulderProfile WalkingDefaults = new(), RidingDefaults = ShoulderProfile.Riding();

    private enum Page { General, Presets, View, Controls, Appearance, Walking, Mounted }

    private static readonly Page[] Pages = Enum.GetValues<Page>();
    private Page page;

    private static string PageTitle(Page item) => item switch
    {
        Page.General => "通用",
        Page.Presets => "预设",
        Page.View => "视点与跟随",
        Page.Controls => "操作与探头",
        Page.Appearance => "外观与特效",
        Page.Walking => "步行越肩",
        Page.Mounted => "骑乘越肩",
        _ => throw new ArgumentOutOfRangeException(nameof(item))
    };

    public MainWindow(Plugin plugin) : base(L.T("POV+ Enhanced 设置###PovPlus"), ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)
    {
        this.plugin = plugin;
        Size = new Vector2(790, 690);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(520, 340),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue)
        };
    }

    public void Dispose() => presetFiles.Reset();
    public override void OnClose()
    {
        recordingKey = false;
        presetFiles.Reset();
        pendingPresetEdit = PresetEdit.None;
    }
    public override void PreDraw() => WindowName = L.T("POV+ Enhanced 设置###PovPlus");

    public override void Draw()
    {
        DrawAxes();
        if (ImGui.Checkbox(L.Label("启用插件"), ref Config.Setting_ModEnabled)) Config.Save();
        if (plugin.RuntimeStatus.Length > 0) ImGui.TextWrapped(plugin.RuntimeStatus);
        ImGui.Separator();

        var em = ImGui.GetFontSize();
        var navWidth = em * 10;
        if (ImGui.GetContentRegionAvail().X < navWidth + em * 24)
        {
            ImGui.SetNextItemWidth(-1);
            if (ImGui.BeginCombo("##settingsPage", L.T(PageTitle(page), inline: true), ImGuiComboFlags.HeightLargest))
            {
                DrawNavigation(compact: true);
                ImGui.EndCombo();
            }
        }
        else
        {
            if (ImGui.BeginChild("settings-nav", new Vector2(navWidth, 0), border: true))
                DrawNavigation(compact: false);
            ImGui.EndChild();
            ImGui.SameLine();
        }

        // Each page owns its scroll position and widget IDs, including the two profiles.
        if (ImGui.BeginChild(PageTitle(page), Vector2.Zero, border: false))
        {
            switch (page)
            {
                case Page.General: General(); break;
                case Page.Presets: PresetsPage(); break;
                case Page.View: FirstPersonView(); break;
                case Page.Controls: Controls(); break;
                case Page.Appearance: Appearance(); break;
                case Page.Walking: ShoulderPage(riding: false); break;
                case Page.Mounted: ShoulderPage(riding: true); break;
            }
        }
        ImGui.EndChild();
        presetFiles.Draw();
    }

    private void DrawNavigation(bool compact)
    {
        foreach (var item in Pages)
        {
            if (item is Page.View or Page.Walking)
            {
                ImGui.Spacing();
                ImGui.Separator();
                ImGui.PushTextWrapPos(0);
                ImGui.TextDisabled(L.T(item == Page.View ? "第一人称" : "越肩视角", inline: compact));
                ImGui.PopTextWrapPos();
            }
            if (ImGui.Selectable(L.Label(PageTitle(item), stacked: !compact), item == page) && page != item)
            {
                recordingKey = false;
                page = item;
            }
            if (compact && item == page) ImGui.SetItemDefaultFocus();
        }
    }

    private void General()
    {
        var language = Enum.IsDefined(Config.Language) ? (int)Config.Language : 0;
        ImGui.SetNextItemWidth(Math.Min(260 * ImGuiHelpers.GlobalScale, ImGui.GetContentRegionAvail().X * 0.65f));
        if (ImGui.Combo("语言 / Language###language", ref language, "自动 / Auto\0简体中文\0English\0中英对照 / 中文 + English\0"))
        {
            Config.Language = (PluginLanguage)language;
            Config.Save();
            plugin.RefreshLanguage();
        }
        Heading("视点校准");
        ImGui.BeginDisabled(!plugin.CanStartCalibration);
        var calibrate = ImGui.Button(L.Label("视点校准引导"));
        ImGui.EndDisabled();
        if (calibrate && plugin.StartCalibration()) return;
        ImGui.TextWrapped(L.T("切到第三人称，用图示和实时标记调整两眼之间的视点。请在正常场景、非战斗状态下使用。"));
        Heading("视角切换");
        Toggle("将越肩视角加入视角切换循环", ref Config.ShoulderCycleEnabled);
        ImGui.TextWrapped(L.T("开启越肩后，按游戏的视角切换键可依次切换第三人称、越肩和第一人称。"));
        Slider("视角切换过渡时间（秒）", ref Config.PerspectiveTransitionSeconds, 0,
            ShoulderPerspectiveBlend.MaxDuration, ShoulderPerspectiveBlend.DefaultDuration, "%.2f");
        ImGui.TextWrapped(L.T("第三人称、越肩和第一人称共用这个时间。设为 0 秒立即切换。"));
        if (ImGui.CollapsingHeader(L.Label("其他模式与视点辅助线")))
        {
            Toggle("第三人称也启用视点绑定", ref Config.Setting_FirstPersonOnly);
            Toggle("集体动作（GPose）中启用视点绑定", ref Config.Setting_GposeEnabled);
            Toggle("显示头部位置与方向辅助线", ref Config.SETTINGS_ShowCameraLocation);
            ImGui.TextWrapped(L.T("辅助线需同时启用第三人称视点绑定，并保持此设置窗口打开。"));
        }
        if (ImGui.CollapsingHeader(L.Label("使用说明")))
        {
            ImGui.TextWrapped(L.T("/pov toggle 可切换启用状态"));
            ImGui.TextWrapped(L.T("中英对照逐项显示中文和英文；自动模式跟随 Dalamud 语言。修改立即生效。"));
            ImGui.TextWrapped(L.T("请在游戏的角色设置中，将第一人称视角自动调整（1st Person Camera Auto Adjustment）设为 Never。左键自由观察、右键回正沿用游戏操作。设置修改后自动保存。"));
        }
    }

    private void FirstPersonView()
    {
        Heading("画面");
        Slider("视野（FOV）", ref Config.Setting_FOV, 0, 5, 0.75f, "%.2f");
        Slider("加速时的最大额外视场角", ref Config.FirstPersonSpeedFovDegrees, 0, FirstPersonSpeedFov.MaxDegrees, 0, "%.0f°");
        ImGui.TextWrapped(L.T("步行和普通跑步保持原视场角。速行、慢跑、冲刺或快速骑乘时，视场角随实际速度拉宽。0° 关闭。"));
        Slider("近裁剪距离（NearPlane）", ref Config.CameraNearPlane, 0.001f, 1, NearPlanePatch.Default, "%.3f");
        if (ImGui.Button(L.Label("设为 0.001"))) { Config.CameraNearPlane = 0.001f; Config.Save(); }
        ImGui.TextWrapped(L.T("数值越小，近处衣服越完整；水雾等粒子可能穿过地形显示。此项只作用于第一人称。"));
        if (ImGui.CollapsingHeader(L.Label("视点偏移")))
        {
            Slider("左右偏移", ref Config.SETTINGS_CameraOffsetX, -1, 1, 0, "%.3f");
            Slider("上下偏移", ref Config.SETTINGS_CameraOffsetY, -1, 1, 0, "%.3f");
            Slider("前后偏移", ref Config.SETTINGS_CameraOffsetZ, -1, 1, 0, "%.3f");
            Slider("额外倾斜", ref Config.CameraTiltOffset, -3, 3, 0, "%.2f");
        }
        Heading("身体姿态");
        Toggle("视角与限位跟随身体姿态", ref Config.FirstPersonBodyRelativeLook);
        if (Config.FirstPersonBodyRelativeLook)
        {
            if (ImGui.CollapsingHeader(L.Label("身体姿态说明")))
            {
                ImGui.TextWrapped(L.T("静止时，躯干姿态决定正视方向和转头限位。弯腰 90° 时正视地面，抬头 90° 可看向前方，继续低头可越过垂直方向。"));
                ImGui.TextWrapped(L.T("移动时减弱持续前倾造成的低头，保留躯干转向、侧倾和头部跟随。停下后恢复完整姿态跟随。"));
            }
            if (BodyRelativeLook.Status.Length > 0) ImGui.TextWrapped(BodyRelativeLook.Status);
        }
        if (ImGui.CollapsingHeader(L.Label("跟随头部旋转")))
        {
            ImGui.TextWrapped(L.T("视点位置始终跟随头部。以下开关额外让画面方向跟随头部动画。"));
            ImGui.TextWrapped(L.T("关联度控制转动幅度，平滑控制跟随速度。50% 表示头部转动 60°，镜头跟随约 30°；仍受转头限位约束。鼠标灵敏度不受关联度影响。"));
            Toggle("跟随左右转动", ref Config.YawEnabled);
            if (Config.YawEnabled)
            {
                Slider("左右关联度", ref Config.HeadYawWeight, 0, 100, 100, "%.0f%%");
                Slider("左右平滑", ref Config.Settings_YawSmoothing, 0, 100, 60, "%.0f%%");
            }
            Toggle("跟随上下转动", ref Config.PitchEnabled);
            if (Config.PitchEnabled)
            {
                Slider("上下关联度", ref Config.HeadPitchWeight, 0, 100, 100, "%.0f%%");
                Slider("上下平滑", ref Config.Settings_PitchSmoothing, 0, 100, 60, "%.0f%%");
            }
            Toggle("跟随侧倾", ref Config.RollEnabled);
            if (Config.RollEnabled)
            {
                Slider("侧倾关联度", ref Config.HeadRollWeight, 0, 100, 100, "%.0f%%");
                Slider("侧倾平滑", ref Config.Settings_RollSmoothing, 0, 100, 60, "%.0f%%");
                ImGui.TextWrapped(L.T("部分动作可能产生较大的画面倾斜。"));
            }
        }
    }

    private void Controls()
    {
        MouseLookSettings();
        Heading("转头范围");
        Toggle("限制转头角度", ref Config.FirstPersonLimitLook);
        ImGui.BeginDisabled(!Config.FirstPersonLimitLook);
        Slider("左右各", ref Config.FirstPersonYawDegrees, 5, 85, 80, "%.0f°");
        Slider("向上", ref Config.FirstPersonLookUpDegrees, 5, 90, 60, "%.0f°");
        Slider("向下", ref Config.FirstPersonLookDownDegrees, 5, 85, 75, "%.0f°");
        Toggle("接近边界时柔和减速", ref Config.FirstPersonSoftLimits);
        if (Config.FirstPersonSoftLimits)
        {
            Slider("提前减速的角度", ref Config.FirstPersonSoftZoneDegrees, 5, 25, 12, "%.0f°");
            ImGui.TextWrapped(L.T("只在继续向外转头时减速，往回看不减速。角度上限仍然有效。"));
        }
        ImGui.EndDisabled();
        Heading("限位探头");
        if (!Config.FirstPersonLimitLook) ImGui.TextWrapped(L.T("需开启转头角度限制。幅度为游戏距离单位，设为 0 可分别关闭。"));
        ImGui.BeginDisabled(!Config.FirstPersonLimitLook);
        Toggle("到达转头限制后，继续拖动来探头", ref Config.FirstPersonLookDownLean);
        if (Config.FirstPersonLookDownLean)
        {
            Slider("前伸幅度", ref Config.FirstPersonLeanForward, 0, LookDownLean.Maximum, LookDownLean.DefaultForward, "%.3f");
            Slider("侧伸幅度（左右共用）", ref Config.FirstPersonLeanSide, 0, LookDownLean.Maximum, LookDownLean.DefaultSide, "%.3f");
            var sensitivity = BoundaryLookAxis.SanitizeSensitivity(Config.FirstPersonLeanSensitivity) * 100;
            if (Slider("伸展灵敏度", ref sensitivity, 10, 100, BoundaryLookAxis.DefaultSensitivity * 100, "%.0f%%", save: false))
            {
                Config.FirstPersonLeanSensitivity = sensitivity / 100;
                Config.Save();
            }
            Slider("前伸时额外低头", ref Config.FirstPersonLeanExtraDownDegrees, 0, 20, 10, "%.0f°");
            Slider("侧伸时额外转头（左右各）", ref Config.FirstPersonLeanExtraSideDegrees, 0, 20, 10, "%.0f°");
            if (ImGui.CollapsingHeader(L.Label("探头说明")))
            {
                ImGui.TextWrapped(L.T("顶到向下或左右上限后，继续拖动才伸展。位移直接跟随鼠标，停下保持，反向拖动先收回。伸展灵敏度只影响伸展和回收，正常转头速度不变；35% 时约需额外 43° 的拖动量伸到最大。"));
                ImGui.TextWrapped(L.T("需开启转头角度限制。幅度为游戏距离单位，设为 0 可分别关闭。"));
                ImGui.TextWrapped(L.T("到原低头限位后，前伸与额外低头同时进行，反向同时收回。最多越过垂直向下 5°（总计 95°）。设为 0 仅保留前伸；两者沿用伸展灵敏度。"));
                ImGui.TextWrapped(L.T("到原左右限位后，侧伸距离与额外转角同步变化。默认每侧多转 10°，原限位 80° 时可到 90°；设为 0 仅保留侧伸。反向同时收回距离和额外转角。"));
            }
            if (FirstPersonLimits.LeanStatus.Length > 0) ImGui.TextWrapped(FirstPersonLimits.LeanStatus);
        }
        ImGui.EndDisabled();
    }

    private void MouseLookSettings()
    {
        Heading("镜头操作");
        if (plugin.StationaryCameraStatus.Length > 0) ImGui.TextWrapped(plugin.StationaryCameraStatus);
        if (plugin.MouseLookStatus.Length > 0) ImGui.TextWrapped(plugin.MouseLookStatus);
        Toggle("第一人称下，移动鼠标直接转动视角", ref Config.FirstPersonMouseLook);
        if (!Config.FirstPersonMouseLook)
        {
            recordingKey = false;
            if (ImGui.CollapsingHeader(L.Label("固定动作与手柄")))
                ImGui.TextWrapped(L.T("坐下、躺下及同类固定/循环动作期间，手柄右摇杆、普通右键和鼠标直控都只转镜头，避免转身打断动作。左摇杆和移动键仍可正常起身。"));
            return;
        }
        var mode = Config.FirstPersonCursorToggle ? 1 : 0;
        ImGui.TextWrapped(L.T("呼出鼠标方式"));
        ImGui.SetNextItemWidth(-1);
        if (ImGui.Combo("##cursorMode", ref mode, L.T("按住快捷键\0按一下切换\0")))
        {
            Config.FirstPersonCursorToggle = mode == 1;
            Config.Save();
        }
        ImGui.TextWrapped(L.T("呼出快捷键：", inline: true) + MouseLookKeys.Name(Config.FirstPersonCursorKey, Config.FirstPersonCursorModifiers));
        if (ImGui.Button(recordingKey ? L.Label("等待按键…（Esc 取消）") : L.Label("录制快捷键")))
        {
            recordingKey = true;
            keyRecorderArmed = false;
            pendingModifier = 0;
        }
        if (Config.Language != PluginLanguage.Bilingual) ImGui.SameLine();
        if (ImGui.Button(L.Label("重置为 Alt")))
        {
            recordingKey = false;
            Config.FirstPersonCursorKey = MouseLookKeys.DefaultKey;
            Config.FirstPersonCursorModifiers = 0;
            Config.Save();
        }
        if (recordingKey) RecordMouseLookKey();
        ImGui.TextWrapped(Config.FirstPersonCursorToggle
            ? L.T("默认锁定视角；按一次快捷键呼出鼠标，再按一次恢复转视角。")
            : L.T("默认锁定视角；按住快捷键呼出鼠标，松开后恢复转视角。"));
        if (ImGui.CollapsingHeader(L.Label("操作说明")))
        {
            ImGui.TextWrapped(L.T("坐下、躺下及同类固定/循环动作期间，手柄右摇杆、普通右键和鼠标直控都只转镜头，避免转身打断动作。左摇杆和移动键仍可正常起身。"));
            ImGui.TextWrapped(L.T("直控时按住左键可自由观察，镜头转动不带动人物朝向；松开左键恢复右键式直控。自由观察仍遵守转头与探头范围。"));
            ImGui.TextWrapped(L.T("支持单键或 Ctrl / Alt / Shift 组合。录制单独修饰键时，按下再松开。请避开常用游戏快捷键；原游戏按键绑定仍生效。锁定时需先呼出鼠标再点击界面。"));
            ImGui.TextWrapped(L.T("设置窗口、文字输入或切出游戏时自动释放；关闭设置、结束输入或返回游戏后恢复。退出第一人称恢复普通操作。"));
        }
    }

    private void RecordMouseLookKey()
    {
        if (!MouseLookKeys.Foreground || MouseLookKeys.Down(27)) { recordingKey = false; return; }
        var any = false;
        foreach (var key in MouseLookKeys.Allowed) any |= MouseLookKeys.Down(key);
        if (!keyRecorderArmed) { if (!any) keyRecorderArmed = true; return; }
        foreach (var key in MouseLookKeys.Allowed)
        {
            if (!MouseLookKeys.Down(key)) continue;
            if (MouseLookKeys.Modifier(key)) { pendingModifier = key; continue; }
            SaveKey(key, MouseLookKeys.Modifiers);
            return;
        }
        if (!any && pendingModifier != 0) SaveKey(pendingModifier, 0);
        void SaveKey(int key, int modifiers)
        {
            Config.FirstPersonCursorKey = key;
            Config.FirstPersonCursorModifiers = modifiers;
            Config.Save();
            recordingKey = false;
        }
    }

    private void Appearance()
    {
        Heading("头部显隐");
        Toggle("隐藏自己的头部", ref Config.FirstPersonHideHead);
        if (plugin.HeadHidingStatus.Length > 0) ImGui.TextWrapped(plugin.HeadHidingStatus);
        ImGui.BeginDisabled(!Config.FirstPersonHideHead);
        Toggle("保留完整头影", ref Config.FirstPersonFullHeadShadow);
        if (Config.FirstPersonFullHeadShadow)
        {
            ImGui.TextWrapped(L.T("请在游戏中开启自身阴影。主画面会隐藏整张脸、头发和头饰，影子保留完整轮廓。脸部模型自带的颈部也会一并隐藏。独立兔耳按模型识别，部分改模仍可能遮挡视线。"));
            if (plugin.HeadShadowStatus.Length > 0) ImGui.TextWrapped(plugin.HeadShadowStatus);
        }
        else ImGui.TextWrapped(L.T("关闭完整头影时，镜头保留颈部，头部和头影一同隐藏。"));
        Toggle("进入时，镜头接近后再隐藏", ref Config.FirstPersonDelayHeadHide);
        if (Config.FirstPersonDelayHeadHide)
            Slider("进入隐藏距离", ref Config.FirstPersonHeadHideDistance, 0.05f, 0.75f, 0.25f, "%.2f");
        Slider("退出恢复距离", ref Config.FirstPersonHeadShowDistance, 0.2f, 1, 0.35f, "%.2f");
        ImGui.TextWrapped(L.T("进入距离越小，隐藏越晚；退出距离越大，恢复越晚。"));

        Heading("保留发梢与耳部细节");
        ImGui.BeginDisabled(Config.FirstPersonFullHeadShadow);
        Toggle("保留远离镜头的发梢", ref Config.FirstPersonPreserveHair);
        Toggle("保留远离镜头的耳部及关联饰物", ref Config.FirstPersonPreserveEars);
        if (Config.FirstPersonPreserveHair || Config.FirstPersonPreserveEars)
        {
            Slider("镜头周围的隐藏范围", ref Config.FirstPersonDetailHideRadius, 0.15f, 0.6f, 0.25f, "%.2f");
            ImGui.TextWrapped(L.T("范围越大，遮挡越少、保留越少。仅支持能识别的头发和耳部骨骼；若出现发丝拉伸或耳部遮挡，请关闭对应选项。"));
        }
        ImGui.EndDisabled();
        ImGui.EndDisabled();

        Heading("近处物件");
        Toggle("保留近镜头的其他角色与物件", ref Config.FirstPersonKeepNearObjects);
        if (plugin.NearObjectsStatus.Length > 0) ImGui.TextWrapped(plugin.NearObjectsStatus);
        if (Config.FirstPersonKeepNearObjects)
            ImGui.TextWrapped(L.T("第一人称下，贴近镜头的角色和物件仍可见。仅对游戏按距离整体隐藏的对象生效，部分静态场景、未加载的物体及模型背面仍可能不可见。"));

        Heading("近处自身特效");
        Toggle("减弱贴近镜头的自身特效", ref Config.FirstPersonReduceSelfVfx);
        if (plugin.VfxStatus.Length > 0) ImGui.TextWrapped(plugin.VfxStatus);
        if (Config.FirstPersonReduceSelfVfx)
        {
            Slider("减弱范围", ref Config.FirstPersonVfxRadius, 0.2f, 3, 1.2f, "%.2f");
            Slider("贴近时保留强度", ref Config.FirstPersonVfxOpacity, 0.05f, 1, 0.25f, "%.2f");
            ImGui.TextWrapped(L.T("0.25 表示最贴近时保留四分之一强度。仅处理施放者和目标均为自己的可识别效果，按整个效果的位置判断远近；部分武器光效可能不在此范围。"));
        }
    }

    private void ShoulderPage(bool riding)
    {
        if (!Config.ShoulderCycleEnabled)
        {
            Toggle("将越肩视角加入视角切换循环", ref Config.ShoulderCycleEnabled);
            if (!Config.ShoulderCycleEnabled) return;
        }
        if (plugin.ShoulderUnavailable) ImGui.TextWrapped(L.T("当前客户端无法启用越肩视角，请查看 Dalamud 日志。"));
        else if (plugin.Shoulder?.FreeLookUnavailable == true)
            ImGui.TextWrapped(L.T("越肩自由镜头的移动方向保护不可用，请查看 Dalamud 日志。"));
        else ImGui.TextWrapped(L.T("按住左键自由观察，松开后镜头回位。按住右键控制方向。"));
        var profile = riding ? Config.MountedShoulder : Config.WalkingShoulder;
        var defaults = riding ? RidingDefaults : WalkingDefaults;
        if (riding) DrawShoulderMotion(profile, defaults, riding);
        DrawShoulderFraming(profile, defaults, riding);
        if (riding)
        {
            Heading("飞行镜头");
            Toggle("启用飞行晃动与侧倾", ref Config.ShoulderFlightMotionEnabled);
            if (Config.ShoulderFlightMotionEnabled)
            {
                Slider("飞行晃动强度", ref Config.ShoulderFlightSwayPercent, 0, 100, ShoulderFlightMotion.DefaultSway, "%.0f%%");
                Slider("转弯最大侧倾角", ref Config.ShoulderFlightBankDegrees, 0, ShoulderFlightMotion.MaxBankDegrees, ShoulderFlightMotion.DefaultBankDegrees, "%.1f°");
                ImGui.TextWrapped(L.T("飞得越快，镜头起伏越明显。转弯时向弯内侧倾，悬停或落地后逐渐回稳。"));
                Slider("天气额外晃动强度", ref Config.ShoulderFlightWeatherPercent, 0, 100, 0, "%.0f%%");
                ImGui.TextWrapped(L.T("强风、暴雪、暴雨等天气会叠加阵风晃动，平飞时最明显。0% 关闭。"));
            }
            Toggle("滑翔时扩大视场角", ref Config.ShoulderGlideFovEnabled);
            if (Config.ShoulderGlideFovEnabled)
            {
                Slider("滑翔额外视场角", ref Config.ShoulderGlideFovDegrees, 0, ShoulderLens.MaxGlideDegrees,
                    ShoulderLens.DefaultGlideDegrees, "%.0f°");
                Slider("滑翔进入延迟（秒）", ref Config.ShoulderGlideEnterDelay, 0, ShoulderGlideTransition.MaxSeconds, 0, "%.2f");
                Slider("滑翔进入过渡（秒）", ref Config.ShoulderGlideEnterSeconds, 0, ShoulderGlideTransition.MaxSeconds,
                    ShoulderGlideTransition.DefaultEnterSeconds, "%.2f");
                Slider("滑翔退出延迟（秒）", ref Config.ShoulderGlideExitDelay, 0, ShoulderGlideTransition.MaxSeconds, 0, "%.2f");
                Slider("滑翔退出过渡（秒）", ref Config.ShoulderGlideExitSeconds, 0, ShoulderGlideTransition.MaxSeconds,
                    ShoulderGlideTransition.DefaultExitSeconds, "%.2f");
                ImGui.TextWrapped(L.T("延迟决定何时开始改变。过渡设为 0 时，镜头只沿用游戏自带的缓动。"));
            }
        }
        else
        {
            DrawShoulderMotion(profile, defaults, riding);
            DrawShoulderCombat();
        }
    }

    private void DrawShoulderCombat()
    {
        Heading("战斗镜头");
        var combat = Config.CombatShoulder;
        Toggle("进战时叠加越肩镜头调整", ref combat.Enabled);
        if (!combat.Enabled) return;
        Slider("额外肩位（左 / 右）", ref combat.Side, -ShoulderCombatSettings.MaxSide, ShoulderCombatSettings.MaxSide, 0, "%.2f");
        Slider("额外高度（降低 / 抬高）", ref combat.Height, -ShoulderCombatSettings.MaxHeight, ShoulderCombatSettings.MaxHeight, ShoulderCombatSettings.DefaultHeight, "%.2f");
        Slider("额外距离（拉近 / 拉远）", ref combat.Distance, -ShoulderCombatSettings.MaxDistance, ShoulderCombatSettings.MaxDistance, ShoulderCombatSettings.DefaultDistance, "%.2f");
        Slider("进战过渡时间（秒）", ref combat.EnterSeconds, 0, ShoulderCombatSettings.MaxSeconds, ShoulderCombatSettings.DefaultEnter, "%.2f");
        Slider("脱战过渡时间（秒）", ref combat.ExitSeconds, 0, ShoulderCombatSettings.MaxSeconds, ShoulderCombatSettings.DefaultExit, "%.2f");
        ImGui.TextWrapped(L.T("战斗中滚轮范围随额外距离平移。脱战时移除偏移，保留你手动滚轮调整的距离。"));
    }

    private void DrawShoulderFraming(ShoulderProfile profile, ShoulderProfile defaults, bool riding)
    {
        Heading("肩位与距离");
        Slider("肩位偏移（负值左肩，正值右肩）", ref profile.Side, riding ? -2 : -1, riding ? 2 : 1, defaults.Side, "%.2f");
        Slider("肩位高度", ref profile.Height, riding ? -1.5f : -0.6f, riding ? 2 : 0.8f, defaults.Height, "%.2f");
        var (min, max) = ShoulderZoom.Range(profile.MinDistance, profile.MaxDistance);
        if (Slider("滚轮最近距离", ref min, ShoulderZoom.SliderMin, ShoulderZoom.SliderMax, defaults.MinDistance, "%.2f", save: false))
        {
            profile.MinDistance = min;
            profile.MaxDistance = max = Math.Max(min, max);
            Config.Save();
        }
        if (Slider("滚轮最远距离", ref max, ShoulderZoom.SliderMin, ShoulderZoom.SliderMax, defaults.MaxDistance, "%.2f", save: false))
        {
            profile.MinDistance = Math.Min(min, max);
            profile.MaxDistance = max;
            Config.Save();
        }
        if (ImGui.CollapsingHeader(L.Label("滚轮缩放说明")))
            ImGui.TextWrapped(L.T("越肩时用滚轮在区间内拉近或拉远，下次进入时沿用上次的距离。两个值相同可固定距离，靠墙时镜头仍会自动收近。"));
        Toggle("随移动速度拉远镜头", ref profile.SpeedZoomEnabled);
        if (profile.SpeedZoomEnabled)
        {
            Slider("速度产生的最大额外距离", ref profile.SpeedZoomDistance, 0, ShoulderSpeedZoom.MaxDistance, ShoulderSpeedZoom.DefaultDistance, "%.2f");
            Slider("速度拉远过渡（秒）", ref profile.SpeedZoomEnterSeconds, 0, ShoulderSpeedZoom.MaxSeconds,
                ShoulderSpeedZoom.DefaultEnterSeconds, "%.2f");
            Slider("速度收回过渡（秒）", ref profile.SpeedZoomExitSeconds, 0, ShoulderSpeedZoom.MaxSeconds,
                ShoulderSpeedZoom.DefaultExitSeconds, "%.2f");
            ImGui.TextWrapped(L.T(riding
                ? "常速骑行时轻微拉远，加速后更明显。飞行升降也计入，停稳后回到滚轮选定的距离。"
                : "常速移动时轻微拉远，加速跑时拉远更明显。按水平移速计算，可与战斗偏移叠加。"));
        }
    }

    private void DrawShoulderMotion(ShoulderProfile profile, ShoulderProfile defaults, bool riding)
    {
        Heading(riding ? "跟随与回正" : "移动跟随");
        Slider("移动跟随滞后（秒）", ref profile.Lag, 0, riding ? ShoulderRig.MaxRidingLagTime : 0.4f, defaults.Lag, "%.2f");
        if (riding)
        {
            Slider("减速与停步回正时间（秒）", ref profile.RecoverySeconds, ShoulderRig.MinRecovery, ShoulderRig.MaxRecovery, defaults.RecoverySeconds, "%.2f");
            Slider("转弯惯性强度", ref profile.TurnInertiaPercent, 0, 100, defaults.TurnInertiaPercent, "%.0f%%");
        }
        Slider("最大滞后距离", ref profile.MaxLag, 0, riding ? ShoulderRig.MaxRidingLagDistance : 0.8f, defaults.MaxLag, "%.2f");
        Slider("上下滞后权重", ref profile.VerticalLagPercent, 0, 100, defaults.VerticalLagPercent, "%.0f%%");
        if (ImGui.CollapsingHeader(L.Label("跟随说明")))
        {
            if (riding)
            {
                ImGui.TextWrapped(L.T("上坐骑后自动使用这组参数。镜头跟随骑手肩位，地面骑行与飞行共用。"));
                ImGui.TextWrapped(L.T("加长回正时间，减速或停步时镜头会更缓地收回。转弯惯性让镜头在坐骑拐弯时轻轻偏向弯外，设为零可关闭。"));
            }
            ImGui.TextWrapped(L.T("移动滞后保留前后与左右的跟随感。上下滞后影响跳跃和坐骑升降，设为零时镜头同步升降。"));
        }
    }

    private static void Heading(string text)
    {
        ImGui.Spacing();
        ImGui.TextWrapped(L.T(text, inline: true));
        ImGui.Separator();
    }

    private void Toggle(string label, ref bool value)
    {
        ImGui.PushID(label);
        var changed = ImGui.Checkbox("##enabled", ref value);
        ImGui.SameLine();
        ImGui.TextWrapped(L.T(label));
        // A wrapped label remains clickable; disabled controls also disable this hit target.
        if (ImGui.IsItemClicked()) { value = !value; changed = true; }
        if (changed) Config.Save();
        ImGui.PopID();
    }

    private bool Slider(string label, ref float value, float min, float max, float reset, string format, bool save = true)
    {
        ImGui.PushID(label);
        var columns = ImGui.GetContentRegionAvail().X >= 29 * ImGui.GetFontSize() &&
            ImGui.BeginTable("##sliderRow", 2, ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.NoSavedSettings | ImGuiTableFlags.NoPadOuterX);
        if (columns)
        {
            ImGui.TableSetupColumn("##label", ImGuiTableColumnFlags.WidthStretch, 0.46f);
            ImGui.TableSetupColumn("##control", ImGuiTableColumnFlags.WidthStretch, 0.54f);
            ImGui.TableNextRow();
            ImGui.TableSetColumnIndex(0);
        }
        ImGui.TextWrapped(L.T(label));
        if (columns) ImGui.TableSetColumnIndex(1);
        var resetWidth = ImGui.CalcTextSize(L.T("重置", inline: true)).X + ImGui.GetStyle().FramePadding.X * 2;
        ImGui.SetNextItemWidth(-resetWidth - ImGui.GetStyle().ItemSpacing.X);
        var changed = ImGui.SliderFloat("##value", ref value, min, max, format, ImGuiSliderFlags.AlwaysClamp);
        ImGui.SameLine();
        if (ImGui.Button(L.Label("重置"))) { value = reset; changed = true; }
        if (changed)
        {
            value = float.IsFinite(value) ? Math.Clamp(value, min, max) : reset;
            if (save) Config.Save();
        }
        if (columns) ImGui.EndTable();
        ImGui.PopID();
        return changed;
    }

    private void DrawAxes()
    {
        if (!Config.SETTINGS_ShowCameraLocation || !Config.Setting_FirstPersonOnly ||
            !Service.GameGui.WorldToScreen(GlobalVars.BoneLocation, out var origin)) return;
        var draw = ImGui.GetBackgroundDrawList();
        draw.AddCircleFilled(origin, 6, 0xffffffff);
        Arrow(GlobalVars.DEBUG_PitchCameraEnd, 4278190335u);
        Arrow(GlobalVars.DEBUG_RollCameraEnd, 4278255360u);
        Arrow(GlobalVars.DEBUG_YawCameraEnd, 4294901760u);
        void Arrow(Vector3 end, uint color)
        {
            if (!Service.GameGui.WorldToScreen(end, out var point) || Vector2.DistanceSquared(origin, point) < 0.01f) return;
            draw.AddLine(origin, point, color, 3);
            var direction = Vector2.Normalize(point - origin);
            var side = new Vector2(-direction.Y, direction.X) * 8;
            draw.AddTriangleFilled(point, point - direction * 12 + side, point - direction * 12 - side, color);
        }
    }
}
