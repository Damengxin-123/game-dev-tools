using System.IO;
using System.Reflection;

namespace GameDevTools;

/// <summary>将正文编辑器资源嵌入程序集，发布版无需联网或查找源码目录。</summary>
internal static class DocumentEditorAssets
{
    /// <summary>包含本地样式与交互脚本的完整正文页面。</summary>
    internal static readonly string Page = Read("html").Replace("/*EDITOR_STYLE*/", Read("css")).Replace("/*EDITOR_SCRIPT*/", Read("js"));

    /// <summary>读取构建时打包的编辑器资源。</summary>
    private static string Read(string extension)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("GameDevTools.DocumentEditor." + extension)
            ?? throw new IOException("正文编辑器资源缺失：" + extension);
        using var reader = new StreamReader(stream); return reader.ReadToEnd();
    }
}
