using Godot;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>在临时目录内验证游戏项目的数据隔离及真实布局。</summary>
public partial class MainUI
{
    /// <summary>检查项目边界、空白数据、重新打开、分类和不同窗口宽度。</summary>
    public async Task CheckGameProjects(bool visual)
    {
        // 失败时直接报告用户可理解的验证项目。
        void Require(bool condition, string text) { if (!condition) throw new InvalidOperationException("项目验证失败：" + text); }
        string parent = Path.Combine(Path.GetTempPath(), "GameProject-check-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(parent);
        string first = GameProject.Create(parent, "海滨冒险"), second = GameProject.Create(parent, "空白游戏");
        // 模拟进程在写入所有者信息前退出，项目应能从空锁恢复。
        File.WriteAllText(Path.Combine(first, GameProject.Manifest + ".lock"), "");
        OpenGame(first); Require(_game?.DirectoryPath == first, "打开游戏项目");
        Require(ItemStore.Kinds.All(kind => !_itemStudio.Store!.Rows(kind).Any()) && !_game!.Entries(false).Any(), "新项目物品、词条、资源、关卡为空");
        bool locked = false; try { using var duplicate = new GameProject(first); } catch (IOException) { locked = true; } Require(locked, "同一游戏项目独占编辑");
        string category = Path.Combine(_game!.LevelsPath, "主城", "街区"); Directory.CreateDirectory(category);
        string path = _game.NewLevelPath(category, "海滨街区"); LevelDocument.AtomicWrite(path, Presets.Demo().Json()); OpenProject(path);
        var material = ItemStore.NewRecord("items", "物品.材料"); material["name"] = "项目甲材料"; _itemStudio.Store!.Save("items", material);
        Require(_game.Entries(true).Length == 2 && _game.Entries(false).Single() == path, "嵌套分类与关卡枚举");
        Require(!_game.ContainsLevel(Path.Combine(parent, "外部.level.json")) && !_game.ContainsLevel(Path.Combine(_game.LevelsPath, "..", "外部.level.json")), "拒绝项目外保存及父目录逃逸");
        _levelSearch.Text = "不存在的关卡"; _levelSearch.EmitSignal(LineEdit.SignalName.TextChanged, _levelSearch.Text); Require(_levelTree.GetRoot()!.GetFirstChild() == null, "关卡名称搜索"); _levelSearch.Text = ""; _levelSearch.EmitSignal(LineEdit.SignalName.TextChanged, "");
        OpenGame(second); Require(_itemStudio.Store!.DirectoryPath == Path.Combine(second, "物品配置") && !_itemStudio.Store.Rows("items").Any() && !_game!.Entries(false).Any(), "切换项目后无其他项目数据");
        Require(!_layoutEditor.Visible && _session.Path == "", "切换项目清除旧关卡和对象");
        string source = Path.Combine(parent, "旧工程.level.json"); string original = Presets.Demo().Json(); LevelDocument.AtomicWrite(source, original); OpenProject(source);
        Require(_game!.ContainsLevel(_session.Path) && File.ReadAllText(source) == original && !File.Exists(source + ".lock"), "导入关卡只修改项目内副本");
        OpenGame(first); Require(_itemStudio.Store!.Rows("items").Single()["name"]!.GetValue<string>() == "项目甲材料", "重新打开恢复项目物品"); OpenProject(path);
        Require(_session.Document.Objects.Count == Presets.Demo().Objects.Count, "重新打开恢复关卡对象");
        _session.Document.Title = "未保存关卡"; _canvas.Commit(); RequestOpenGame(second);
        var closeDialog = _workspaceCloseDialog;
        Require(closeDialog?.Visible == true && _game!.DirectoryPath == first, "切换游戏项目先保护未保存关卡标签");
        closeDialog!.Hide();
        closeDialog.EmitSignal(ConfirmationDialog.SignalName.Canceled);
        Require(_workspaceCloseDialog == null && _game!.DirectoryPath == first && SamePath(_session.Path, path) &&
            _session.Dirty && _session.Document.Title == "未保存关卡", "取消切换后保留项目、关卡和草稿");
        _canvas.History(false);
        NewProject(); var naming = GetChildren().OfType<ConfirmationDialog>().Last(dialog => dialog.Title == "新增关卡布局"); naming.FindChildren("*", "LineEdit", true, false).OfType<LineEdit>().Single().Text = "空白支线"; naming.EmitSignal(ConfirmationDialog.SignalName.Confirmed);
        Require(_session.Document.Title == "空白支线" && _session.Document.Objects.Count == 0 && File.Exists(_session.Path), "项目列表新增空白关卡并保存到项目目录"); OpenProject(path);
        _contextLevel = path; RunLevelAction(LevelAction.Svg); Require(_exportOptions.Visible && _svg, "项目项右键进入 SVG 导出"); _exportOptions.Hide();
        string svg = Path.Combine(parent, "右键导出.svg"); await ExportTo(svg); Require(File.Exists(svg) && File.ReadAllText(svg).Contains("DesktopTool.LevelLayout"), "右键目标导出保留工程元数据");
        SetExplorerVisible(false); Require(!_explorerPanel.Visible, "资源树可隐藏"); SetExplorerVisible(true);
        await CheckUiImprovements(visual);
        if (visual)
        {
            string output = ProjectSettings.GlobalizePath("res://build/验证"); Directory.CreateDirectory(output); var window = GetWindow();
            window.Mode = Window.ModeEnum.Maximized;
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await CheckListHoverAndMenu("最大化");
            _canvas.Fit(); _canvas.Select(6);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            Require(window.ContentScaleAspect == Window.ContentScaleAspectEnum.Expand, "最大化允许画布横向扩展");
            Require(Math.Abs(GetViewportRect().Size.Aspect() - ((Vector2)window.Size).Aspect()) < .01, "最大化视口匹配窗口比例，无两侧黑边");
            Require(_workspace.GetGlobalRect().End.X <= GetViewportRect().End.X + 1, "展开面板没有超出窗口");
            using (var image = GetViewport().GetTexture().GetImage()) image.SavePng(Path.Combine(output, "关卡布局_展开.png"));
            window.Mode = Window.ModeEnum.Windowed; window.Size = new Vector2I(1180, 760); SetExplorerVisible(false); _levelBrowser.Visible = false;
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); _canvas.Fit();
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            Require(_workspace.GetGlobalRect().End.X <= GetViewportRect().End.X + 1, "小窗口折叠布局没有超出窗口");
            using (var image = GetViewport().GetTexture().GetImage()) image.SavePng(Path.Combine(output, "关卡布局_收起.png"));
        }
        _session.Reset(new LevelDocument()); _game?.Dispose(); _game = null;
        GD.Print("PASS：游戏项目空白初始化 / 独占锁 / 嵌套分类 / 搜索 / 项目边界 / 物品与关卡隔离 / 重新打开 / 旧关卡副本导入 / 导航收起" + (visual ? " / 最大化与小窗口布局" : ""));
    }
}
