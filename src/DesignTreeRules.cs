using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace GameDevTools;

/// <summary>原生属性表的字段定义，供默认值、界面和数据校验共同使用。</summary>
/// <param name="Key">稳定字段名。</param><param name="Label">中文字段名称。</param>
/// <param name="Kind">文本、数字、布尔、选择、列表或引用类型。</param><param name="Default">初始值。</param>
/// <param name="Min">最小数值。</param><param name="Max">最大数值。</param><param name="Unit">显示单位。</param>
/// <param name="Options">选择项。</param><param name="Children">列表行的字段。</param>
public sealed record DesignTreeField(string Key, string Label, string Kind = "text", string Default = "", double Min = 0, double Max = 1000000, string Unit = "", string[]? Options = null, DesignTreeField[]? Children = null);

/// <summary>本工具独立定义的节点目录、参数契约和图约束。</summary>
public static class DesignTreeRules
{
    /// <summary>固定的五个 AI 分析入口。</summary>
    public static readonly string[] Entries = ["entry.calm", "entry.found", "entry.near", "entry.attacked", "entry.death"];
    /// <summary>普通状态与专属死亡状态。</summary>
    public static readonly string[] States = ["idle", "patrol", "alert", "combat", "flee", "death"];
    /// <summary>具体行为对应的状态分类。</summary>
    public static readonly Dictionary<string, string> Actions = new()
    {
        ["wait"] = "idle", ["point_patrol"] = "patrol", ["route_patrol"] = "patrol", ["spawn_patrol"] = "patrol",
        ["alert"] = "alert", ["melee"] = "combat", ["ranged"] = "combat", ["buff"] = "combat", ["defend"] = "combat",
        ["random_flee"] = "flee", ["point_flee"] = "flee", ["route_flee"] = "flee", ["spawn_flee"] = "flee", ["enter_death"] = "death"
    };
    /// <summary>交互节点目录。</summary>
    public static readonly string[] Interactions = ["start", "entrance", "dialogue", "exit", "chest", "warehouse", "trade", "mechanism", "transfer", "page", "quest"];
    /// <summary>需要显式启用的七种交互功能。</summary>
    public static readonly string[] Features = ["chest", "warehouse", "trade", "mechanism", "transfer", "page", "quest"];
    /// <summary>类型和状态的中文名称。</summary>
    private static readonly Dictionary<string, string> Labels = new()
    {
        ["entry.calm"] = "平静状态", ["entry.found"] = "发现敌人", ["entry.near"] = "敌人靠近", ["entry.attacked"] = "受到攻击", ["entry.death"] = "角色死亡",
        ["idle"] = "闲置", ["patrol"] = "巡逻", ["alert"] = "警戒", ["combat"] = "战斗", ["flee"] = "逃跑", ["death"] = "死亡",
        ["wait"] = "待机", ["point_patrol"] = "定点巡逻", ["route_patrol"] = "路线巡逻", ["spawn_patrol"] = "刷怪点巡逻",
        ["melee"] = "释放近战技能", ["ranged"] = "释放远程技能", ["buff"] = "释放增益技能", ["defend"] = "防卫",
        ["random_flee"] = "随机逃跑", ["point_flee"] = "定点逃跑", ["route_flee"] = "固定路线逃跑", ["spawn_flee"] = "逃跑至刷怪点", ["enter_death"] = "进入死亡",
        ["start"] = "开始", ["entrance"] = "入口", ["dialogue"] = "对话", ["exit"] = "退出", ["chest"] = "宝箱", ["warehouse"] = "仓库", ["trade"] = "交易", ["mechanism"] = "机关", ["transfer"] = "物品传递", ["page"] = "功能界面", ["quest"] = "任务"
    };
    /// <summary>返回可创建节点类型；行为树保持严格的四层图。</summary>
    public static string[] Types(string kind) => kind == "behavior" ? Entries.Concat(States.Select(s => "state." + s)).Concat(States.Select(s => "phase." + s)).Concat(Actions.Keys.Select(a => "action." + a)).ToArray() : Interactions;
    /// <summary>获得节点或状态的中文名称。</summary>
    public static string Label(string type)
    {
        if (Labels.TryGetValue(type, out var text)) return text;
        string[] parts = type.Split('.'); return parts.Length == 2 ? (parts[0] == "state" ? "状态 · " : parts[0] == "phase" ? "阶段 · " : "行为 · ") + Labels.GetValueOrDefault(parts[1], parts[1]) : type;
    }
    /// <summary>判断不可删除或复制的固定入口。</summary>
    public static bool Fixed(string type) => type == "start" || type.StartsWith("entry.");
    /// <summary>创建数字字段，长度和时间由单位显式标注。</summary>
    private static DesignTreeField Number(string key, string label, double value, string unit = "", double min = 0, double max = 1000000) => new(key, label, "number", value.ToString(System.Globalization.CultureInfo.InvariantCulture), min, max, unit);
    /// <summary>创建开关字段。</summary>
    private static DesignTreeField Toggle(string key, string label, bool value = false) => new(key, label, "bool", value ? "true" : "false");
    /// <summary>创建固定选项字段。</summary>
    private static DesignTreeField Choice(string key, string label, params string[] options) => new(key, label, "choice", options[0], Options: options);
    /// <summary>创建引擎无关的物品、技能或属性引用字段。</summary>
    private static DesignTreeField Reference(string key, string label, string kind = "item") => new(key, label, kind);
    /// <summary>创建可逐行增删的结构化配置列表。</summary>
    private static DesignTreeField List(string key, string label, params DesignTreeField[] children) => new(key, label, "list", Children: children);
    /// <summary>物品清单通用字段，引用当前游戏项目的物品标识。</summary>
    private static DesignTreeField Inventory(string key, string label) => List(key, label, Reference("itemId", "物品"), new("quantity", "数量", "integer", "1", 1, 999999));
    /// <summary>资产级配置，交互功能参数直接保存在本地树节点中。</summary>
    public static DesignTreeField[] Settings(string kind)
    {
        if (kind == "interaction") return Features.SelectMany(f => new[] { Toggle("enable_" + f, "启用" + Label(f) + "功能"), Toggle("multiple_" + f, "允许多个" + Label(f) + "节点", f == "quest") }).ToArray();
        return [Toggle("vision", "启用视觉", true), Number("sightMeters", "发现距离", 30, " m", .01), Number("loseSightMeters", "丢失目标距离", 35, " m", .01), Number("viewHalfAngle", "视野半角", 60, " °", 0, 180), Number("sightMemorySeconds", "视觉记忆时间（0 为不超时）", 5, " s"), Toggle("hearing", "启用听觉", true), Number("hearingMeters", "听觉距离", 20, " m", .01), Number("hearingMemorySeconds", "声音记忆时间（0 为不超时）", 3, " s"), Toggle("hostile", "感知敌对目标", true), Toggle("neutral", "感知中立目标"), Toggle("friendly", "感知友方目标"), Number("nearEnterMeters", "靠近进入距离", 5, " m"), Number("nearExitMeters", "靠近退出距离", 7, " m", .01), Number("attackedAlertSeconds", "受击警觉时间", 5, " s")];
    }
    /// <summary>按节点类型返回适用字段，隐藏其他节点的参数。</summary>
    public static DesignTreeField[] Fields(string type)
    {
        if (type.StartsWith("entry.")) return [new("priority", "入口优先级（较大优先）", "integer", type switch { "entry.found" => "100", "entry.near" => "200", "entry.attacked" => "300", "entry.death" => "1000", _ => "0" })];
        if (type.StartsWith("state.") || type.StartsWith("phase."))
        {
            var fields = new List<DesignTreeField> { Number("healthMin", "最低生命值比例", 0, "", 0, 1), Number("healthMax", "最高生命值比例", 1, "", 0, 1) };
            if (type == "state.combat") fields.Add(Number("chaseMeters", "追击距离（0 为不限）", 100, " m")); return fields.ToArray();
        }
        if (type.StartsWith("action."))
        {
            string action = type[7..]; var fields = new List<DesignTreeField> { Toggle("interruptible", "可以打断", true), Choice("motion", "运动类型", "按行为默认", "闲置", "低速移动", "中速移动", "高速移动", "警惕", "近战攻击", "远程攻击", "防御", "技能", "倒地", "受击", "跳跃") };
            if (action is "wait" or "point_patrol" or "route_patrol" or "spawn_patrol") fields.Add(Number("waitSeconds", "等待时间（待机为0时持续）", 1, " s"));
            if (action is "point_patrol" or "point_flee") fields.Add(new("pointId", "场景点位标识"));
            if (action is "route_patrol" or "route_flee") fields.Add(new("routeId", "场景路线标识"));
            if (action == "route_patrol") fields.Add(Choice("routeMode", "巡逻方式", "沿路线往返", "依次循环"));
            if (action == "route_flee") { fields.Add(Toggle("useOnce", "仅使用一次", true)); fields.Add(Number("deviationMeters", "导航可偏离范围", 0, " m")); }
            if (action is "melee" or "ranged" or "buff") fields.Add(Reference("skillId", "技能物品", "skill"));
            if (action == "melee") fields.Add(Number("releaseMeters", "近战释放距离", 2, " m", .01));
            if (action is "alert" or "defend" or "ranged") { fields.Add(Number("minMeters", "最小敌人距离", 3, " m")); fields.Add(Number("maxMeters", "最大敌人距离", 6, " m")); }
            if (action == "random_flee") { fields.Add(Number("stepMeters", "单次逃跑距离", 10, " m", .01)); fields.Add(Number("safeMeters", "安全距离", 20, " m", .01)); }
            return fields.ToArray();
        }
        if (type == "start") return [];
        var result = new List<DesignTreeField> { new("prompt", "交互提示文本", "multiline"), new("iconId", "图标", "asset") };
        if (type is "entrance" or "dialogue" or "quest") result.Add(new("dialogue", "角色发言文本", "multiline"));
        if (type is not ("entrance" or "exit")) result.Add(Toggle("closeDialogue", "执行后关闭交互对话框"));
        if (type != "exit")
        {
            result.Add(List("requirements", "节点限制（全部满足）", Choice("kind", "限制类型", "物品", "属性", "状态", "任务"), new("id", "物品 / 属性 / 状态 / 任务标识"), Number("value", "数量 / 最低属性值", 1), Choice("questState", "允许的任务状态", "未接取", "进行中", "已完成", "已领取奖励", "已失败"), Choice("effect", "生效方式", "显示与执行", "仅显示", "仅执行")));
        }
        switch (type)
        {
            case "chest": result.Add(Inventory("items", "宝箱物品")); result.Add(new("completionLimit", "获取完成限定数量（0 为全部）", "integer", "0")); break;
            case "warehouse": result.Add(new("slotCount", "仓库槽位数量", "integer", "100", 1)); break;
            case "trade": result.Add(List("goods", "商品清单", Reference("itemId", "物品"), new("quantity", "库存数量", "integer", "1", 0), Toggle("limited", "有限库存", true))); result.Add(Reference("currencyId", "货币物品")); result.Add(Number("sellRate", "售卖价值比例", 1)); result.Add(Number("purchaseRate", "收购价值比例", 1)); break;
            case "mechanism": result.Add(new("mechanismId", "机关功能标识")); result.Add(Choice("initialState", "初始机关状态", "关闭", "开启", "锁定")); result.Add(new("openPrompt", "开启时提示文本")); result.Add(new("closedPrompt", "关闭时提示文本")); break;
            case "transfer": result.Add(Inventory("items", "物品传递清单")); result.Add(Choice("direction", "物品传递方向", "给予玩家", "从玩家收取")); break;
            case "page": result.Add(new("pageId", "功能页面标识")); result.Add(new("serviceId", "关联服务标识（可选）")); break;
            case "quest": result.Add(new("seriesId", "任务系列标识")); result.Add(new("questId", "任务标识")); result.Add(Toggle("useQuestText", "使用任务可视化文本", true)); result.Add(Choice("operation", "任务操作", "按当前进度自动处理", "接取任务", "提交任务", "查看任务")); break;
        }
        return result.ToArray();
    }
    /// <summary>生成字段默认值，不覆盖已有配置。</summary>
    public static void FillDefaults(JsonObject data, IEnumerable<DesignTreeField> fields)
    {
        foreach (var f in fields)
            if (!data.ContainsKey(f.Key)) data[f.Key] = f.Kind switch { "bool" => JsonValue.Create(f.Default == "true"), "number" => JsonValue.Create(double.Parse(f.Default, System.Globalization.CultureInfo.InvariantCulture)), "integer" => JsonValue.Create(int.Parse(f.Default, System.Globalization.CultureInfo.InvariantCulture)), "list" => new JsonArray(), _ => JsonValue.Create(f.Default) };
    }
    /// <summary>安全读取数值，缺失或类型错误返回非有限值供校验。</summary>
    public static double Value(JsonObject data, string key) => double.TryParse(data[key]?.ToJsonString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double value) ? value : double.NaN;
    /// <summary>读取开关，错误类型按关闭处理并由字段校验报告。</summary>
    public static bool Enabled(JsonObject data, string key) => data[key] is JsonValue v && v.TryGetValue<bool>(out bool enabled) && enabled;
    /// <summary>读取文本字段，不转换其他 JSON 类型。</summary>
    public static string Text(JsonObject data, string key) => data[key] is JsonValue v && v.TryGetValue<string>(out var text) ? text : "";
    /// <summary>检查新增连接；行为图允许共享状态和同类行为，交互图保持单父无环。</summary>
    public static string ConnectionError(DesignTreeDocument doc, string parent, string child)
    {
        var a = doc.Nodes.FirstOrDefault(n => n.Id == parent); var b = doc.Nodes.FirstOrDefault(n => n.Id == child);
        if (a == null || b == null || a == b) return "请选择两个不同且存在的节点。";
        if (a.Children.Contains(child)) return "这两个节点已经连接。";
        if (Fixed(b.Type)) return "固定入口不能连接父节点。";
        if (doc.Kind == "behavior")
        {
            bool valid = a.Type.StartsWith("entry.") && b.Type.StartsWith("state.") && (a.Type == "entry.death" ? b.Type == "state.death" : b.Type != "state.death")
                || a.Type.StartsWith("state.") && b.Type == "phase." + a.Type[6..]
                || a.Type.StartsWith("phase.") && b.Type.StartsWith("action.") && Actions.GetValueOrDefault(b.Type[7..]) == a.Type[6..];
            if (!valid) return "只允许连接：入口 → 状态 → 同类阶段 → 同类行为；死亡使用专属分支。";
            if (b.Type.StartsWith("phase.") && doc.Nodes.Any(n => n.Children.Contains(child))) return "阶段只能属于一个状态。";
        }
        else
        {
            if (a.Type == "exit") return "退出节点不能连接子项。";
            if (b.Type == "entrance" && a.Type != "start") return "入口只能连接开始节点。";
            if (doc.Nodes.Any(n => n.Children.Contains(child))) return "交互节点只能有一个父项。";
        }
        var seen = new HashSet<string>(); var pending = new Stack<string>(); pending.Push(child);
        var lookup = doc.Nodes.ToDictionary(n => n.Id);
        while (pending.TryPop(out string? id)) { if (id == parent) return "不能创建循环连接。"; if (!seen.Add(id) || !lookup.TryGetValue(id, out var node)) continue; foreach (string next in node.Children) pending.Push(next); }
        return "";
    }
    /// <summary>检查草稿完整性与参数，返回可定位的中文诊断；不会阻止本地保存。</summary>
    public static List<string> Validate(DesignTreeDocument doc)
    {
        var errors = new List<string>(); var lookup = doc.Nodes.ToDictionary(n => n.Id);
        // 对属性类型和数值范围使用同一份界面字段定义。
        void Check(JsonObject data, IEnumerable<DesignTreeField> fields, string owner)
        {
            foreach (var f in fields)
            {
                var value = data[f.Key]; bool valid;
                if (f.Kind is "number" or "integer") { double number = Value(data, f.Key); valid = double.IsFinite(number) && number >= f.Min && number <= f.Max && (f.Kind != "integer" || number == Math.Truncate(number)); }
                else if (f.Kind == "bool") valid = value is JsonValue b && b.TryGetValue<bool>(out _);
                else if (f.Kind == "list") { valid = value is JsonArray; if (value is JsonArray rows) foreach (var row in rows) { if (row is JsonObject obj) Check(obj, f.Children!, owner + " / " + f.Label); else errors.Add(owner + "：" + f.Label + "存在非法列表行"); } }
                else { valid = value is JsonValue t && t.TryGetValue<string>(out string? text) && (f.Options == null || f.Options.Contains(text)); }
                if (!valid) errors.Add(owner + "：" + f.Label + "缺失、类型或范围不正确");
            }
        }
        Check(doc.Settings, Settings(doc.Kind), "整树配置");
        foreach (string type in doc.Kind == "behavior" ? Entries : new[] { "start" }) if (doc.Nodes.Count(n => n.Type == type) != 1) errors.Add("必须保留一个“" + Label(type) + "”固定入口");
        var reached = new HashSet<string>(); var pending = new Stack<string>(doc.Nodes.Where(n => Fixed(n.Type)).Select(n => n.Id));
        while (pending.TryPop(out string? id)) if (reached.Add(id) && lookup.TryGetValue(id, out var node)) foreach (string next in node.Children) pending.Push(next);
        foreach (var n in doc.Nodes)
        {
            string owner = n.Title; Check(n.Parameters, Fields(n.Type), owner);
            if (string.IsNullOrWhiteSpace(owner)) errors.Add("存在未命名节点：" + n.Id);
            if (!reached.Contains(n.Id)) errors.Add(owner + "：未连接到固定入口");
            foreach (string child in n.Children.ToArray())
            {
                // 临时移除当前边，复用连线检查，不改变保存数据。
                int index = n.Children.IndexOf(child); n.Children.RemoveAt(index); string reason;
                try { reason = ConnectionError(doc, n.Id, child); } finally { n.Children.Insert(index, child); }
                if (reason != "") errors.Add(owner + "：" + reason);
            }
            if (doc.Kind == "behavior")
            {
                if ((n.Type.StartsWith("entry.") || n.Type.StartsWith("state.") || n.Type.StartsWith("phase.")) && n.Children.Count == 0) errors.Add(owner + "：尚未连接子节点");
                if (n.Type.StartsWith("state.") || n.Type.StartsWith("phase."))
                {
                    double min = Value(n.Parameters, "healthMin"), max = Value(n.Parameters, "healthMax");
                    if (min > max) errors.Add(owner + "：生命值下限不能大于上限");
                    if (n.Type.StartsWith("state.")) foreach (string child in n.Children) if (lookup.TryGetValue(child, out var phase) && (Value(phase.Parameters, "healthMin") < min || Value(phase.Parameters, "healthMax") > max)) errors.Add(phase.Title + "：阶段生命值区间必须包含于父状态区间内");
                }
                if (n.Type is "action.point_patrol" or "action.point_flee" && Text(n.Parameters, "pointId") == "") errors.Add(owner + "：请填写点位标识");
                if (n.Type is "action.route_patrol" or "action.route_flee" && Text(n.Parameters, "routeId") == "") errors.Add(owner + "：请填写路线标识");
                if (n.Type is "action.melee" or "action.ranged" or "action.buff" && Text(n.Parameters, "skillId") == "") errors.Add(owner + "：请选择技能物品");
                if (n.Type is "action.alert" or "action.defend" or "action.ranged" && Value(n.Parameters, "minMeters") > Value(n.Parameters, "maxMeters")) errors.Add(owner + "：最小敌人距离不能大于最大距离");
            }
            else
            {
                if (Features.Contains(n.Type))
                {
                    if (!Enabled(doc.Settings, "enable_" + n.Type)) errors.Add(owner + "：整树配置尚未启用" + Label(n.Type) + "功能");
                    if (!Enabled(doc.Settings, "multiple_" + n.Type) && doc.Nodes.Count(o => o.Type == n.Type) > 1) errors.Add(owner + "：该功能默认只允许一个节点");
                }
                if (n.Type == "quest" && (Text(n.Parameters, "seriesId") == "" || Text(n.Parameters, "questId") == "")) errors.Add(owner + "：请填写任务系列与任务标识");
                if (n.Type == "page" && Text(n.Parameters, "pageId") == "") errors.Add(owner + "：请填写功能页面标识");
                if (n.Parameters["requirements"] is JsonArray requirements) foreach (var row in requirements.OfType<JsonObject>()) if (Text(row, "id") == "") errors.Add(owner + "：节点限制缺少目标标识");
                foreach (string key in new[] { "items", "goods" }) if (n.Parameters[key] is JsonArray rows) foreach (var row in rows.OfType<JsonObject>()) if (Text(row, "itemId") == "") errors.Add(owner + "：物品清单存在未选择的物品");
            }
        }
        if (doc.Kind == "behavior")
        {
            if (Value(doc.Settings, "nearExitMeters") <= Value(doc.Settings, "nearEnterMeters")) errors.Add("事件分析：靠近退出距离必须严格大于进入距离");
            if (Enabled(doc.Settings, "vision") && Value(doc.Settings, "loseSightMeters") < Value(doc.Settings, "sightMeters")) errors.Add("视觉配置：丢失目标距离不能小于发现距离");
        }
        return errors.Distinct().ToList();
    }
}
