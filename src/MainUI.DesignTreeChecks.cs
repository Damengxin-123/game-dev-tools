using Godot;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>只在临时项目里验证节点图编辑与旧文件导入。</summary>
public partial class MainUI
{
    /// <summary>从项目目录新建图，验证编辑、保存重开和导入时保留原件。</summary>
    private async Task CheckDesignTrees(bool visual)
    {
        string parent = Path.Combine(Path.GetTempPath(), "NodeGraph-check-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(parent);
        OpenGame(GameProject.Create(parent, "海滨冒险"));
        var library = _graphStudio.Library!;
        _graphStudio.ContextCommands(new ExplorerEntry { IsBranch = true }).Single(c => c.Text == "新建节点图").Run();
        var dialog = _graphStudio.GetChildren().OfType<ConfirmationDialog>().Single(d => d.Title == "新建节点图");
        dialog.FindChildren("*", "LineEdit", true, false).OfType<LineEdit>().First().Text = "通行检查";
        dialog.EmitSignal(ConfirmationDialog.SignalName.Confirmed);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (_activeWorkspaceDocument?.Page != "graph") throw new InvalidOperationException("新建节点图未打开编辑标签。");
        await _graphStudio.CheckNativeInteraction(visual);
        var session = _graphStudio.Session; string snapshot = session.Document!.Json();
        if (!_graphStudio.Save()) throw new InvalidOperationException("节点图未能保存。");
        session.Discard();
        if (session.Document!.Json() != snapshot || session.Dirty) throw new InvalidOperationException("保存重读未完整恢复节点与连线。");

        const string legacy = """
            {"format":"GameDevTools.DesignTree","version":1,"kind":"interaction","id":"v1","title":"旧流程","nodes":[
              {"id":"a","type":"start","title":"开始","x":20,"y":100,"children":["b"],"parameters":{"prompt":"通行"}},
              {"id":"b","type":"exit","title":"完成","x":320,"y":100,"children":[]}
            ]}
            """;
        string source = Path.Combine(parent, "旧流程.interaction.json"); File.WriteAllText(source, legacy);
        var imported = DesignTreeDocument.Parse(File.ReadAllText(library.ImportLegacy(library.Root, source)), "graph");
        if (File.ReadAllText(source) != legacy || imported.Nodes[0].Extensions!["parameters"].GetProperty("prompt").GetString() != "通行" ||
            imported.Edges.Single() != new DesignTreeEdge("a", 0, "b", 0)) throw new InvalidOperationException("旧版导入未保留数据。");
        GD.Print("PASS 节点图 / 新建标签 / 点击选中 / 名称与颜色 / 多引脚连线 / 删除与撤销 / 复制 / 保存重开 / 旧树导入");
    }
}
