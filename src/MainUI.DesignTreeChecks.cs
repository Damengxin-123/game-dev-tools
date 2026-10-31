using Godot;
using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>只使用临时游戏项目验证设计树的保存、约束和原生交互。</summary>
public partial class MainUI
{
    /// <summary>检查跨项目隔离、分类、连线、历史、文件锁、外部冲突和页面保存保护。</summary>
    private async Task CheckDesignTrees(bool visual)
    {
        // 所有写入位于临时项目，不读取或改动用户游戏项目。
        void Require(bool value, string message) { if (!value) throw new InvalidOperationException("设计树验证失败：" + message); }
        void Reject(Action action, string message) { bool failed = false; try { action(); } catch (Exception e) when (e is IOException or InvalidOperationException or ArgumentException) { failed = true; } Require(failed, message); }
        string parent = Path.Combine(Path.GetTempPath(), "DesignTree-check-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(parent);
        string first = GameProject.Create(parent, "海滨冒险"), second = GameProject.Create(parent, "空白游戏"); OpenGame(first); Require(_game != null && _behaviorStudio.Library != null && _interactionStudio.Library != null, "两个页面绑定游戏项目");
        var behaviors = _behaviorStudio.Library!; var interactions = _interactionStudio.Library!;
        Require(!behaviors.Entries(false).Any() && !interactions.Entries(false).Any(), "新项目没有预置树和其他项目数据");
        string category = behaviors.AddCategory(behaviors.Root, "怪物"); category = behaviors.AddCategory(category, "首领");
        string behaviorPath = behaviors.Create(category, "宝箱怪首领"), interactionPath = interactions.Create(interactions.Root, "海港商人");
        var ai = DesignTreeDocument.Parse(File.ReadAllText(behaviorPath), "behavior");
        Require(ai.Nodes.Count == 5 && DesignTreeRules.Entries.All(type => ai.Nodes.Count(n => n.Type == type) == 1), "五个固定入口");
        // 使用完整分支验证状态共享和各层语义，而不是只做序列化自校验。
        foreach (var (entryType, stateType, actionType) in new[] { ("entry.calm", "idle", "wait"), ("entry.found", "alert", "alert"), ("entry.near", "combat", "defend"), ("entry.death", "death", "enter_death") })
        {
            var entry = ai.Nodes.Single(n => n.Type == entryType); var state = ai.Add("state." + stateType, 380, entry.Y); var phase = ai.Add("phase." + stateType, 720, entry.Y); var action = ai.Add("action." + actionType, 1060, entry.Y);
            ai.Connect(entry.Id, state.Id); ai.Connect(state.Id, phase.Id); ai.Connect(phase.Id, action.Id);
        }
        var combat = ai.Nodes.Single(n => n.Type == "state.combat"); ai.Connect(ai.Nodes.Single(n => n.Type == "entry.attacked").Id, combat.Id);
        Require(DesignTreeRules.Validate(ai).Count == 0, "完整行为图及共享状态合法");
        var sharedPhase = ai.Add("phase.combat", 720, 540); ai.Connect(combat.Id, sharedPhase.Id); ai.Connect(sharedPhase.Id, ai.Nodes.Single(n => n.Type == "action.defend").Id);
        var otherCombat = ai.Add("state.combat", 380, 720); Reject(() => ai.Connect(otherCombat.Id, sharedPhase.Id), "阶段禁止多父项"); ai.Delete(new[] { otherCombat.Id });
        Reject(() => ai.Connect(combat.Id, ai.Nodes.Single(n => n.Type == "action.wait").Id), "禁止跨层和跨状态连线");
        var protectedId = ai.Nodes[0].Id; ai.Delete(new[] { protectedId }); Require(ai.Nodes.Any(n => n.Id == protectedId), "固定入口不可删除");
        ai.Settings["nearExitMeters"] = 3; Require(DesignTreeRules.Validate(ai).Any(s => s.Contains("严格大于")), "事件距离滞回检查"); ai.Settings["nearExitMeters"] = 7;
        ai.Nodes.Single(n => n.Type == "phase.idle").Parameters["healthMin"] = .8; ai.Nodes.Single(n => n.Type == "phase.idle").Parameters["healthMax"] = .2; Require(DesignTreeRules.Validate(ai).Any(s => s.Contains("下限")), "生命值条件检查"); ai.Nodes.Single(n => n.Type == "phase.idle").Parameters["healthMin"] = 0; ai.Nodes.Single(n => n.Type == "phase.idle").Parameters["healthMax"] = 1;
        LevelDocument.AtomicWrite(behaviorPath, ai.Json());
        _behaviorStudio.Open(behaviorPath); var session = _behaviorStudio.Session; var nodeId = session.Document!.Nodes.Single(n => n.Type == "action.wait").Id;
        session.Document.Nodes.Single(n => n.Id == nodeId).Parameters["waitSeconds"] = 2.75; session.Commit(); Require(session.Dirty, "修改产生未保存状态");
        session.History(false); Require(!session.Dirty, "撤销准确回到保存点"); session.History(true); Require(session.Dirty && DesignTreeRules.Value(session.Document!.Nodes.Single(n => n.Id == nodeId).Parameters, "waitSeconds") == 2.75, "重做恢复秒值"); session.Save();
        Reject(() => { using var locked = new DesignTreeSession(); locked.Open(behaviorPath, "behavior"); }, "树文件侧车锁");
        File.AppendAllText(behaviorPath, "\n"); Reject(session.Save, "外部改动拒绝覆盖"); session.Discard();
        string backup = behaviors.Copy(category, session.Document!, "首领副本"); var copied = DesignTreeDocument.Parse(File.ReadAllText(backup), "behavior"); Require(copied.Id != session.Document!.Id && !copied.Nodes.Select(n => n.Id).Intersect(session.Document.Nodes.Select(n => n.Id)).Any() && DesignTreeRules.Validate(copied).Count == 0, "副本具有新标识且内部连接完整");
        Reject(() => behaviors.Delete(category), "禁止删除非空分类和已锁定条目");
        Reject(() => behaviors.NewPath(Path.Combine(behaviors.Root, ".."), "越界"), "禁止分类路径逃逸");
        string moved = Path.Combine(behaviors.Root, "首领改名.behavior.json"); string originalId = session.Document.Id; session.Relocate(moved); Require(!File.Exists(behaviorPath) && File.Exists(moved) && session.Document.Id == originalId, "分类移动保持树标识"); session.Reset();
        string movedCategory = behaviors.MoveCategory(category, behaviors.Root, "首领分类"); Require(File.Exists(Path.Combine(movedCategory, Path.GetFileName(backup))), "分类重命名保留树内容");
        _behaviorStudio.Open(moved); _behaviorStudio.Session.Document!.Description = "切换保护"; _behaviorStudio.Session.Commit(); ShowPage("behavior"); ShowPage("interaction");
        var guard = _behaviorStudio.GetChildren().OfType<ConfirmationDialog>().Single(d => d.Title == "保存行为树修改？"); Require(guard.Visible && _page == "behavior", "切页先保护未保存修改"); guard.Hide(); guard.EmitSignal(ConfirmationDialog.SignalName.Canceled); _behaviorStudio.Session.Discard();
        var talk = DesignTreeDocument.Parse(File.ReadAllText(interactionPath), "interaction"); var entrance = talk.Nodes.Single(n => n.Type == "entrance");
        var dialogue = talk.Add("dialogue", 680, 80); dialogue.Title = "商人的问候"; dialogue.Parameters["prompt"] = "聊聊海港"; dialogue.Parameters["dialogue"] = "今天的海风很舒服。"; entrance.Children.Clear(); talk.Connect(entrance.Id, dialogue.Id); talk.Connect(dialogue.Id, talk.Nodes.Single(n => n.Type == "exit").Id);
        Reject(() => talk.Connect(dialogue.Id, entrance.Id), "禁止交互循环与入口错误父项");
        var chest = talk.Add("chest", 680, 260); talk.Connect(entrance.Id, chest.Id); Require(DesignTreeRules.Validate(talk).Any(s => s.Contains("启用")), "功能开关参与校验"); talk.Settings["enable_chest"] = true;
        var chest2 = talk.Add("chest", 680, 420); talk.Connect(entrance.Id, chest2.Id); Require(DesignTreeRules.Validate(talk).Any(s => s.Contains("只允许一个")), "功能节点数量限制"); talk.Settings["multiple_chest"] = true;
        chest.Parameters["items"] = new JsonArray(new JsonObject { ["itemId"] = "项目自定义物品", ["quantity"] = 2 });
        Require(DesignTreeRules.Validate(talk).Count == 0, "独立交互图的对话和功能参数完整"); LevelDocument.AtomicWrite(interactionPath, talk.Json()); _interactionStudio.Open(interactionPath);
        ShowPage("interaction"); await _interactionStudio.CheckNativeInteraction(visual, "交互树"); _interactionStudio.Save(); ShowPage("behavior"); await _behaviorStudio.CheckNativeInteraction(visual, "行为树");
        _behaviorStudio.Save(); _interactionStudio.Save(); OpenGame(second); Require(_behaviorStudio.Session.Document == null && _interactionStudio.Session.Document == null && !_behaviorStudio.Library!.Entries(false).Any() && !_interactionStudio.Library!.Entries(false).Any(), "切换项目清空两个编辑页及列表");
        OpenGame(first); _behaviorStudio.Open(moved); _interactionStudio.Open(interactionPath); Require(_behaviorStudio.Session.Document!.Id == originalId && _interactionStudio.Session.Document!.Nodes.Any(n => DesignTreeRules.Text(n.Parameters, "dialogue") == "今天的海风很舒服。"), "重开恢复节点标识、业务参数和文本");
        // 测试结束主动释放所有临时项目的锁。
        _behaviorStudio.Session.Reset(); _interactionStudio.Session.Reset(); _session.Reset(new LevelDocument()); _game?.Dispose(); _game = null;
        GD.Print("PASS：行为树与交互树 / 多树与嵌套分类 / 项目隔离 / 图连接约束 / 功能参数与数量 / 保存重开 / 撤销重做 / 固定入口保护 / 文件锁 / 外部冲突 / 复制移动 / 原生交互与切页保护。临时目录：" + parent);
    }
}
