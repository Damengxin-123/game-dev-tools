using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace GameDevTools;

/// <summary>根据节点类型生成直接编辑业务数据的中文属性面板。</summary>
public partial class DesignTreePage
{
    /// <summary>为普通字段增加清晰标题。</summary>
    private static void Field(VBoxContainer box, string title, Control input)
    { box.AddChild(Text(title, 12)); input.SizeFlagsHorizontal = SizeFlags.ExpandFill; box.AddChild(input); }
    /// <summary>重建当前选择的参数面板，不改变文档。</summary>
    private void RenderInspector()
    {
        if (_fields == null) return; Clear(_fields); var doc = Session.Document; if (doc == null) return;
        var node = doc.Nodes.FirstOrDefault(n => n.Id == _selected);
        if (node == null)
        {
            _selected = ""; _fields.AddChild(Text("整树配置", 18)); _fields.AddChild(Text(doc.Title, 14));
            var description = new TextEdit { Text = doc.Description, CustomMinimumSize = new Vector2(0, 90), WrapMode = TextEdit.LineWrappingMode.Boundary }; Field(_fields, "设计说明", description);
            description.TextChanged += () => { doc.Description = description.Text; Edited(false); };
            var explanation = Text(Kind == "behavior" ? "入口优先级较大者优先。\n状态、阶段和行为按排列序号执行。\n生命值范围包含两端。" : "功能参数直接保存在各功能节点中。\n物品使用当前游戏项目的稳定标识。\n任务、页面和场景对象使用自定义标识。", 12); explanation.AutowrapMode = TextServer.AutowrapMode.WordSmart; _fields.AddChild(explanation);
            RenderFields(_fields, doc.Settings, DesignTreeRules.Settings(Kind)); return;
        }
        _fields.AddChild(Text(DesignTreeRules.Label(node.Type), 18)); var title = new LineEdit { Text = node.Title }; Field(_fields, "节点名称", title);
        title.TextChanged += value => { node.Title = value; if (_visuals.TryGetValue(node.Id, out var graph)) graph.Title = value; Edited(false); };
        if (!DesignTreeRules.Fixed(node.Type))
        {
            var order = new SpinBox { MinValue = 0, MaxValue = 1000000, Step = 1, Value = node.Order, UpdateOnTextChanged = false }; Field(_fields, "排列序号（较小优先）", order); order.ValueChanged += value => { node.Order = (int)value; Edited(); };
        }
        var id = Text("节点标识：" + node.Id, 10); id.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis; id.TooltipText = node.Id; _fields.AddChild(id);
        _fields.AddChild(Button("返回整树配置", () => SelectNode(""))); _fields.AddChild(new HSeparator());
        RenderFields(_fields, node.Parameters, DesignTreeRules.Fields(node.Type));
        _fields.AddChild(new HSeparator()); _fields.AddChild(Text("子节点连接", 14));
        foreach (string childId in node.Children.OrderBy(id => doc.Nodes.First(n => n.Id == id).Order).ThenBy(id => id, StringComparer.Ordinal).ToArray())
        {
            var target = doc.Nodes.First(n => n.Id == childId); var row = new HBoxContainer(); _fields.AddChild(row); var targetButton = Button(target.Title, () => SelectNode(childId)); targetButton.SizeFlagsHorizontal = SizeFlags.ExpandFill; targetButton.ClipText = true; row.AddChild(targetButton);
            row.AddChild(Button("断开", () => { node.Children.Remove(childId); Edited(); RenderInspector(); }));
        }
        var candidates = doc.Nodes.Where(n => DesignTreeRules.ConnectionError(doc, node.Id, n.Id) == "").ToArray();
        if (candidates.Length > 0)
        {
            var choice = new OptionButton(); foreach (var target in candidates) choice.AddItem(target.Title + " · " + DesignTreeRules.Label(target.Type)); _fields.AddChild(choice);
            _fields.AddChild(Button("连接所选子节点", () => { doc.Connect(node.Id, candidates[choice.Selected].Id); Edited(); RenderInspector(); }));
        }
    }
    /// <summary>创建字段控件，结构化列表由原生输入行直接编辑。</summary>
    private void RenderFields(VBoxContainer box, JsonObject data, IEnumerable<DesignTreeField> definitions)
    {
        foreach (var field in definitions)
        {
            var f = field;
            if (f.Kind == "list")
            {
                var header = new HBoxContainer(); box.AddChild(header); var title = Text(f.Label, 13); title.SizeFlagsHorizontal = SizeFlags.ExpandFill; header.AddChild(title);
                var content = new VBoxContainer(); box.AddChild(content);
                // 增删列表行后只重建属性区，不重新创建图节点。
                header.AddChild(Button("添加", () => { if (data[f.Key] is not JsonArray) data[f.Key] = new JsonArray(); var row = new JsonObject(); DesignTreeRules.FillDefaults(row, f.Children!); data[f.Key]!.AsArray().Add(row); Edited(false); RenderInspector(); }));
                if (data[f.Key] is JsonArray rows)
                {
                    for (int index = 0; index < rows.Count; index++)
                    {
                        int position = index; if (rows[index] is not JsonObject row) continue; var panel = new PanelContainer(); panel.AddThemeStyleboxOverride("panel", Box("f4f8ff", "d9e4f2")); content.AddChild(panel);
                        var fields = new VBoxContainer(); panel.AddChild(fields); fields.AddChild(Button("移除第 " + (index + 1) + " 项", () => { rows.RemoveAt(position); Edited(false); RenderInspector(); })); RenderFields(fields, row, f.Children!);
                    }
                }
            }
            else if (f.Kind == "bool")
            {
                var check = new CheckBox { Text = f.Label, ButtonPressed = DesignTreeRules.Enabled(data, f.Key) }; box.AddChild(check); check.Toggled += value => { data[f.Key] = value; Edited(false); };
            }
            else if (f.Kind is "number" or "integer")
            {
                double value = DesignTreeRules.Value(data, f.Key); SpinBox number = f.Kind == "number" ? new DecimalSpinBox() : new SpinBox();
                number.MinValue = f.Min; number.MaxValue = f.Max; number.Step = f.Kind == "number" ? .01 : 1; number.Value = double.IsFinite(value) ? value : f.Min; number.Suffix = f.Unit; number.UpdateOnTextChanged = false; Field(box, f.Label, number);
                number.ValueChanged += next => { data[f.Key] = f.Kind == "integer" ? JsonValue.Create((int)next) : JsonValue.Create(next); Edited(false); };
            }
            else if (f.Kind == "choice")
            {
                var options = f.Options!; var choice = new OptionButton(); foreach (string option in options) choice.AddItem(option); choice.Select(Array.IndexOf(options, DesignTreeRules.Text(data, f.Key))); Field(box, f.Label, choice);
                choice.ItemSelected += index => { data[f.Key] = options[(int)index]; Edited(false); };
            }
            else if (f.Kind == "multiline")
            {
                var input = new TextEdit { Text = DesignTreeRules.Text(data, f.Key), CustomMinimumSize = new Vector2(0, 85), WrapMode = TextEdit.LineWrappingMode.Boundary }; Field(box, f.Label, input); input.TextChanged += () => { data[f.Key] = input.Text; Edited(false); UpdateSummary(); };
            }
            else
            {
                var input = new LineEdit { Text = DesignTreeRules.Text(data, f.Key), PlaceholderText = f.Kind is "item" or "skill" or "asset" or "attribute" ? "本项目标识 / 自定义稳定标识" : "请输入" + f.Label }; Field(box, f.Label, input);
                input.TextChanged += value => { data[f.Key] = value; Edited(false); };
                if (f.Kind is "item" or "skill" or "asset" or "attribute")
                {
                    var choices = ReferenceChoices(f.Kind); var picker = new OptionButton(); picker.AddItem("从本项目选择…"); foreach (var (_, name) in choices) picker.AddItem(name); box.AddChild(picker);
                    picker.ItemSelected += index => { if (index <= 0) return; string value = choices[(int)index - 1].Id; input.Text = value; data[f.Key] = value; Edited(false); };
                }
            }
        }
    }
    /// <summary>读取当前项目可用引用，数据标识不依赖 UE 标签和资源路径。</summary>
    private (string Id, string Name)[] ReferenceChoices(string kind)
    {
        var store = Items?.Invoke(); if (store == null) return [];
        if (kind == "attribute") return ItemStore.Attributes(store.Database).Select(row => (ItemStore.Text(row, "id"), ItemStore.Text(row, "name"))).ToArray();
        return store.Rows(kind == "asset" ? "assets" : "items").Where(row => kind != "skill" || ItemStore.Text(row, "category").Contains("技能")).OrderBy(row => ItemStore.Text(row, "name"), StringComparer.CurrentCulture).Select(row => (ItemStore.Text(row, "id"), ItemStore.Text(row, "name"))).ToArray();
    }
    /// <summary>编辑交互文本时只刷新受影响节点的简短摘要。</summary>
    private void UpdateSummary()
    {
        var node = Session.Document?.Nodes.FirstOrDefault(n => n.Id == _selected); if (node == null || !_summaries.TryGetValue(node.Id, out var label)) return;
        string prompt = DesignTreeRules.Text(node.Parameters, "prompt"); if (prompt.Length > 25) prompt = prompt[..25] + "…"; label.Text = DesignTreeRules.Label(node.Type) + "\n" + prompt;
    }
}
