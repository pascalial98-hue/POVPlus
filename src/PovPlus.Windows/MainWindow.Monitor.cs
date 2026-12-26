using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace PovPlus.Windows;

public partial class MainWindow
{
    private Configuration PreviewBaseline;
    private ushort baselineMount;
    private string baselineScene;
    private int guideHandle;
    private Vector2 handleOrigin, valueOrigin, subjectOrigin;
    private MountProfile guideProfile;
    private bool guideDirty;

    private void CapturePreview()
    {
        if (baselineScene == studioScene && baselineMount == Config.Mounts.Id && PreviewBaseline != null) return;
        // Only copy the camera settings, never the entire user's preset or mount library.
        PreviewBaseline = CameraPresets.Capture(Config).ToObject<Configuration>()!;
        baselineMount = Config.Mounts.Id;
        if (baselineMount != 0)
        {
            PreviewBaseline.Mounts.Saved[baselineMount] = Config.Mounts.Current.Copy();
            PreviewBaseline.Mounts.Select(true, baselineMount);
        }
        baselineScene = studioScene;
        compareDefaults = false;
    }

    private void FinishGuideEdit()
    {
        guideHandle = 0;
        guideProfile = null;
        if (!guideDirty) return;
        guideDirty = false;
        Config.Save();
    }

    private void DrawMonitor(bool strip)
    {
        var em = SettingsUi.Em;
        float w = ImGui.GetContentRegionAvail().X;
        float gap = SettingsUi.Xs;
        var first = IsFirst(studioScene);
        bool frame = studioScene is "mounted" or "walk";
        bool film = studioScene == "film";
        bool outside = outsideCamera && !first;
        bool mounted = page == Page.Mounted;
        CapturePreview();
        ReadOptics();
        bool editable = !compareDefaults && !(mounted && Config.Mounts.Pending);
        if (guideHandle != 0 && (!editable || outside || !ReferenceEquals(guideProfile, Config.Mounts.Current)))
            FinishGuideEdit();
        if (!first)
        {
            var half = (w - gap) / 2;
            if (Choice("lens", "镜头视角", !outside, half, "\uf030")) { outsideCamera = false; FinishFramingEdit(); }
            ImGui.SameLine(0, gap);
            if (Choice("rig", "外部视角", outside, half, "\uf1b2")) { outsideCamera = true; FinishGuideEdit(); }
        }
        else
        {
            SettingsUi.Label("视点模拟");
            ImGui.SameLine(0, SettingsUi.Sm);
            SettingsUi.Caption(SceneName(studioScene));
        }

        if (!paused && guideHandle == 0 && !orbiting && dragAxis < 0)
            previewTime = (previewTime + Math.Clamp(ImGui.GetIO().DeltaTime, 0f, .08f)) % 12;
        float time = previewTime;
        var remaining = ImGui.GetContentRegionAvail().Y;
        float dy = ImGui.GetStyle().ItemSpacing.Y;
        var barHeight = 2 * ImGui.GetFrameHeight() + em + 4 * dy + (strip ? em * 3.9f + dy : 0);
        bool tiny = remaining - barHeight < 7 * em;
        if (tiny) barHeight -= em + ImGui.GetFrameHeight() + 2 * dy;
        var size = new Vector2(w, Math.Max(em * 3, remaining - barHeight));
        var p = ImGui.GetCursorScreenPos();
        var draw = ImGui.GetWindowDrawList();
        if (outside)
        {
            DrawStudioRig(studioScene, time, compareDefaults, !hideGuides, size);
        }
        else
        {
            ImGui.PushID(studioScene);
            ImGui.PushID(mounted ? Config.Mounts.Id : -1);
            ImGui.InvisibleButton("##studioCanvas", size);
            ImGui.PopID();
            ImGui.PopID();
            if (ImGui.IsItemVisible())
            {
                var cfg = compareDefaults ? PreviewBaseline : Config;
                var route = compareDefaults ? beforeRoute : previewRoute;
                FirstPersonPreview? eye = null;
                PreviewFrame pose;
                if (first)
                {
                    eye = FirstPersonPreview.At(cfg,studioScene,time,optics.BaseFov);
                    // An independent inspection camera shows the head and its frustum.
                    var target = new Vector3(0,1.19f,-.24f);
                    var distance = studioScene == "appearance" ? Math.Max(3.15f,cfg.WalkingShoulder.Distance*1.85f) : 3.15f;
                    if (studioScene == "appearance") target.Z += distance * .195f;
                    var observer = target + Vector3.Normalize(new Vector3(1,.27f,.43f)) * distance;
                    pose = new(observer,target,Vector3.UnitY,Quaternion.Identity,.78f,optics.Aspect,
                        0,Vector3.Zero,0,0,0,0);
                }
                else pose = PreviewAt(studioScene,time);
                var view = first ? size : LensPreview.Fit(size, pose.Aspect);
                var min = p + (size-view) * .5f;
                var camera = new PreviewCamera(pose,min,view,.025f);
                draw.AddRectFilled(p,p+size,SettingsTheme.Navigation,4);
                draw.PushClipRect(min, min + view, true);
                LensPreview.Draw(draw, camera, cfg, studioScene, time, pose, route, optics.BaseFov,
                    optics.Pitch, !hideGuides, eye);
                if (!hideGuides && (frame || (film && cfg.Mounts.Current.ShoulderFlightFramingEnabled)))
                    Guides(camera, min, view, film, editable && (!film || Config.Mounts.Current.ShoulderFlightFramingEnabled));
                draw.PopClipRect();
                draw.AddRect(min,min+view,SettingsTheme.Edge);
                var fov = (eye?.Fov ?? pose.Fov) * 180 / MathF.PI;
                var lensLabel = first ? $"FOV {fov:F1}°   {eye.Value.Near:F3} m"
                    : $"FOV {fov:F1}°   {Vector3.Distance(pose.Target,pose.Eye):F2} m";
                var metrics = ImGui.CalcTextSize(lensLabel);
                if (size.X > metrics.X + 10 * em)
                {
                    var pos = p + new Vector2(size.X - metrics.X - em, .8f * em);
                    draw.AddRectFilled(pos - new Vector2(.45f,.25f)*em,
                        pos + metrics + new Vector2(.45f,.25f)*em,SettingsTheme.Overlay,4);
                    draw.AddText(pos, SettingsTheme.Paper, lensLabel);
                }
                if (!first && min.Y-p.Y > 1.55f*em)
                {
                    bool sampled = optics.Valid && (studioScene != "third" || (optics.ThirdDistance > 0 && optics.ThirdFov > 0));
                    var source = SettingsUi.Text(sampled ? "游戏镜头参数" : "示例镜头参数");
                    var info = $"{source}    {pose.Aspect:F2} : 1    {SettingsUi.Text("俯仰")} {optics.Pitch * 180 / MathF.PI:F1}°";
                    var width = ImGui.CalcTextSize(info).X;
                    if (width < size.X - em)
                        draw.AddText(p + new Vector2((size.X-width)*.5f,size.Y-1.34f*em),SettingsTheme.Muted,info);
                }
            }
        }
        var badge = SettingsUi.Text(compareDefaults ? "调整前" : "模拟预览");
        var label = p + new Vector2(.55f * em);
        draw.AddRectFilled(label, label + ImGui.CalcTextSize(badge) + new Vector2(em, em * .5f), SettingsTheme.Overlay, 4);
        draw.AddText(label + new Vector2(.5f, .25f) * em, compareDefaults ? SettingsTheme.Gold : SettingsTheme.Paper, badge);
        draw.AddRect(p, p + size, SettingsTheme.Edge, 3);
        if (!tiny)
        {
            var hint = compareDefaults ? "仅预览调整前的效果" :
                outside ? frame ? "拖相机调肩位和高度 · 点选出轴 · 拖空白旋转" : "拖动旋转 · 双击复位" :
                film && !Config.Mounts.Current.ShoulderFlightFramingEnabled ? "电影镜头已关闭，当前为普通飞行构图" :
                !hideGuides && film ? "金线调平飞位置，蓝框调留白" :
                !hideGuides && frame ? "拖动十字调整肩位和高度" :
                studioScene == "glide" ? "第 1–6 秒滑翔，随后恢复" : "模拟示意，以游戏画面为准";
            var msg = SettingsUi.Text(hint);
            draw.AddText(ImGui.GetCursorScreenPos(), SettingsTheme.Muted, msg);
            ImGui.Dummy(new Vector2(w, em));
            if (ImGui.IsItemHovered()) SettingsUi.Tip(SettingsUi.Both(hint));
            ImGui.SetNextItemWidth(w);
            if (ImGui.SliderFloat("##scrub", ref previewTime, 0, 12, "%.1f s", ImGuiSliderFlags.NoInput))
                paused = true;
            SettingsUi.Tip(SettingsUi.Both("拖动时间轴暂停预览"));
        }
        if (Tool("play", paused ? "\uf04b" : "\uf04c", paused ? "播放" : "暂停", paused)) paused = !paused;
        ImGui.SameLine(0, gap);
        if (Tool("restart", "\uf01e", "重新播放")) { previewTime = 0; paused = false; }
        ImGui.SameLine(0, gap);
        if (Tool("grid", "\uf00a", "显示辅助线", !hideGuides)) hideGuides = !hideGuides;
        if (outside)
        {
            ImGui.SameLine(0, gap);
            if (Tool("resetOrbit", "\uf05b", "复位观察角度")) ResetRigOrbit();
        }
        if (frame)
        {
            ImGui.SameLine(0, gap);
            ImGui.BeginDisabled(!editable);
            if (Tool("mirror", SettingsUi.Mirror, "左右肩镜像"))
            {
                var profile = mounted ? Config.Mounts.Current.MountedShoulder : Config.WalkingShoulder;
                profile.Side = -profile.Side; Config.Save();
            }
            ImGui.EndDisabled();
        }
        ImGui.SameLine(0, gap);
        var endWidth = Math.Max(em * 2, ImGui.GetContentRegionAvail().X);
        if (Choice("compare", compareDefaults ? "查看当前" : "对比调整前", compareDefaults,
            endWidth, "\uf24d")) compareDefaults = !compareDefaults;
    }

    private void Guides(PreviewCamera camera, Vector2 p, Vector2 size, bool flight, bool editable)
    {
        var d = ImGui.GetWindowDrawList();
        var e = SettingsUi.Em;
        var current = compareDefaults ? PreviewBaseline : Config;
        var m = current.Mounts.Current;
        bool mount = page == Page.Mounted;
        var profile = mount ? m.MountedShoulder : current.WalkingShoulder;
        var mouse = ImGui.GetMousePos();
        var center = p + size * .5f;
        float level = m.ShoulderFlightLevelPercent * .01f;
        var line = p.Y + level * size.Y;
        var h = m.ShoulderFlightHorizontalPercent * size.X * .01f;
        // A dive can cross the reticle, while a climb must leave space for the mount.
        // Show the solver's two distinct endpoints instead of a symmetric rectangle.
        var top = center.Y + ShoulderFlightFraming.Composition(-Vector2.UnitY,m.FlightComposition).Y * size.Y;
        var bottom = center.Y + ShoulderFlightFraming.Composition(Vector2.UnitY,m.FlightComposition).Y * size.Y;
        var v = line-top;
        float xRange = mount ? ShoulderRig.RidingSideLimit : 1;
        float yMin = mount ? ShoulderRig.RidingMinHeight : -.6f;
        float yMax = mount ? ShoulderRig.RidingMaxHeight : .8f;
        Vector2 a = new(p.X + 1.8f * e, line);
        Vector2 b = new(center.X + h, line);
        Vector2 c = new(center.X,top);
        if (v < e * 1.4f && h < e * 1.6f) { b.X += e; c.Y -= e; }
        var subject = camera.Project(new Vector3(0,mount ? 2.12f : 1.55f,0));
        var inset = Vector2.Min(size*.35f,new Vector2(e));
        var cross = Vector2.Clamp(subject,p+inset,p+size-inset);
        bool over = editable && ImGui.IsItemHovered() && ImGui.IsMouseHoveringRect(p,p+size);
        int hot = !over ? 0 : flight ?
            Vector2.Distance(mouse, b) < e ? 2 : Vector2.Distance(mouse, c) < e ? 3 :
            Math.Abs(mouse.Y - line) < .72f * e ? 1 : 0 : 4;
        if (hot != 0 && ImGui.IsItemActivated())
        {
            guideHandle = hot; handleOrigin = mouse; subjectOrigin = subject; guideProfile = Config.Mounts.Current;
            valueOrigin = hot == 4 ? new(profile.Side, profile.Height) :
                new(hot == 1 ? m.ShoulderFlightLevelPercent : hot == 2 ? m.ShoulderFlightHorizontalPercent : m.ShoulderFlightVerticalPercent, 0);
        }
        if (guideHandle != 0 && ImGui.IsItemActive() && editable)
        {
            Vector2 delta = (mouse - handleOrigin) / size;
            void Edit(ref float val, float next)
            {
                if (!float.IsFinite(next) || next == val) return;
                val = next; guideDirty = true;
            }
            switch (guideHandle)
            {
                case 1: Edit(ref m.ShoulderFlightLevelPercent, Math.Clamp(valueOrigin.X + delta.Y * 100,
                    ShoulderFlightFraming.MinLevel, ShoulderFlightFraming.MaxLevel)); break;
                case 2: Edit(ref m.ShoulderFlightHorizontalPercent, Math.Clamp(valueOrigin.X + delta.X * 100, 0, ShoulderFlightFraming.MaxPercent)); break;
                case 3:
                    // Invert the dive endpoint, including the additional range above centre.
                    var extra = Math.Max(0,m.ShoulderFlightLevelPercent-50);
                    var range = valueOrigin.X + extra*Math.Min(1,valueOrigin.X/14f) - delta.Y*100;
                    float value = range < 14+extra ? range/(1+extra/14) : range-extra;
                    Edit(ref m.ShoulderFlightVerticalPercent, delta.Y==0 ? valueOrigin.X :
                        Math.Clamp(value,0,ShoulderFlightFraming.MaxPercent));
                    break;
                case 4:
                    // Intersect the dragged subject ray with the original XY plane.
                    // Account for the depth change when moving vertically at a steep pitch.
                    var ray = camera.Ray(subjectOrigin + mouse - handleOrigin);
                    if (mouse == handleOrigin) {
                        Edit(ref profile.Side,valueOrigin.X);
                        Edit(ref profile.Height,valueOrigin.Y);
                    }
                    else if (Math.Abs(ray.Z) > .0001f)
                    {
                        float z = Vector3.Distance(camera.Eye, new Vector3(profile.Side,
                            (mount ? 2.12f : 1.55f)+profile.Height,0));
                        var shift = z*(camera.Forward - ray*(camera.Forward.Z/ray.Z));
                        Edit(ref profile.Side,Math.Clamp(shift.X,-xRange,xRange));
                        Edit(ref profile.Height,Math.Clamp(shift.Y,yMin,yMax));
                    }
                    break;
            }
        }
        if (hot != 0 || guideHandle != 0) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeAll);
        void Grab(Vector2 pos, bool vertical)
        {
            var half = (vertical ? new Vector2(.85f, .61f) : new Vector2(.61f, .85f)) * e;
            d.AddRectFilled(pos - half, pos + half, SettingsTheme.Lens, 4);
            var dir = vertical ? Vector2.UnitY : Vector2.UnitX;
            var side = new Vector2(-dir.Y,dir.X);
            for (int sign = -1; sign <= 1; sign += 2)
                d.AddTriangleFilled(pos + dir * (sign * .39f * e), pos + (side * .22f + dir * sign * .07f) * e,
                    pos + (-side * .22f + dir * sign * .07f) * e, SettingsTheme.Navigation);
        }
        if (flight)
        {
            var corners = new Vector2(center.X, (top+bottom)*.5f);
            var r = new Vector2(h, (bottom-top)*.5f);
            d.AddRectFilled(corners - r, corners + r, 0x1edcc660);
            d.AddRect(corners - r, corners + r, SettingsTheme.Lens, 0, ImDrawFlags.None, 1.5f);
            d.AddLine(new(p.X, line), new(p.X + size.X, line), SettingsTheme.Gold, 1.5f);
            d.AddRectFilled(a - e * new Vector2(1.6f,.7f), a + e * new Vector2(1.6f,.7f), SettingsTheme.Gold, 4);
            var text = $"{level * 100:0}%";
            d.AddText(a - ImGui.CalcTextSize(text) / 2, SettingsTheme.Navigation, text);
            if (editable) { Grab(b, false); Grab(c, true); }
        }
        else if (editable)
        {
            d.AddCircleFilled(cross, e, SettingsTheme.Overlay, 22);
            d.AddCircle(cross, e, SettingsTheme.Gold, 22, 1.4f);
            d.AddLine(cross - Vector2.UnitX * e * .6f, cross + Vector2.UnitX * e * .6f, SettingsTheme.Gold, 2);
            d.AddLine(cross - Vector2.UnitY * e * .6f, cross + Vector2.UnitY * e * .6f, SettingsTheme.Gold, 2);
        }
    }

    private void FlightStrip()
    {
        var gap = SettingsUi.Sm;
        var width = (ImGui.GetContentRegionAvail().X - 2 * gap) / 3;
        var size = new Vector2(width, 3.9f * SettingsUi.Em);
        var d = ImGui.GetWindowDrawList();
        for (int i = 0; i < AirScenes.Length; i++)
        {
            if (i != 0) ImGui.SameLine(0, gap);
            var scene = AirScenes[i];
            bool active = studioScene == scene;
            var p = ImGui.GetCursorScreenPos();
            if (ImGui.InvisibleButton("shot-" + scene, size)) ChangeScene(scene);
            var color = active ? SettingsTheme.Gold : ImGui.IsItemHovered() ? SettingsTheme.Paper : SettingsTheme.Muted;
            d.PushClipRect(p, p + size, true);
            // These are navigation icons. Their shape stays legible even at extreme zoom or offset.
            var top = active ? 0xff503622u : ImGui.IsItemHovered() ? 0xff433020u : 0xff372717u;
            d.AddRectFilledMultiColor(p, p + size, top, top, SettingsTheme.Navigation, SettingsTheme.Navigation);
            var hub = p + new Vector2(width * .5f, size.Y * .36f);
            var span = size.Y * .285f;
            var wing = new Vector2(1f, i == 1 ? .48f : 0) * span;
            var nose = new Vector2(i == 1 ? .58f : 0, -1.19f) * span;
            var lift = -Vector2.UnitY * (.55f * span);
            if (i == 0)
            {
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    var edge = hub + Vector2.UnitX * span * sign * 1.47f;
                    d.AddLine(edge - Vector2.UnitY * span * .52f, edge + Vector2.UnitY * span * .52f, color);
                    for (int y = -1; y <= 1; y += 2)
                    {
                        var a = edge + Vector2.UnitY * span * y * .52f;
                        d.AddLine(a, a - Vector2.UnitX * span * sign * .32f, color);
                    }
                }
            }
            else if (i == 1)
                d.AddLine(hub - wing * 1.7f, hub + wing * 1.7f, 0x85efdfb0, 1.2f);
            else
            {
                for (int sign = -1; sign <= 1; sign += 2)
                    for (int j = 0; j < 3; ++j)
                    {
                        var b = hub + new Vector2(sign * (1.3f + j * .29f), .32f) * span;
                        d.AddLine(b, b + new Vector2(-.24f * sign, -.9f + j * .22f) * span, 0x9bffeaae, 1.2f);
                    }
            }
            PaperDart.Draw(d, hub, wing, nose, lift, active ? 1f : .78f);
            string text = SettingsUi.Text(SceneName(scene));
            var tw = ImGui.CalcTextSize(text).X;
            d.AddText(p + new Vector2(Math.Max(2, (width - tw)/2), size.Y - 1.4f * SettingsUi.Em), color, text);
            d.AddRect(p + Vector2.One, p + size - Vector2.One, active ? SettingsTheme.Gold : SettingsTheme.Edge, 4, ImDrawFlags.None, active ? 2 : 1);
            d.PopClipRect();
            SettingsUi.Translation(SceneName(scene));
        }
    }
}
