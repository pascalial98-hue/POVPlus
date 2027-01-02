using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace PovPlus.Windows;

public partial class MainWindow
{
    private string search = "";
    private bool focusSearch;
    private static readonly (string Scene, string Card, string Title, string Alias)[] Links =
    [
        ("general","视角切换","战斗时不生效","战斗拉近 打本 进战"),
        ("general","视角切换","移动时自动切换到越肩","移动拉近 自动切换"),
        ("general","视角切换","上坐骑时自动切换到越肩","骑乘自动切换"),
        ("general","视角切换","仅从第三人称自动切换","上坐骑时自动切换到越肩"),
        ("general","视角切换","继承第三人称距离","上坐骑时自动切换到越肩"),
        ("general","视角切换","第三人称继承骑乘越肩距离","下坐骑 下马 双向继承"),
        ("mounted","肩位与距离","骑乘共用设置","本坐骑"),
        ("rideMotion","自由观察","左键观察后自动回正","骑乘越肩"),
        ("general","视角切换","将越肩视角加入视角切换循环（启用越肩视角）","循环"),
        ("general","视角切换","混合视角模式","滚轮切换 鼠标滚轮 手柄缩放 拉近 拉远"),
        ("general","视角切换","缩放切换防误触","滚轮切换防误触 手柄缩放 混合视角 连续滚动 滚动两次"),
        ("general","视角切换","连续拉近时停在越肩","混合视角 缩放防误触 越肩最近距离 滚轮 手柄 防止进入第一人称"),
        ("general","视角切换","切换视角时显示提示","视角提示 当前视角 屏幕上方"),
        ("immersive","生效视角","沉浸式镜头","抖动 步态"),
        ("immersive","生效视角","普通第三人称",""),
        ("immersive","生效视角","越肩视角","步行越肩"),
        ("immersive","步态与强度","运动风格","轻柔 自然 强烈"),
        ("immersive","动作反馈","叠加技能镜头反馈","普攻"),
        ("immersive","动作反馈","主动转镜时减弱",""),
        ("immersive","动作反馈","战斗时减弱",""),
        ("mounted","肩位与距离","基础距离","坐骑太大 坐骑挡住"),
        ("bank","启用飞行晃动与侧倾","飞行晃动强度","头晕 太晃 抖动"),
        ("general","视点校准","视点校准",""),
        ("general","界面","语言","悬浮动态演示"),
        ("general","界面","锁定窗口位置",""),
        ("general","高级","集体动作（GPose）中启用视点绑定","辅助线"),
        ("general","高级","第三人称也启用视点绑定",""),
        ("presets",null,"预设","导入 导出"),
        ("eye","视点偏移","视点偏移",""),
        ("pose","身体姿态","身体姿态","弯腰"),
        ("pose","跟随头部旋转","跟随头部旋转","关联度 平滑"),
        ("turn","鼠标直控","鼠标直控","快捷键 呼出鼠标"),
        ("turn","鼠标直控","进入第一人称时默认直控",""),
        ("turn","转头范围","限制转头角度","柔和减速"),
        ("turn","限位探头","限位探头",""),
        ("appearance","头部显隐","隐藏自己的头部","头部隐藏方式"),
        ("appearance","头部显隐","保留完整头影","发梢 耳部"),
        ("appearance","近处物件","近处物件",""),
        ("appearance","近处自身特效","近处自身特效",""),
        ("third","第三人称电影镜头","第三人称电影镜头",""),
        ("walk","肩位与距离","滚轮范围",""),
        ("mounted","肩位与距离","滚轮范围",""),
        ("motion","速度与距离","随移动速度拉远镜头","拉远过渡"),
        ("rideMotion","速度与距离","随移动速度拉远镜头","拉远过渡"),
        ("combat","战斗镜头","战斗镜头","进战 脱战"),
        ("film","飞行电影镜头","飞行电影镜头",""),
        ("film","飞行电影镜头","飞行准星",""),
        ("glide","滑翔时扩大视场角","进入与退出时间","滑翔延迟 滑翔过渡"),
    ];

    private void OpenStudioSearch()
    {
        search = ""; focusSearch = true; ImGui.OpenPopup("##studioSearch");
    }
    private void DrawStudioSearch()
    {
        if (ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows) && ImGui.GetIO().KeyCtrl &&
            ImGui.IsKeyPressed(ImGuiKey.K) && !recordingKey && !ImGui.GetIO().WantTextInput) OpenStudioSearch();
        float em = SettingsUi.Em;
        var width = Math.Min(28 * em, ImGui.GetWindowWidth() - 2 * em);
        ImGui.SetNextWindowSize(new Vector2(width, Math.Min(23 * em, ImGui.GetWindowHeight() - 2 * em)));
        if (!ImGui.BeginPopup("##studioSearch")) return;
        if (focusSearch) { ImGui.SetKeyboardFocusHere(); focusSearch = false; }
        ImGui.SetNextItemWidth(-1);
        var enter = ImGui.InputTextWithHint("##query", SettingsUi.Text("查找设置"), ref search, 120, ImGuiInputTextFlags.EnterReturnsTrue);
        if (SettingsUi.Button("战斗拉近")) search = "战斗拉近";
        ImGui.SameLine();
        if (SettingsUi.Button("坐骑太大")) search = "坐骑太大";
        ImGui.SameLine();
        if (SettingsUi.Button("太晃")) search = "太晃";
        ImGui.Separator();
        bool selected = false;
        string query = search.Trim();
        int count = 0;
        string resultScene = null, resultCard = null;
        bool Contains(string key) => key != null && (key.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            UiText.Catalog.TryGetValue(key, out var en) && en.Contains(query, StringComparison.OrdinalIgnoreCase));

        void Result(string scene, string card, string title, string alias)
        {
            if (query.Length != 0 && !Contains(title) && !Contains(card) && !Contains(alias) &&
                !Contains(SceneName(scene)) && !Contains(ViewName(scene))) return;
            string caption = SettingsUi.Text(title);
            string context = SettingsUi.Text(ViewName(scene));
            if (scene is not ("general" or "presets" or "third" or "immersive")) context += " / " + SettingsUi.Text(SceneName(scene));
            ImGui.PushID(count);
            var contextWidth = ImGui.CalcTextSize(context).X;
            bool stacked = ImGui.CalcTextSize(caption).X + contextWidth + 2 * em > ImGui.GetContentRegionAvail().X;
            bool choose = ImGui.Selectable(caption, false, ImGuiSelectableFlags.DontClosePopups,
                new Vector2(0, stacked ? em * 2.25f : em));
            var a = ImGui.GetItemRectMin();
            var b = ImGui.GetItemRectMax();
            var pos = new Vector2(stacked ? a.X + SettingsUi.Sm : b.X - contextWidth - em,
                b.Y - em - ImGui.GetStyle().ItemSpacing.Y * .5f);
            ImGui.GetWindowDrawList().AddText(pos, SettingsTheme.Muted, context);
            ImGui.PopID();
            if (choose || (enter && count == 0))
            {
                selected = true; resultScene = scene; resultCard = card;
                if (scene == "film") showCameraTiming = true;
                if (scene == "glide") showGlideTiming = true;
            }
            count++;
        }
        if (ImGui.BeginChild("results", Vector2.Zero, false))
        {
            foreach (var entry in Links) Result(entry.Scene, entry.Card, entry.Title, entry.Alias);
            foreach (var k in Bindings.All)
            {
                if (k.Scene == "mounted" && k.Key == "基础距离" || k.Key == "飞行晃动强度") continue;
                Result(k.Scene, k.Card, k.Key, k.SearchAliases);
            }
            if (count == 0) SettingsUi.Caption("未找到设置");
        }
        ImGui.EndChild();
        if (selected)
        {
            RequestScene(resultScene, resultCard);
            ImGui.CloseCurrentPopup();
        }
        ImGui.EndPopup();
    }
}
