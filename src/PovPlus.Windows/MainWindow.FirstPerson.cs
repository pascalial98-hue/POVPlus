using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace PovPlus.Windows;

public partial class MainWindow
{
    private const float Degrees = 180f / MathF.PI;
    private void FirstPersonView()
    {
        Card("画面", () =>
        {
            Tune("视野（FOV）", help: "以度数设置基础视野。");
            Tune("加速时的最大额外视场角",
                help: "步行和普通跑步保持原视场角。速行、慢跑、冲刺或快速骑乘时，视场角随实际速度拉宽。0° 关闭。");
            Tune("近裁剪距离（NearPlane）",
                help: "数值越小，近处衣服越完整；水雾等粒子可能穿过地形显示。此项只作用于第一人称。",
                accessory: () => { if (SettingsUi.IconButton("设为 0.001", "\uf078", SettingsUi.Both("设为 0.001"))) { Config.CameraNearPlane = .001f; Config.Save(); } });
        }, () => { Config.Setting_FOV = Factory.Setting_FOV; Config.FirstPersonSpeedFovDegrees = 0; Config.CameraNearPlane = NearPlanePatch.Default; });
        Card("视点偏移", () =>
        {
            Tune("左右偏移");
            Tune("上下偏移");
            Tune("前后偏移");
            Tune("额外倾斜");

        }, () => Config.SETTINGS_CameraOffsetX = Config.SETTINGS_CameraOffsetY = Config.SETTINGS_CameraOffsetZ = Config.CameraTiltOffset = 0, help: "十字是眼位。正面看左右和高度，侧面看前后；画框表示镜头倾斜。", demo: DemoGroup.Offset, headerAction: () =>
        {
            ImGui.BeginDisabled(!plugin.CanStartCalibration);
            if (SettingsUi.IconButton("重新校准", "\uf05b", SettingsUi.Both("重新校准"))) plugin.StartCalibration();
            ImGui.EndDisabled();
        });
    }

    private void FollowSettings()
    {
        Card("跟随头部旋转", () =>
        {
            var rowWidth = ImGui.GetContentRegionAvail().X;
            var stacked = rowWidth < 27 * SettingsUi.Em;
            if (!stacked)
            {
                if (!ImGui.BeginTable("##axes", 4, ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.NoSavedSettings)) return;
                ImGui.TableSetupColumn("##axis", ImGuiTableColumnFlags.WidthFixed, 2.8f * SettingsUi.Em);
                ImGui.TableSetupColumn("##active", ImGuiTableColumnFlags.WidthFixed, 2.2f * SettingsUi.Em);
                ImGui.TableSetupColumn("##weight"); ImGui.TableSetupColumn("##smoothing");
                ImGui.TableNextRow();
                foreach (var key in new[] { "方向", "启用", "关联度", "平滑" }) { ImGui.TableNextColumn(); SettingsUi.Note(SettingsUi.Text(key)); SettingsUi.Translation(key); }
            }
            Axis(stacked, rowWidth, "左右", "跟随左右转动", "左右关联度", "左右平滑", ref Config.YawEnabled, ref Config.HeadYawWeight, ref Config.Settings_YawSmoothing);
            Axis(stacked, rowWidth, "上下", "跟随上下转动", "上下关联度", "上下平滑", ref Config.PitchEnabled, ref Config.HeadPitchWeight, ref Config.Settings_PitchSmoothing);
            Axis(stacked, rowWidth, "侧倾", "跟随侧倾", "侧倾关联度", "侧倾平滑", ref Config.RollEnabled, ref Config.HeadRollWeight, ref Config.Settings_RollSmoothing);
            if (!stacked) ImGui.EndTable();
        }, () =>
        {
            Config.YawEnabled = Config.PitchEnabled = Config.RollEnabled = false;
            Config.HeadYawWeight = Config.HeadPitchWeight = Config.HeadRollWeight = 100;
            Config.Settings_YawSmoothing = Config.Settings_PitchSmoothing = Config.Settings_RollSmoothing = 60;
        }, "关联度控制转动幅度，平滑控制跟随速度。50% 表示头部转动 60°，镜头跟随约 30°；仍受转头限位约束。鼠标灵敏度不受关联度影响。", demo: DemoGroup.Follow);
        Card("身体姿态", () => { SettingsUi.Caption("静止时跟随躯干方向，移动时减弱持续前倾。"); Status(BodyRelativeLook.Status); },
            () => Config.FirstPersonBodyRelativeLook = false,
            "开启后，金线表示镜头正视方向。原地弯腰时它随身体朝下，跑动前倾时更接近平视。圆弧表示已启用的转头范围。",
            Config.FirstPersonBodyRelativeLook, () => { Config.FirstPersonBodyRelativeLook = !Config.FirstPersonBodyRelativeLook; Config.Save(); }, "视角与限位跟随身体姿态", demo: DemoGroup.BodyPose);
    }

    private void Axis(bool stacked, float rowWidth, string label, string toggle, string weightKey, string smoothKey, ref bool active, ref float weight, ref float smooth)
    {
        if (stacked)
        {
            var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
            SettingsUi.HighlightRow(label, rowWidth);
            SettingsUi.Label(label, hoverDemo);
            SettingsUi.SameLineAt(right - SettingsUi.Em * 2.05f);
            if (SettingsUi.Pill("###" + toggle, active, toggle)) { active = !active; Config.Save(); }
            ImGui.BeginDisabled(!active);
            StackedNumber("关联度", weightKey, ref weight, 100, 100, "%.0f%%");
            StackedNumber("平滑", smoothKey, ref smooth, 100, 60, "%.0f%%");
            ImGui.EndDisabled();
            ImGui.Spacing();
            return;
        }
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        SettingsUi.HighlightRow(label, rowWidth, tableRow: true);
        SettingsUi.Label(label, hoverDemo);
        ImGui.TableNextColumn();
        if (SettingsUi.Pill("###" + toggle, active, toggle)) { active = !active; Config.Save(); }
        ImGui.BeginDisabled(!active);
        ImGui.TableNextColumn();
        if (SettingsUi.Number(weightKey, ref weight, 0, 100, 100, "%.0f%%", ImGui.GetContentRegionAvail().X, hoverDemo)) Config.Save();
        ImGui.TableNextColumn();
        if (SettingsUi.Number(smoothKey, ref smooth, 0, 100, 60, "%.0f%%", ImGui.GetContentRegionAvail().X, hoverDemo)) Config.Save();
        ImGui.EndDisabled();
    }

    private void StackedNumber(string label, string key, ref float value, float max, float reset, string format)
    {
        var x = ImGui.GetCursorScreenPos().X;
        var width = ImGui.GetContentRegionAvail().X;
        var widest = label is "进入" or "退出" ? "进入" : "平滑";
        var labelWidth = Math.Max(3.5f * SettingsUi.Em, ImGui.CalcTextSize(SettingsUi.Text(widest)).X + SettingsUi.Sm);
        ImGui.AlignTextToFramePadding();
        SettingsUi.Note(SettingsUi.Text(label));
        if (!hoverDemo.Offer(key)) SettingsUi.Tip(SettingsUi.Both(key));
        if (width >= labelWidth + 9 * SettingsUi.Em) SettingsUi.SameLineAt(x + labelWidth);
        if (SettingsUi.Number(key, ref value, 0, max, reset, format, ImGui.GetContentRegionAvail().X, hoverDemo)) Config.Save();
    }

    private static bool Segment(string key, string left, string right, bool second)
    {
        ImGui.PushID(key);
        bool result = second;
        if (SettingsUi.Button(left, second ? SettingsUi.ButtonKind.Secondary : SettingsUi.ButtonKind.Primary)) result = false;
        ImGui.SameLine(0, SettingsUi.Xs);
        if (SettingsUi.Button(right, second ? SettingsUi.ButtonKind.Primary : SettingsUi.ButtonKind.Secondary)) result = true;
        ImGui.PopID();
        return result;
    }

    private void Controls()
    {
        Status(plugin.StationaryCameraStatus);
        Card("鼠标直控", () =>
        {
            Toggle("进入第一人称时默认直控", ref Config.FirstPersonMouseLookOnEntry);
            if (Config.FirstPersonMouseLookOnEntry)
            {
                SettingsUi.Row("呼出鼠标方式", () =>
                {
                    bool mode = Segment("##cursorMode", "按住", "切换", Config.FirstPersonCursorToggle);
                    if (mode != Config.FirstPersonCursorToggle) { Config.FirstPersonCursorToggle = mode; Config.Save(); }
                }, 10 * SettingsUi.Em);
            }
            else SettingsUi.Caption("每次进入第一人称时先保留鼠标指针。按下方快捷键切换直控，退出第一人称后重置。");
            SettingsUi.Row("录制快捷键", () =>
            {
                string caption = recordingKey ? SettingsUi.Text("等待按键…（Esc 取消）") : "[ " + MouseLookKeys.Name(Config.FirstPersonCursorKey, Config.FirstPersonCursorModifiers) + " ]";
                if (SettingsUi.Button("录制快捷键", caption: caption)) { recordingKey = true; keyRecorderArmed = false; pendingModifier = 0; }
                if (Config.FirstPersonCursorKey != MouseLookKeys.DefaultKey || Config.FirstPersonCursorModifiers != 0)
                {
                    ImGui.SameLine();
                    if (SettingsUi.IconButton("resetKey", SettingsUi.Undo, SettingsUi.Both("重置为 Alt"))) { recordingKey = false; Config.FirstPersonCursorKey = MouseLookKeys.DefaultKey; Config.FirstPersonCursorModifiers = 0; Config.Save(); }
                }
            }, 12 * SettingsUi.Em);
            if (recordingKey) RecordMouseLookKey();
            if (plugin.MouseLookStatus == L.T("设置窗口打开时，自动释放鼠标。")) SettingsUi.Caption("设置窗口打开时，自动释放鼠标。");
            else Status(plugin.MouseLookStatus);
        }, () =>
        {
            Config.FirstPersonMouseLook = false;
            Config.FirstPersonMouseLookOnEntry = true;
            Config.FirstPersonCursorToggle = false;
            Config.FirstPersonCursorKey = MouseLookKeys.DefaultKey;
            Config.FirstPersonCursorModifiers = 0;
            recordingKey = false;
        },
        "坐下、躺下及同类固定/循环动作期间，手柄右摇杆、普通右键和鼠标直控都只转镜头，避免转身打断动作。左摇杆和移动键仍可正常起身。",
        Config.FirstPersonMouseLook, () => { Config.FirstPersonMouseLook = !Config.FirstPersonMouseLook; recordingKey = false; Config.Save(); }, "第一人称下，移动鼠标直接转动视角");
        Card("转头范围", () =>
        {
            Tune("左右各");
            Tune("向上");
            Tune("向下");
            Toggle("接近边界时柔和减速", ref Config.FirstPersonSoftLimits);
            if (Config.FirstPersonSoftLimits) Tune("提前减速的角度");
        }, () => { Config.FirstPersonLimitLook = true; Config.FirstPersonYawDegrees = 80; Config.FirstPersonLookUpDegrees = 60; Config.FirstPersonLookDownDegrees = 75; Config.FirstPersonSoftLimits = true; Config.FirstPersonSoftZoneDegrees = 12; },
        "只在继续向外转头时减速，往回看不减速。角度上限仍然有效。", Config.FirstPersonLimitLook, () => { Config.FirstPersonLimitLook = !Config.FirstPersonLimitLook; Config.Save(); }, "限制转头角度", demo: DemoGroup.Limits);
        Card("限位探头", () =>
        {
            Tune("前伸幅度");
            Tune("侧伸幅度（左右共用）");
            Tune("伸展灵敏度");
            Tune("前伸时额外低头");
            Tune("侧伸时额外转头（左右各）");
            Status(FirstPersonLimits.LeanStatus);
        }, () => { Config.FirstPersonLookDownLean = true; Config.FirstPersonLeanForward = LookDownLean.DefaultForward; Config.FirstPersonLeanSide = LookDownLean.DefaultSide; Config.FirstPersonLeanSensitivity = BoundaryLookAxis.DefaultSensitivity; Config.FirstPersonLeanExtraDownDegrees = Config.FirstPersonLeanExtraSideDegrees = 10; },
        "顶到向下或左右上限后，继续拖动才伸展。位移直接跟随鼠标，停下保持，反向拖动先收回。伸展灵敏度只影响伸展和回收，正常转头速度不变；35% 时约需额外 43° 的拖动量伸到最大。",
        Config.FirstPersonLookDownLean, () => { Config.FirstPersonLookDownLean = !Config.FirstPersonLookDownLean; Config.Save(); }, "到达转头限制后，继续拖动来探头",
        Config.FirstPersonLimitLook ? null : "需开启转头角度限制。", () => jumpTo = "转头范围", demo: DemoGroup.Lean);
    }

    private void Appearance()
    {
        Card("头部显隐", () =>
        {
            Status(plugin.HeadHidingStatus);
            SettingsUi.Label("头部隐藏方式");
            var details = Segment("headMode", "保留完整头影", "保留发梢与耳部细节", !Config.FirstPersonFullHeadShadow);
            if (details == Config.FirstPersonFullHeadShadow) { Config.FirstPersonFullHeadShadow = !details; Config.Save(); }
            if (!details) Status(plugin.HeadShadowStatus);
            Toggle("进入时，镜头接近后再隐藏", ref Config.FirstPersonDelayHeadHide);
            if (Config.FirstPersonDelayHeadHide) HeadDistances();
            else Tune("退出恢复距离");
        }, () => { Config.FirstPersonHideHead = Config.FirstPersonFullHeadShadow = Config.FirstPersonDelayHeadHide = true; Config.FirstPersonHeadHideDistance = .25f; Config.FirstPersonHeadShowDistance = .35f; },
        "请在游戏中开启自身阴影。主画面会隐藏整张脸、头发和头饰，影子保留完整轮廓。脸部模型自带的颈部也会一并隐藏。独立兔耳按模型识别，部分改模仍可能遮挡视线。",
        Config.FirstPersonHideHead, () => { Config.FirstPersonHideHead = !Config.FirstPersonHideHead; Config.Save(); }, "隐藏自己的头部");
        if (!Config.FirstPersonFullHeadShadow) Card("保留发梢与耳部细节", () =>
        {
            Toggle("保留远离镜头的发梢", ref Config.FirstPersonPreserveHair);
            Toggle("保留远离镜头的耳部及关联饰物", ref Config.FirstPersonPreserveEars);
            if (Config.FirstPersonPreserveHair || Config.FirstPersonPreserveEars)
                Tune("镜头周围的隐藏范围");
        }, () => { Config.FirstPersonPreserveHair = Config.FirstPersonPreserveEars = false; Config.FirstPersonDetailHideRadius = .25f; },
        blocked: Config.FirstPersonHideHead ? null : "需开启隐藏自己的头部。", jump: () => jumpTo = "头部显隐");
        Card("近处物件", () => { SettingsUi.Caption("保留近镜头的其他角色与物件"); Status(plugin.NearObjectsStatus); },
            () => Config.FirstPersonKeepNearObjects = false,
            "第一人称下，贴近镜头的角色和物件仍可见。仅对游戏按距离整体隐藏的对象生效，部分静态场景、未加载的物体及模型背面仍可能不可见。",
            Config.FirstPersonKeepNearObjects, () => { Config.FirstPersonKeepNearObjects = !Config.FirstPersonKeepNearObjects; Config.Save(); }, "保留近镜头的其他角色与物件");
        Card("近处自身特效", () =>
        {
            Tune("减弱范围");
            Tune("贴近时保留强度");
            Status(plugin.VfxStatus);
        }, () => { Config.FirstPersonReduceSelfVfx = false; Config.FirstPersonVfxRadius = 1.2f; Config.FirstPersonVfxOpacity = .25f; },
        "0.25 表示最贴近时保留四分之一强度。仅处理施放者和目标均为自己的可识别效果，按整个效果的位置判断远近；部分武器光效可能不在此范围。",
        Config.FirstPersonReduceSelfVfx, () => { Config.FirstPersonReduceSelfVfx = !Config.FirstPersonReduceSelfVfx; Config.Save(); }, "减弱贴近镜头的自身特效");
    }

    private bool draggingShowDistance;
    private void HeadDistances()
    {
        var changed = SettingsUi.RangeTrack("##headDistances", .05f, 1f,
            ref Config.FirstPersonHeadHideDistance, ref Config.FirstPersonHeadShowDistance,
            ref draggingShowDistance, firstMax: .75f, secondMin: .2f) != 0;
        if (ImGui.BeginTable("##headBounds", 2, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoSavedSettings))
        {
            ImGui.TableNextColumn();
            changed |= BoundInput("进入隐藏距离", ref Config.FirstPersonHeadHideDistance, .25f, .05f, .75f);
            ImGui.TableNextColumn();
            changed |= BoundInput("退出恢复距离", ref Config.FirstPersonHeadShowDistance, .35f, .2f, 1f);
            ImGui.EndTable();
        }
        if (changed) Config.Save();
    }
}
