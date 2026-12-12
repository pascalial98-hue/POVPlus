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

    private static readonly Page[] Pages =
        [Page.General, Page.View, Page.Controls, Page.Appearance, Page.Walking, Page.Mounted, Page.Presets];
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
        presetFiles.Reset();
    }
    public override void OnClose()
    {
        EndCalibration(false);
        FinishFramingEdit();
        cameraSelected = false;
        recordingKey = false;
        presetFiles.Reset();
        pendingPresetEdit = PresetEdit.None;
        renaming = namingNew = focusName = false;
    }
    public override void PreDraw() => WindowName = L.T("POV+ Enhanced 设置###PovPlus");

    public override void Draw()
    {
        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            if (orbiting && ImGui.IsMouseReleased(ImGuiMouseButton.Left) && ImGui.GetMouseDragDelta() == Vector2.Zero)
                cameraSelected = false;
            FinishFramingEdit();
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
    private void DrawSettings()
    {
        var em = SettingsUi.Em;
        var mode = !Config.Setting_ModEnabled ? "已关闭" : plugin.Shoulder?.Active == true ? "越肩视角" :
            Service.ObjectTable?.LocalPlayer != null && POVCameraFunctionality.FirstPersonViewActive() ? "第一人称" : "第三人称";
        var state = SettingsUi.Text(mode);
        if (Config.Setting_ModEnabled) state += " · " + SettingsUi.Text("已启用");
        var available = ImGui.GetContentRegionAvail().X;
        var statusWidth = ImGui.CalcTextSize(state).X + em;
        var height = ImGui.GetFrameHeight();
        var grip = Math.Max(em, available - statusWidth - 2.05f * em - 2 * height - 4 * ImGui.GetStyle().ItemSpacing.X);
        SettingsTheme.DrawHeaderGrip(grip, IsPinned);
        if (ImGui.BeginPopupContextItem("##headerOptions")) { HeaderMenu(); ImGui.EndPopup(); }
        ImGui.SameLine();
        var p = ImGui.GetCursorScreenPos();
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(p, p + new Vector2(statusWidth, height), SettingsTheme.Field, height / 2);
        draw.AddText(p + new Vector2(em / 2, (height - em) / 2), SettingsTheme.Muted, state);
        ImGui.Dummy(new Vector2(statusWidth, height));
        ImGui.SameLine();
        if (SettingsUi.Pill("###" + "启用插件", Config.Setting_ModEnabled, "启用插件")) { Config.Setting_ModEnabled = !Config.Setting_ModEnabled; Config.Save(); }
        ImGui.SameLine();
        if (SettingsUi.IconButton("more", SettingsUi.Menu, SettingsUi.Both("窗口选项"))) ImGui.OpenPopup("##more");
        if (ImGui.BeginPopup("##more")) { HeaderMenu(); ImGui.EndPopup(); }
        ImGui.SameLine();
        if (SettingsUi.IconButton("closeSettings", SettingsUi.Close, SettingsUi.Both("关闭设置"))) IsOpen = false;
        if (plugin.RuntimeStatus.Length > 0) Status(plugin.RuntimeStatus);
        ImGui.Separator();
        bool compact = available < 34 * em;
        var navWidth = em * (compact ? 2.65f : 9.35f);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, SettingsTheme.SidebarGlass);
        if (ImGui.BeginChild("settings-nav", new Vector2(navWidth, 0), false))
            DrawNavigation(compact);
        ImGui.EndChild();
        ImGui.PopStyleColor();
        ImGui.SameLine();
        var bodyWidth = Math.Min(40 * em, ImGui.GetContentRegionAvail().X);
        var title = CalibrationActive ? "视点校准" : PageTitle(page);
        if (ImGui.BeginChild(title, new Vector2(bodyWidth, 0), false))
        {
            var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
            ImGui.SetWindowFontScale(1.15f);
            ImGui.TextUnformatted(SettingsUi.Text(title));
            ImGui.SetWindowFontScale(1);
            if (CalibrationActive)
            {
                SettingsUi.SameLineAt(right - Math.Min(9 * em, bodyWidth * .4f));
                LanguagePicker(plugin);
            }
            ImGui.Spacing();
            if (CalibrationActive) DrawCalibrationPage();
            else switch (page)
            {
                case Page.General: General(); break;
                case Page.View: FirstPersonView(); break;
                case Page.Controls: Controls(); break;
                case Page.Appearance: Appearance(); break;
                case Page.Walking: ShoulderPage(false); break;
                case Page.Mounted: ShoulderPage(true); break;
                case Page.Presets: PresetsPage(); break;
            }
        }
        ImGui.EndChild();
    }

    private void HeaderMenu()
    {
        if (ImGui.MenuItem(SettingsUi.Id("锁定窗口位置"), "", IsPinned)) IsPinned = !IsPinned;
        if (ImGui.MenuItem(SettingsUi.Id("视点校准引导"), "", false, !CalibrationActive && plugin.CanStartCalibration)) plugin.StartCalibration();
        if (ImGui.MenuItem(SettingsUi.Id("打开文档")))
            Dalamud.Utility.Util.OpenLink("https://github.com/pascalial98-hue/POVPlus#readme");
    }

    private void DrawNavigation(bool compact)
    {
        var em = SettingsUi.Em;
        foreach (var item in Pages)
        {
            if (item == Page.View || item == Page.Walking || item == Page.Presets)
            {
                ImGui.Spacing();
                if (compact || item == Page.Presets) ImGui.Separator();
                else
                {
                    ImGui.SetWindowFontScale(.9f);
                    SettingsUi.Note(SettingsUi.Text(item == Page.View ? "第一人称" : "越肩视角").ToUpperInvariant());
                    ImGui.SetWindowFontScale(1);
                }
            }
            string key = PageTitle(item);
            var icon = item switch
            {
                Page.General => "\uf1de",
                Page.View => "\uf06e",
                Page.Controls => "\uf11b",
                Page.Appearance => "\uf042",
                Page.Walking => "\uf554",
                Page.Mounted => "\uf6f0",
                _ => "\uf02e"
            };
            var p = ImGui.GetCursorScreenPos();
            var size = new Vector2(ImGui.GetContentRegionAvail().X, 1.9f * em);
            var selected = item == (CalibrationActive ? Page.General : page);
            if (ImGui.Selectable("###" + key, selected, ImGuiSelectableFlags.None, size) && (CalibrationActive || item != page))
            {
                EndCalibration(false, keepSettingsOpen: true);
                FinishFramingEdit(); cameraSelected = false; recordingKey = false; page = item;
            }
            var dl = ImGui.GetWindowDrawList();
            if (selected) dl.AddRectFilled(p, p + new Vector2(.18f * em, size.Y), SettingsTheme.Gold);
            var offset = new Vector2(compact ? (size.X - em) / 2 : .60f * em, (size.Y - em) / 2);
            SettingsUi.Icon(icon, p + offset, selected ? SettingsTheme.Gold : SettingsTheme.Muted);
            if (!compact) dl.AddText(p + new Vector2(2 * em, offset.Y), SettingsTheme.Paper, SettingsUi.Text(key));
            SettingsUi.Tip(SettingsUi.Both(key));
        }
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
            Toggle("上坐骑时自动切换到越肩", ref Config.ShoulderOnMount,
                "从第一或第三人称上坐骑时切到越肩，下坐骑后恢复原视角。骑乘中手动切换过视角则保留你的选择。无需将越肩加入切换循环。");
            Slider("视角切换过渡时间（秒）", ref Config.PerspectiveTransitionSeconds, 0, ShoulderPerspectiveBlend.MaxDuration, ShoulderPerspectiveBlend.DefaultDuration, "%.2f s");
        }, () =>
        {
            Config.ShoulderCycleEnabled = Factory.ShoulderCycleEnabled;
            Config.ShoulderOnMount = Factory.ShoulderOnMount;
            Config.PerspectiveTransitionSeconds = Factory.PerspectiveTransitionSeconds;
        },
        "开启越肩后，按游戏的视角切换键可依次切换第三人称、越肩和第一人称。");
        Card("高级", () =>
        {
            Toggle("第三人称也启用视点绑定", ref Config.Setting_FirstPersonOnly);
            Toggle("集体动作（GPose）中启用视点绑定", ref Config.Setting_GposeEnabled);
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
    private void Toggle(string key, ref bool value, string help = null)
    {
        var current = value; bool clicked = false;
        ImGui.PushID(key);
        bool labelClicked = SettingsUi.Row(key, () => clicked = SettingsUi.Pill("##enabled", current, key), SettingsUi.Em * 2.05f, help, hoverDemo);
        clicked |= labelClicked;
        ImGui.PopID();
        if (clicked) { value = !value; Config.Save(); }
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
