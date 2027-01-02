using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace PovPlus.Windows;

public partial class MainWindow
{
    // Resolve the destination again on every edit. A mount swap replaces the current profile.
    private delegate ref float KnobTarget(Configuration c);
    private sealed record Knob(string Scene, string Card, string Key, KnobTarget Target,
        float Low, float High, float Reset, string Format, float Scale, string StaticHelp = null, string SearchAliases = null)
    {
        internal readonly string Id = Scene + "/" + Key;
        internal bool Mounted => Scene is "mounted" or "rideMotion" or "film" or "bank" or "glide";
    }

    private static class Bindings
    {
        internal static readonly Knob[] All =
        [
            new("mounted", "肩位与距离", "肩位", c => ref c.Mounts.Current.MountedShoulder.Side, -ShoulderRig.RidingSideLimit, ShoulderRig.RidingSideLimit, RidingDefaults.Side, "%.2f m", 1),
            new("mounted", "肩位与距离", "高度", c => ref c.Mounts.Current.MountedShoulder.Height, ShoulderRig.RidingMinHeight, ShoulderRig.RidingMaxHeight, RidingDefaults.Height, "%.2f m", 1),
            new("mounted", "肩位与距离", "基础距离", c => ref c.Mounts.Current.MountedShoulder.Distance, ShoulderZoom.SliderMin, ShoulderZoom.MountedMax, RidingDefaults.Distance, "%.2f m", 1),
            new("walk", "肩位与距离", "肩位", c => ref c.WalkingShoulder.Side, -1, 1, WalkingDefaults.Side, "%.2f m", 1),
            new("walk", "肩位与距离", "高度", c => ref c.WalkingShoulder.Height, -.6f, .8f, WalkingDefaults.Height, "%.2f m", 1),
            new("walk", "肩位与距离", "基础距离", c => ref c.WalkingShoulder.Distance, ShoulderZoom.SliderMin, ShoulderZoom.SliderMax, WalkingDefaults.Distance, "%.2f m", 1),
            new("immersive", "步态与强度", "第三人称强度", c => ref c.ImmersiveThirdPersonStrength, ImmersiveMotionDefaults.MinStrengthPercent, ImmersiveMotionDefaults.MaxStrengthPercent, ImmersiveMotionDefaults.DefaultStrengthPercent, "%.0f%%", 1),
            new("immersive", "步态与强度", "越肩强度", c => ref c.ImmersiveShoulderStrength, ImmersiveMotionDefaults.MinStrengthPercent, ImmersiveMotionDefaults.MaxStrengthPercent, ImmersiveMotionDefaults.DefaultStrengthPercent, "%.0f%%", 1),
            new("immersive", "步态与强度", "响应柔和度", c => ref c.ImmersiveSoftnessMs, ImmersiveMotionDefaults.MinSoftnessMs, ImmersiveMotionDefaults.MaxSoftnessMs, ImmersiveMotionDefaults.DefaultSoftnessMs, "%.0f ms", 1),
            new("general", "视角切换", "视角切换过渡时间（秒）", c => ref c.PerspectiveTransitionSeconds, 0, ShoulderPerspectiveBlend.MaxDuration, ShoulderPerspectiveBlend.DefaultDuration, "%.2f s", 1),
            new("third", "第三人称电影镜头", "横移幅度", c => ref c.ThirdPersonLeadPercent, 0, ThirdPersonFraming.MaxPercent, ThirdPersonFraming.DefaultPercent, "%.1f%%", 1),
            new("third", "第三人称电影镜头", "回中时间", c => ref c.ThirdPersonReturnSeconds, ThirdPersonFraming.MinReturn, ThirdPersonFraming.MaxReturn, ThirdPersonFraming.DefaultReturn, "%.2f s", 1),
            new("eye", "画面", "视野（FOV）", c => ref c.Setting_FOV, 0, 5, .75f, "%.1f°", Degrees),
            new("eye", "画面", "加速时的最大额外视场角", c => ref c.FirstPersonSpeedFovDegrees, 0, FirstPersonSpeedFov.MaxDegrees, 0, "%.0f°", 1),
            new("eye", "画面", "近裁剪距离（NearPlane）", c => ref c.CameraNearPlane, .001f, 1, NearPlanePatch.Default, "%.3f m", 1),
            new("eye", "视点偏移", "左右偏移", c => ref c.SETTINGS_CameraOffsetX, -1, 1, 0, "%.3f m", 1),
            new("eye", "视点偏移", "上下偏移", c => ref c.SETTINGS_CameraOffsetY, -1, 1, 0, "%.3f m", 1),
            new("eye", "视点偏移", "前后偏移", c => ref c.SETTINGS_CameraOffsetZ, -1, 1, 0, "%.3f m", 1),
            new("eye", "视点偏移", "额外倾斜", c => ref c.CameraTiltOffset, -3, 3, 0, "%.1f°", Degrees),
            new("turn", "转头范围", "左右各", c => ref c.FirstPersonYawDegrees, 5, 85, 80, "%.0f°", 1),
            new("turn", "转头范围", "向上", c => ref c.FirstPersonLookUpDegrees, 5, 90, 60, "%.0f°", 1),
            new("turn", "转头范围", "向下", c => ref c.FirstPersonLookDownDegrees, 5, 85, 75, "%.0f°", 1),
            new("turn", "转头范围", "提前减速的角度", c => ref c.FirstPersonSoftZoneDegrees, 5, 25, 12, "%.0f°", 1),
            new("turn", "限位探头", "前伸幅度", c => ref c.FirstPersonLeanForward, 0, LookDownLean.Maximum, LookDownLean.DefaultForward, "%.3f m", 1),
            new("turn", "限位探头", "侧伸幅度（左右共用）", c => ref c.FirstPersonLeanSide, 0, LookDownLean.Maximum, LookDownLean.DefaultSide, "%.3f m", 1),
            new("turn", "限位探头", "伸展灵敏度", c => ref c.FirstPersonLeanSensitivity, .1f, 1, BoundaryLookAxis.DefaultSensitivity, "%.0f%%", 100),
            new("turn", "限位探头", "前伸时额外低头", c => ref c.FirstPersonLeanExtraDownDegrees, 0, 20, 10, "%.0f°", 1),
            new("turn", "限位探头", "侧伸时额外转头（左右各）", c => ref c.FirstPersonLeanExtraSideDegrees, 0, 20, 10, "%.0f°", 1),
            new("appearance", "头部显隐", "退出恢复距离", c => ref c.FirstPersonHeadShowDistance, .2f, 1, .35f, "%.2f m", 1),
            new("appearance", "保留发梢与耳部细节", "镜头周围的隐藏范围", c => ref c.FirstPersonDetailHideRadius, .15f, .6f, .25f, "%.2f m", 1),
            new("appearance", "近处自身特效", "减弱范围", c => ref c.FirstPersonVfxRadius, .2f, 3, 1.2f, "%.2f m", 1),
            new("appearance", "近处自身特效", "贴近时保留强度", c => ref c.FirstPersonVfxOpacity, .05f, 1, .25f, "%.0f%%", 100),
            new("rideMotion", "跟随与回正", "移动跟随滞后（秒）", c => ref c.Mounts.Current.MountedShoulder.Lag, 0, ShoulderRig.MaxRidingLagTime, RidingDefaults.Lag, "%.2f s", 1),
            new("motion", "移动跟随", "移动跟随滞后（秒）", c => ref c.WalkingShoulder.Lag, 0, .4f, WalkingDefaults.Lag, "%.2f s", 1),
            new("rideMotion", "跟随与回正", "减速与停步回正时间（秒）", c => ref c.Mounts.Current.MountedShoulder.RecoverySeconds, ShoulderRig.MinRecovery, ShoulderRig.MaxRecovery, RidingDefaults.RecoverySeconds, "%.2f s", 1),
            new("rideMotion", "跟随与回正", "转弯惯性强度", c => ref c.Mounts.Current.MountedShoulder.TurnInertiaPercent, 0, 100, RidingDefaults.TurnInertiaPercent, "%.0f%%", 1),
            new("rideMotion", "跟随与回正", "最大滞后距离", c => ref c.Mounts.Current.MountedShoulder.MaxLag, 0, ShoulderRig.MaxRidingLagDistance, RidingDefaults.MaxLag, "%.2f m", 1),
            new("motion", "移动跟随", "最大滞后距离", c => ref c.WalkingShoulder.MaxLag, 0, .8f, WalkingDefaults.MaxLag, "%.2f m", 1),
            new("rideMotion", "跟随与回正", "上下滞后权重", c => ref c.Mounts.Current.MountedShoulder.VerticalLagPercent, 0, 100, RidingDefaults.VerticalLagPercent, "%.0f%%", 1),
            new("rideMotion", "跟随与回正", "骑乘垂直稳定", c => ref c.Mounts.Current.MountedShoulder.RiderStabilityPercent, 0, 100, RidingDefaults.RiderStabilityPercent, "%.0f%%", 1,
                StaticHelp: "调高此项可减弱骑手坐姿起伏带来的镜头颠簸。设为 0% 关闭。坐骑实际升降、手动设置的镜头高度和飞行特效不受影响。",
                SearchAliases: "坐骑颠簸 骑手起伏 上下晃动 防抖 稳定性"),
            new("rideMotion", "跟随与回正", "骑乘左右稳定", c => ref c.Mounts.Current.MountedShoulder.RiderLateralStabilityPercent, 0, 100, RidingDefaults.RiderLateralStabilityPercent, "%.0f%%", 1,
                StaticHelp: "以坐骑朝向为准，调高此项可减弱骑手左右摇摆带来的镜头晃动。设为 0% 关闭。主动转向、转弯惯性和手动设置的肩位不受影响。",
                SearchAliases: "坐骑摇晃 骑手左右摇摆 左右晃动 横向稳定 水平稳定 防抖 稳定性"),
            new("motion", "移动跟随", "上下滞后权重", c => ref c.WalkingShoulder.VerticalLagPercent, 0, 100, WalkingDefaults.VerticalLagPercent, "%.0f%%", 1),
            new("rideMotion", "速度与距离", "速度产生的最大额外距离", c => ref c.Mounts.Current.MountedShoulder.SpeedZoomDistance, 0, ShoulderSpeedZoom.MaxDistance, RidingDefaults.SpeedZoomDistance, "%.2f m", 1),
            new("motion", "速度与距离", "速度产生的最大额外距离", c => ref c.WalkingShoulder.SpeedZoomDistance, 0, ShoulderSpeedZoom.MaxDistance, WalkingDefaults.SpeedZoomDistance, "%.2f m", 1),
            new("combat", "战斗镜头", "额外肩位（左 / 右）", c => ref c.CombatShoulder.Side, -ShoulderCombatSettings.MaxSide, ShoulderCombatSettings.MaxSide, Factory.CombatShoulder.Side, "%.2f m", 1),
            new("combat", "战斗镜头", "额外高度（降低 / 抬高）", c => ref c.CombatShoulder.Height, -ShoulderCombatSettings.MaxHeight, ShoulderCombatSettings.MaxHeight, Factory.CombatShoulder.Height, "%.2f m", 1),
            new("combat", "战斗镜头", "额外距离（拉近 / 拉远）", c => ref c.CombatShoulder.Distance, -ShoulderCombatSettings.MaxDistance, ShoulderCombatSettings.MaxDistance, Factory.CombatShoulder.Distance, "%.2f m", 1),
            new("film", "飞行电影镜头", "平飞时人物位置", c => ref c.Mounts.Current.ShoulderFlightLevelPercent, ShoulderFlightFraming.MinLevel, ShoulderFlightFraming.MaxLevel, ShoulderFlightFraming.DefaultLevel, "%.0f%%", 1),
            new("film", "飞行电影镜头", "水平留白", c => ref c.Mounts.Current.ShoulderFlightHorizontalPercent, 0, ShoulderFlightFraming.MaxPercent, ShoulderFlightFraming.DefaultHorizontal, "%.0f%%", 1),
            new("film", "飞行电影镜头", "垂直留白", c => ref c.Mounts.Current.ShoulderFlightVerticalPercent, 0, ShoulderFlightFraming.MaxPercent, ShoulderFlightFraming.DefaultVertical, "%.0f%%", 1),
            new("film", "飞行电影镜头", "构图过渡时间", c => ref c.Mounts.Current.ShoulderFlightFramingSeconds, ShoulderFlightFraming.MinSeconds, ShoulderFlightFraming.MaxSeconds, ShoulderFlightFraming.DefaultSeconds, "%.2f s", 1),
            new("film", "飞行电影镜头", "镜头前瞻强度", c => ref c.Mounts.Current.ShoulderFlightAimPercent, 0, 100, ShoulderFlightFraming.DefaultAim, "%.0f%%", 1),
            new("film", "飞行电影镜头", "机动额外拉远", c => ref c.Mounts.Current.ShoulderFlightPullback, 0, ShoulderFlightFraming.MaxPullback, ShoulderFlightFraming.DefaultPullback, "%.2f m", 1),
            new("bank", "启用飞行晃动与侧倾", "飞行晃动强度", c => ref c.Mounts.Current.ShoulderFlightSwayPercent, 0, 100, ShoulderFlightMotion.DefaultSway, "%.0f%%", 1),
            new("bank", "启用飞行晃动与侧倾", "转弯最大侧倾角", c => ref c.Mounts.Current.ShoulderFlightBankDegrees, 0, ShoulderFlightMotion.MaxBankDegrees, ShoulderFlightMotion.DefaultBankDegrees, "%.1f°", 1),
            new("bank", "启用飞行晃动与侧倾", "天气额外晃动强度", c => ref c.Mounts.Current.ShoulderFlightWeatherPercent, 0, 100, 0, "%.0f%%", 1),
            new("glide", "滑翔速度感", "边缘径向模糊", c => ref c.Mounts.Current.ShoulderGlideBlurPercent, 0, 100, GlideEffects.DefaultBlur, "%.0f%%", 1),
            new("glide", "滑翔速度感", "滑翔微震", c => ref c.Mounts.Current.ShoulderGlideVibrationPercent, 0, 100, GlideEffects.DefaultVibration, "%.0f%%", 1),
            new("glide", "滑翔时扩大视场角", "滑翔额外视场角", c => ref c.Mounts.Current.ShoulderGlideFovDegrees, 0, ShoulderLens.MaxGlideDegrees, ShoulderLens.DefaultGlideDegrees, "%.0f°", 1),
        ];
    }

    private bool showCameraTiming, showGlideTiming;
    private readonly Dictionary<(ushort,string),float> lastStrength = new();
    private static readonly string[] SeedFavorites =
        ["mounted/" + "基础距离", "bank/" + "转弯最大侧倾角", "glide/" + "边缘径向模糊", "glide/" + "滑翔微震"];

    private List<string> Favorites => Config.StudioFavorites ??= new List<string>(SeedFavorites);
    private bool Reveal(string title, ref bool open)
    {
        var caption = SettingsUi.Text(title);
        if (ImGui.Button((open ? "–  " : "+  ") + caption + "###" + title, new Vector2(-1, ImGui.GetFrameHeight() * 1.15f)))
            open = !open;
        SettingsUi.Translation(title);
        return open;
    }

    private void Tune(string key, string help = null, Action accessory = null)
    {
        foreach (var k in Bindings.All)
            if (k.Scene == studioScene && k.Key == key) { Tune(k, false, help, accessory); return; }
    }

    private bool Inactive(Knob k) => k.Card switch
    {
        "飞行电影镜头" => !Config.Mounts.Current.ShoulderFlightFramingEnabled,
        "启用飞行晃动与侧倾" => !Config.Mounts.Current.ShoulderFlightMotionEnabled,
        "滑翔时扩大视场角" => !Config.Mounts.Current.ShoulderGlideFovEnabled,
        "速度与距离" => !(k.Mounted ? Config.Mounts.Current.MountedShoulder : Config.WalkingShoulder).SpeedZoomEnabled,
        "战斗镜头" => !Config.CombatShoulder.Enabled,
        "第三人称电影镜头" => !Config.ThirdPersonFramingEnabled,
        "转头范围" => !Config.FirstPersonLimitLook || k.Key == "提前减速的角度" && !Config.FirstPersonSoftLimits,
        "限位探头" => !Config.FirstPersonLimitLook || !Config.FirstPersonLookDownLean,
        "头部显隐" => !Config.FirstPersonHideHead || Config.FirstPersonDelayHeadHide,
        "保留发梢与耳部细节" => !Config.FirstPersonHideHead || Config.FirstPersonFullHeadShadow ||
            !(Config.FirstPersonPreserveEars || Config.FirstPersonPreserveHair),
        "近处自身特效" => !Config.FirstPersonReduceSelfVfx,
        _ => false
    };

    private void Tune(Knob k, bool favorite, string help = null, Action accessory = null)
    {
        float em = SettingsUi.Em, h = ImGui.GetFrameHeight();
        // A setting with its own text-only hint must not inherit the card's unrelated animation.
        var demo = favorite || k.StaticHelp != null ? null : hoverDemo;
        help ??= k.StaticHelp;
        var dirtyScope = k.Mounted && Config.Mounts.Pending;
        var blocked = favorite && (dirtyScope || Inactive(k));
        var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        ImGui.PushID(k.Id);
        if (k.Mounted) ImGui.PushID(Config.Mounts.Id);
        ref float target = ref k.Target(Config);
        if (favorite)
        {
            var text = SettingsUi.Text(ViewName(k.Scene)) + "  /  " + SettingsUi.Text(k.Scene == "immersive" ? k.Card : SceneName(k.Scene));
            ImGui.PushStyleColor(ImGuiCol.Text, SettingsTheme.Muted);
            if (ImGui.SmallButton(text + "###origin")) RequestScene(k.Scene, k.Card);
            ImGui.PopStyleColor();
        }
        if (k.Card == "滑翔速度感" && !dirtyScope)
        {
            if (Tool("fx", "\uf011", "单独开关此效果", target > 0))
            {
                var slot = (Config.Mounts.EditId, k.Id);
                if (target > 0) { lastStrength[slot] = target; target = 0; }
                else target = lastStrength.GetValueOrDefault(slot, k.Reset);
                Config.Save();
            }
            ImGui.SameLine(0, SettingsUi.Xs);
        }
        var inline = !favorite && k.Scene == "immersive" && ImGui.GetContentRegionAvail().X > 22 * em;
        var numberWidth = inline ? ImGui.GetContentRegionAvail().X * .54f : 0;
        var capEnd = right - numberWidth - h - SettingsUi.Sm - (accessory == null ? 0 : h + SettingsUi.Xs);
        var labelEnd = capEnd - (k.StaticHelp != null ? 1.75f * em : 0);
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + Math.Max(2 * em, labelEnd - ImGui.GetCursorScreenPos().X));
        SettingsUi.Label(k.Key, demo);
        ImGui.PopTextWrapPos();
        if (help != null && ImGui.GetItemRectMax().X + 1.5f * em < capEnd) SettingsUi.Help(help);
        else if (help != null && !SettingsUi.Bilingual) SettingsUi.Tip(SettingsUi.Both(help));
        if (accessory != null) { SettingsUi.SameLineAt(capEnd); accessory(); }
        SettingsUi.SameLineAt(right - h);
        bool starred = Favorites.Contains(k.Id);
        if (Tool("star", "\uf005", starred ? "从常用移除" : "添加到常用", starred))
        {
            if (starred) Favorites.RemoveAll(id => id == k.Id);
            else Favorites.Add(k.Id);
            Config.Save();
        }

        if (blocked)
        {
            if (dirtyScope) SettingsUi.Caption("未识别到坐骑，暂不保存骑乘设置。");
            else if (SettingsUi.Button("前往设置", caption: SettingsUi.Text("前往开启") + " · " + SettingsUi.Text(k.Card)))
                RequestScene(k.Scene, k.Card);
        }
        else
        {
            if (inline) SettingsUi.SameLineAt(right - h - SettingsUi.Sm - numberWidth);
            float lo = k.Low, hi = k.High;
            if (k.Scene == "walk" && k.Key == "基础距离")
                (lo, hi) = ShoulderZoom.Range(Config.WalkingShoulder.MinDistance, Config.WalkingShoulder.MaxDistance);
            float edited = target * k.Scale;
            var reset = Math.Clamp(k.Reset, lo, hi);
            ImGui.BeginDisabled(hi <= lo);
            if (SettingsUi.Number(k.Key, ref edited, lo * k.Scale, hi * k.Scale, reset * k.Scale, k.Format,
                inline ? numberWidth : ImGui.GetContentRegionAvail().X, demo))
            {
                var next = edited == reset * k.Scale ? reset : Math.Clamp(edited / k.Scale, lo, hi);
                if (k.Key == "基础距离")
                {
                    if (k.Mounted) plugin.Shoulder?.UseProfileDistance();
                    (k.Mounted ? Config.Mounts.Current.MountedShoulder : Config.WalkingShoulder).SetBaseDistance(next, k.Mounted);
                }
                else target = next;
                if (k.Scene == "immersive" && k.Key != "响应柔和度") Config.SyncCurrentImmersiveStyleStrengths();
                Config.Save();
            }
            ImGui.EndDisabled();
        }
        if (k.Mounted) ImGui.PopID();
        ImGui.PopID();
        ImGui.Spacing();
    }

    private void DrawFavorites()
    {
        if (Favorites.Count == 0) SettingsUi.Caption("点击滑条旁的星标，加入常用。");
        // Apply star changes at the next item boundary without invalidating a live enumerator.
        for (int i = 0; i < Favorites.Count; )
        {
            string id = Favorites[i];
            foreach (var k in Bindings.All)
                if (k.Id == id) { Tune(k, true); ImGui.Separator(); break; }
            if (i < Favorites.Count && Favorites[i] == id) i++;
        }
    }
}
