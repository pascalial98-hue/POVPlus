using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace PovPlus.Windows;

internal enum DemoGroup { None, Offset, Framing, Combat, Lean, Limits, Follow, Motion, Speed, Flight, Glide, BodyPose, FlightFraming, ThirdPerson, Immersive }
internal enum DemoPart
{
    All, X, Y, Z, Roll, Range, Up, Down, Zone, ForwardAngle, SideAngle, Sensitivity, Lag, Distance, Vertical, Inertia, Recovery, Enter, Exit, Weather, Sway, Fov, EnterDelay, ExitDelay,
    ImmersiveThirdPerson, ImmersiveShoulder, ImmersiveSkills, ImmersiveStyle, ImmersiveSoftness, ImmersiveTurn, ImmersiveCombat
}

// Each settings window owns one clock. An item must be hovered in consecutive
// frames; moving from a label to its own readout keeps the same demonstration.
internal sealed class HoverDemo
{
    private const double Delay = .35;
    private DemoGroup group, hoveredGroup;
    private bool riding, hoveredRiding;
    private string help, hoveredKey, hoveredHelp;
    private DemoPart part;
    private int lastFrame = -2, shownFrame = -2;
    private double since;
    private string reading;
    private Vector2 anchorMin, anchorMax;
    internal double Seconds => Math.Max(0, ImGui.GetTime() - since - Delay);
    internal bool Showing => shownFrame == ImGui.GetFrameCount();
    internal DemoPart Part => part;
    internal float FramingBottom { private get; set; }

    internal void Bind(DemoGroup value, bool mounted, string helpKey)
    {
        group = value;
        riding = mounted;
        help = helpKey;
    }

    internal bool Offer(string key, bool overview = false, string readout = null)
    {
        if (group == DemoGroup.None) return false;
        if (!ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled) || ImGui.IsMouseDown(ImGuiMouseButton.Left)) return true;
        var frame = ImGui.GetFrameCount();
        if (frame - lastFrame > 1 || hoveredGroup != group || hoveredRiding != riding || hoveredKey != key)
            since = ImGui.GetTime();
        lastFrame = frame;
        hoveredGroup = group;
        hoveredRiding = riding;
        hoveredKey = key;
        hoveredHelp = help;
        part = overview ? DemoPart.All : Focus(key);
        reading = readout;
        anchorMin = ImGui.GetItemRectMin();
        anchorMax = ImGui.GetItemRectMax();
        if (ImGui.GetTime() - since >= Delay) shownFrame = frame;
        return true;
    }

    internal bool Inline(bool mounted) => Showing && hoveredGroup == DemoGroup.Framing && hoveredRiding == mounted;

    internal void Tooltip(Configuration config, Vector3? draftOffsets = null)
    {
        if (!Showing) return;
        float em = SettingsUi.Em;
        var min = ImGui.GetWindowPos() + new Vector2(5);
        var max = min + ImGui.GetWindowSize() - new Vector2(10);
        var padding = ImGui.GetStyle().WindowPadding;
        float width = Math.Min(20 * em, max.X - min.X - padding.X * 2);
        if (width <= 0) return;
        bool animate = config.HoverDemosEnabled && hoveredGroup != DemoGroup.Framing;
        float diagramWidth = Math.Min(14 * em, width);
        var size = new Vector2(diagramWidth, diagramWidth * 8 / 14);
        var label = part == DemoPart.All ? "" : SettingsUi.Both(hoveredKey);
        if (reading != null) label += "   " + reading;
        var copy = hoveredHelp;
        if (hoveredGroup == DemoGroup.ThirdPerson && part == DemoPart.X)
            copy = "按画面宽度设置最大横移幅度。侧移时轻微偏移，急转时更明显。";
        if (hoveredGroup == DemoGroup.FlightFraming)
            copy = hoveredKey switch
            {
                "镜头前瞻强度" => "转弯和升降时，镜头沿弧线提前看向飞行方向。设为 0 只移动构图。",
                "机动额外拉远" => "加速、急转或俯冲时额外拉远，与速度拉远叠加。设为 0 关闭。",
                "构图过渡时间" => "时间越长，人物换边越慢，出弯后保留的惯性越明显。",
                _ => copy
            };
        if (hoveredGroup == DemoGroup.Framing && part is not (DemoPart.Range or DemoPart.All))
            copy = "金色相机沿选中的方向移动，淡色圆环标出默认位置。";
        if (hoveredGroup == DemoGroup.Offset && DemoCanvas.OffsetIsZero(DemoCanvas.EyeOffsets(config, draftOffsets), part) && config.HoverDemosEnabled)
            copy = "当前偏移为零。十字以原位为中心往返，淡色十字标出默认眼位。";
        if (hoveredGroup == DemoGroup.Immersive)
            copy = part switch
            {
                DemoPart.ImmersiveThirdPerson => "普通第三人称下随步伐与落地缓冲轻移镜头。淡色框为自然 100% 参考，金色框随当前风格与强度实时变化。",
                DemoPart.ImmersiveShoulder => "越肩视角下采用更克制的镜头律动，保留脚步与动作重量感，同时避免准星漂移或遮挡目标。",
                DemoPart.ImmersiveSkills => "开启后，技能蓄势、释放与收势会叠加金色光环所示的镜头冲击；关闭时仅保留柔和的基础步态与呼吸。",
                DemoPart.ImmersiveStyle => "淡色框为自然风格参考，金色框实时对比当前档位（轻柔、自然、强烈）的律动幅度。",
                DemoPart.ImmersiveSoftness => "淡色曲线为默认 140 ms 参考，金色曲线与画框实时展示当前响应柔和度。数值越小越利落，越大越平滑。",
                DemoPart.ImmersiveTurn => "主动转镜时，开启减弱会将金色位移幅度从淡色全幅收束至约 45%，避免扫转镜头发晃。",
                DemoPart.ImmersiveCombat => "进入战斗时，开启减弱会让金色画框相对淡色脱战参考更平稳收敛，保证锁定目标时的视野稳定。",
                _ => string.IsNullOrEmpty(copy)
                    ? "左格演示步态与落地缓冲，右格演示技能镜头反馈。淡色框为默认参考，金色框随当前参数实时变化。"
                    : copy
            };
        var text = SettingsUi.Both(copy);
        // Measure against the parent window, including wrapped bilingual copy.
        var gap = ImGui.GetStyle().ItemSpacing.Y;
        float TextHeight(float wrap) => ImGui.CalcTextSize(text, false, wrap).Y
            + (label.Length > 0 ? ImGui.CalcTextSize(label, false, wrap).Y + gap : 0);
        var room = max.Y - min.Y;
        if (TextHeight(width) + size.Y + gap + padding.Y * 2 > room)
            width = Math.Max(width, max.X - min.X - padding.X * 2);
        var textHeight = TextHeight(width);
        if (animate && size.Y > room - padding.Y * 2 - textHeight - gap)
        {
            size.Y = Math.Max(0, room - padding.Y * 2 - textHeight - gap);
            size.X = size.Y * 14 / 8;
        }
        var height = padding.Y * 2 + textHeight + (animate ? size.Y + gap : 0);
        var cursor = ImGui.GetMousePos();
        var x = Math.Clamp(cursor.X + em, min.X, Math.Max(min.X, max.X - width - 2 * padding.X));
        var below = anchorMax.Y + gap;
        if (hoveredGroup == DemoGroup.Framing && config.HoverDemosEnabled) below = Math.Max(below, FramingBottom + gap);
        var y = below + height <= max.Y ? below : Math.Max(min.Y, anchorMin.Y - gap - height);
        ImGui.SetNextWindowPos(new Vector2(x, y));
        ImGui.SetNextWindowSize(new Vector2(width + 2 * padding.X, 0));
        ImGui.BeginTooltip();
        if (animate && size.Y > 0)
        {
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + (width - size.X) / 2);
            var c = new DemoCanvas(ImGui.GetWindowDrawList(), ImGui.GetCursorScreenPos(), size);
            c.Draw(hoveredGroup, part, Seconds, config, hoveredRiding, draftOffsets);
            ImGui.Dummy(size);
        }
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + width);
        if (label.Length > 0) ImGui.TextUnformatted(label);
        ImGui.PushStyleColor(ImGuiCol.Text, SettingsTheme.Muted);
        ImGui.TextUnformatted(text);
        ImGui.PopStyleColor();
        ImGui.PopTextWrapPos();
        ImGui.EndTooltip();
    }

    private static DemoPart Focus(string key) => key switch
    {
        "肩位" or "左右偏移" or "肩位偏移（负值左肩，正值右肩）" or "额外肩位（左 / 右）" or "侧伸幅度（左右共用）" or "左右各" or "左右" or "左右关联度" or "左右平滑" => DemoPart.X,
        "高度" or "上下偏移" or "肩位高度" or "额外高度（降低 / 抬高）" or "上下" or "上下关联度" or "上下平滑" => DemoPart.Y,
        "前后偏移" or "基础距离" or "额外距离（拉近 / 拉远）" or "前伸幅度" => DemoPart.Z,
        "额外倾斜" or "侧倾" or "侧倾关联度" or "侧倾平滑" or "转弯最大侧倾角" => DemoPart.Roll,
        "滚轮范围" or "滚轮最近距离" or "滚轮最远距离" => DemoPart.Range,
        "向上" => DemoPart.Up,
        "向下" => DemoPart.Down,
        "提前减速的角度" or "接近边界时柔和减速" => DemoPart.Zone,
        "前伸时额外低头" => DemoPart.ForwardAngle,
        "侧伸时额外转头（左右各）" => DemoPart.SideAngle,
        "伸展灵敏度" => DemoPart.Sensitivity,
        "移动跟随滞后（秒）" => DemoPart.Lag,
        "最大滞后距离" or "速度产生的最大额外距离" => DemoPart.Distance,
        "上下滞后权重" => DemoPart.Vertical,
        "转弯惯性强度" => DemoPart.Inertia,
        "减速与停步回正时间（秒）" => DemoPart.Recovery,
        "滑翔进入延迟（秒）" => DemoPart.EnterDelay,
        "滑翔退出延迟（秒）" => DemoPart.ExitDelay,
        "进战过渡时间（秒）" or "速度拉远过渡（秒）" or "滑翔进入过渡（秒）" => DemoPart.Enter,
        "脱战过渡时间（秒）" or "速度收回过渡（秒）" or "滑翔退出过渡（秒）" => DemoPart.Exit,
        "飞行晃动强度" => DemoPart.Sway,
        "水平留白" or "横移幅度" => DemoPart.X,
        "回中时间" => DemoPart.Recovery,
        "垂直留白" => DemoPart.Y,
        "平飞时人物位置" => DemoPart.Vertical,
        "镜头前瞻强度" => DemoPart.Inertia,
        "机动额外拉远" => DemoPart.Distance,
        "构图过渡时间" => DemoPart.Recovery,
        "天气额外晃动强度" => DemoPart.Weather,
        "滑翔额外视场角" => DemoPart.Fov,
        "普通第三人称" or "第三人称强度" => DemoPart.ImmersiveThirdPerson,
        "越肩视角" or "越肩强度" => DemoPart.ImmersiveShoulder,
        "叠加技能镜头反馈" => DemoPart.ImmersiveSkills,
        "运动风格" => DemoPart.ImmersiveStyle,
        "响应柔和度" => DemoPart.ImmersiveSoftness,
        "主动转镜时减弱" => DemoPart.ImmersiveTurn,
        "战斗时减弱" => DemoPart.ImmersiveCombat,
        _ => DemoPart.All
    };
}
