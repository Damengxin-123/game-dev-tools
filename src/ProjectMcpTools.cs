using System.Collections.Generic;

namespace GameDevTools;

/// <summary>关卡设计分类下的项目与关卡生命周期工具目录。</summary>
public static class ProjectMcpTools
{
    /// <summary>由主界面执行的项目管理接口，不要求事先打开关卡。</summary>
    public static readonly HashSet<string> Names = ["project.get_workspace", "project.create", "project.open", "level.create", "level.open", "level.save"];

    /// <summary>生成中文参数说明。</summary>
    private static object P(string type, string description) => new { type, description };

    /// <summary>生成具备明确读写提示的标准工具声明。</summary>
    private static object Tool(string name, string title, string description, Dictionary<string, object> properties, string[] required, bool readOnly = false) => new {
        name, title = "关卡设计／" + title, description,
        inputSchema = new { type = "object", properties, required, additionalProperties = false },
        annotations = new { readOnlyHint = readOnly, destructiveHint = !readOnly, openWorldHint = false }
    };

    /// <summary>返回从空工作空间开始创建项目、绘图并保存所需的接口。</summary>
    public static object[] Catalog()
    {
        var state = P("string", "project.get_workspace 返回的 workspaceRevision；每次创建或切换前重新读取，防止操作过期目标");
        return [
            Tool("project.get_workspace", "读取项目与关卡列表", "无需打开项目。查询当前项目、关卡及修订号、未保存内容、当前项目全部关卡、最近项目和默认新建位置。先调用本接口，再决定使用当前项目或新建项目。", new(), [], true),
            Tool("project.create", "创建并打开游戏项目", "新建独立空项目并切换到关卡布局；不覆盖同名目录。parent 可省略，使用工作空间返回的默认目录。任何页面有未保存内容时拒绝切换，不弹出交互窗口。", new() { ["name"] = P("string", "简短中文项目名称"), ["parent"] = P("string", "可选的本机已存在父目录绝对路径；省略使用默认位置"), ["expectedWorkspaceRevision"] = state }, ["name", "expectedWorkspaceRevision"]),
            Tool("project.open", "打开已有游戏项目", "打开包含游戏项目.game.json 的项目目录，复用项目锁与全部页面绑定；未保存内容或过期工作空间状态会拒绝操作。", new() { ["path"] = P("string", "游戏项目目录的本机绝对路径"), ["expectedWorkspaceRevision"] = state }, ["path", "expectedWorkspaceRevision"]),
            Tool("level.create", "新建并打开空白关卡", "在当前项目新建空白 .level.json 并显示画布；同名关卡自动加序号，不覆盖已有文件。可指定项目关卡目录内的相对分类，缺失分类自动创建。", new() { ["title"] = P("string", "简短中文关卡名称"), ["category"] = P("string", "相对关卡根目录的分类，例如 主城/街区；省略为根目录，禁止父目录跳转"), ["expectedWorkspaceRevision"] = state }, ["title", "expectedWorkspaceRevision"]),
            Tool("level.open", "打开项目内关卡", "打开当前游戏项目内的已有关卡，拒绝项目外路径或链接；未保存内容时拒绝切换。不会导入或改写外部旧工程。", new() { ["path"] = P("string", "工作空间返回的关卡路径；支持相对当前关卡根目录的路径"), ["expectedWorkspaceRevision"] = state }, ["path", "expectedWorkspaceRevision"]),
            Tool("level.save", "保存当前关卡", "将当前正式对象以原子替换保存到当前文件，保留历史及 Qt 兼容侧车锁。不另存到其他位置，不自动完成或丢弃人工草稿。", new() { ["path"] = P("string", "level.get_document 返回的当前关卡绝对路径，用于核对目标"), ["expectedRevision"] = P("string", "当前关卡最新 revision；绘图后使用最新返回值") }, ["path", "expectedRevision"])
        ];
    }
}
