using Godot;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>通过真实原生控件信号验证树编辑页面。</summary>
public partial class DesignTreePage
{
    /// <summary>检查节点属性、画布移动、断线重连和图形布局。</summary>
    internal async Task CheckNativeInteraction(bool visual, string name)
    {
        // 对实际控件发信号，以覆盖文档操作之外的页面接线。
        void Require(bool value, string text) { if (!value) throw new InvalidOperationException(name + "界面验证失败：" + text); }
        Require(_editor.IsVisibleInTree(), "当前页面处于可见状态");
        var doc = Session.Document!; var node = doc.Nodes.First(n => !DesignTreeRules.Fixed(n.Type)); SelectNode(node.Id);
        var title = _fields.GetChildren().OfType<LineEdit>().First(); title.Text = node.Title + " 验证"; title.EmitSignal(LineEdit.SignalName.TextChanged, title.Text); Require(Session.Dirty && node.Title == title.Text, "属性表直接修改节点");
        var graphNode = _visuals[node.Id]; var old = graphNode.PositionOffset; graphNode.PositionOffset += new Vector2(40, 20); _graph.EmitSignal(GraphEdit.SignalName.EndNodeMove); Require(node.X == old.X + 40 && node.Y == old.Y + 20, "节点拖动完成后提交布局");
        var parent = doc.Nodes.First(n => n.Children.Count > 0); string child = parent.Children[0];
        _graph.EmitSignal(GraphEdit.SignalName.DisconnectionRequest, _visuals[parent.Id].Name, 0, _visuals[child].Name, 0); Require(!parent.Children.Contains(child), "原生端口断线");
        _graph.EmitSignal(GraphEdit.SignalName.ConnectionRequest, _visuals[parent.Id].Name, 0, _visuals[child].Name, 0); Require(parent.Children.Contains(child), "原生端口连线");
        string[] allIds = doc.Nodes.Select(n => n.Id).ToArray(); History(false); History(true); Require(Session.Document!.Nodes.Select(n => n.Id).SequenceEqual(allIds), "图操作历史不改变稳定标识");
        _search.Text = "不存在的树名称"; _search.EmitSignal(LineEdit.SignalName.TextChanged, _search.Text); Require(_browser.GetRoot()!.GetFirstChild() == null, "树目录搜索"); _search.Text = ""; _search.EmitSignal(LineEdit.SignalName.TextChanged, "");
        SelectNode(node.Id); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); Arrange();
        if (visual)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); _graph.QueueRedraw(); await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            Require(_graph.Size.X >= 260 && _fields.GetGlobalRect().End.X <= GetViewportRect().End.X + 1, "画布与属性表处于可见工作区");
            string output = ProjectSettings.GlobalizePath("res://build/验证"); Directory.CreateDirectory(output); using var image = GetViewport().GetTexture().GetImage(); image.SavePng(Path.Combine(output, name + ".png"));
        }
    }
}
