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

    private enum Page { General, Presets, View, Controls, Appearance, Walking, Mounted, Third }

    private Page page = Page.Mounted;

    public MainWindow(Plugin plugin) : base(L.T("POV+ Enhanced 设置###PovPlus"),
        ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)
    {
        this.plugin = plugin;
        AllowClickthrough = false;
        Size = new Vector2(790, 690);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(520, 340),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue)
        };
    }

    public void Dispose()
    {
        EndCalibration(false);
        FinishFramingEdit();
        FinishGuideEdit();
        presetFiles.Reset();
    }
    public override void OnClose()
    {
        EndCalibration(false);
        FinishFramingEdit();
        FinishGuideEdit();
        cameraSelected = false;
        recordingKey = false;
        quickMode = quickFolded = quickFavorites = compareDefaults = false;
        baselineScene = null;
        presetFiles.Reset();
        pendingPresetEdit = PresetEdit.None;
        renaming = namingNew = focusName = false;
    }
    public override void Draw()
    {
        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            if (orbiting && ImGui.IsMouseReleased(ImGuiMouseButton.Left) && ImGui.GetMouseDragDelta() == Vector2.Zero)
                cameraSelected = false;
            FinishFramingEdit();
            FinishGuideEdit();
        }
        if (!CalibrationActive) DrawAxes();
        using (SettingsTheme.Push(ImGui.GetFontSize()))
        {
            SettingsTheme.DrawSurface();
            DrawSettings();
            hoverDemo.Tooltip(Config, CalibrationActive ? calibration.Draft : null);
        }
        presetFiles.Draw();
    }

    private readonly HoverDemo hoverDemo = new();
    private bool advancedOpen;
    private string jumpTo;
    private static readonly Configuration Factory = new();
    private void HeaderMenu()
    {
        if (ImGui.MenuItem(SettingsUi.Id("锁定窗口位置"), "", IsPinned)) IsPinned = !IsPinned;
        if (ImGui.MenuItem(SettingsUi.Id("视点校准引导"), "", false, !CalibrationActive && plugin.CanStartCalibration)) plugin.StartCalibration();
        if (ImGui.MenuItem(SettingsUi.Id("打开文档")))
            Dalamud.Utility.Util.OpenLink("https://github.com/pascalial98-hue/POVPlus#readme");
    }

    private void General()
    {
        Card("视点校准", () =>
        {
            // Opening the guide does not imply that its draft was saved.
            SettingsUi.Caption(Config.HasSeenCalibrationGuide == true ? "已查看校准引导" : "待校准");
            ImGui.TextUnformatted($"X  {Config.SETTINGS_CameraOffsetX:F3}     Y  {Config.SETTINGS_CameraOffsetY:F3}     Z  {Config.SETTINGS_CameraOffsetZ:F3} m");
            CalibrationButton();
        });
        Card("视角切换", () =>
        {
            Toggle("将越肩视角加入视角切换循环", ref Config.ShoulderCycleEnabled);
            Toggle("移动时自动切换到越肩", ref Config.ShoulderOnMove,
                "从第三人称起步时自动切到越肩，停稳后回到第三人称。手动选择的越肩会一直保留。第一人称不受影响。若同时开启上坐骑自动切换，骑乘期间以坐骑设置为准。");
            ImGui.BeginDisabled(!Config.ShoulderOnMove);
            {
                ImGui.Indent(SettingsUi.Em);
                Toggle("战斗时不生效", ref Config.PauseShoulderOnMoveInCombat,
                    "战斗中暂停移动自动切换。若进战前因移动自动切入越肩，镜头会回到原来的第三人称距离。手动选择的视角不受影响，脱战后恢复自动切换。");
                ImGui.Unindent(SettingsUi.Em);
            }
            ImGui.EndDisabled();
            Toggle("上坐骑时自动切换到越肩", ref Config.ShoulderOnMount,
                "从第一或第三人称上坐骑时切到越肩，下坐骑后恢复原视角。骑乘中手动切换过视角则保留你的选择。无需将越肩加入切换循环。");
            Tune("视角切换过渡时间（秒）");
        }, () =>
        {
            Config.ShoulderCycleEnabled = Factory.ShoulderCycleEnabled;
            Config.ShoulderOnMove = Factory.ShoulderOnMove;
            Config.PauseShoulderOnMoveInCombat = Factory.PauseShoulderOnMoveInCombat;
            Config.ShoulderOnMount = Factory.ShoulderOnMount;
            Config.PerspectiveTransitionSeconds = Factory.PerspectiveTransitionSeconds;
        },
        "开启越肩后，按游戏的视角切换键可依次切换第三人称、越肩和第一人称。");
        Card("沉浸式镜头", () =>
        {
            SettingsUi.Caption("为普通第三人称与越肩视角叠加轻柔的动作与技能镜头律动，不接管镜头旋转。");
            var padX = ImGui.GetStyle().FramePadding.X * 2f;
            if (Config.Setting_FirstPersonOnly && Config.ImmersiveThirdPersonEnabled)
            {
                Status(L.T("已开启旧版第三人称硬绑定，普通第三人称沉浸式运动将自动让位。"));
                if (SettingsUi.Button("关闭第三人称视点绑定"))
                {
                    Config.Setting_FirstPersonOnly = false;
                    Config.Save();
                }
            }
            Toggle("普通第三人称", ref Config.ImmersiveThirdPersonEnabled);
            Toggle("越肩视角", ref Config.ImmersiveShoulderEnabled);
            var skillsEnabled = ImmersiveMotionRouter.NormalizeMode(Config.ImmersiveMode) == ImmersiveAlgorithmMode.BasePlusBlm;
            if (Toggle("叠加技能镜头反馈", ref skillsEnabled,
                "开启后在基础动作之上叠加全部战斗职业的 PvE 技能镜头反馈；关闭则仅保留基础动作响应。", save: false))
            {
                Config.ImmersiveMode = skillsEnabled
                    ? ImmersiveAlgorithmMode.BasePlusBlm
                    : ImmersiveAlgorithmMode.BaseOnly;
                Config.Save();
            }
            var styleWidth = ImGui.CalcTextSize(SettingsUi.Text("轻柔")).X +
                ImGui.CalcTextSize(SettingsUi.Text("自然")).X +
                ImGui.CalcTextSize(SettingsUi.Text("强烈")).X + padX * 3f + SettingsUi.Xs * 2f;
            SettingsUi.Row("运动风格", () =>
            {
                var next = StyleSegment("##immersiveStyle", Config.ImmersiveStyle, hoverDemo);
                if (next != Config.ImmersiveStyle) { Config.SelectImmersiveStyle(next); Config.Save(); }
            }, styleWidth, demo: hoverDemo);
            if (Slider("第三人称强度", ref Config.ImmersiveThirdPersonStrength,
                ImmersiveMotionDefaults.MinStrengthPercent, ImmersiveMotionDefaults.MaxStrengthPercent,
                ImmersiveMotionDefaults.DefaultStrengthPercent, "%.0f%%", save: false))
            {
                Config.SyncCurrentImmersiveStyleStrengths();
                Config.Save();
            }
            if (Slider("越肩强度", ref Config.ImmersiveShoulderStrength,
                ImmersiveMotionDefaults.MinStrengthPercent, ImmersiveMotionDefaults.MaxStrengthPercent,
                ImmersiveMotionDefaults.DefaultStrengthPercent, "%.0f%%", save: false))
            {
                Config.SyncCurrentImmersiveStyleStrengths();
                Config.Save();
            }
            Slider("响应柔和度", ref Config.ImmersiveSoftnessMs,
                ImmersiveMotionDefaults.MinSoftnessMs, ImmersiveMotionDefaults.MaxSoftnessMs,
                ImmersiveMotionDefaults.DefaultSoftnessMs, "%.0f ms",
                help: "数值越小越贴合动作细节，数值越大越平滑柔和。");
            Toggle("主动转镜时减弱", ref Config.ImmersiveAttenuateOnTurn,
                "转动镜头时自动减弱沉浸式位移，避免转镜发晃。");
            Toggle("战斗时减弱", ref Config.ImmersiveAttenuateInCombat,
                "进入战斗后自动降低沉浸式位移幅度，保证视野稳定。");
        }, () => Config.ResetImmersiveCameraDefaults(),
        "提取角色相对骨架根的动作动态与战斗技能节奏，轻柔叠加到普通第三人称与越肩镜头目标点；保留原有镜头旋转与碰撞。",
        demo: DemoGroup.Immersive);
        InterfaceSettings();
    }

    private void ThirdSettings()
    {
        Card("第三人称电影镜头", () =>
        {
            Tune("横移幅度", help: "按画面宽度设置最大横移幅度。侧移时轻微偏移，急转时更明显。");
            Tune("回中时间");
        }, () =>
        {
            Config.ThirdPersonFramingEnabled = false;
            Config.ThirdPersonLeadPercent = ThirdPersonFraming.DefaultPercent;
            Config.ThirdPersonReturnSeconds = ThirdPersonFraming.DefaultReturn;
        }, "普通第三人称下，镜头向转弯方向轻移，给前方留出空间。直行或停下后平滑回中。切入越肩或第一人称时暂停。",
        Config.ThirdPersonFramingEnabled, () => { Config.ThirdPersonFramingEnabled = !Config.ThirdPersonFramingEnabled; Config.Save(); },
        demo: DemoGroup.ThirdPerson);
    }

    private void InterfaceSettings()
    {
        Card("高级", () =>
        {
            Toggle("第三人称也启用视点绑定", ref Config.Setting_FirstPersonOnly);
            Toggle("集体动作（GPose）中启用视点绑定", ref Config.Setting_GposeEnabled,
                "选中自己时跟随拍照角色的头部，选中其他角色时使用游戏镜头。此开关随预设保存。");
            Toggle("显示头部位置与方向辅助线", ref Config.SETTINGS_ShowCameraLocation);
        }, () => { Config.Setting_FirstPersonOnly = Config.Setting_GposeEnabled = Config.SETTINGS_ShowCameraLocation = false; },
        "辅助线需同时启用第三人称视点绑定，并保持此设置窗口打开。", advancedOpen, () => advancedOpen = !advancedOpen, disclosure: true);
        Card("界面", () =>
        {
            SettingsUi.Row("语言", () => LanguagePicker(plugin), 12 * SettingsUi.Em);
            Toggle("悬浮动态演示", ref Config.HoverDemosEnabled);
            bool pinned = IsPinned;
            SettingsUi.Row("锁定窗口位置", () => { if (SettingsUi.Pill("##pin", pinned, "锁定窗口位置")) IsPinned = !pinned; }, 2.05f * SettingsUi.Em);
        }, help: "请在游戏的角色设置中，将第一人称视角自动调整（1st Person Camera Auto Adjustment）设为 Never。左键自由观察、右键回正沿用游戏操作。设置修改后自动保存。");
    }

    internal static void LanguagePicker(Plugin plugin)
    {
        var selected = (int)plugin.Configuration.Language;
        ImGui.SetNextItemWidth(-1);
        var options = string.Join('\0', SettingsUi.Text("自动"), "简体中文", "English", SettingsUi.Text("中英对照"), "");
        if (ImGui.Combo("###language", ref selected, options))
        {
            plugin.Configuration.Language = (PluginLanguage)selected;
            plugin.Configuration.Save(); plugin.RefreshLanguage();
        }
    }

    private void CalibrationButton()
    {
        var ready = plugin.CanStartCalibration;
        ImGui.BeginDisabled(!ready);
        if (SettingsUi.Button("视点校准引导", SettingsUi.ButtonKind.Primary, SettingsUi.Text("开始校准"))) plugin.StartCalibration();
        ImGui.EndDisabled();
        if (!ready) SettingsUi.Caption("请在角色加载完成后，于非战斗的普通场景校准。");
    }

    private void Card(string title, Action body, Action reset = null, string help = null, bool? enabled = null,
        Action flip = null, string switchKey = null, string blocked = null, Action jump = null, Action headerAction = null, bool disclosure = false, DemoGroup demo = DemoGroup.None)
    {
        if (jumpTo == title) { ImGui.SetScrollFromPosY(ImGui.GetCursorPosY(), 0); jumpTo = null; }
        hoverDemo.Bind(demo, page == Page.Mounted, help);
        SettingsUi.Card(title, body, reset == null ? null : () => { reset(); Config.Save(); }, help, enabled, flip, switchKey, blocked, jump, headerAction, disclosure, demo == DemoGroup.None ? null : hoverDemo);
        hoverDemo.Bind(DemoGroup.None, false, null);
    }
    private bool Toggle(string key, ref bool value, string help = null, bool save = true)
    {
        var current = value; bool clicked = false;
        ImGui.PushID(key);
        bool labelClicked = SettingsUi.Row(key, () => clicked = SettingsUi.Pill("##enabled", current, key), SettingsUi.Em * 2.05f, help, hoverDemo);
        clicked |= labelClicked;
        ImGui.PopID();
        if (clicked)
        {
            value = !value;
            if (save) Config.Save();
        }
        return clicked;
    }
    private bool Slider(string key, ref float value, float low, float high, float reset, string format,
        bool save = true, float unitScale = 1, string help = null, Action accessory = null)
    {
        float edited = value * unitScale;
        bool changed = false;
        var width = ImGui.GetContentRegionAvail().X * .53f;
        SettingsUi.Row(key, () =>
        {
            var avail = ImGui.GetContentRegionAvail().X;
            float extra = accessory == null ? 0 : ImGui.GetFrameHeight() + SettingsUi.Xs;
            changed = SettingsUi.Number(key, ref edited, low * unitScale, high * unitScale, reset * unitScale, format, avail - extra, hoverDemo);
            if (accessory != null) { ImGui.SameLine(0, SettingsUi.Xs); accessory(); }
        }, width, help, hoverDemo);
        if (changed)
        {
            value = edited == reset * unitScale ? reset : Math.Clamp(edited / unitScale, low, high);
            if (save) Config.Save();
        }
        return changed;
    }
    private static ImmersiveMotionStyle StyleSegment(string key, ImmersiveMotionStyle current, HoverDemo? demo = null)
    {
        var style = Enum.IsDefined(current) ? current : ImmersiveMotionStyle.Natural;
        ImGui.PushID(key);
        if (SettingsUi.Button("轻柔", style == ImmersiveMotionStyle.Gentle ? SettingsUi.ButtonKind.Primary : SettingsUi.ButtonKind.Secondary))
            style = ImmersiveMotionStyle.Gentle;
        demo?.Offer("运动风格");
        ImGui.SameLine(0, SettingsUi.Xs);
        if (SettingsUi.Button("自然", style == ImmersiveMotionStyle.Natural ? SettingsUi.ButtonKind.Primary : SettingsUi.ButtonKind.Secondary))
            style = ImmersiveMotionStyle.Natural;
        demo?.Offer("运动风格");
        ImGui.SameLine(0, SettingsUi.Xs);
        if (SettingsUi.Button("强烈", style == ImmersiveMotionStyle.Strong ? SettingsUi.ButtonKind.Primary : SettingsUi.ButtonKind.Secondary))
            style = ImmersiveMotionStyle.Strong;
        demo?.Offer("运动风格");
        ImGui.PopID();
        return style;
    }
    private static void Status(string status)
    {
        if (string.IsNullOrWhiteSpace(status)) return;
        var lines = status.Split('\n');
        var main = SettingsUi.Bilingual && !UiText.IsChinese(PluginLanguage.Automatic, Service.PluginInterface?.UiLanguage) ? lines[^1] : lines[0];
        SettingsUi.Icon("\uf071", ImGui.GetCursorScreenPos(), SettingsTheme.Gold);
        ImGui.Dummy(new Vector2(SettingsUi.Em)); ImGui.SameLine(); SettingsUi.Note(SettingsUi.SafeGlyphs(main));
        SettingsUi.Tip(SettingsUi.SafeGlyphs(status));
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
