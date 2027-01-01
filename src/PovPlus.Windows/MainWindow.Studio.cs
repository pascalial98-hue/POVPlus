using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;

namespace PovPlus.Windows;

public partial class MainWindow
{
    private string studioScene = "film";
    private string pendingScene, pendingCard;
    private bool quickMode, quickFolded, quickFavorites, outsideCamera, compactPreview;
    private bool paused, compareDefaults, hideGuides;
    private float previewTime;
    private Vector2? resumeLiveSize;
    private string lastFirst = "eye", lastWalk = "walk", lastRide = "film", lastFlight = "film";
    private static readonly string[] FirstScenes = ["eye", "pose", "turn", "appearance"];
    private static readonly string[] WalkScenes = ["walk", "motion", "combat"];
    private static readonly string[] RideScenes = ["mounted", "rideMotion", "flight"];
    private static readonly string[] AirScenes = ["film", "bank", "glide"];
    private static bool IsFlight(string s) => s is "film" or "bank" or "glide";
    private static bool IsFirst(string s) => s is "eye" or "pose" or "turn" or "appearance";
    private static string ViewName(string scene) => scene switch
    {
        "eye" or "turn" or "pose" or "appearance" => "第一人称",
        "walk" or "motion" or "combat" => "步行越肩",
        "third" => "第三人称",
        "immersive" => "沉浸式镜头",
        "general" => "通用",
        "presets" => "预设",
        _ => "骑乘越肩"
    };
    private static string SceneName(string scene) => scene switch
    {
        "eye" => "视点", "pose" => "跟随", "turn" => "操作与探头", "appearance" => "外观与特效",
        "mounted" or "walk" => "构图", "rideMotion" or "motion" => "运动",
        "combat" => "战斗", "film" => "电影镜头", "bank" => "晃动与侧倾", "glide" => "滑翔效果",
        "third" => "第三人称电影镜头", "flight" => "飞行",
        _ => ViewName(scene)
    };
    private static Page OwnerPage(string scene) => scene switch
    {
        "immersive" => Page.Immersive,
        "general" => Page.General, "presets" => Page.Presets, "third" => Page.Third,
        "eye" or "pose" => Page.View, "turn" => Page.Controls, "appearance" => Page.Appearance,
        "walk" or "motion" or "combat" => Page.Walking,
        _ => Page.Mounted
    };

    public override void PreDraw()
    {
        var quick = quickMode && !CalibrationActive;
        var folded = quick && quickFolded;
        // Separate persistent ImGui windows so docking never overwrites the full editor's bounds.
        WindowName = quick ? "POV+###PovPlusLive" : L.T("POV+ Enhanced 设置###PovPlus");
        Size = quick ? new Vector2(355, 565) : new Vector2(790, 690);
        SizeCondition = ImGuiCond.FirstUseEver;
        if (quick && !folded && resumeLiveSize is { } restoredSize)
        {
            Size = restoredSize;
            SizeCondition = ImGuiCond.Always;
            resumeLiveSize = null;
        }
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = quick ? new Vector2(305, folded ? 44 : 300) : new Vector2(520, 340),
            MaximumSize = folded ? new Vector2(float.MaxValue, 48) : new Vector2(float.MaxValue)
        };
        if (quick)
        {
            var vp = ImGui.GetMainViewport();
            Position = vp.WorkPos + new Vector2(Math.Max(0, vp.WorkSize.X - 380 * ImGuiHelpers.GlobalScale),
                Math.Min(75, Math.Max(0, vp.WorkSize.Y - 590 * ImGuiHelpers.GlobalScale)));
            PositionCondition = ImGuiCond.FirstUseEver;
        }
        else Position = null;
    }

    private void RequestScene(string scene, string card = null)
    {
        pendingScene = scene; pendingCard = card;
    }
    private void ChangeScene(string scene)
    {
        if (scene == "flight") scene = lastFlight;
        if (CalibrationActive) EndCalibration(false, keepSettingsOpen: true);
        FinishFramingEdit(); FinishGuideEdit();
        cameraSelected = recordingKey = quickFavorites = compactPreview = false;
        jumpTo = null;
        if (scene != studioScene)
        {
            baselineScene = null;
            previewTime = 0;
            compareDefaults = false;
            outsideCamera = scene is "mounted" or "walk";
        }
        studioScene = scene;
        page = OwnerPage(scene);
        if (IsFirst(scene)) lastFirst = scene;
        if (page == Page.Walking) lastWalk = scene;
        if (page == Page.Mounted) lastRide = scene;
        if (IsFlight(scene)) lastFlight = scene;
    }

    private static bool Tool(string id, string glyph, string tooltip, bool selected = false)
    {
        var pos = ImGui.GetCursorScreenPos();
        var side = ImGui.GetFrameHeight();
        ImGui.PushStyleColor(ImGuiCol.Button, selected ? 0x343cc5f4u : 0x0affffffu);
        var hit = ImGui.Button("###" + id, new Vector2(side));
        ImGui.PopStyleColor();
        SettingsUi.Icon(glyph, pos + new Vector2((side - SettingsUi.Em) / 2), selected ? SettingsTheme.Gold : SettingsTheme.Muted);
        SettingsUi.Tip(SettingsUi.Both(tooltip));
        return hit;
    }

    // Caption is localized, but the button identity always uses the scene or action ID.
    private static bool Choice(string id, string label, bool active, float width, string glyph = null, bool underline = false)
    {
        var em = SettingsUi.Em;
        var p = ImGui.GetCursorScreenPos();
        var size = new Vector2(Math.Max(em, width), ImGui.GetFrameHeight() + SettingsUi.Xs);
        ImGui.PushStyleColor(ImGuiCol.Button, active ? (underline ? 0x144bceffu : SettingsTheme.Selected) : 0x0affffffu);
        bool hit = ImGui.Button("###" + id, size);
        ImGui.PopStyleColor();
        var text = SettingsUi.Text(label);
        float tw = ImGui.CalcTextSize(text).X;
        bool icon = glyph != null && (tw + em * 2 < width || tw > width - 4);
        bool onlyIcon = icon && tw > width - 4;
        var dl = ImGui.GetWindowDrawList();
        var color = active ? SettingsTheme.Gold : SettingsTheme.Paper;
        dl.PushClipRect(p, p + size, true);
        var x = (width - (onlyIcon ? em : tw + (icon ? em * 1.4f : 0))) / 2;
        var t = p + new Vector2(Math.Max(1, x), (size.Y - em) * .5f);
        if (icon) { SettingsUi.Icon(glyph, t, color); t.X += em * 1.4f; }
        if (!onlyIcon) dl.AddText(t, ImGui.GetColorU32(color), text);
        if (active && underline) dl.AddRectFilled(p + new Vector2(0, size.Y - 2), p + size, color);
        dl.PopClipRect();
        if (onlyIcon || tw > width - 4 || SettingsUi.Bilingual) SettingsUi.Tip(SettingsUi.Both(label));
        return hit;
    }

    // The selected editor page can differ from the camera currently in use.
    private string LiveViewKey => plugin.Shoulder switch
    {
        { LivePerspective: PovPerspective.FirstPerson } => "第一人称",
        { LivePerspective: PovPerspective.ThirdPerson } => "第三人称",
        { LivePerspective: PovPerspective.Shoulder } live => live.LiveMounted ? "骑乘越肩" : "步行越肩",
        _ => null
    };

    private void DrawSettings()
    {
        if (pendingScene != null)
        {
            ChangeScene(pendingScene);
            jumpTo = pendingCard;
            if (quickMode) { quickMode = quickFavorites = quickFolded = false; }
            if (jumpTo == "高级") advancedOpen = true;
            pendingScene = pendingCard = null;
        }
        if (!CalibrationActive) page = OwnerPage(studioScene);
        if (quickMode && !CalibrationActive) { LivePanel(); return; }

        var em = SettingsUi.Em;
        var width = ImGui.GetContentRegionAvail().X;
        var h = ImGui.GetFrameHeight();
        var gap = SettingsUi.Xs;
        var controls = 4 * h + 2.05f * em + 5 * gap;
        SettingsTheme.DrawHeaderGrip(Math.Max(2 * em, width - controls), IsPinned, LiveViewKey);
        if (ImGui.BeginPopupContextItem("##headerOptions")) { HeaderMenu(); ImGui.EndPopup(); }
        ImGui.SameLine(0, gap);
        if (Tool("search", "\uf002", "查找设置")) OpenStudioSearch();
        ImGui.SameLine(0, gap);
        if (Tool("presets", "\uf02e", "预设", page == Page.Presets && !CalibrationActive)) ChangeScene("presets");
        ImGui.SameLine(0, gap);
        if (SettingsUi.Pill("###" + "启用插件", Config.Setting_ModEnabled, "启用插件"))
        { Config.Setting_ModEnabled = !Config.Setting_ModEnabled; Config.Save(); }
        ImGui.SameLine(0, gap);
        if (Tool("more", SettingsUi.Menu, "窗口选项")) ImGui.OpenPopup("##more");
        if (ImGui.BeginPopup("##more")) { HeaderMenu(); ImGui.EndPopup(); }
        ImGui.SameLine(0, gap);
        if (Tool("closeSettings", SettingsUi.Close, "关闭设置")) IsOpen = false;
        DrawStudioSearch();

        var w = (width - gap * 5) / 6;
        bool compactNav = w < 6.5f * em;
        bool navIcons = !compactNav && ImGui.CalcTextSize(SettingsUi.Text("沉浸式镜头")).X + 2 * em < w;
        bool Nav(string id, string full, string compact, bool active, string glyph)
        {
            var key = (compactNav && full == "沉浸式镜头") || ImGui.CalcTextSize(SettingsUi.Text(full)).X > w - 6
                ? compact : full;
            var icon = navIcons || ImGui.CalcTextSize(SettingsUi.Text(key)).X > w - 4 ? glyph : null;
            var hit = Choice(id, key, active && !CalibrationActive, w, icon, true);
            if (key != full) SettingsUi.Tip(SettingsUi.Both(full));
            return hit;
        }
        if (Nav("navEye", "第一人称", "第一", IsFirst(studioScene), "\uf06e")) ChangeScene(lastFirst);
        ImGui.SameLine(0, gap);
        if (Nav("navNormal", "第三人称", "第三", studioScene == "third", "\uf030")) ChangeScene("third");
        ImGui.SameLine(0, gap);
        if (Nav("navWalk", "步行越肩", "步行", page == Page.Walking, "\uf554")) ChangeScene(lastWalk);
        ImGui.SameLine(0, gap);
        if (Nav("navRide", "骑乘越肩", "骑乘", page == Page.Mounted, "\uf6f0")) ChangeScene(lastRide);
        ImGui.SameLine(0, gap);
        if (Nav("navImmersive", "沉浸式镜头", "沉浸", page == Page.Immersive, "\uf21e")) ChangeScene("immersive");
        ImGui.SameLine(0, gap);
        if (Choice("navOptions", "通用", page == Page.General || CalibrationActive, w, navIcons ? "\uf1de" : null, true)) ChangeScene("general");
        ImGui.Spacing();
        if (!string.IsNullOrEmpty(plugin.RuntimeStatus)) Status(plugin.RuntimeStatus);
        if (CalibrationActive || page is Page.General or Page.Presets or Page.Immersive)
        {
            var title = CalibrationActive ? "视点校准" : ViewName(studioScene);
            if (ImGui.BeginChild(title, new Vector2(0, 0), false))
            {
                if (CalibrationActive)
                {
                    var end = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
                    SettingsUi.Label(title); SettingsUi.SameLineAt(end - Math.Min(10 * em, width * .42f));
                    LanguagePicker(plugin);
                    DrawCalibrationPage();
                }
                else if (page == Page.Presets) PresetsPage();
                else if (page == Page.Immersive) ImmersivePage();
                else General();
            }
            ImGui.EndChild();
            return;
        }
        StudioLayout(width);
    }

    private void StudioLayout(float width)
    {
        var em = SettingsUi.Em;
        var gap = SettingsUi.Sm;
        bool narrow = width < 37 * em || ImGui.GetContentRegionAvail().Y < 23 * em;
        bool riding = page == Page.Mounted;
        if (riding || page == Page.Walking)
        {
            if (plugin.ShoulderUnavailable) Status(SettingsUi.Text("当前客户端无法启用越肩视角，请查看 Dalamud 日志。"));
            else if (plugin.Shoulder?.FreeLookUnavailable == true)
                Status(SettingsUi.Text("越肩自由镜头的移动方向保护不可用，请查看 Dalamud 日志。"));
        }
        var liveWidth = Math.Max(6 * em, ImGui.CalcTextSize(SettingsUi.Text("实景调节")).X + 1.4f * em);
        var autoWidth = Math.Max(5 * em, ImGui.CalcTextSize(SettingsUi.Text("自动切换")).X + em);
        var start = ImGui.GetCursorScreenPos();
        float left = width - liveWidth - 2 * gap - autoWidth;
        if (narrow) left -= ImGui.GetFrameHeight() + gap;
        if (riding)
        {
            if (ImGui.BeginChild("##mountContext", new Vector2(Math.Max(5 * em, left), ImGui.GetFrameHeight() + SettingsUi.Xs),
                false, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
                MountProfileBar();
            ImGui.EndChild();
        }
        else
        {
            ImGui.AlignTextToFramePadding(); ImGui.TextUnformatted(SettingsUi.Text(ViewName(studioScene)));
        }
        SettingsUi.SameLineAt(start.X + Math.Max(5 * em, left) + gap);
        if (narrow)
        {
            if (Tool("showPreview", compactPreview ? "\uf1de" : "\uf06e", compactPreview ? "编辑参数" : "模拟预览"))
                compactPreview = !compactPreview;
            ImGui.SameLine(0, gap);
        }
        if (Choice("autoSwitch", "自动切换", false, autoWidth)) RequestScene("general", "视角切换");
        ImGui.SameLine(0, gap);
        if (Choice("toLive", "实景调节", true, liveWidth, "\uf065"))
        {
            quickMode = true; quickFolded = quickFavorites = false;
            FinishGuideEdit(); FinishFramingEdit();
        }
        ImGui.Spacing();
        var scenes = riding ? RideScenes : page == Page.Walking ? WalkScenes : IsFirst(studioScene) ? FirstScenes : null;
        if (scenes != null) DrawSceneBar(scenes);
        if (narrow && IsFlight(studioScene)) DrawSceneBar(AirScenes);
        float height = Math.Max(em * 5, ImGui.GetContentRegionAvail().Y);
        float panel = narrow ? width : Math.Clamp(width * .405f, 19.5f * em, 26 * em);
        if (!narrow || compactPreview)
        {
            var previewWidth = narrow ? width : width - panel - gap;
            if (ImGui.BeginChild("##monitor", new Vector2(previewWidth, height), false,
                ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
            {
                bool strip = !narrow && IsFlight(studioScene);
                DrawMonitor(strip);
                if (strip) FlightStrip();
            }
            ImGui.EndChild();
            if (narrow) return;
            ImGui.SameLine(0, gap);
        }
        StudioEditor(panel, height);
        if (!narrow && outsideCamera) DrawStudioRigDemo();
    }

    private void DrawSceneBar(string[] scenes)
    {
        var gap = SettingsUi.Xs;
        var width = (ImGui.GetContentRegionAvail().X - (scenes.Length - 1) * gap) / scenes.Length;
        for (int i = 0; i < scenes.Length; ++i)
        {
            var s = scenes[i];
            if (i > 0) ImGui.SameLine(0, gap);
            if (Choice("section" + s, SceneName(s), studioScene == s || (s == "flight" && IsFlight(studioScene)), width))
                ChangeScene(s);
        }
        ImGui.Spacing();
    }

    private void StudioEditor(float width, float height)
    {
        bool ride = page == Page.Mounted;
        if (ImGui.BeginChild("edit-" + studioScene, new Vector2(width, height), false))
        {
            if (ride) ImGui.PushID(Config.Mounts.Id);
            ImGui.BeginDisabled(ride && Config.Mounts.Pending);
            switch (studioScene)
            {
                case "eye": FirstPersonView(); break;
                case "turn": Controls(); break;
                case "pose": FollowSettings(); break;
                case "appearance": Appearance(); break;
                case "third": ThirdSettings(); break;
                case "mounted": case "walk":
                    DrawShoulderFraming(ride ? Config.Mounts.Current.MountedShoulder : Config.WalkingShoulder,
                        ride ? RidingDefaults : WalkingDefaults, ride);
                    break;
                case "motion": case "rideMotion":
                    DrawShoulderMotion(ride ? Config.Mounts.Current.MountedShoulder : Config.WalkingShoulder,
                        ride ? RidingDefaults : WalkingDefaults, ride);
                    break;
                case "combat": DrawShoulderCombat(); break;
                default: DrawShoulderFlight(Config.Mounts.Current); break;
            }
            ImGui.EndDisabled();
            if (ride) ImGui.PopID();
        }
        ImGui.EndChild();
    }

    private void LivePanel()
    {
        float em = SettingsUi.Em, gap = SettingsUi.Xs, h = ImGui.GetFrameHeight();
        var width = ImGui.GetContentRegionAvail().X;
        SettingsTheme.DrawHeaderGrip(Math.Max(em, width - 4 * (h + gap)), IsPinned, LiveViewKey);
        ImGui.SameLine(0, gap);
        if (Tool("quickStars", "\uf005", "常用", quickFavorites)) { quickFavorites = !quickFavorites; quickFolded = false; }
        ImGui.SameLine(0, gap);
        if (Tool("quickCollapse", quickFolded ? "\uf067" : "\uf068", quickFolded ? "展开" : "收起"))
        {
            if (!quickFolded) resumeLiveSize = ImGui.GetWindowSize() / Math.Max(.01f, ImGuiHelpers.GlobalScale);
            quickFolded = !quickFolded;
        }
        ImGui.SameLine(0, gap);
        if (Tool("quickBack", "\uf065", "返回工作台")) quickFolded = quickMode = quickFavorites = false;
        ImGui.SameLine(0, gap);
        if (Tool("quickClose", SettingsUi.Close, "关闭设置")) IsOpen = false;
        if (quickFolded) return;
        if (quickFavorites || page == Page.Mounted) MountProfileBar();
        if (Choice("liveSettings", "当前分组", !quickFavorites, (width-gap)/2)) quickFavorites = false;
        ImGui.SameLine(0, gap);
        if (Choice("liveFavorites", "常用", quickFavorites, (width-gap)/2, "\uf005")) quickFavorites = true;
        if (quickFavorites)
        {
            if (ImGui.BeginChild("##quickPins", new Vector2(0,0), false)) DrawFavorites();
            ImGui.EndChild();
        }
        else
        {
            if (page == Page.Mounted)
            {
                DrawSceneBar(RideScenes);
                if (IsFlight(studioScene)) DrawSceneBar(AirScenes);
            }
            else if (page == Page.Walking) DrawSceneBar(WalkScenes);
            else if (IsFirst(studioScene)) DrawSceneBar(FirstScenes);
            StudioEditor(width, Math.Max(4 * em, ImGui.GetContentRegionAvail().Y));
        }
    }
}
