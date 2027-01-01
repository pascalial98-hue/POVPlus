using System;
using Dalamud.Bindings.ImGui;

namespace PovPlus.Windows;

public partial class MainWindow
{
    private void ImmersivePage()
    {
        var skillsEnabled = ImmersiveMotionRouter.NormalizeMode(Config.ImmersiveMode) == ImmersiveAlgorithmMode.BasePlusBlm;
        Card("生效视角", () =>
        {
            SettingsUi.Caption(Config.ImmersiveThirdPersonEnabled || Config.ImmersiveShoulderEnabled
                ? "镜头随步伐起伏、俯仰和侧倾。骑乘时暂停。"
                : "开启下方任一视角，步态和动作反馈才会生效。");
            Toggle("普通第三人称", ref Config.ImmersiveThirdPersonEnabled);
            Toggle("越肩视角", ref Config.ImmersiveShoulderEnabled);
            if (Config.Setting_FirstPersonOnly && Config.ImmersiveThirdPersonEnabled)
            {
                Status(L.T("已开启旧版第三人称硬绑定，普通第三人称沉浸式运动将自动让位。"));
                if (SettingsUi.Button("关闭第三人称视点绑定"))
                {
                    Config.Setting_FirstPersonOnly = false;
                    Config.Save();
                }
            }
            if (plugin.Shoulder?.ImmersiveMotionFailed == true)
                Status(L.T("沉浸式镜头已暂停。请关闭两种视角的沉浸效果后重新开启。"));
            else if (skillsEnabled && plugin.Shoulder?.ActionSignalsFailed == true)
                Status(L.T("战斗反馈采集已暂停，基础动作仍生效。重新开启技能反馈可重试。"));
        }, () =>
        {
            Config.ImmersiveThirdPersonEnabled = Factory.ImmersiveThirdPersonEnabled;
            Config.ImmersiveShoulderEnabled = Factory.ImmersiveShoulderEnabled;
        }, "普通第三人称与步行越肩可分别启用。镜头跟随角色实际步伐，停下后恢复平稳，不改变移动方向。",
        demo: DemoGroup.Immersive);

        Card("步态与强度", () =>
        {
            SettingsUi.Caption("每种风格单独保存两种视角的强度。");
            var width = ImGui.GetContentRegionAvail().X;
            var minButton = Math.Max(ImGui.CalcTextSize(SettingsUi.Text("轻柔")).X,
                Math.Max(ImGui.CalcTextSize(SettingsUi.Text("自然")).X, ImGui.CalcTextSize(SettingsUi.Text("强烈")).X))
                + ImGui.GetStyle().FramePadding.X * 2;
            var segmentWidth = Math.Max(minButton * 3 + SettingsUi.Xs * 2, width * .54f);
            if (segmentWidth > width * .59f)
            {
                SettingsUi.Label("运动风格", hoverDemo);
                StyleSegment(width);
            }
            else SettingsUi.Row("运动风格", () => StyleSegment(segmentWidth), segmentWidth, demo: hoverDemo);
            Tune("第三人称强度");
            Tune("越肩强度");
            Tune("响应柔和度", help: "数值越小越贴合动作细节，数值越大越平滑柔和。");
        }, Config.ResetImmersiveStyleDefaults,
        "每种风格分别记住两种视角的强度。柔和度由所有风格共用。重置本组会恢复所有风格的默认强度。",
        demo: DemoGroup.Immersive);

        Card("动作反馈", () =>
        {
            if (Toggle("叠加技能镜头反馈", ref skillsEnabled,
                "开启后，普攻与 PvE 技能会带动镜头。关闭后仅保留步态、跳跃和落地等基础动作反馈。", save: false))
            {
                Config.ImmersiveMode = skillsEnabled
                    ? ImmersiveAlgorithmMode.BasePlusBlm
                    : ImmersiveAlgorithmMode.BaseOnly;
                Config.Save();
            }
            Toggle("主动转镜时减弱", ref Config.ImmersiveAttenuateOnTurn,
                "转动镜头时自动减弱沉浸式位移，避免转镜发晃。");
            Toggle("战斗时减弱", ref Config.ImmersiveAttenuateInCombat,
                "进入战斗后自动降低沉浸式位移幅度，保证视野稳定。");
        }, () =>
        {
            Config.ImmersiveMode = Factory.ImmersiveMode;
            Config.ImmersiveAttenuateOnTurn = Factory.ImmersiveAttenuateOnTurn;
            Config.ImmersiveAttenuateInCombat = Factory.ImmersiveAttenuateInCombat;
        }, "两种视角共用这些设置。只想保留步态和跳跃时，可以关闭技能反馈。",
        demo: DemoGroup.Immersive);
    }

    private void StyleSegment(float width)
    {
        float step = (width - SettingsUi.Xs * 2) / 3;
        void Style(string key, ImmersiveMotionStyle style)
        {
            bool selected = Config.ImmersiveStyle == style;
            if (SettingsUi.Button(key, selected ? SettingsUi.ButtonKind.Primary : SettingsUi.ButtonKind.Secondary,
                width: step) && !selected)
            {
                Config.SelectImmersiveStyle(style);
                Config.Save();
            }
            hoverDemo.Offer("运动风格");
        }

        ImGui.PushID("##immersiveStyle");
        Style("轻柔", ImmersiveMotionStyle.Gentle);
        ImGui.SameLine(0, SettingsUi.Xs);
        Style("自然", ImmersiveMotionStyle.Natural);
        ImGui.SameLine(0, SettingsUi.Xs);
        Style("强烈", ImmersiveMotionStyle.Strong);
        ImGui.PopID();
    }
}
