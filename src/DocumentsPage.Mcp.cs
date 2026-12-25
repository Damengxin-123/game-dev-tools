using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>复用文档连接的 MCP 查询与保存事务，和人工页面操作互斥。</summary>
public partial class DocumentsPage
{
    /// <summary>读取文本字段，正文保留原始空格。</summary>
    private static string McpText(JsonElement value, string name, string fallback = "") => value.TryGetProperty(name, out var field) ? field.GetString()! : fallback;
    /// <summary>文档库当前修订号，包括连接目标与完整目录快照。</summary>
    private string DocumentRevision() => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(_libraryDirectory + "\n" + _catalog.GetRawText())));
    /// <summary>当前连接目标，用于区分真实库和临时验证库。</summary>
    private string _libraryDirectory = "";
    /// <summary>查询或保存已存在的文档库，通过原服务保留原子写入及密码锁。</summary>
    internal async Task<object> ExecuteDocumentMcp(string name, JsonElement args, CancellationToken cancel)
    {
        if (_busy || GetChildren().OfType<Window>().Any(w => w.Visible)) throw new InvalidOperationException("文档页面正在操作或处理弹窗，请稍后重试。");
        _busy = true; UpdateActions();
        try
        {
            cancel.ThrowIfCancellationRequested();
            RequireProjectLibrary(); await ConnectLibrary(DataDirectory);
            cancel.ThrowIfCancellationRequested();
            string revision = DocumentRevision(), id = McpText(args, "id");
            var items = _catalog.GetProperty("items").EnumerateArray().ToArray();
            var categories = _catalog.GetProperty("categories").EnumerateArray().ToArray();
            bool editorOpen = _backend!.EditorOpen;
            if (name == "documents.get_library") return new { path = _libraryDirectory, projectPath = ProjectDirectory, projectName = ProjectName, revision, editorOpen, savedContentOnly = true, documentCount = items.Length, categories };
            if (name == "documents.list_documents")
            {
                int offset = args.TryGetProperty("offset", out var o) ? o.GetInt32() : 0, limit = args.TryGetProperty("limit", out var l) ? l.GetInt32() : 50;
                if (offset < 0 || limit is < 1 or > 200) throw new ArgumentException("分页范围无效。");
                string search = McpText(args, "search"), category = McpText(args, "categoryId");
                if (category != "" && !categories.Any(x => McpText(x, "id") == category)) throw new ArgumentException("分类不存在。");
                var rows = items.Where(x => (category == "" || McpText(x, "categoryId") == category) && McpText(x, "title").Contains(search, StringComparison.OrdinalIgnoreCase)).ToArray();
                return new { revision, editorOpen, savedContentOnly = true, total = rows.Length, documents = rows.Skip(offset).Take(limit).ToArray(), nextOffset = offset < rows.Length && limit < rows.Length - offset ? (int?)(offset + limit) : null };
            }
            if (name == "documents.get_document") return new { revision, editorOpen, savedContentOnly = true, document = await _backend.Request("getNote", id) };
            if (editorOpen) throw new InvalidOperationException("文档仍处于编辑状态，请先保存并关闭该项目的文档标签，再执行 MCP 写入。");
            if (McpText(args, "expectedRevision") != revision) throw new InvalidOperationException("文档库版本已变化，请重新读取 documents.get_library。");
            string changedId = id;
            if (name == "documents.save_document")
            {
                var patch = args.GetProperty("document"); id = McpText(patch, "id");
                var input = new Dictionary<string, object>();
                if (patch.TryGetProperty("id", out _))
                {
                    if (!items.Any(x => McpText(x, "id") == id)) throw new ArgumentException("文档不存在，新建请省略 id。");
                    var current = await _backend.Request("getNote", id);
                    foreach (string key in new[] { "id", "title", "html", "categoryId", "styles" }) if (current.TryGetProperty(key, out var field)) input[key] = field.Clone();
                }
                else if (!patch.TryGetProperty("title", out _) || !patch.TryGetProperty("html", out _)) throw new ArgumentException("新建文档需要 title 和 html。");
                if (patch.TryGetProperty("html", out var html))
                {
                    // 原服务可读取本地图片，MCP 仅允许显式内嵌资源，防止 HTML 间接读取磁盘。
                    if (Regex.IsMatch(html.GetString()!, @"(?:src\s*=\s*['""\s]*(?!data:)[^'""\s>]+|file\s*:)", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1))) throw new ArgumentException("HTML 图片必须使用内嵌 data URL，不允许文件或网络资源引用。");
                }
                foreach (var field in patch.EnumerateObject()) input[field.Name] = field.Value.Clone();
                cancel.ThrowIfCancellationRequested();
                var saved = await _backend.Request("saveNote", input); changedId = McpText(saved, "id");
            }
            else
            {
                cancel.ThrowIfCancellationRequested();
                if (name == "documents.delete_document") await _backend.Request("deleteNotes", (object)new[] { id });
                else if (name == "documents.move_document") await _backend.Request("moveNote", id, McpText(args, "categoryId"), McpText(args, "beforeId"));
                else if (name == "documents.edit_category")
                {
                    string action = McpText(args, "action"), title = McpText(args, "name").Trim();
                    if (action == "add") { if (args.TryGetProperty("id", out _)) throw new ArgumentException("新建分类请省略 id。"); }
                    else if (action is "rename" or "delete") { if (id == "default" || !categories.Any(x => McpText(x, "id") == id)) throw new ArgumentException("请选择有效的自建分类。"); }
                    else throw new ArgumentException("分类动作必须为 add、rename 或 delete。");
                    if (action == "delete")
                    {
                        if (args.TryGetProperty("name", out _) || items.Any(x => McpText(x, "categoryId") == id)) throw new ArgumentException("只能删除空分类，且不接受 name 参数。");
                        await _backend.Request("deleteNoteCategory", id);
                    }
                    else
                    {
                        if (title.Length == 0) throw new ArgumentException("分类名称不能为空。");
                        await _backend.Request("saveNoteCategory", id, title);
                        await RefreshCatalog(); changedId = McpText(_catalog.GetProperty("categories").EnumerateArray().First(x => McpText(x, "name") == title), "id");
                    }
                }
                else throw new ArgumentException("未知文档接口。");
            }
            await RefreshCatalog();
            return new { revision = DocumentRevision(), id = changedId, saved = true, path = _libraryDirectory };
        }
        finally { _busy = false; if (_alive) UpdateActions(); }
    }
}
