using Godot;
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>MCP 功能页和引擎主线程调度。</summary>
public partial class MainUI
{
    /// <summary>当前本机服务。</summary>
    private McpServer? _mcp;
    /// <summary>关卡分类的业务实现。</summary>
    private LevelMcpTools _levelMcp = null!;
    /// <summary>可交互单位独立分类的业务实现。</summary>
    private InteractableMcpTools _interactableMcp = null!;
    /// <summary>可交互单位服务分类开关。</summary>
    private CheckBox _mcpInteractables = null!;
    /// <summary>物品配置分类的业务实现。</summary>
    private ItemMcpTools _itemMcp = null!;
    /// <summary>人物与背景设定的独立业务实现。</summary>
    private LoreMcpTools _charactersMcp = null!, _backgroundMcp = null!;
    /// <summary>人物与背景服务的独立分类开关。</summary>
    private CheckBox _mcpCharacters = null!, _mcpBackground = null!;
    /// <summary>物品服务分类开关。</summary>
    private CheckBox _mcpItems = null!;
    /// <summary>项目文档库的服务分类开关。</summary>
    private CheckBox _mcpDocuments = null!;
    /// <summary>网络到主线程的有限任务队列。</summary>
    private readonly ConcurrentQueue<(Func<Task<object>> Run, TaskCompletionSource<object> Completion)> _mcpQueue = new();
    /// <summary>端口输入。</summary>
    private SpinBox _mcpPort = null!;
    /// <summary>分类开关。</summary>
    private CheckBox _mcpCategory = null!;
    /// <summary>服务状态。</summary>
    private Label _mcpState = null!;
    /// <summary>工具调用记录。</summary>
    private Label _mcpActivity = null!;
    /// <summary>客户端配置显示区。</summary>
    private TextEdit _mcpConfig = null!;
    /// <summary>启动按钮。</summary>
    private Button _mcpStart = null!;
    /// <summary>创建分类化 MCP 管理页面。</summary>
    private void BuildMcp()
    {
        SetProcess(false); _charactersMcp = new LoreMcpTools(_characterStudio); _backgroundMcp = new LoreMcpTools(_backgroundStudio); _itemMcp = new ItemMcpTools(_itemStudio); _interactableMcp = new InteractableMcpTools(_itemStudio); _levelMcp = new LevelMcpTools(_session, _canvas, CaptureForMcp);
        // 升级时移除旧版连接凭证，后续不再生成或保存。
        if (_preferences.HasSectionKey("mcp", "token")) { _preferences.EraseSectionKey("mcp", "token"); SavePreferences(); }
        var page = Page("mcp"); page.AddChild(Text("MCP 服务", 29)); page.AddChild(Text("让 AI 连接当前工作空间，编辑关卡布局、物品配置、可交互单位、人物设计、背景设定、节点图和项目文档库。", 14, "7d8798"));
        var controls = new HBoxContainer(); page.AddChild(controls); controls.AddChild(Text("本机端口", 13)); int configuredPort = (int)_preferences.GetValue("mcp", "port", McpServer.DefaultPort); if (configuredPort < 1024 || configuredPort > 65535 || configuredPort == 24680) configuredPort = McpServer.DefaultPort; _mcpPort = Number(configuredPort, 1024, 65535, ""); _mcpPort.Step = 1; _mcpPort.SizeFlagsHorizontal = SizeFlags.Fill; controls.AddChild(_mcpPort);
        _mcpStart = Button("启动服务", () => { if (_mcp == null) { try { StartMcp((int)_mcpPort.Value); } catch (Exception e) { Error(e); } } else StopMcp(); }, true); controls.AddChild(_mcpStart);
        _mcpState = Text("服务已停止", 13, "7d8798"); controls.AddChild(_mcpState);
        var auto = new CheckBox { Text = "启动软件时自动开启", ButtonPressed = (bool)_preferences.GetValue("mcp", "autostart", true) }; auto.Toggled += v => { _preferences.SetValue("mcp", "autostart", v); _preferences.Save("user://settings.cfg"); }; page.AddChild(auto); auto.TooltipText = "软件启动时开启本机 MCP；确认退出软件时关闭服务并释放端口。";
        var categories = new VBoxContainer(); page.AddChild(Card(categories)); categories.AddChild(Text("功能分类", 18));
        _mcpCategory = new CheckBox { Text = "关卡设计", ButtonPressed = (bool)_preferences.GetValue("mcp", "level_enabled", true) }; categories.AddChild(_mcpCategory);
        _mcpCategory.Toggled += enabled => { if (_mcp != null) _mcp.LevelEnabled = enabled; _preferences.SetValue("mcp", "level_enabled", enabled); _preferences.Save("user://settings.cfg"); };
        categories.AddChild(Text("项目与关卡   创建 / 打开项目 · 新建 / 切换关卡 · 保存关卡", 13, "576278"));
        categories.AddChild(Text("读取信息   当前关卡 · 查找对象 · 节点与样式详情 · 绘图预设", 13, "576278"));
        categories.AddChild(Text("绘制与编辑   批量创建 / 修改 / 删除 · 撤销 / 重做", 13, "576278")); categories.AddChild(Text("预览   定位对象 · 获取关卡 PNG 图像", 13, "576278"));
        categories.AddChild(Text("AI 可新建关卡画出想法，修改实时显示并支持撤销；完成后可通过接口保存。", 12, "7d8798"));
        _mcpItems = new CheckBox { Text = "物品配置", ButtonPressed = (bool)_preferences.GetValue("mcp", "items_enabled", true) }; categories.AddChild(_mcpItems);
        _mcpItems.Toggled += enabled => { if (_mcp != null) _mcp.ItemEnabled = enabled; _preferences.SetValue("mcp", "items_enabled", enabled); _preferences.Save("user://settings.cfg"); };
        categories.AddChild(Text("读取与编辑   物品 · 词条 · 分类 · 图标；写入立即保存，人工草稿优先。", 13, "576278"));
        _mcpInteractables = new CheckBox { Text = "可交互单位", ButtonPressed = (bool)_preferences.GetValue("mcp", "interactables_enabled", true) }; categories.AddChild(_mcpInteractables);
        _mcpInteractables.Toggled += enabled => { if (_mcp != null) _mcp.InteractablesEnabled = enabled; _preferences.SetValue("mcp", "interactables_enabled", enabled); SavePreferences(); };
        categories.AddChild(Text("单位集合与成员   查询 / 新增 / 修改 / 复制 / 删除 · 效果图导入与预览；写入立即保存。", 13, "576278"));
        // 两个设定功能各自保存开关，复用同一服务连接。
        foreach (string kind in new[] { "characters", "background" })
        {
            var toggle = new CheckBox { Text = LoreDocument.Label(kind), ButtonPressed = (bool)_preferences.GetValue("mcp", kind + "_enabled", true) }; categories.AddChild(toggle);
            if (kind == "characters") _mcpCharacters = toggle; else _mcpBackground = toggle;
            toggle.Toggled += enabled => { if (_mcp != null) { if (kind == "characters") _mcp.CharactersEnabled = enabled; else _mcp.BackgroundEnabled = enabled; } _preferences.SetValue("mcp", kind + "_enabled", enabled); _preferences.Save("user://settings.cfg"); };
            categories.AddChild(Text("项目列表与条目   多级分类 · 全文查询 · 新增 / 修改 / 移动 / 复制 / 删除；写入立即保存。", 13, "576278"));
        }
        _mcpDocuments = new CheckBox { Text = "文档", ButtonPressed = (bool)_preferences.GetValue("mcp", "documents_enabled", true) }; categories.AddChild(_mcpDocuments);
        _mcpDocuments.Toggled += enabled => { if (_mcp != null) _mcp.DocumentsEnabled = enabled; _preferences.SetValue("mcp", "documents_enabled", enabled); SavePreferences(); };
        categories.AddChild(Text("项目文档库   查询 / 富文本读写 / 分类 / 移动 / 删除；写入立即保存，文档处于编辑状态时拒绝写入。", 13, "576278"));
        _mcpEditors = new CheckBox { Text = "节点图、时间线、UI 设计、资源管理、软件设置", ButtonPressed = (bool)_preferences.GetValue("mcp", "editors_enabled", true) }; categories.AddChild(_mcpEditors);
        _mcpEditors.Toggled += enabled => { if (_mcp != null) _mcp.EditorsEnabled = enabled; _preferences.SetValue("mcp", "editors_enabled", enabled); SavePreferences(); };
        categories.AddChild(Text("完整文档读写 · 树文件与分类 · 素材导入 · 资源资料及回收站；写入立即保存并保护人工草稿。", 13, "576278"));
        var help = new VBoxContainer(); page.AddChild(Card(help));
        var helpActions = new HBoxContainer(); help.AddChild(helpActions); helpActions.AddChild(Text("功能说明查询", 18)); helpActions.AddChild(Spacer());
        helpActions.AddChild(Button("复制 AI 功能使用提示词", () => { try { EnableAiFunctionHelp(); } catch (Exception e) { Error(e); } }, true));
        help.AddChild(Text("将提示词交给 AI，它会按你的任务查询说明并调用接口；点击时自动启动服务。", 13, "576278"));
        page.AddChild(Text("客户端连接配置", 18)); page.AddChild(Text("支持 Streamable HTTP；Codex 请复制 TOML 配置，其他客户端使用 JSON。分类变更后刷新工具列表。", 13, "7d8798"));
        _mcpConfig = new TextEdit { Editable = false, CustomMinimumSize = new Vector2(0, 180), SizeFlagsVertical = SizeFlags.ExpandFill }; page.AddChild(_mcpConfig);
        var actions = new HBoxContainer(); page.AddChild(actions); actions.AddChild(Button("复制连接配置", () => DisplayServer.ClipboardSet(_mcpConfig.Text))); actions.AddChild(Button("复制 Codex 配置", () => { DisplayServer.ClipboardSet(BuildCodexMcpConfig()); _mcpActivity.Text = "Codex 配置已复制，请追加或更新 ~/.codex/config.toml 中的 game_dev_tools 条目。"; }));
        _mcpActivity = Text("尚无工具调用", 12, "7d8798"); page.AddChild(_mcpActivity);
        _mcpPort.ValueChanged += _ => UpdateMcpConfig(); UpdateMcpConfig();
        if (auto.ButtonPressed && !_checking) { try { StartMcp((int)_mcpPort.Value); } catch (Exception e) { _mcpState.Text = "启动失败：" + e.Message; } }
    }
    /// <summary>生成当前地址的客户端 JSON 配置。</summary>
    private void UpdateMcpConfig()
    { _mcpConfig.Text = JsonSerializer.Serialize(new { mcpServers = new { game_dev_tools = new { type = "http", url = $"http://127.0.0.1:{(int)_mcpPort.Value}/mcp" } } }, new JsonSerializerOptions { WriteIndented = true }); }
    /// <summary>生成 Codex 原生 TOML 配置，包含当前地址及可选连接设置。</summary>
    internal string BuildCodexMcpConfig()
    {
        string url = $"http://127.0.0.1:{(int)_mcpPort.Value}/mcp";
        return $$"""
            # 游戏开发辅助工具：随工具软件启动和关闭。
            [mcp_servers.game_dev_tools]
            url = {{JsonSerializer.Serialize(url)}}
            enabled = true
            required = false
            startup_timeout_sec = 10.00
            tool_timeout_sec = 65.00
            """;
    }

    /// <summary>确保查询服务可用，并生成可直接交给 AI 的连接与自助使用提示词。</summary>
    internal string EnableAiFunctionHelp(bool copyToClipboard = true)
    {
        if (_mcp == null) StartMcp((int)_mcpPort.Value, !_checking);
        UpdateMcpConfig();
        string prompt = $$$"""
            请通过以下本机 MCP 服务，按我的任务自行查询功能使用说明，然后直接调用对应接口完成任务。收到这段提示词后先查询功能索引；如果还没有具体任务，简要说明可用功能并等待我的任务，不要自行修改数据。

            连接方式：Streamable HTTP。服务地址：{{{_mcp!.Url}}}
            MCP 客户端连接配置：
            {{{_mcpConfig.Text}}}

            若已经连接此地址，请刷新工具列表。HTTP 请求使用 Content-Type: application/json、Accept: application/json, text/event-stream。
            先调用 initialize（protocolVersion: 2025-11-25，capabilities: {}，clientInfo: {name: "function-assistant", version: "1.0"}），再发送 notifications/initialized，然后调用 tools/list。后续 HTTP 请求使用协商得到的 MCP-Protocol-Version；服务无需会话 ID。

            功能说明查询接口为 help.query。首次 tools/call 参数：
            {"name":"help.query","arguments":{}}
            根据任务用中文功能名、关键词或完整接口名继续查询，例如：
            {"name":"help.query","arguments":{"query":"关卡设计"}}
            {"name":"help.query","arguments":{"query":"item.save_record"}}

            返回 categories 为功能索引；matches 包含分类启用状态 enabled、前提条件 prerequisites、操作流程 workflow、实际工具声明 tool（含 inputSchema）、具体约束 usage 和 tools/call 示例 example。读取这些说明后按真实参数直接完成我提出的任务，无需我再粘贴各个功能的说明。
            绘制通用流程时，查询“节点图”说明，通过 graph.get_document 核对目录和版本，用 graph.manage 打开或新建文件。graph.apply 通过节点 ID 和从 0 起算的引脚下标记录连线。数组整段替换，保留无关成员和已有 ID，成功立即保存。
            当我要求“把你的想法画给我”等关卡绘图任务时，先查询关卡设计说明并调用 project.get_workspace。根据任务使用当前项目或调用 project.create 新建项目；未指定存放位置时可省略 parent，使用默认“游戏设计项目”目录。调用 level.create 新建一张中文命名的空白关卡，避免覆盖已有布局；每次创建或切换前重新获取 workspaceRevision 并传入 expectedWorkspaceRevision。查询预设后用 level.apply 分批画出有名称、尺度清楚的布局；完成后调用 level.view 显示全图、level.capture 看图检查，并用最新路径和 revision 调用 level.save 保存。向我说明设计想法及保存位置。没有匹配时缩短关键词或按索引中的完整接口名重查，不要猜测接口。说明中未提供 MCP 接口的页面暂时不能直接调用。
            说明查询始终可用，无需打开项目。业务执行需对应分类启用。项目创建和打开无需预先打开关卡；绘图前通过接口准备目标项目和关卡。物品操作使用当前游戏项目的物品库。分类未启用时提示我在软件中启用。修改前读取实际目标、版本和 ID，示例占位值必须替换；版本冲突时重新读取，有人工草稿或拖动时等待用户完成。关卡绘图先更新内存，再通过 level.save 显式保存；物品、可交互单位、人物设计与背景设定写入成功立即保存。可交互单位使用 interactables.*，先 get_document 获取集合、单位、图片和整数 revision；save_unit 配置名称、function（功能）、description（设定）、destructible（是否可破坏）和 iconId（效果图），import_image 导入图片并返回可引用的 ID。人物设计和背景设定用各自 get_document 读取当前项目资料库与分类，按返回的字符串 revision 和真实 ID 编辑；不需要打开关卡，有人工未保存修改时等待用户处理。文档库使用 documents.*，需先创建或打开游戏项目。每次切换项目后调用 documents.get_library 重新核对路径和 revision，用 list_documents 查找，再用 get_document 读取已保存的 HTML。写入立即保存，文档处于编辑状态时请用户保存并关闭，锁定文档不接收密码。仅执行我已提出任务范围内的操作。

            长度用米、时间用秒，显示两位小数。请保持软件和服务运行；本机回环地址需要 AI 客户端能够访问同一台电脑。
            """;
        if (copyToClipboard) DisplayServer.ClipboardSet(prompt);
        _mcpActivity.Text = "功能使用提示词已生成；AI 可通过 help.query 自行查询说明。";
        return prompt;
    }

    /// <summary>开启当前关卡的 MCP 读取入口，成功后复制完整连接与读取提示词。</summary>
    private string EnableAiLevelRead(bool copyToClipboard = true)
    {
        if (_game == null || _session.Path == "") throw new InvalidOperationException("请先打开需要让 AI 读取的关卡。");
        _mcpCategory.SetPressedNoSignal(true);
        if (_mcp == null) StartMcp((int)_mcpPort.Value, !_checking); else _mcp.LevelEnabled = true;
        if (!_checking) { _preferences.SetValue("mcp", "level_enabled", true); _preferences.Save("user://settings.cfg"); }
        UpdateMcpConfig(); string prompt = BuildLevelReadPrompt();
        if (copyToClipboard) DisplayServer.ClipboardSet(prompt);
        Status("MCP 已开启，关卡读取提示词已复制。粘贴给 AI 即可；请保持软件和此关卡打开。");
        return prompt;
    }

    /// <summary>生成指向当前关卡的中文提示词，包含连接、握手及完整数据读取方法。</summary>
    private string BuildLevelReadPrompt()
    {
        string target = JsonSerializer.Serialize(new { project = _game!.Name, title = _session.Document.Title, path = _session.Path }, LevelDocument.Options);
        return $$$"""
            请通过以下本机 MCP 服务读取这个关卡的设计数据，并根据实际数据理解布局。此请求仅要求读取和分析，请先不要修改关卡。

            目标关卡：
            {{{target}}}

            连接方式：Streamable HTTP。服务地址：{{{_mcp!.Url}}}
            MCP 客户端连接配置：
            {{{_mcpConfig.Text}}}

            如果客户端已经连接该地址，请刷新工具列表。HTTP 请求使用 Content-Type: application/json、Accept: application/json, text/event-stream。
            按标准 MCP 流程先调用 initialize（protocolVersion: 2025-11-25，capabilities: {}，clientInfo: {name: "level-reader", version: "1.0"}），再发送 notifications/initialized，然后调用 tools/list。

            获取完整关卡数据的 tools/call 参数：
            {"name":"level.get_document","arguments":{"includeObjects":true}}
            它会返回 path、title、revision、单位、坐标方向、辅助设置、全部对象的 ID、名称、类型、预设、顶点、颜色、尺寸及对象顺序。请核对返回的 path 和 title 与目标关卡一致；如果不一致，请停止并让用户重新在目标关卡上点击“让 AI 读取”。

            需要分批检查时使用 level.list_objects（支持 query、preset、kind、offset、limit），再用 level.get_objects 按 ids 获取详情；需要查看布局图片时调用 level.capture，参数 {"width":1280}。
            长度单位为米，时间单位为秒，显示保留两位小数；X 向右、Y 向下。颜色包含透明度时采用 #AARRGGBB。读取包含当前未保存的正式对象修改，尚未完成的绘图草稿请根据 hasDraft 状态提示用户先完成。

            服务由本机软件提供，请在读取期间保持软件运行并保持此关卡打开。
            """;
    }
    /// <summary>启动本地服务，只有启动成功才保存端口。</summary>
    public void StartMcp(int port, bool persist = true)
    {
        StopMcp(); _mcp = new McpServer(port, QueueMcp) { LevelEnabled = _mcpCategory.ButtonPressed, ItemEnabled = _mcpItems.ButtonPressed, InteractablesEnabled = _mcpInteractables.ButtonPressed, CharactersEnabled = _mcpCharacters.ButtonPressed, BackgroundEnabled = _mcpBackground.ButtonPressed, DocumentsEnabled = _mcpDocuments.ButtonPressed, EditorsEnabled = _mcpEditors.ButtonPressed }; _mcpPort.Value = port; _mcpPort.Editable = false;
        if (persist) { _preferences.SetValue("mcp", "port", port); _preferences.Save("user://settings.cfg"); } _mcpState.Text = "运行中  " + _mcp.Url; _mcpStart.Text = "停止服务"; SetProcess(true);
    }
    /// <summary>关闭监听器并丢弃尚未执行的请求。</summary>
    public void StopMcp()
    { _mcp?.Dispose(); _mcp = null; while (_mcpQueue.TryDequeue(out var item)) item.Completion.TrySetCanceled(); SetProcess(false); if (_mcpState != null) { _mcpState.Text = "服务已停止"; _mcpStart.Text = "启动服务"; _mcpPort.Editable = true; } }
    /// <summary>将一个工具操作排队到 Godot 主线程，超时请求不会延迟执行。</summary>
    private async Task<object> QueueMcp(string name, JsonElement args, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested(); if (_mcpQueue.Count >= 32) throw new InvalidOperationException("工具请求繁忙，请稍后重试。");
        var completion = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = cancel.Register(() => completion.TrySetCanceled(cancel));
        _mcpQueue.Enqueue((async () =>
        {
            cancel.ThrowIfCancellationRequested();
            if (EditorMcpTools.Names.Contains(name))
            {
                if (_mcp?.EditorsEnabled != true) throw new InvalidOperationException("设计编辑器分类已关闭。");
                var editorResult = name == "ui.export_png" ? await ExportUiMcp(args) : await ExecuteEditorMcp(name, args);
                _mcpActivity.Text = $"{DateTime.Now:HH:mm:ss}  已完成 {name}";
                return editorResult;
            }
            if (name.StartsWith("documents.", StringComparison.Ordinal))
            {
                if (_mcp?.DocumentsEnabled != true) throw new InvalidOperationException("文档分类已关闭。");
                _mcpActivity.Text = $"{DateTime.Now:HH:mm:ss}  执行 {name}";
                var documentsResult = await DocumentMcpTools.Execute(_documentsStudio, name, args, cancel);
                _mcpActivity.Text = $"{DateTime.Now:HH:mm:ss}  已完成 {name}";
                return documentsResult;
            }
            if (InteractableMcpTools.Names.Contains(name))
            {
                if (_mcp?.InteractablesEnabled != true) throw new InvalidOperationException("可交互单位分类已关闭。");
                if (_game == null) throw new InvalidOperationException("请先创建或打开游戏项目。");
                if (name is not ("interactables.get_document" or "interactables.list_units" or "interactables.get_unit" or "interactables.get_image")) { CheckMcpFileInteraction(); if (EditorBusy(_interactableStudio) || EditorBusy(_itemStudio) || EditorBusy(_resourceStudio)) throw new InvalidOperationException("请先完成配置页面中的弹窗操作。"); }
                var unitResult = _interactableMcp.Execute(name, args);
                _mcpActivity.Text = $"{DateTime.Now:HH:mm:ss}  已完成 {name}"; return unitResult;
            }
            bool itemTool = name.StartsWith("item.", StringComparison.Ordinal), charactersTool = name.StartsWith("characters.", StringComparison.Ordinal), backgroundTool = name.StartsWith("background.", StringComparison.Ordinal);
            bool loreTool = charactersTool || backgroundTool, projectTool = ProjectMcpTools.Names.Contains(name);
            if (!projectTool && !_checking && (loreTool ? _game == null : itemTool ? _itemStudio.Store == null : _game == null || _session.Path == "")) throw new InvalidOperationException("请先打开游戏项目及对应功能数据；人物设计和背景设定无需打开关卡。");
            if ((charactersTool ? _mcp?.CharactersEnabled : backgroundTool ? _mcp?.BackgroundEnabled : itemTool ? _mcp?.ItemEnabled : _mcp?.LevelEnabled) != true) throw new InvalidOperationException("该功能分类已关闭。");
            _mcpActivity.Text = $"{DateTime.Now:HH:mm:ss}  执行 {name}";
            if (loreTool && !name.EndsWith(".get_document") && !name.EndsWith(".list_entries") && !name.EndsWith(".get_entry")) CheckMcpFileInteraction();
            var result = projectTool ? await ExecuteProjectMcp(name, args) : charactersTool ? _charactersMcp.Execute(name, args) : backgroundTool ? _backgroundMcp.Execute(name, args) : itemTool ? _itemMcp.Execute(name, args) : await _levelMcp.Execute(name, args);
            _mcpActivity.Text = $"{DateTime.Now:HH:mm:ss}  已完成 {name}"; return result;
        }, completion));
        return await completion.Task;
    }
    /// <summary>只在服务运行时处理工具队列，网络线程不直接修改场景。</summary>
    public override void _Process(double delta)
    { if (_mcpQueue.TryDequeue(out var item) && !item.Completion.Task.IsCompleted) ExecuteQueuedMcp(item.Run, item.Completion); }
    /// <summary>保留引擎同步上下文，传播工具错误给调用者。</summary>
    private async void ExecuteQueuedMcp(Func<Task<object>> run, TaskCompletionSource<object> completion)
    { try { completion.TrySetResult(await run()); } catch (Exception e) { _mcpActivity.Text = "工具调用失败：" + e.Message; completion.TrySetException(e); } }
    /// <summary>生成只供返回给 AI 的 PNG，不触碰用户文件。</summary>
    private async Task<byte[]> CaptureForMcp(int width)
    {
        if (DisplayServer.GetName() == "headless") throw new InvalidOperationException("无图形模式无法生成 PNG，请在正常软件窗口中调用。");
        string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "game-dev-mcp-" + Guid.NewGuid().ToString("N") + ".png");
        try { await ExportPng(path, width, false); return await File.ReadAllBytesAsync(path); } finally { if (File.Exists(path)) File.Delete(path); }
    }
    /// <summary>提供验证使用的本机服务地址。</summary>
    public string McpUrl() => _mcp?.Url ?? "";
}
