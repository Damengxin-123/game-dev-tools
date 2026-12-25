using System;

namespace GameDevTools;

/// <summary>资源树上下文命令，明确操作目标与编辑器准备要求。</summary>
internal sealed record ExplorerContextCommand(
    /// <summary>中文命令名称。</summary>
    string Text,
    /// <summary>针对固定目标执行的业务操作。</summary>
    Action Run,
    /// <summary>执行前打开目标文件或其所属界面。</summary>
    bool ActivateEditor = false,
    /// <summary>新建操作需要显示所属编辑页面。</summary>
    bool ShowEditor = false,
    /// <summary>在该命令之前插入分隔线。</summary>
    bool Separator = false,
    /// <summary>当前业务条件是否允许执行。</summary>
    bool Enabled = true,
    /// <summary>删除完成后清理已不存在的文件标签。</summary>
    bool RemovesFile = false);
