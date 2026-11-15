using Godot;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>UI 设计功能的必要集成验证入口，业务数据仅写入临时项目。</summary>
public partial class MainUI
{
    /// <summary>在临时项目中验证真实页面、控件层级、预设与保存重开。</summary>
    private async Task CheckUiDesign(bool visual)
    {
        string directory = ProjectSettings.GlobalizePath("res://build/验证/UI设计"); Directory.CreateDirectory(directory);
        string projectPath = GameProject.Create(directory, "临时项目_" + Guid.NewGuid().ToString("N"));
        OpenGame(projectPath, false); ShowPage("ui_design");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await _uiDesignStudio.CheckUiDesign(visual, directory, _game!);
        _uiDesignStudio.Session.Document!.Screens[0].Name += "草稿"; _uiDesignStudio.Session.Commit();
        if (!McpUnsavedAreas().Contains("UI 设计")) throw new InvalidOperationException("项目切换未识别 UI 未保存区域。");
        _uiDesignStudio.Session.Discard(); _uiDesignStudio.Refresh();
        string other = GameProject.Create(directory, "隔离项目_" + Guid.NewGuid().ToString("N")); OpenGame(other, false);
        if (_uiDesignStudio.Session.Document!.Screens.Count != 0 || _uiDesignStudio.Session.Document.Presets.Count != 0) throw new InvalidOperationException("UI 数据未随游戏项目隔离。");
        OpenGame(projectPath, false);
        if (_uiDesignStudio.Session.Document!.Presets.Count != 1) throw new InvalidOperationException("切回项目未恢复 UI 预设。");
        GD.Print("PASS：UI 绘图与属性 / 层级组合与循环保护 / 跨界面预设独立实例 / 撤销重做 / 素材复制 / 原子保存重开与锁冲突");
    }
}
