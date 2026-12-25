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
    public static object Execute(JsonElement args, bool levelEnabled, bool itemEnabled, bool charactersEnabled = true, bool backgroundEnabled = true, bool documentsEnabled = true, bool editorsEnabled = true, bool interactablesEnabled = true)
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
            new { id = "item", title = "物品配置", aliases = "物品 集合 词条 图标 项目资源 资源 分类 稀有度 角色属性 可交互单位 interactables", enabled = itemEnabled,
                prerequisites = "在 MCP 服务页启用物品配置，并在物品配置页打开目标数据目录；不是资源管理页面的通用文件操作接口。",
                workflow = new[] { "调用 item.get_catalog 获取物品集合 collections、当前整数 revision、有效分类、属性、效果和 itemExample、affixExample。", "用 item.list_records 搜索，或用 item.get_record 读取完整记录；kind 为 items（物品）、affixes（词条）、assets（图标）、interactables（可交互单位）。", "按读取到的真实字段构造记录；所有写入使用最新整数 expectedRevision，后续写入使用上一次返回的 revision。示例中的 0 只是占位，不能照抄。", "成功写入立即保存并刷新界面。人工草稿未保存、外部文件改动、锁或引用冲突时先解决冲突，重新读取后再操作；不要覆盖用户修改。" }, catalog = ItemMcpTools.Catalog() },
            new { id = "interactables", title = "可交互单位", aliases = "交互单位 单位集合 可破坏 功能 设定 效果图", enabled = interactablesEnabled,
                prerequisites = "启用可交互单位分类，创建或打开游戏项目；无需打开关卡，与物品和图标共享整数版本。",
                workflow = new[] { "先 get_document 核对 path、revision、hasDraft、collections、units 和 images。所有读取仅返回已保存数据。", "edit_collection 的 add 新建集合；rename、duplicate、delete 使用真实集合 id；删除集合同时删除成员。", "save_unit 的 unit 新增必须包含 name 和 collectionId；更新提供 id，只覆盖传入字段。function 为功能，description 为设定，destructible 为是否可破坏，iconId 为效果图资源 ID。", "import_image 用本机图片绝对路径导入，返回 id 和新 revision；再 save_unit 设置 iconId，空字符串移除图片。get_image 返回 PNG 缩略图。", "list_units 支持集合过滤和名称、功能、设定全文搜索；duplicate_unit 可复制至另一集合；delete_unit 删除指定单位。", "写入 expectedRevision 使用当前整数版本，成功立即保存并同步页面；共享库人工草稿、弹窗、版本过期及磁盘冲突时拒绝写入。图片导入和单位绑定为两个独立保存步骤。" }, catalog = InteractableMcpTools.Catalog() },
            new { id = "characters", title = "人物设计", aliases = "人物 角色 NPC 怪物 简介 正文 设定 项目列表 分类", enabled = charactersEnabled,
                prerequisites = "在 MCP 服务页启用人物设计，并创建或打开游戏项目；无需打开关卡。项目创建与切换可复用 project.*，该组工具位于关卡设计分类。",
                workflow = new[] { "先调用 characters.get_document 获取项目资料路径、当前字符串 revision 和多级分类 ID。", "用 list_entries 全文搜索和分页，get_entry 读取名称、类型、简介与完整正文。includeEntries=true 可一次读取完整资料库。", "写入前核对目标和最新 revision；save_entry 省略 id 新建，带 id 仅修改提供字段，category 使用分类 ID。edit_category 管理目录，duplicate_entry 复制，delete_entry 删除。", "成功写入立即保存并刷新页面，保留界面撤销历史。存在人工未保存内容、弹窗或外部文件冲突时拒绝写入；失败后重新读取，不自动保存人工草稿。" }, catalog = LoreMcpTools.Catalog("characters") },
            new { id = "background", title = "背景设定", aliases = "背景 世界观 历史 地理 组织 规则 正文 设定 项目列表 分类", enabled = backgroundEnabled,
                prerequisites = "在 MCP 服务页启用背景设定，并创建或打开游戏项目；无需打开关卡。项目创建与切换可复用 project.*，该组工具位于关卡设计分类。",
                workflow = new[] { "先调用 background.get_document 获取项目资料路径、当前字符串 revision 和多级分类 ID。", "用 list_entries 全文搜索和分页，get_entry 读取名称、类型、简介与完整正文。includeEntries=true 可一次读取完整资料库。", "写入前核对目标和最新 revision；save_entry 省略 id 新建，带 id 仅修改提供字段，category 使用分类 ID。edit_category 管理目录，duplicate_entry 复制，delete_entry 删除。", "成功写入立即保存并刷新页面，保留界面撤销历史。存在人工未保存内容、弹窗或外部文件冲突时拒绝写入；失败后重新读取，不自动保存人工草稿。" }, catalog = LoreMcpTools.Catalog("background") },
            new { id = "documents", title = "文档", aliases = "富文本 HTML 文档库 分类 正文 样式 DaDocH", enabled = documentsEnabled,
                prerequisites = "启用文档分类，并创建或打开游戏项目。仅访问当前项目目录内的“文档”资料库；切换项目后需重新读取 revision。",
                workflow = new[] { "调用 documents.get_library 读取分类及 revision；list_documents 按标题或分类分页查找，get_document 读取已保存的 HTML 与样式。", "save_document 省略 id 新建，提供 id 仅更新指定字段；写入必须使用最新 expectedRevision，立即保存并刷新列表。", "move_document 移动排序；edit_category 新建、重命名或删除空分类；delete_document 删除指定记录。", "文档处于编辑状态时拒绝写入，请用户先保存并关闭。锁定文档读取失败，不通过 MCP 接收密码或更改密码锁。HTML 图片只接受内嵌 data URL。" }, catalog = DocumentMcpTools.Catalog() },
            new { id = "editors", title = "节点图 时间线 UI设计 资源管理 软件设置", aliases = "graph timeline ui resources app 主题 设置 素材 控件 图像 字体 回收站", enabled = editorsEnabled,
                prerequisites = "除 app 软件设置外，需创建或打开游戏项目；编辑节点图前先通过 graph.manage 创建或打开文件。", workflow = new[] { "先调用对应分类 get_document，读取 revision、document、目录和 example。", "apply.patch 递归合并对象，数组显式整段替换；保留未涉及成员及 ID。graph.get_document 的 example 展示节点与连线。", "manage 管理节点图与分类或通用资源；ui.import_asset 返回可用于图像或字体字段的相对路径。", "写入使用最新 expectedRevision 并立即保存；人工草稿、输入焦点、弹窗或外部冲突时拒绝。history 撤销或重做一次并保存。" }, catalog = EditorMcpTools.Catalog() },
            new { id = "help", title = "功能说明", aliases = "帮助 使用说明 功能查询", enabled = true,
                prerequisites = "保持软件与本机 MCP 服务运行，无需打开项目。", workflow = new[] { "空 query 获取索引；再用中文关键词、分类 ID 或完整工具名查询详情。", "查看 enabled、前提条件、workflow、inputSchema 和 example，再按用户任务调用业务接口。", "分类关闭时只能查阅说明，请用户在软件中启用；未找到时缩短关键词，不要猜测不存在的接口。" }, catalog = Catalog() }
        };
        var entries = groups.SelectMany(g => g.catalog.Select(t => new { group = g, tool = JsonSerializer.SerializeToElement(t, McpServer.Json) })).ToArray();
        var exact = entries.Where(e => e.tool.GetProperty("name").GetString()!.Equals(query, StringComparison.OrdinalIgnoreCase)).ToArray();
        // 共享分类开关的编辑器仍可按功能名分别查阅说明。
        var editor = EditorMcpTools.Groups.FirstOrDefault(g => g.Key.Equals(query, StringComparison.OrdinalIgnoreCase) || g.Value == query).Key;
        var matches = query.Length == 0 ? [] : exact.Length > 0 ? exact : editor != null
            ? entries.Where(e => e.tool.GetProperty("name").GetString()!.StartsWith(editor + ".", StringComparison.Ordinal)).ToArray()
            : entries.Where(e =>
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
        "level.configure" => "title 修改标题；settings 局部更新网格、角度吸附与辅助显示；order 必须提供全部对象 ID，按底层到顶层排列。需要最新 expectedRevision，修改后调用 level.save。",
        "level.history" => "action=undo（撤销）或 redo（重做），必须先读取当前 revision；会影响最近一次完整编辑操作。",
        "level.view" => "id 可选；fit 默认 true，用于查看全图。仅改变当前视图和选中对象。",
        "level.capture" => "width 为 256 至 2048 的整数，默认 1280；返回 MCP image PNG 内容，软件须运行在图形模式。",
        "item.edit_collection" => "kind 为 items（物品）、affixes（词条）、assets（项目资源图标），省略默认为 items；add 新建集合（name、category），defaultIconCollectionId 可指定默认图标集合；configure 更新集合设置，rename 改名；duplicate 复制全部成员；delete 删除集合和成员，有外部引用时拒绝。使用最新 expectedRevision。",
        "item.get_catalog" => "获取物品集合 collections、有效枚举和新建模板，复制 itemExample 或 affixExample 后修改需要的字段；新建时省略模板 id，由软件分配。",
        "item.get_snapshot" => "返回完整业务 JSON，包含 revision 和扩展字段。数据量较大时优先分页查询。",
        "item.list_records" => "kind 必填；collectionId 按集合筛选物品、词条或图标；search 搜索名称及分类，category 包含后代，offset 默认 0、limit 为 1 至 200。用 total 与已读数量判断是否继续分页。",
        "item.get_record" => "kind 与 id 必填；使用返回的完整记录及 revision 准备后续修改。",
        "item.save_record" => "record 省略 id 新建物品或词条，带真实 id 更新且只覆盖提供字段；分类必须有效，collectionId 指定同类型集合；省略集合时按类型兼容归组。assets 只能更新名称、分类与集合归属，新增图标使用 item.import_resources。",
        "item.delete_record" => "只能删除未被引用的记录；先确认真实 kind、id 和最新修订号。",
        "item.edit_category" => "add 时 path 是父路径，name 是新单层名称；rename 时 path 是目标且 name 必填；delete 只能删除空分类。重命名联动下级记录。",
        "item.import_resources" => "paths 为当前服务所在电脑的真实绝对图片路径，一次 1 至 200 项；collectionId 使用项目资源中实际的图标集合标识；category 可省略，采用集合类型。",
        "item.get_image" => "id 必须来自 kind=assets 的登记图标，返回 MCP image 缩略图内容。",
        _ when name.StartsWith("interactables.") => "通过 get_document 读取真实集合和图片 ID、最新整数 revision；save_unit 新增必须提供 name、collectionId，更新只覆盖已提供字段。效果图使用 iconId，空字符串移除；导入后使用返回的新版本继续绑定。delete 集合会删除其全部成员。人工草稿、版本或文件冲突均不覆盖。",
        _ when name.StartsWith("documents.") => "先创建或打开游戏项目，再 get_library 读取最新 revision。写入传 expectedRevision，自动保存。正文为 HTML；局部更新保留未提供的字段。人工文档处于编辑状态时拒绝写入；只读返回已保存内容。分类为单层，default 为默认分类。MCP 不提供密码和导入导出弹窗接口。",
        _ when name.StartsWith("characters.") || name.StartsWith("background.") => "分类目录和条目使用稳定 ID；空 parent 或 category 为根目录。edit_category 的 add 新建、update 重命名或移动、delete 仅删空分类；save_entry 只覆盖提供字段。所有写入传入本功能当前资料库最新字符串 expectedRevision，成功立即保存；人工修改未保存时拒绝写入。",
        "graph.manage" => "使用 catalog 返回的项目内绝对路径。create、add_category 提供 title。copy、move、move_category 提供源 path 和目标 title。目标 parent 默认根目录。open、delete 和 delete_category 提供源 path。分类仅能在空时删除。",
        "graph.get_document" or "graph.apply" => EditorMcpTools.GraphUsage,
        _ when EditorMcpTools.Names.Contains(name) => "先读取对应 get_document。apply 使用 patch 对象局部合并，数组完整替换；保留其他成员和稳定 ID。manage 按 action 使用路径或 ID。写入 expectedRevision 必须为最新返回值。时间线为故事年，UI 长度为米、颜色为 #RRGGBBAA。",
        _ => "query 留空返回功能索引；中文关键词返回相关功能，完整接口名仅返回该接口。"
    };

    /// <summary>提供与实际参数模式对应的调用参数模板；动态标识由 AI 读取后替换。</summary>
    private static JsonElement Example(string name)
    {
        if (EditorMcpTools.Names.Contains(name))
        {
            string operation = name.Split('.')[1];
            return JsonSerializer.SerializeToElement(operation switch {
                "configure" => (object)new { expectedRevision = "最新revision", theme = "champagne", fontSize = 14 },
                "apply" => (object)new { expectedRevision = "最新revision", patch = new { } },
                "history" => new { expectedRevision = "最新revision", action = "undo" },
                "export_png" => new { expectedRevision = "最新revision", screenId = "实际界面ID", destination = "尚不存在的绝对PNG路径" },
                "import_asset" => new { expectedRevision = "最新revision", path = "本机素材绝对路径", font = false },
                "manage" when name.StartsWith("resources.") => new { expectedRevision = "最新revision", action = "save_category", name = "新分类" },
                "manage" => new { expectedRevision = "最新revision", action = "create", title = "新节点图" },
                _ => new { }
            });
        }
        if (name.StartsWith("interactables."))
        {
            return JsonSerializer.SerializeToElement(name switch {
                "interactables.edit_collection" => (object)new { action = "add", name = "门窗", expectedRevision = 0 },
                "interactables.save_unit" => new { unit = new { collectionId = "实际单位集合ID", name = "木门", function = "打开或关闭", description = "海港民居的木门", destructible = true, iconId = "" }, expectedRevision = 0 },
                "interactables.list_units" => new { collectionId = "实际单位集合ID", search = "木门", offset = 0, limit = 50 },
                "interactables.get_unit" => new { id = "实际单位ID" },
                "interactables.get_image" => new { id = "实际图片ID" },
                "interactables.import_image" => new { path = "C:\\效果图\\木门.png", expectedRevision = 0 },
                "interactables.duplicate_unit" or "interactables.delete_unit" => new { id = "实际单位ID", expectedRevision = 0 },
                _ => new { }
            });
        }
        if (name.StartsWith("documents."))
        {
            return JsonSerializer.SerializeToElement(name switch {
                "documents.save_document" => (object)new { expectedRevision = "最新revision", document = new { title = "海滨策划", html = "<h1>海滨新城</h1><p>设计正文</p>" } },
                "documents.get_document" => new { id = "文档ID" },
                "documents.delete_document" => new { id = "文档ID", expectedRevision = "最新revision" },
                "documents.move_document" => new { id = "文档ID", categoryId = "default", expectedRevision = "最新revision" },
                "documents.edit_category" => new { action = "add", name = "策划", expectedRevision = "最新revision" },
                "documents.list_documents" => new { search = "海滨", offset = 0, limit = 50 },
                _ => new { }
            });
        }
        if (name.StartsWith("characters.") || name.StartsWith("background."))
        {
            string operation = name[(name.IndexOf('.') + 1)..];
            return JsonSerializer.SerializeToElement(operation switch {
                "get_document" => (object)new { includeEntries = true },
                "list_entries" => new { search = "海港", offset = 0, limit = 50 },
                "get_entry" => new { id = "读取到的条目ID" },
                "save_entry" => new { expectedRevision = "当前功能最新revision", entry = new { name = "港口记录", summary = "海滨新城的日常", description = "完整设定正文\n保留换行" } },
                "edit_category" => new { action = "add", name = "海港", parent = "", expectedRevision = "当前功能最新revision" },
                _ => new { id = "读取到的条目ID", expectedRevision = "当前功能最新revision" }
            }, McpServer.Json);
        }
        return JsonSerializer.Deserialize<JsonElement>(name switch {
        "project.create" => "{\"name\":\"海滨构想\",\"expectedWorkspaceRevision\":\"刚读取的workspaceRevision\"}",
        "project.open" => "{\"path\":\"从最近项目读取的绝对目录\",\"expectedWorkspaceRevision\":\"刚读取的workspaceRevision\"}",
        "level.create" => "{\"title\":\"海滨广场方案\",\"expectedWorkspaceRevision\":\"刚读取的workspaceRevision\"}",
        "level.open" => "{\"path\":\"从关卡列表读取的path\",\"expectedWorkspaceRevision\":\"刚读取的workspaceRevision\"}",
        "level.save" => "{\"path\":\"当前关卡绝对路径\",\"expectedRevision\":\"绘图后最新的revision\"}",
        "level.get_document" => "{\"includeObjects\":true}",
        "level.list_objects" => "{\"query\":\"公会\",\"offset\":0,\"limit\":50}",
        "level.get_objects" => "{\"ids\":[\"从列表读取的对象ID\"]}",
        "level.apply" => "{\"expectedRevision\":\"从当前关卡读取的revision\",\"operations\":[{\"action\":\"create\",\"object\":{\"preset\":\"建筑\",\"name\":\"新建商铺\",\"points\":[[10.00,10.00],[22.00,10.00],[22.00,18.00],[10.00,18.00]]}}]}",
        "level.configure" => "{\"expectedRevision\":\"最新revision\",\"settings\":{\"gridStep\":1.00}}",
        "level.history" => "{\"expectedRevision\":\"从当前关卡读取的revision\",\"action\":\"undo\"}",
        "level.view" => "{\"fit\":true}",
        "level.capture" => "{\"width\":1280}",
        "item.edit_collection" => "{\"action\":\"add\",\"name\":\"恢复药剂\",\"category\":\"物品.消耗品\",\"expectedRevision\":0}",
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
}
