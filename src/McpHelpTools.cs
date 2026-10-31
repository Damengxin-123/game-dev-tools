using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace GameDevTools;

/// <summary>无需打开项目即可查询的 MCP 功能说明，参数模式复用实际工具目录。</summary>
public static class McpHelpTools
{
    /// <summary>功能说明查询接口的稳定名称。</summary>
    public const string Name = "help.query";

    /// <summary>公开只读查询接口，空参数返回功能索引。</summary>
    public static object[] Catalog() => [new {
        name = Name, title = "功能说明／查询使用方法",
        description = "按中文功能名、关键词、分类或完整接口名查询使用说明、实际参数模式和调用示例。不填 query 返回功能索引；无需打开项目，分类关闭时仍可查阅说明，但不能执行对应业务工具。",
        inputSchema = new { type = "object", properties = new { query = new { type = "string", description = "例如：关卡设计、绘图、物品配置、词条、level.apply、item.save_record；留空查看索引" } }, additionalProperties = false },
        annotations = new { readOnlyHint = true, destructiveHint = false, openWorldHint = false }
    }];

    /// <summary>查询说明并附带实时分类状态；仅生成文档，不读取或修改业务数据。</summary>
    public static object Execute(JsonElement args, bool levelEnabled, bool itemEnabled)
    {
        if (args.ValueKind != JsonValueKind.Object || args.EnumerateObject().Any(p => p.Name != "query")) throw new ArgumentException("arguments 必须是对象，且仅支持 query 参数。");
        string query = "";
        if (args.TryGetProperty("query", out var value))
        {
            if (value.ValueKind != JsonValueKind.String) throw new ArgumentException("query 必须是字符串。");
            query = value.GetString()!.Trim();
            if (query.Length > 200) throw new ArgumentException("查询内容最多 200 个字符，请使用功能关键词或接口名。");
        }
        var groups = new[] {
            new { id = "level", title = "关卡设计", aliases = "项目 工作空间 新建 创建 打开 保存 关卡布局 绘图 地图 建筑 道路 NPC", enabled = levelEnabled,
                prerequisites = "在 MCP 服务页启用关卡设计。无需事先创建项目：先调用 project.get_workspace，再通过 project.create/open 和 level.create/open 准备目标。绘图前核对项目、path、title。",
                workflow = new[] { "先调用 project.get_workspace 获取项目、关卡列表和 workspaceRevision。无项目时 project.create（parent 可省略，使用默认位置）或 project.open。", "为了把新想法画给用户，优先在合适项目中用 level.create 新建中文命名关卡，避免混入已有布局；创建和打开均须传入最新 expectedWorkspaceRevision。", "调用 level.get_document 获取当前 revision、hasDraft 和 interacting；有草稿或正在拖动时等待用户完成。", "用 level.get_presets 查询预设，用 level.list_objects、level.get_objects 获取真实对象 ID 和坐标。", "仅按用户任务调用 level.apply，expectedRevision 使用最新字符串版本；成功后使用返回的新版本。批次任意失败全部不生效，一次批次对应一次撤销。", "绘图后用 level.view 展示全图、level.capture 看图检查，最后用当前 path 和最新 revision 调用 level.save 保存，再向用户解释设计与保存位置。修改实时显示，保留撤销历史；未保存的人工内容不自动丢弃。" }, catalog = ProjectMcpTools.Catalog().Concat(LevelMcpTools.Catalog()).ToArray() },
            new { id = "item", title = "物品配置", aliases = "物品 词条 图标 资源 分类 稀有度 角色属性", enabled = itemEnabled,
                prerequisites = "在 MCP 服务页启用物品配置，并在物品配置页打开目标数据目录；不是资源管理页面的通用文件操作接口。",
                workflow = new[] { "调用 item.get_catalog 获取当前整数 revision、有效分类、属性、效果和 itemExample、affixExample。", "用 item.list_records 搜索，或用 item.get_record 读取完整记录；kind 为 items（物品）、affixes（词条）、assets（图标）。", "按读取到的真实字段构造记录；所有写入使用最新整数 expectedRevision，后续写入使用上一次返回的 revision。示例中的 0 只是占位，不能照抄。", "成功写入立即保存并刷新界面。人工草稿未保存、外部文件改动、锁或引用冲突时先解决冲突，重新读取后再操作；不要覆盖用户修改。" }, catalog = ItemMcpTools.Catalog() },
            new { id = "help", title = "功能说明", aliases = "帮助 使用说明 功能查询", enabled = true,
                prerequisites = "保持软件与本机 MCP 服务运行，无需打开项目。", workflow = new[] { "空 query 获取索引；再用中文关键词、分类 ID 或完整工具名查询详情。", "查看 enabled、前提条件、workflow、inputSchema 和 example，再按用户任务调用业务接口。", "分类关闭时只能查阅说明，请用户在软件中启用；未找到时缩短关键词，不要猜测不存在的接口。" }, catalog = Catalog() }
        };
        var entries = groups.SelectMany(g => g.catalog.Select(t => new { group = g, tool = JsonSerializer.SerializeToElement(t, McpServer.Json) })).ToArray();
        var exact = entries.Where(e => e.tool.GetProperty("name").GetString()!.Equals(query, StringComparison.OrdinalIgnoreCase)).ToArray();
        var matches = query.Length == 0 ? [] : exact.Length > 0 ? exact : entries.Where(e =>
            e.group.id.Equals(query, StringComparison.OrdinalIgnoreCase) || e.group.title.Contains(query, StringComparison.OrdinalIgnoreCase) || e.group.aliases.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            e.tool.GetProperty("name").GetString()!.Contains(query, StringComparison.OrdinalIgnoreCase) || e.tool.GetProperty("title").GetString()!.Contains(query, StringComparison.OrdinalIgnoreCase) || e.tool.GetProperty("description").GetString()!.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
        var data = new {
            query, mode = query.Length == 0 ? "index" : matches.Length > 0 ? "details" : "not_found", found = query.Length == 0 || matches.Length > 0,
            note = "说明可始终查询；enabled 仅表示分类开关，实际调用还需满足前提条件。仅执行用户已提出的任务；读取说明本身不授权任何修改。长度用米、时间用秒，显示两位小数；关卡 X 向右、Y 向下，透明颜色用 Qt #AARRGGBB。",
            categories = groups.Select(g => new { g.id, g.title, g.enabled, tools = entries.Where(e => e.group.id == g.id).Select(e => new { name = e.tool.GetProperty("name").GetString(), title = e.tool.GetProperty("title").GetString() }) }),
            matches = matches.Select(e => new { category = e.group.title, e.group.enabled, e.group.prerequisites, e.group.workflow, tool = e.tool, usage = Usage(e.tool.GetProperty("name").GetString()!), example = new { method = "tools/call", @params = new { name = e.tool.GetProperty("name").GetString(), arguments = Example(e.tool.GetProperty("name").GetString()!) } } }),
            nextStep = query.Length == 0 ? "根据用户任务选择索引中的分类或接口，用 help.query 查询详情。" : matches.Length == 0 ? "未找到匹配功能，请使用 categories 中的中文分类或完整工具名重试；当前没有说明的页面不能通过 MCP 直接操作。" : "按匹配项说明与真实参数执行用户任务；占位版本、ID、分类和路径须替换为读取到的实际值。"
        };
        return new { content = new[] { new { type = "text", text = JsonSerializer.Serialize(data, McpServer.Json) } }, structuredContent = data, isError = false };
    }

    /// <summary>补充单个接口的业务约束，帮助 AI 正确解释实际参数模式。</summary>
    private static string Usage(string name) => name switch {
        "project.get_workspace" => "即使没有项目也可调用；currentLevel 或 project 为 null 表示尚未打开。返回 defaultProjectParent、unsavedAreas、levels 和最近项目。切换操作使用最新 workspaceRevision。",
        "project.create" => "name 为新项目文件夹及显示名称；省略 parent 时使用默认的游戏设计项目目录。指定 parent 时必须是已有绝对目录。同名目录拒绝覆盖。会打开新项目，再调用 level.create 准备画布。",
        "project.open" => "path 是项目目录，不是单个关卡或旧版 DesktopTool 文件。复用项目独占锁和所有页面绑定。未保存内容须先处理。",
        "level.create" => "需要已打开项目；category 可省略或使用 主城/街区 等相对分类。创建空白文件并打开画布，同名自动加序号。返回 currentLevel.path 和 revision。禁止 ../ 和项目外分类。",
        "level.open" => "从 project.get_workspace 的 levels 中选择 path；仅打开当前项目内关卡。返回当前关卡状态，接着读取完整文档和预设。",
        "level.save" => "path 与 expectedRevision 必须对应当前关卡；保存采用原子替换且保留锁及撤销历史。不会自动完成草稿或触发待处理的人工切换，错误时重新读取或等待用户完成操作。",
        "level.get_document" => "includeObjects=true 时返回全部正式对象及设置，包含尚未保存的正式修改；草稿不属于正式对象。",
        "level.list_objects" => "query 按名称包含匹配，preset 完全匹配；kind 为 points、polyline 或 polygon。使用 nextOffset 继续分页。",
        "level.get_objects" => "ids 必须来自当前关卡；一次 1 至 256 个，返回完整顶点、颜色、尺寸和图层。",
        "level.get_presets" => "创建对象前查询有效预设，避免猜测预设名称、类型和默认尺寸。",
        "level.apply" => "create 自动分配 ID；update 必须提供 id，只更新已提供字段，points 替换全部顶点；delete 的 object 只能包含 id。每批最多 128 项、8192 个顶点，单对象最多 2048 点；折线至少 2 点、多边形至少 3 点。新对象在顶层。",
        "level.history" => "action=undo（撤销）或 redo（重做），必须先读取当前 revision；会影响最近一次完整编辑操作。",
        "level.view" => "id 可选；fit 默认 true，用于查看全图。仅改变当前视图和选中对象。",
        "level.capture" => "width 为 256 至 2048 的整数，默认 1280；返回 MCP image PNG 内容，软件须运行在图形模式。",
        "item.get_catalog" => "获取有效枚举和新建模板，复制 itemExample 或 affixExample 后修改需要的字段；新建时省略模板 id，由软件分配。",
        "item.get_snapshot" => "返回完整业务 JSON，包含 revision 和扩展字段。数据量较大时优先分页查询。",
        "item.list_records" => "kind 必填；search 搜索名称及分类，category 包含后代，offset 默认 0、limit 为 1 至 200。用 total 与已读数量判断是否继续分页。",
        "item.get_record" => "kind 与 id 必填；使用返回的完整记录及 revision 准备后续修改。",
        "item.save_record" => "record 省略 id 新建物品或词条，带真实 id 更新且只覆盖提供字段；分类必须有效。assets 只能更新名称与分类，新增图标使用 item.import_resources。",
        "item.delete_record" => "只能删除未被引用的记录；先确认真实 kind、id 和最新修订号。",
        "item.edit_category" => "add 时 path 是父路径，name 是新单层名称；rename 时 path 是目标且 name 必填；delete 只能删除空分类。重命名联动下级记录。",
        "item.import_resources" => "paths 为当前服务所在电脑的真实绝对图片路径，一次 1 至 200 项；category 使用实际有效资源分类。",
        "item.get_image" => "id 必须来自 kind=assets 的登记图标，返回 MCP image 缩略图内容。",
        _ => "query 留空返回功能索引；中文关键词返回相关功能，完整接口名仅返回该接口。"
    };

    /// <summary>提供与实际参数模式对应的调用参数模板；动态标识由 AI 读取后替换。</summary>
    private static JsonElement Example(string name) => JsonSerializer.Deserialize<JsonElement>(name switch {
        "project.create" => "{\"name\":\"海滨构想\",\"expectedWorkspaceRevision\":\"刚读取的workspaceRevision\"}",
        "project.open" => "{\"path\":\"从最近项目读取的绝对目录\",\"expectedWorkspaceRevision\":\"刚读取的workspaceRevision\"}",
        "level.create" => "{\"title\":\"海滨广场方案\",\"expectedWorkspaceRevision\":\"刚读取的workspaceRevision\"}",
        "level.open" => "{\"path\":\"从关卡列表读取的path\",\"expectedWorkspaceRevision\":\"刚读取的workspaceRevision\"}",
        "level.save" => "{\"path\":\"当前关卡绝对路径\",\"expectedRevision\":\"绘图后最新的revision\"}",
        "level.get_document" => "{\"includeObjects\":true}",
        "level.list_objects" => "{\"query\":\"公会\",\"offset\":0,\"limit\":50}",
        "level.get_objects" => "{\"ids\":[\"从列表读取的对象ID\"]}",
        "level.apply" => "{\"expectedRevision\":\"从当前关卡读取的revision\",\"operations\":[{\"action\":\"create\",\"object\":{\"preset\":\"建筑\",\"name\":\"新建商铺\",\"points\":[[10.00,10.00],[22.00,10.00],[22.00,18.00],[10.00,18.00]]}}]}",
        "level.history" => "{\"expectedRevision\":\"从当前关卡读取的revision\",\"action\":\"undo\"}",
        "level.view" => "{\"fit\":true}",
        "level.capture" => "{\"width\":1280}",
        "item.list_records" => "{\"kind\":\"items\",\"search\":\"药水\",\"offset\":0,\"limit\":50}",
        "item.get_record" => "{\"kind\":\"items\",\"id\":\"从列表读取的记录ID\"}",
        "item.save_record" => "{\"kind\":\"items\",\"expectedRevision\":0,\"record\":{\"name\":\"新建材料\",\"category\":\"物品.材料\"}}",
        "item.delete_record" => "{\"kind\":\"items\",\"id\":\"从列表读取的记录ID\",\"expectedRevision\":0}",
        "item.edit_category" => "{\"kind\":\"items\",\"action\":\"add\",\"path\":\"物品\",\"name\":\"新分类\",\"expectedRevision\":0}",
        "item.import_resources" => "{\"paths\":[\"C:\\\\图标\\\\药水.png\"],\"category\":\"从目录读取的资源分类\",\"expectedRevision\":0}",
        "item.get_image" => "{\"id\":\"从assets列表读取的图标ID\"}",
        Name => "{\"query\":\"关卡设计\"}",
        _ => "{}"
    });
}
