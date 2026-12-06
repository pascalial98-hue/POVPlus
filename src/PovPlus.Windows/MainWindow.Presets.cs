using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ImGuiFileDialog;

namespace PovPlus.Windows;

public partial class MainWindow
{
    private enum PresetEdit { None, Update, Delete }

    private const string PresetFileFilter = ".json";
    private readonly FileDialogManager presetFiles = new();
    private int selectedPreset = -1;
    private string newPresetName = "", selectedPresetName = "", presetStatus = "";
    private PresetEdit pendingPresetEdit;

    private bool namingNew, renaming, focusName;
    private CameraPreset lastApplied, matching;
    private double nextComparison;

    private void PresetsPage()
    {
        var presets = Config.Presets ??= new();
        var headerRight = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
        SettingsUi.Label("已保存的预设");
        SettingsUi.Help("预设保存视点校准、第一人称和越肩设置。语言、插件启用状态及鼠标快捷键由全局设置管理。");
        ImGui.SameLine(headerRight - 2 * ImGui.GetFrameHeight() - SettingsUi.Sm);
        if (SettingsUi.IconButton("导入 JSON", SettingsUi.Import, SettingsUi.Both("导入 JSON")))
            presetFiles.OpenFileDialog(SettingsUi.Text("导入镜头预设"), PresetFileFilter,
                (confirmed, paths) => { if (confirmed && paths.Count == 1) ImportPresets(paths[0]); },
                selectionCountMax: 1, isModal: true);
        ImGui.SameLine(0, SettingsUi.Sm);
        ImGui.BeginDisabled(presets.Count == 0);
        if (SettingsUi.IconButton("导出全部", SettingsUi.Export, SettingsUi.Both("导出全部"))) ExportPresets(presets.ToArray());
        ImGui.EndDisabled();
        if (presetStatus.Length > 0) { SettingsUi.Note(SettingsUi.Text(presetStatus)); SettingsUi.Translation(presetStatus); }
        if (presets.Count == 0)
        {
            Card("保存当前设置", () =>
            {
                SettingsUi.Note(SettingsUi.Text("暂无预设。可以保存当前设置或导入预设文件。"));
                NewPresetEditor(true);
            });
            return;
        }
        if (selectedPreset < 0 || selectedPreset >= presets.Count) SelectPreset(0);
        if (ImGui.GetTime() >= nextComparison)
        {
            var current = CameraPresets.Capture(Config);
            bool Matches(CameraPreset p) => p != null && Newtonsoft.Json.Linq.JToken.DeepEquals(current, p.Settings);
            matching = Matches(lastApplied) ? lastApplied : presets.FirstOrDefault(Matches);
            nextComparison = ImGui.GetTime() + .35;
        }
        if (!ImGui.BeginTable("##presetColumns", 2, ImGuiTableFlags.NoSavedSettings | ImGuiTableFlags.SizingStretchProp)) return;
        ImGui.TableSetupColumn("##list", ImGuiTableColumnFlags.WidthStretch, .42f);
        ImGui.TableSetupColumn("##details", ImGuiTableColumnFlags.WidthStretch, .58f);
        ImGui.TableNextColumn();
        if (ImGui.BeginListBox("##savedPresets", new Vector2(-1, ImGui.GetFrameHeightWithSpacing() * Math.Clamp(presets.Count + 1, 4, 10))))
        {
            for (var i = 0; i < presets.Count; ++i)
            {
                ImGui.PushID(i);
                var item = presets[i];
                if (selectedPreset == i && renaming)
                {
                    if (focusName) { ImGui.SetKeyboardFocusHere(); focusName = false; }
                    ImGui.SetNextItemWidth(-1);
                    if (ImGui.InputText("##renamePreset", ref selectedPresetName, 193, ImGuiInputTextFlags.EnterReturnsTrue))
                    {
                        if (selectedPresetName.Trim() == item.Name) renaming = false;
                        else RenamePreset(item);
                    }
                    if (ImGui.IsKeyPressed(ImGuiKey.Escape)) renaming = false;
                }
                else
                {
                    string badge = item == matching ? "当前" : item == lastApplied ? "已修改" : null;
                    string label = item.Name.Replace('#', '＃') + (badge == null ? "" : "   · " + SettingsUi.Text(badge));
                    if (ImGui.Selectable(label + "###preset", selectedPreset == i, ImGuiSelectableFlags.AllowDoubleClick))
                    {
                        SelectPreset(i);
                        if (ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left)) renaming = focusName = true;
                    }
                    SettingsUi.Tip(item.Name + (badge == null ? "" : " · " + SettingsUi.Both(badge)));
                }
                ImGui.PopID();
            }
            ImGui.EndListBox();
        }
        NewPresetEditor(false);
        ImGui.TableNextColumn();
        Card("预设详情", () => DrawSelectedPreset(presets[selectedPreset]));
        ImGui.EndTable();
    }

    private void NewPresetEditor(bool empty)
    {
        if (!namingNew)
        {
            if (SettingsUi.Button("保存为新预设", empty ? SettingsUi.ButtonKind.Primary : SettingsUi.ButtonKind.Secondary,
                    empty ? SettingsUi.Text("保存当前设置为预设") : "+ " + SettingsUi.Text("新建")))
                namingNew = focusName = true;
            return;
        }
        if (focusName) { ImGui.SetKeyboardFocusHere(); focusName = false; }
        ImGui.SetNextItemWidth(-1);
        bool submit = ImGui.InputTextWithHint("##newPreset", SettingsUi.Text("新预设名称"), ref newPresetName, 193, ImGuiInputTextFlags.EnterReturnsTrue);
        if (SettingsUi.Button("保存为新预设", SettingsUi.ButtonKind.Primary, SettingsUi.Text("保存")) || submit) SaveNewPreset();
        ImGui.SameLine();
        if (SettingsUi.Button("取消")) namingNew = false;
    }

    private void DrawSelectedPreset(CameraPreset preset)
    {
        ImGui.PushTextWrapPos(0);
        ImGui.TextUnformatted(preset.Name);
        ImGui.PopTextWrapPos();
        if (SettingsUi.Button("应用预设", SettingsUi.ButtonKind.Primary, SettingsUi.Text("应用"))) ApplyPreset(preset);
        ImGui.SameLine();
        if (SettingsUi.IconButton("presetActions", SettingsUi.Menu, SettingsUi.Both("预设操作"))) ImGui.OpenPopup("##presetActions");
        if (ImGui.BeginPopup("##presetActions"))
        {
            if (ImGui.MenuItem(SettingsUi.Id("重命名"))) renaming = focusName = true;
            if (ImGui.MenuItem(SettingsUi.Id("导出所选"))) ExportPresets([preset]);
            ImGui.PushStyleColor(ImGuiCol.Text, SettingsTheme.Danger);
            if (ImGui.MenuItem(SettingsUi.Id("删除预设"))) pendingPresetEdit = PresetEdit.Delete;
            ImGui.PopStyleColor();
            ImGui.EndPopup();
        }
        if (SettingsUi.Button("用当前设置更新预设", caption: SettingsUi.Text("用当前设置覆盖")))
            pendingPresetEdit = PresetEdit.Update;
        if (pendingPresetEdit == PresetEdit.None) return;
        SettingsUi.Note(string.Format(SettingsUi.Text(pendingPresetEdit == PresetEdit.Update
            ? "用当前镜头设置更新「{0}」？" : "删除预设「{0}」？"), preset.Name));
        if (SettingsUi.Button("确认", pendingPresetEdit == PresetEdit.Delete ? SettingsUi.ButtonKind.Danger : SettingsUi.ButtonKind.Primary))
            EditSelectedPreset(preset);
        ImGui.SameLine();
        if (SettingsUi.Button("取消")) pendingPresetEdit = PresetEdit.None;
    }

    private void SelectPreset(int index)
    {
        renaming = false;
        nextComparison = 0;
        selectedPreset = index;
        selectedPresetName = index >= 0 ? Config.Presets[index].Name : "";
        pendingPresetEdit = PresetEdit.None;
    }

    private void SaveNewPreset()
    {
        var name = newPresetName.Trim();
        if (!CheckPresetName(name, Config.Presets)) return;
        var presets = new List<CameraPreset>(Config.Presets);
        if (presets.Count >= CameraPresets.MaxCount)
        {
            presetStatus = "已达到预设数量上限。";
            return;
        }
        presets.Add(new CameraPreset { Name = name, Settings = CameraPresets.Capture(Config) });
        if (SavePresetList(presets, presets.Count - 1, "已保存新预设。"))
        {
            newPresetName = "";
            namingNew = false;
            lastApplied = presets[^1];
        }
    }

    private bool CheckPresetName(string name, IEnumerable<CameraPreset> others)
    {
        if (!CameraPresets.ValidName(name))
            presetStatus = "请输入有效的预设名称（最多 48 个字符）。";
        else if (CameraPresets.HasName(others, name))
            presetStatus = "已有同名预设，请换一个名称。";
        else return true;
        return false;
    }

    private void RenamePreset(CameraPreset preset)
    {
        var name = selectedPresetName.Trim();
        if (name == preset.Name || !CheckPresetName(name, Config.Presets.Where(item => item != preset))) return;
        var presets = new List<CameraPreset>(Config.Presets);
        presets[selectedPreset] = new CameraPreset { Name = name, Settings = preset.Settings };
        if (SavePresetList(presets, selectedPreset, "已重命名预设。") && lastApplied == preset)
            lastApplied = presets[selectedPreset];
    }

    private void EditSelectedPreset(CameraPreset preset)
    {
        var presets = new List<CameraPreset>(Config.Presets);
        var update = pendingPresetEdit == PresetEdit.Update;
        var index = selectedPreset;
        if (update)
            presets[index] = new CameraPreset { Name = preset.Name, Settings = CameraPresets.Capture(Config) };
        else
        {
            presets.RemoveAt(index);
            index = Math.Min(index, presets.Count - 1);
        }
        if (SavePresetList(presets, index, update ? "已更新预设。" : "已删除预设。"))
        {
            if (update) lastApplied = presets[index];
            else if (lastApplied == preset) lastApplied = null;
        }
    }

    private bool SavePresetList(List<CameraPreset> presets, int index, string success)
    {
        var previous = Config.Presets;
        try
        {
            Config.Presets = presets;
            Config.Save();
        }
        catch (Exception ex)
        {
            Config.Presets = previous;
            PresetError(ex, "无法保存预设，请查看 Dalamud 日志。");
            return false;
        }
        SelectPreset(index);
        presetStatus = success;
        return true;
    }

    private void ApplyPreset(CameraPreset preset)
    {
        var previous = CameraPresets.Capture(Config);
        try
        {
            CameraPresets.Apply(Config, preset.Settings);
            try { Config.Save(); }
            catch
            {
                CameraPresets.Apply(Config, previous);
                throw;
            }
            pendingPresetEdit = PresetEdit.None;
            lastApplied = preset;
            nextComparison = 0;
            presetStatus = "已应用预设。";
        }
        catch (Exception ex)
        {
            PresetError(ex, "无法应用预设，请查看 Dalamud 日志。");
        }
    }

    private void ImportPresets(string path)
    {
        try
        {
            var imported = CameraPresets.Read(path);
            var presets = new List<CameraPreset>(Config.Presets);
            var first = presets.Count;
            if (first + imported.Count > CameraPresets.MaxCount)
            {
                presetStatus = "导入后会超过预设数量上限。";
                return;
            }
            foreach (var preset in imported)
            {
                preset.Name = CameraPresets.UniqueName(presets, preset.Name);
                presets.Add(preset);
            }
            SavePresetList(presets, first, "预设已导入，可从列表选择并应用。");
        }
        catch (Exception ex)
        {
            PresetError(ex, "无法导入。请确认文件是有效的 POV+ Enhanced 预设 JSON。");
        }
    }

    private void ExportPresets(CameraPreset[] presets)
    {
        var fileName = presets.Length == 1 ? "POVPlus-preset" : "POVPlus-presets";
        presetFiles.SaveFileDialog(SettingsUi.Text("导出镜头预设"), PresetFileFilter, fileName, ".json",
            (confirmed, path) =>
            {
                if (!confirmed) return;
                if (File.Exists(path))
                {
                    presetStatus = "文件已存在，请另选文件名。";
                    return;
                }
                try
                {
                    CameraPresets.Write(path, presets);
                    presetStatus = "预设已导出为 JSON。";
                }
                catch (Exception ex)
                {
                    PresetError(ex, "无法导出预设，请查看 Dalamud 日志。");
                }
            }, startPath: null, isModal: true);
    }

    private void PresetError(Exception ex, string status)
    {
        Service.Log.Warning(ex, "POV+ preset operation failed.");
        presetStatus = status;
    }
}
