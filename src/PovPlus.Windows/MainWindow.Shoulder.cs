using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace PovPlus.Windows;

public partial class MainWindow
{
    private ushort shownMount;
    private string shownMountName = "";

    private static string MountCaption(string name, string status, string full, float available)
    {
        if (ImGui.CalcTextSize(full).X <= available) return full;
        const string dots = "…";
        var suffix = dots + " · " + status;
        if (string.IsNullOrEmpty(name) || ImGui.CalcTextSize(suffix).X + 3 * SettingsUi.Em > available)
        {
            if (string.IsNullOrEmpty(name)) name = status;
            if (ImGui.CalcTextSize(name).X <= available) return name;
            suffix = dots;
        }
        var starts = System.Globalization.StringInfo.ParseCombiningCharacters(name);
        int lo = 0, hi = starts.Length;
        while (hi - lo > 1)
        {
            int mid = (lo + hi) / 2;
            if (ImGui.CalcTextSize(name[..starts[mid]] + suffix).X <= available) lo = mid;
            else hi = mid;
        }
        return lo == 0 ? suffix : name[..starts[lo]] + suffix;
    }

    private void FinishMountEdit()
    {
        FinishFramingEdit();
        FinishGuideEdit();
        cameraSelected = false;
        baselineScene = null;
        compareDefaults = false;
    }

    private void MountProfileBar()
    {
        var profiles = Config.Mounts;
        if (shownMount != profiles.Id)
        {
            FinishMountEdit();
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
        var label = !profiles.Riding || profiles.EditingShared ? "骑乘共用设置" :
            profiles.Dedicated ? "专属设置" : "调整后单独保存";
        var status = SettingsUi.Text(label);
        var caption = profiles.Riding ? shownMountName + " · " + status : status;
        var width = ImGui.GetContentRegionAvail().X;
        var right = ImGui.GetCursorScreenPos().X + width;
        var gap = SettingsUi.Sm;
        float ButtonWidth(string key) => ImGui.CalcTextSize(SettingsUi.Text(key)).X + 2 * ImGui.GetStyle().FramePadding.X;
        var selectorWidth = profiles.Riding ? ButtonWidth("本坐骑") + ButtonWidth("共用") + SettingsUi.Xs : 0;
        var compact = width < selectorWidth + ButtonWidth("删除专属") + 9 * SettingsUi.Em;
        var deleteWidth = profiles.Dedicated ? (compact ? ImGui.GetFrameHeight() : ButtonWidth("删除专属")) + gap : 0;
        var room = width - deleteWidth - 2 * SettingsUi.Em;
        bool dropdown = selectorWidth > room - 2 * SettingsUi.Em;
        if (dropdown) selectorWidth = Math.Max(ImGui.GetFrameHeight(), room - 2 * SettingsUi.Em);
        ImGui.AlignTextToFramePadding();
        var visible = MountCaption(shownMountName, status, caption, room - selectorWidth);
        ImGui.TextUnformatted(visible);
        if (visible != caption) SettingsUi.Tip(caption);
        SettingsUi.Help("本坐骑：修改后单独保存。共用：本次骑乘中，构图、运动、飞行和滚轮都修改共用设置，已有专属设置保留。换乘或下坐骑后退出共用编辑。普通预设只读写共用设置。");
        if (!profiles.Riding) return;
        SettingsUi.SameLineAt(right - deleteWidth - selectorWidth);
        ImGui.PushID(shownMount);
        bool shared;
        if (dropdown)
        {
            int selected = profiles.EditingShared ? 1 : 0;
            ImGui.SetNextItemWidth(selectorWidth);
            ImGui.Combo("##mountScope", ref selected, string.Join('\0', SettingsUi.Text("本坐骑"), SettingsUi.Text("共用"), ""));
            shared = selected == 1;
        }
        else shared = Segment("##mountScope", "本坐骑", "共用", profiles.EditingShared);
        if (shared != profiles.EditingShared)
        {
            FinishMountEdit();
            profiles.SetEditingShared(shared);
        }
        if (deleteWidth > 0 && !shared)
        {
            ImGui.SameLine(0, gap);
            var remove = compact
                ? SettingsUi.IconButton("##deleteMount", "\uf2ed", SettingsUi.Both("删除这只坐骑的专属设置，恢复共用"))
                : SettingsUi.Button("删除专属", SettingsUi.ButtonKind.Danger);
            if (remove) ImGui.OpenPopup("##useShared");
        }
        if (ImGui.BeginPopup("##useShared"))
        {
            ImGui.TextUnformatted(shownMountName);
            ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + 19 * SettingsUi.Em);
            SettingsUi.Caption("将删除这只坐骑的专属构图、运动和飞行设置。");
            ImGui.PopTextWrapPos();
            if (SettingsUi.Button("确认恢复", SettingsUi.ButtonKind.Danger))
            {
                FinishMountEdit();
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

    private void DrawShoulderFraming(ShoulderProfile p, ShoulderProfile d, bool riding)
    {
        Card("肩位与距离", () =>
        {
            Tune("肩位");
            Tune("高度");
            if (riding && plugin.Shoulder?.InheritedDistance is float inherited)
            {
                SettingsUi.Note($"{SettingsUi.Text("本次骑乘临时距离")}  {inherited:F2} m");
                if (SettingsUi.Button("改用已保存的距离")) plugin.Shoulder.UseProfileDistance();
            }
            Tune("基础距离");
            WheelRange(p, d, riding);
        }, () => { if (riding) plugin.Shoulder?.UseProfileDistance(); p.Side = d.Side; p.Height = d.Height; p.MinDistance = d.MinDistance; p.MaxDistance = d.MaxDistance; p.Distance = d.Distance; },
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
            Tune("移动跟随滞后（秒）");
            if (riding)
            {
                Tune("减速与停步回正时间（秒）");
                Tune("转弯惯性强度");
            }
            Tune("最大滞后距离");
            Tune("上下滞后权重");
            if (riding)
            {
                Tune("骑乘垂直稳定");
                Tune("骑乘左右稳定");
            }
        }, () =>
        {
            p.Lag = d.Lag;
            p.MaxLag = d.MaxLag;
            p.VerticalLagPercent = d.VerticalLagPercent;
            if (riding)
            {
                p.RecoverySeconds = d.RecoverySeconds;
                p.TurnInertiaPercent = d.TurnInertiaPercent;
                p.RiderStabilityPercent = d.RiderStabilityPercent;
                p.RiderLateralStabilityPercent = d.RiderLateralStabilityPercent;
            }
        },
        "移动滞后保留前后与左右的跟随感。上下滞后影响跳跃和坐骑升降，设为零时镜头同步升降。", demo: DemoGroup.Motion);
        if (riding)
            Card("自由观察", () =>
            {
                Toggle("左键观察后自动回正", ref Config.MountedFreeLookAutoReturn,
                    "关闭后，松开左键会保留观察角度。移动时保持原方向，右键可重新接管方向。所有坐骑共用。");
            }, () => Config.MountedFreeLookAutoReturn = Factory.MountedFreeLookAutoReturn);
        Card("速度与距离", () =>
        {
            Tune("速度产生的最大额外距离");
            Times("过渡", "速度拉远过渡（秒）", ref p.SpeedZoomEnterSeconds, d.SpeedZoomEnterSeconds,
                "速度收回过渡（秒）", ref p.SpeedZoomExitSeconds, d.SpeedZoomExitSeconds, ShoulderSpeedZoom.MaxSeconds);
        }, () => { p.SpeedZoomEnabled = d.SpeedZoomEnabled; p.SpeedZoomDistance = d.SpeedZoomDistance; p.SpeedZoomEnterSeconds = d.SpeedZoomEnterSeconds; p.SpeedZoomExitSeconds = d.SpeedZoomExitSeconds; },
        riding ? "常速骑行时轻微拉远，加速后更明显。飞行升降也计入，停稳后回到滚轮选定的距离。" : "常速移动时轻微拉远，加速跑时拉远更明显。按水平移速计算，可与战斗偏移叠加。",
        p.SpeedZoomEnabled, () => { p.SpeedZoomEnabled = !p.SpeedZoomEnabled; Config.Save(); }, "随移动速度拉远镜头", demo: DemoGroup.Speed);
    }
    private void Times(string row, string enterKey, ref float enter, float enterDefault, string exitKey, ref float exit, float exitDefault, float max)
    {
        if (ImGui.GetContentRegionAvail().X < 26 * SettingsUi.Em)
        {
            SettingsUi.Label(row);
            StackedNumber("进入", enterKey, ref enter, max, enterDefault, "%.2f s");
            StackedNumber("退出", exitKey, ref exit, max, exitDefault, "%.2f s");
            return;
        }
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
            Tune("额外肩位（左 / 右）");
            Tune("额外高度（降低 / 抬高）");
            Tune("额外距离（拉近 / 拉远）");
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
        if (studioScene == "film") Card("飞行电影镜头", () =>
        {
            Tune("平飞时人物位置");
            Tune("水平留白");
            Tune("垂直留白");
            if (Reveal("前瞻与过渡", ref showCameraTiming))
            {
            Tune("构图过渡时间");
            Tune("镜头前瞻强度");
            Tune("机动额外拉远");
            }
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
        if (studioScene == "bank") Card("启用飞行晃动与侧倾", () =>
        {
            Tune("飞行晃动强度");
            Tune("转弯最大侧倾角");
            Tune("天气额外晃动强度");
        }, () => { flight.ShoulderFlightMotionEnabled = true; flight.ShoulderFlightSwayPercent = Factory.ShoulderFlightSwayPercent; flight.ShoulderFlightBankDegrees = Factory.ShoulderFlightBankDegrees; flight.ShoulderFlightWeatherPercent = 0; },
        "强风、暴雪、暴雨等天气会叠加阵风晃动，平飞时最明显。0% 关闭。", flight.ShoulderFlightMotionEnabled, () => { flight.ShoulderFlightMotionEnabled = !flight.ShoulderFlightMotionEnabled; Config.Save(); }, demo: DemoGroup.Flight);
        if (studioScene != "glide") return;
        Card("滑翔速度感", () =>
        {
            Tune("边缘径向模糊");
            Tune("滑翔微震");
        }, () =>
        {
            flight.ShoulderGlideBlurPercent = GlideEffects.DefaultBlur;
            flight.ShoulderGlideVibrationPercent = GlideEffects.DefaultVibration;
        }, "滑翔时，模糊沿实际飞行方向展开，画面中央保持清晰，边缘的游戏界面可能变模糊。微震以上下为主，不改变飞行方向。两项都随速度增强，设为 0% 可分别关闭，无需开启滑翔广角。");
        Card("滑翔时扩大视场角", () =>
        {
            Tune("滑翔额外视场角");
            if (!Reveal("进入与退出时间", ref showGlideTiming)) return;
            Times("延迟", "滑翔进入延迟（秒）", ref flight.ShoulderGlideEnterDelay, 0, "滑翔退出延迟（秒）", ref flight.ShoulderGlideExitDelay, 0, ShoulderGlideTransition.MaxSeconds);
            Times("过渡", "滑翔进入过渡（秒）", ref flight.ShoulderGlideEnterSeconds, ShoulderGlideTransition.DefaultEnterSeconds, "滑翔退出过渡（秒）", ref flight.ShoulderGlideExitSeconds, ShoulderGlideTransition.DefaultExitSeconds, ShoulderGlideTransition.MaxSeconds);
        }, () => { flight.ShoulderGlideFovEnabled = false; flight.ShoulderGlideFovDegrees = Factory.ShoulderGlideFovDegrees; flight.ShoulderGlideEnterDelay = flight.ShoulderGlideExitDelay = 0; flight.ShoulderGlideEnterSeconds = Factory.ShoulderGlideEnterSeconds; flight.ShoulderGlideExitSeconds = Factory.ShoulderGlideExitSeconds; },
        "延迟决定何时开始改变。过渡设为 0 时，镜头只沿用游戏自带的缓动。", flight.ShoulderGlideFovEnabled, () => { flight.ShoulderGlideFovEnabled = !flight.ShoulderGlideFovEnabled; Config.Save(); }, demo: DemoGroup.Glide);
    }
}
