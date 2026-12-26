using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace PovPlus.Windows;

public partial class MainWindow
{
    private void ShoulderPage(bool riding)
    {
        bool included = Config.ShoulderCycleEnabled;
        var cycle = "将越肩视角加入视角切换循环";
        bool touched = false;
        var pressed = SettingsUi.Row(included ? "已加入视角循环" : "加入视角循环", () =>
            touched = SettingsUi.Pill("###" + cycle, included, cycle), SettingsUi.Em * 2.05f);
        if (touched || pressed) { Config.ShoulderCycleEnabled = !included; Config.Save(); }
        if (plugin.ShoulderUnavailable) Status(SettingsUi.Text("当前客户端无法启用越肩视角，请查看 Dalamud 日志。"));
        else if (plugin.Shoulder?.FreeLookUnavailable == true)
            Status(SettingsUi.Text("越肩自由镜头的移动方向保护不可用，请查看 Dalamud 日志。"));
        if (riding) MountProfileBar();
        var p = riding ? Config.Mounts.Current.MountedShoulder : Config.WalkingShoulder;
        var d = riding ? RidingDefaults : WalkingDefaults;
        if (!ImGui.BeginTabBar("##shoulderSections")) return;
        ImGui.BeginDisabled(riding && Config.Mounts.Pending);
        Tab("构图", () => DrawShoulderFraming(p, d, riding));
        Tab("运动", () => DrawShoulderMotion(p, d, riding));
        Tab(riding ? "飞行" : "战斗", () => { if (riding) DrawShoulderFlight(Config.Mounts.Current); else DrawShoulderCombat(); });
        ImGui.EndDisabled();
        ImGui.EndTabBar();
    }

    private ushort shownMount;
    private string shownMountName = "";

    private void MountProfileBar()
    {
        var profiles = Config.Mounts;
        if (shownMount != profiles.Id)
        {
            FinishFramingEdit();
            cameraSelected = false;
            shownMount = profiles.Id;
            shownMountName = "";
            if (shownMount != 0)
            {
                try
                {
                    shownMountName = Service.DataManager?.GetExcelSheet<Lumina.Excel.Sheets.Mount>()
                        .GetRowOrDefault(shownMount)?.Singular.ExtractText() ?? "";
                }
                catch (Exception ex) { Service.Log?.Warning(ex, "Mount name unavailable for {MountId}.", shownMount); }
                if (string.IsNullOrWhiteSpace(shownMountName)) shownMountName = "#" + shownMount;
            }
        }
        if (profiles.Pending)
        {
            SettingsUi.Caption("未识别到坐骑，暂不保存骑乘设置。");
            return;
        }
        var label = profiles.Dedicated ? "专属设置" : profiles.Riding ? "调整后单独保存" : "骑乘共用设置";
        var caption = SettingsUi.Text(label);
        if (profiles.Riding) caption = shownMountName + " · " + caption;
        var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        var action = "恢复共用";
        var actionWidth = ImGui.CalcTextSize(SettingsUi.Text(action)).X + 2 * ImGui.GetStyle().FramePadding.X;
        var available = ImGui.GetContentRegionAvail().X - SettingsUi.Em * 2 - (profiles.Dedicated ? actionWidth : 0);
        ImGui.AlignTextToFramePadding();
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + Math.Max(SettingsUi.Em * 4, available));
        ImGui.TextUnformatted(caption);
        ImGui.PopTextWrapPos();
        SettingsUi.Help("骑乘时修改构图、运动、飞行或滚轮距离，会自动为当前坐骑保存整套设置。下坐骑后可编辑共用设置。普通预设只读写共用设置。");
        if (!profiles.Dedicated) return;
        SettingsUi.SameLineAt(right - actionWidth);
        ImGui.PushID(shownMount);
        if (SettingsUi.Button(action)) ImGui.OpenPopup("##useShared");
        if (ImGui.BeginPopup("##useShared"))
        {
            ImGui.TextUnformatted(shownMountName);
            ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + 19 * SettingsUi.Em);
            SettingsUi.Caption("将删除这只坐骑的专属构图、运动和飞行设置。");
            ImGui.PopTextWrapPos();
            if (SettingsUi.Button("确认恢复", SettingsUi.ButtonKind.Danger))
            {
                FinishFramingEdit();
                profiles.UseShared();
                Config.Save();
                ImGui.CloseCurrentPopup();
            }
            ImGui.SameLine();
            if (SettingsUi.Button("取消")) ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
        }
        ImGui.PopID();
    }

    private void Tab(string key, Action draw)
    {
        var open = ImGui.BeginTabItem(SettingsUi.Id(key));
        SettingsUi.Translation(key);
        if (!open) return;
        // Drop any active drag on a mount swap without changing the selected tab.
        if (page == Page.Mounted) ImGui.PushID(Config.Mounts.Id);
        draw();
        if (page == Page.Mounted) ImGui.PopID();
        ImGui.EndTabItem();
    }

    private void DrawShoulderFraming(ShoulderProfile p, ShoulderProfile d, bool riding)
    {
        Card("肩位与距离", () =>
        {
            DrawFramingPlot(p, d, riding ? ShoulderRig.RidingSideLimit : 1,
                riding ? ShoulderRig.RidingMinHeight : -.6f, riding ? ShoulderRig.RidingMaxHeight : .8f, riding);
            WheelRange(p, d, riding);
            if (Config.HoverDemosEnabled && hoverDemo.Inline(riding)) DrawFramingDemo(p, d, riding);
        }, () => { p.Side = d.Side; p.Height = d.Height; p.MinDistance = d.MinDistance; p.MaxDistance = d.MaxDistance; p.Distance = d.Distance; },
        riding ? "直接调整 Z 可扩展滚轮范围。滚轮只在范围内缩放，两端相同可固定距离。靠墙时镜头仍会自动收近。"
            : "越肩时用滚轮在区间内拉近或拉远，下次进入时沿用上次的距离。两个值相同可固定距离，靠墙时镜头仍会自动收近。", demo: DemoGroup.Framing);
    }

    private bool dragFar;
    private void WheelRange(ShoulderProfile p, ShoulderProfile d, bool riding)
    {
        var (lo, hi) = ShoulderZoom.Range(p.MinDistance, p.MaxDistance, riding);
        const float min = ShoulderZoom.SliderMin;
        var max = riding ? ShoulderZoom.MountedMax : ShoulderZoom.SliderMax;
        SettingsUi.Label("滚轮范围", hoverDemo);
        int moved = SettingsUi.RangeTrack("##wheelRange", min, max, ref lo, ref hi, ref dragFar);
        hoverDemo.Offer("滚轮范围");
        if (moved == 1) hi = Math.Max(hi, lo);
        if (moved == 2) lo = Math.Min(lo, hi);
        bool changed = moved != 0;
        if (ImGui.BeginTable("##wheelBounds", 2, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoSavedSettings))
        {
            ImGui.TableNextColumn();
            if (BoundInput("滚轮最近距离", ref lo, d.MinDistance, min, max)) { hi = Math.Max(lo, hi); changed = true; }
            ImGui.TableNextColumn();
            if (BoundInput("滚轮最远距离", ref hi, d.MaxDistance, min, max)) { lo = Math.Min(lo, hi); changed = true; }
            ImGui.EndTable();
        }
        if (changed)
        {
            p.MinDistance = lo; p.MaxDistance = hi; p.Distance = Math.Clamp(p.Distance, lo, hi); Config.Save();
        }
    }
    private bool BoundInput(string key, ref float value, float reset, float min = ShoulderZoom.SliderMin, float max = ShoulderZoom.SliderMax)
    {
        ImGui.PushID(key);
        SettingsUi.Note(SettingsUi.Text(key));
        hoverDemo.Offer(key);
        ImGui.SetNextItemWidth(-ImGui.GetFrameHeight() - SettingsUi.Sm);
        var changed = ImGui.DragFloat("##value", ref value, (max - min) / 500f, min, max, "%.2f m", ImGuiSliderFlags.AlwaysClamp);
        hoverDemo.Offer(key);
        if (changed) value = float.IsFinite(value) ? Math.Clamp(value, min, max) : reset;
        if (value != reset)
        {
            ImGui.SameLine();
            if (SettingsUi.IconButton("重置", SettingsUi.Undo, SettingsUi.Both("重置") + " · " + reset.ToString("F2") + " m"))
            { value = reset; changed = true; }
        }
        ImGui.PopID();
        return changed;
    }
    private void DrawShoulderMotion(ShoulderProfile p, ShoulderProfile d, bool riding)
    {
        Card(riding ? "跟随与回正" : "移动跟随", () =>
        {
            Slider("移动跟随滞后（秒）", ref p.Lag, 0, riding ? ShoulderRig.MaxRidingLagTime : .4f, d.Lag, "%.2f s");
            if (riding)
            {
                Slider("减速与停步回正时间（秒）", ref p.RecoverySeconds, ShoulderRig.MinRecovery, ShoulderRig.MaxRecovery, d.RecoverySeconds, "%.2f s");
                Slider("转弯惯性强度", ref p.TurnInertiaPercent, 0, 100, d.TurnInertiaPercent, "%.0f%%");
            }
            Slider("最大滞后距离", ref p.MaxLag, 0, riding ? ShoulderRig.MaxRidingLagDistance : .8f, d.MaxLag, "%.2f m");
            Slider("上下滞后权重", ref p.VerticalLagPercent, 0, 100, d.VerticalLagPercent, "%.0f%%");
        }, () => { p.Lag = d.Lag; p.MaxLag = d.MaxLag; p.VerticalLagPercent = d.VerticalLagPercent; if (riding) { p.RecoverySeconds = d.RecoverySeconds; p.TurnInertiaPercent = d.TurnInertiaPercent; } },
        "移动滞后保留前后与左右的跟随感。上下滞后影响跳跃和坐骑升降，设为零时镜头同步升降。", demo: DemoGroup.Motion);
        Card("速度与距离", () =>
        {
            Slider("速度产生的最大额外距离", ref p.SpeedZoomDistance, 0, ShoulderSpeedZoom.MaxDistance, d.SpeedZoomDistance, "%.2f m");
            Times("过渡", "速度拉远过渡（秒）", ref p.SpeedZoomEnterSeconds, d.SpeedZoomEnterSeconds,
                "速度收回过渡（秒）", ref p.SpeedZoomExitSeconds, d.SpeedZoomExitSeconds, ShoulderSpeedZoom.MaxSeconds);
        }, () => { p.SpeedZoomEnabled = d.SpeedZoomEnabled; p.SpeedZoomDistance = d.SpeedZoomDistance; p.SpeedZoomEnterSeconds = d.SpeedZoomEnterSeconds; p.SpeedZoomExitSeconds = d.SpeedZoomExitSeconds; },
        riding ? "常速骑行时轻微拉远，加速后更明显。飞行升降也计入，停稳后回到滚轮选定的距离。" : "常速移动时轻微拉远，加速跑时拉远更明显。按水平移速计算，可与战斗偏移叠加。",
        p.SpeedZoomEnabled, () => { p.SpeedZoomEnabled = !p.SpeedZoomEnabled; Config.Save(); }, "随移动速度拉远镜头", demo: DemoGroup.Speed);
    }
    private void Times(string row, string enterKey, ref float enter, float enterDefault, string exitKey, ref float exit, float exitDefault, float max)
    {
        if (!ImGui.BeginTable("##times" + row, 3, ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.NoSavedSettings)) return;
        ImGui.TableSetupColumn("##kind", ImGuiTableColumnFlags.WidthFixed, 4 * SettingsUi.Em);
        ImGui.TableSetupColumn("##in"); ImGui.TableSetupColumn("##out");
        ImGui.TableNextColumn(); SettingsUi.Label(row);
        ImGui.TableNextColumn(); SettingsUi.Note(SettingsUi.Text("进入")); if (!hoverDemo.Offer(enterKey)) SettingsUi.Tip(SettingsUi.Both(enterKey));
        if (SettingsUi.Number(enterKey, ref enter, 0, max, enterDefault, "%.2f s", ImGui.GetContentRegionAvail().X, hoverDemo)) Config.Save();
        ImGui.TableNextColumn(); SettingsUi.Note(SettingsUi.Text("退出")); if (!hoverDemo.Offer(exitKey)) SettingsUi.Tip(SettingsUi.Both(exitKey));
        if (SettingsUi.Number(exitKey, ref exit, 0, max, exitDefault, "%.2f s", ImGui.GetContentRegionAvail().X, hoverDemo)) Config.Save();
        ImGui.EndTable();
    }
    private void DrawShoulderCombat()
    {
        var p = Config.CombatShoulder; var d = Factory.CombatShoulder;
        Card("战斗镜头", () =>
        {
            Slider("额外肩位（左 / 右）", ref p.Side, -ShoulderCombatSettings.MaxSide, ShoulderCombatSettings.MaxSide, d.Side, "%.2f m");
            Slider("额外高度（降低 / 抬高）", ref p.Height, -ShoulderCombatSettings.MaxHeight, ShoulderCombatSettings.MaxHeight, d.Height, "%.2f m");
            Slider("额外距离（拉近 / 拉远）", ref p.Distance, -ShoulderCombatSettings.MaxDistance, ShoulderCombatSettings.MaxDistance, d.Distance, "%.2f m");
            Times("过渡", "进战过渡时间（秒）", ref p.EnterSeconds, d.EnterSeconds, "脱战过渡时间（秒）", ref p.ExitSeconds, d.ExitSeconds, ShoulderCombatSettings.MaxSeconds);
        }, () => { p.Enabled = d.Enabled; p.Side = d.Side; p.Height = d.Height; p.Distance = d.Distance; p.EnterSeconds = d.EnterSeconds; p.ExitSeconds = d.ExitSeconds; },
        "战斗中滚轮范围随额外距离平移。脱战时移除偏移，保留你手动滚轮调整的距离。", p.Enabled, () => { p.Enabled = !p.Enabled; Config.Save(); }, "进战时叠加越肩镜头调整", demo: DemoGroup.Combat);
    }
    internal static void DrawFlightReticle(float opacity, float bank)
    {
        if (opacity <= 0) return;
        var viewport = ImGui.GetMainViewport();
        var center = viewport.Pos + viewport.Size * 0.5f;
        DrawBankMark(ImGui.GetBackgroundDrawList(viewport), center, ImGuiHelpers.GlobalScale, opacity, bank);
    }

    internal static void DrawBankMark(ImDrawListPtr draw, Vector2 center, float scale, float opacity, float bank)
    {
        uint Ink(uint color, float alpha) => color | ((uint)(255 * alpha * opacity) << 24);
        var edge = Ink(0x0006080b, .47f);
        var white = Ink(0x00ffffff, .94f);
        var (sin, cos) = MathF.SinCos(bank);
        var axis = new Vector2(cos, sin) * scale;
        var thickness = Math.Max(1.2f, 2.1f * scale);
        // AddLine offsets coordinates by half a pixel. Keep both segments
        // collinear with the fixed dot, including at 90 degrees.
        var origin = center - new Vector2(.5f);
        for (int side = -1; side <= 1; side += 2)
        {
            var inner = origin + axis * (side * 16);
            var outer = origin + axis * (side * 54);
            draw.AddLine(inner, outer, edge, thickness + 1.8f * scale);
            draw.AddLine(inner, outer, white, thickness);
        }
        var radius = Math.Max(1.55f, 2.7f * scale);
        draw.AddCircleFilled(center, radius + 1.15f * scale, edge, 20);
        draw.AddCircleFilled(center, radius, white, 20);
    }

    private void FlightReticlePicker(MountProfile flight)
    {
        var selected = (int)flight.ShoulderFlightReticle;
        var em = SettingsUi.Em;
        var preview = new Vector2(2.6f * em, ImGui.GetFrameHeight());
        if (flight.ShoulderFlightReticle != FlightReticleMode.Off)
            DrawBankMark(ImGui.GetWindowDrawList(), ImGui.GetCursorScreenPos() + preview * .5f, em / 46f, 1, 0);
        ImGui.Dummy(preview);
        ImGui.SameLine(0, SettingsUi.Sm);
        ImGui.SetNextItemWidth(-1);
        var options = string.Join('\0', SettingsUi.Text("始终显示"), SettingsUi.Text("仅移动时显示"), SettingsUi.Text("关闭"), "");
        if (!ImGui.Combo("###flightReticle", ref selected, options)) return;
        flight.ShoulderFlightReticle = (FlightReticleMode)selected;
        Config.Save();
    }

    private void DrawShoulderFlight(MountProfile flight)
    {
        Card("飞行电影镜头", () =>
        {
            Slider("平飞时人物位置", ref flight.ShoulderFlightLevelPercent, ShoulderFlightFraming.MinLevel,
                ShoulderFlightFraming.MaxLevel, ShoulderFlightFraming.DefaultLevel, "%.0f%%");
            Slider("水平留白", ref flight.ShoulderFlightHorizontalPercent, 0, ShoulderFlightFraming.MaxPercent,
                ShoulderFlightFraming.DefaultHorizontal, "%.0f%%");
            Slider("垂直留白", ref flight.ShoulderFlightVerticalPercent, 0, ShoulderFlightFraming.MaxPercent,
                ShoulderFlightFraming.DefaultVertical, "%.0f%%");
            Slider("构图过渡时间", ref flight.ShoulderFlightFramingSeconds, ShoulderFlightFraming.MinSeconds,
                ShoulderFlightFraming.MaxSeconds, ShoulderFlightFraming.DefaultSeconds, "%.2f s");
            Slider("镜头前瞻强度", ref flight.ShoulderFlightAimPercent, 0, 100, ShoulderFlightFraming.DefaultAim, "%.0f%%");
            Slider("机动额外拉远", ref flight.ShoulderFlightPullback, 0, ShoulderFlightFraming.MaxPullback,
                ShoulderFlightFraming.DefaultPullback, "%.2f m");
            SettingsUi.Row("飞行准星", () => FlightReticlePicker(flight), 14 * SettingsUi.Em,
                "白点固定在画面中心，两侧短线随骑乘模型侧倾。选择“仅移动时显示”后，升降时也会显示，悬停时淡出。关闭准星不影响电影镜头或飞控引导线。");
        }, () =>
        {
            flight.ShoulderFlightFramingEnabled = false;
            flight.ShoulderFlightReticle = Factory.ShoulderFlightReticle;
            flight.ShoulderFlightHorizontalPercent = Factory.ShoulderFlightHorizontalPercent;
            flight.ShoulderFlightVerticalPercent = Factory.ShoulderFlightVerticalPercent;
            flight.ShoulderFlightFramingSeconds = Factory.ShoulderFlightFramingSeconds;
            flight.ShoulderFlightLevelPercent = Factory.ShoulderFlightLevelPercent;
            flight.ShoulderFlightAimPercent = Factory.ShoulderFlightAimPercent;
            flight.ShoulderFlightPullback = Factory.ShoulderFlightPullback;
        }, "平飞位置从画面顶部算起，50% 为居中。转弯和升降时镜头先看向前方，人物随后摆动。准星固定在中央，自由观察暂停换边，悬停回到原肩位。",
        flight.ShoulderFlightFramingEnabled, () => { flight.ShoulderFlightFramingEnabled = !flight.ShoulderFlightFramingEnabled; Config.Save(); },
        demo: DemoGroup.FlightFraming);
        Card("启用飞行晃动与侧倾", () =>
        {
            Slider("飞行晃动强度", ref flight.ShoulderFlightSwayPercent, 0, 100, ShoulderFlightMotion.DefaultSway, "%.0f%%");
            Slider("转弯最大侧倾角", ref flight.ShoulderFlightBankDegrees, 0, ShoulderFlightMotion.MaxBankDegrees, ShoulderFlightMotion.DefaultBankDegrees, "%.1f°");
            Slider("天气额外晃动强度", ref flight.ShoulderFlightWeatherPercent, 0, 100, 0, "%.0f%%");
        }, () => { flight.ShoulderFlightMotionEnabled = true; flight.ShoulderFlightSwayPercent = Factory.ShoulderFlightSwayPercent; flight.ShoulderFlightBankDegrees = Factory.ShoulderFlightBankDegrees; flight.ShoulderFlightWeatherPercent = 0; },
        "强风、暴雪、暴雨等天气会叠加阵风晃动，平飞时最明显。0% 关闭。", flight.ShoulderFlightMotionEnabled, () => { flight.ShoulderFlightMotionEnabled = !flight.ShoulderFlightMotionEnabled; Config.Save(); }, demo: DemoGroup.Flight);
        Card("滑翔速度感", () =>
        {
            Slider("边缘径向模糊", ref flight.ShoulderGlideBlurPercent, 0, 100, GlideEffects.DefaultBlur, "%.0f%%");
            Slider("滑翔微震", ref flight.ShoulderGlideVibrationPercent, 0, 100, GlideEffects.DefaultVibration, "%.0f%%");
        }, () =>
        {
            flight.ShoulderGlideBlurPercent = GlideEffects.DefaultBlur;
            flight.ShoulderGlideVibrationPercent = GlideEffects.DefaultVibration;
        }, "滑翔时随速度增强，设为 0% 可分别关闭。模糊保留画面中央，可能影响边缘的游戏界面。微震以上下为主，不改变飞行方向。无需开启滑翔广角。");
        Card("滑翔时扩大视场角", () =>
        {
            Slider("滑翔额外视场角", ref flight.ShoulderGlideFovDegrees, 0, ShoulderLens.MaxGlideDegrees, ShoulderLens.DefaultGlideDegrees, "%.0f°");
            Times("延迟", "滑翔进入延迟（秒）", ref flight.ShoulderGlideEnterDelay, 0, "滑翔退出延迟（秒）", ref flight.ShoulderGlideExitDelay, 0, ShoulderGlideTransition.MaxSeconds);
            Times("过渡", "滑翔进入过渡（秒）", ref flight.ShoulderGlideEnterSeconds, ShoulderGlideTransition.DefaultEnterSeconds, "滑翔退出过渡（秒）", ref flight.ShoulderGlideExitSeconds, ShoulderGlideTransition.DefaultExitSeconds, ShoulderGlideTransition.MaxSeconds);
        }, () => { flight.ShoulderGlideFovEnabled = false; flight.ShoulderGlideFovDegrees = Factory.ShoulderGlideFovDegrees; flight.ShoulderGlideEnterDelay = flight.ShoulderGlideExitDelay = 0; flight.ShoulderGlideEnterSeconds = Factory.ShoulderGlideEnterSeconds; flight.ShoulderGlideExitSeconds = Factory.ShoulderGlideExitSeconds; },
        "延迟决定何时开始改变。过渡设为 0 时，镜头只沿用游戏自带的缓动。", flight.ShoulderGlideFovEnabled, () => { flight.ShoulderGlideFovEnabled = !flight.ShoulderGlideFovEnabled; Config.Save(); }, demo: DemoGroup.Glide);
    }
}
