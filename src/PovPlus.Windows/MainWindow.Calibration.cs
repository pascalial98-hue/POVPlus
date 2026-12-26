using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;

namespace PovPlus.Windows;

public partial class MainWindow
{
    private readonly CalibrationState calibration = new();
    private ISharedImmediateTexture? artwork;
    private bool artworkFailed;
    private bool frameValid, pointVisible, returnToSettings;
    private CalibrationFrame frame;
    private nint calibrationActor, calibrationCamera;
    internal bool CalibrationActive => calibration.Active;

    internal void BeginCalibration(nint actor, nint camera)
    {
        if (!calibration.Begin(new Vector3(Config.SETTINGS_CameraOffsetX, Config.SETTINGS_CameraOffsetY, Config.SETTINGS_CameraOffsetZ))) return;
        returnToSettings = IsOpen;
        quickMode = quickFolded = false;
        FinishGuideEdit();
        calibrationActor = actor;
        calibrationCamera = camera;
        frameValid = pointVisible = false;
        FinishFramingEdit();
        recordingKey = cameraSelected = false;
        presetFiles.Reset();
    }

    internal bool CalibrationMatches(nint actor, nint camera) => calibrationActor == actor && calibrationCamera == camera;

    internal void EndCalibration(bool save, bool keepSettingsOpen = false)
    {
        if (!CalibrationActive) return;
        var result = calibration.End(save);
        if (!returnToSettings && !keepSettingsOpen) IsOpen = false;
        frameValid = pointVisible = false;
        calibrationActor = calibrationCamera = 0;
        if (result is not { } value) return;
        Config.SETTINGS_CameraOffsetX = value.X;
        Config.SETTINGS_CameraOffsetY = value.Y;
        Config.SETTINGS_CameraOffsetZ = value.Z;
        Config.Save();
    }

    // Independent of the old third-person binding/debug settings: read the
    // actual head pose each draw, using exactly the first-person offset math.
    internal void DrawCalibrationMarker()
    {
        frameValid = pointVisible = false;
        if (!plugin.CalibrationEnvironmentReady) return;
        frameValid = CalibrationViewpoint.TryRead(calibration.Draft, out frame);
        if (!frameValid || !Service.GameGui.WorldToScreen(frame.Position, out var point)) return;
        pointVisible = true;
        var draw = ImGui.GetBackgroundDrawList();
        var scale = ImGuiHelpers.GlobalScale;
        Axis(frame.Right, 0xff7e7eff);
        Axis(frame.Up, 0xff8ae4a2);
        Axis(frame.Forward, 0xffffba7e);
        draw.AddCircle(point, 9 * scale, 0xcc101010, 32, 5 * scale);
        draw.AddCircle(point, 9 * scale, 0xffffdf65, 32, 2 * scale);
        draw.AddLine(point - new Vector2(14 * scale, 0), point + new Vector2(14 * scale, 0), 0xffffdf65, 2 * scale);
        draw.AddLine(point - new Vector2(0, 14 * scale), point + new Vector2(0, 14 * scale), 0xffffdf65, 2 * scale);
        var label = L.T("视点", inline: true);
        var textPos = point + new Vector2(18, -9) * scale;
        draw.AddText(textPos + Vector2.One * scale, 0xff101010, label);
        draw.AddText(textPos, 0xffffdf65, label);
        void Axis(Vector3 direction, uint colour)
        {
            if (Service.GameGui.WorldToScreen(frame.Position + direction, out var end))
                draw.AddLine(point, end, colour, 2 * scale);
        }
    }

    private void DrawCalibrationPage()
    {
        // Keep confirmation accessible even at the settings window's minimum height.
        var footer = ImGui.GetFrameHeightWithSpacing() + SettingsUi.Sm;
        if (ImGui.BeginChild("##calibrationBody", new Vector2(0, -footer), false))
        {
            SettingsUi.Card("对齐鼻梁", () =>
            {
                SettingsUi.Label("把青色十字移到两眼之间的鼻梁处。");
                DrawCalibrationDiagram();
                SettingsUi.Caption("左键拖动绕看角色，滚轮缩放。可把这个窗口拖到一旁，露出脸部。");
            }, help: "先从正面调左右和上下，再从侧面调前后：视点贴近鼻梁表面，不要放在鼻尖或头部深处。");

            const string help = "拖动数值可调整，Ctrl+点击可直接输入；－/＋ 每次微调 0.001。";
            hoverDemo.Bind(DemoGroup.Offset, false, help);
            SettingsUi.Card("视点偏移", () =>
            {
                CalibrationAxis("左右偏移", ref calibration.Draft.X);
                CalibrationAxis("上下偏移", ref calibration.Draft.Y);
                CalibrationAxis("前后偏移", ref calibration.Draft.Z);
                if (!frameValid) SettingsUi.Caption("正在等待角色头部加载，暂时无法显示视点。");
                else if (!pointVisible) SettingsUi.Caption("视点不在画面内，请转动或拉远镜头，或将偏移归零。");
            }, reset: () => calibration.Draft = Vector3.Zero, help: help);
            hoverDemo.Bind(DemoGroup.None, false, null);
            SettingsUi.Caption("离开此页会放弃未保存的偏移。保存后可用游戏的视角切换键进入第一人称。");
        }
        ImGui.EndChild();
        ImGui.BeginDisabled(!frameValid);
        if (SettingsUi.Button("保存并完成", SettingsUi.ButtonKind.Primary)) EndCalibration(true);
        ImGui.EndDisabled();
        ImGui.SameLine();
        if (SettingsUi.Button("取消本次调整")) EndCalibration(false);
    }

    private void CalibrationAxis(string key, ref float value)
    {
        var draft = value;
        ImGui.PushID(key);
        SettingsUi.Row(key, () =>
        {
            var stepWidth = ImGui.GetFrameHeight();
            var gap = SettingsUi.Xs;
            SettingsUi.Number(key, ref draft, -1, 1, 0, "%.3f m", ImGui.GetContentRegionAvail().X - 2 * (stepWidth + gap), hoverDemo, dragSpeed: .001f);
            ImGui.SameLine(0, gap);
            if (ImGui.Button("-##minus", new Vector2(stepWidth, 0))) draft -= .001f;
            SettingsUi.Tip("−0.001 m");
            ImGui.SameLine(0, gap);
            if (ImGui.Button("+##plus", new Vector2(stepWidth, 0))) draft += .001f;
            SettingsUi.Tip("+0.001 m");
        }, ImGui.GetContentRegionAvail().X * .59f, demo: hoverDemo);
        ImGui.PopID();
        value = CalibrationState.Offset(draft);
    }

    private void DrawCalibrationDiagram()
    {
        // Shared, assembly-embedded artwork: no network or per-frame decoding.
        // Dalamud owns this shared texture and releases unused resources.
        if (artwork == null && !artworkFailed)
        {
            try { artwork = Service.TextureProvider.GetFromManifestResource(typeof(Plugin).Assembly, "PovPlus.Assets.calibration-heads.png"); }
            catch (Exception ex) { artworkFailed = true; Service.Log.Warning(ex, "POV+ calibration artwork unavailable."); }
        }
        // Obtain only a frame-scoped wrap; do not retain or dispose a shared wrap.
        var texture = artwork?.GetWrapOrDefault();
        if (texture == null)
        {
            SettingsUi.Caption("示意图正在加载或暂不可用；仍可按文字说明调整实时视点。");
            return;
        }
        var em = SettingsUi.Em;
        var origin = ImGui.GetCursorScreenPos();
        var gap = SettingsUi.Sm;
        var width = (ImGui.GetContentRegionAvail().X - gap) / 2;
        var height = Math.Min(8 * em, width * .76f);
        var tile = new Vector2(width, height);
        var draw = ImGui.GetWindowDrawList();
        const uint marker = 0xffffdf65;
        for (int panel = 0; panel < 2; panel++)
        {
            var at = origin + new Vector2(panel * (width + gap), 0);
            var nose = new Vector2(panel == 0 ? .523f : .797f, .433f);
            // The atlas contains two square portraits. Crop each around its nose
            // root without stretching it, then project that same UV for the ring.
            var span = new Vector2(.83f, .83f * height / width);
            var uv = Vector2.Clamp(nose - span * .5f, Vector2.Zero, Vector2.One - span);
            var atlasUv = new Vector2((panel + uv.X) * .5f, uv.Y);
            draw.AddImageRounded(texture.Handle, at, at + tile, atlasUv, atlasUv + new Vector2(span.X * .5f, span.Y),
                0xffffffff, .4f * em);
            draw.AddRect(at, at + tile, SettingsTheme.Edge, .4f * em);
            var target = at + (nose - uv) / span * tile;
            var radius = em * .43f;
            draw.AddLine(new Vector2(at.X + gap, target.Y), new Vector2(at.X + width - gap, target.Y), 0x58ffdf65);
            draw.AddCircleFilled(target, radius + 2, 0x991b1916);
            draw.AddCircle(target, radius, marker, 28, em * .10f);
            draw.AddCircleFilled(target, em * .10f, marker);
            draw.AddLine(target - Vector2.UnitX * (radius + gap), target + Vector2.UnitX * (radius + gap), marker);
            draw.AddLine(target - Vector2.UnitY * (radius + gap), target + Vector2.UnitY * (radius + gap), marker);
            var title = SettingsUi.Text(panel == 0 ? "正面：两眼之间" : "侧面：鼻梁表面");
            var label = at + new Vector2(gap, height - em - gap);
            draw.AddRectFilled(label - new Vector2(.25f * em), label + ImGui.CalcTextSize(title) + new Vector2(.25f * em), SettingsTheme.Overlay, .2f * em);
            draw.AddText(label, SettingsTheme.Paper, title);
        }
        ImGui.Dummy(new Vector2(2 * width + gap, height));
    }
}
