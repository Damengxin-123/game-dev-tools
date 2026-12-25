using Godot;
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>在隔离临时目录中检查文档连接、存储兼容和原生列表交互。</summary>
public partial class DocumentsPage
{
    /// <summary>打开临时文档窗口检查 MCP 写入保护，最后只关闭本次测试窗口。</summary>
    internal async Task CheckMcpEditorGuard(string id, Func<Task> check)
    {
        await OpenEmbedded(id);
        try { await check(); }
        finally { CloseDocument(); }
    }

    /// <summary>验证完整连接和保存重开流程，不读写用户文档库。</summary>
    internal async Task CheckDocuments(bool visual)
    {
        // 失败时保留明确的业务步骤。
        void Require(bool condition, string detail) { if (!condition) throw new InvalidOperationException("文档验证失败：" + detail); }
        string parent = Path.Combine(Path.GetTempPath(), "GameDevDocuments-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(parent);
        using var project = new GameProject(GameProject.Create(parent, "文档验证项目")); string directory = project.DocumentsPath;
        var backend = new DocumentBackend(); backend.Open(directory); BindProject(backend, project);
        _busy = true;
        try
        {
            await ConnectLibrary(directory);
            await _backend!.Request("saveNoteCategory", "", "游戏设计");
            await RefreshCatalog();
            string category = _catalog.GetProperty("categories").EnumerateArray().Single(x => x.GetProperty("name").GetString() == "游戏设计").GetProperty("id").GetString()!;
            using var sample = Image.CreateEmpty(8, 8, false, Image.Format.Rgb8); sample.Fill(new Color("66aadd"));
            string html = "<h1>海滨新城</h1><ol><li>世界设定</li></ol><table><tr><td>港口</td></tr></table><p><img src=\"data:image/png;base64," + Convert.ToBase64String(sample.SavePngToBuffer()) + "\"></p>";
            var saved = await _backend.Request("saveNote", new { title = "海滨设计文档", html, categoryId = category, styles = new[] { new { name = "正文", fontSize = 16 } } });
            string id = saved.GetProperty("id").GetString()!, package = saved.GetProperty("packagePath").GetString()!;
            Require(File.Exists(package) && Path.GetFullPath(package).StartsWith(directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase), "保存到隔离目录");
            using (var zip = ZipFile.OpenRead(package)) Require(zip.GetEntry("index.html") != null && zip.GetEntry("document.json") != null && zip.Entries.Any(x => x.FullName.StartsWith("resources/")), "DaDocH 正文、元数据和图片资源");
            var reopened = await _backend.Request("getNote", id);
            Require(reopened.GetProperty("html").GetString()!.Contains("海滨新城") && reopened.GetProperty("styles")[0].GetProperty("name").GetString() == "正文", "富文本和样式预设重读");
            await RefreshCatalog(); Require(_ids.Count == 1, "保存后列表更新");
            _search.Text = "没有这个标题"; DrawList(); Require(_ids.Count == 0, "标题搜索"); _search.Text = "海滨"; DrawList(); Require(_ids.Count == 1, "中文搜索");
            await _backend.Request("saveNoteCategory", category, "策划文档");
            await _backend.Request("moveNote", id, "default", "");
            await _backend.Request("deleteNoteCategory", category); await RefreshCatalog(); Require(_catalog.GetProperty("items")[0].GetProperty("categoryId").GetString() == "default", "分类重命名、移动和删除");
            // 页面渲染验证使用临时库里的示例，不打开真实用户文档。
            if (visual)
            {
                await OpenEmbedded(id);
                await Task.Delay(500);
                Require(_bodyView!.Editing && _editor.Visible, "主页面正文控件已打开");
                // 检查原生颜色盘可显示，并验证文字颜色和背景色保留在正文中。
                var formats = _editor.GetChildren().OfType<HFlowContainer>().Single();
                foreach (var color in formats.GetChildren().OfType<ColorPickerButton>())
                {
                    color.GetPopup().Popup();
                    Require(color.GetPopup().ForceNative && color.GetPopup().Visible, color.Text + "使用可见原生颜色盘");
                    color.GetPopup().Hide();
                }
                await BodyScript("(()=>{const r=document.createRange();r.selectNodeContents(body.querySelector('h1'));getSelection().removeAllRanges();getSelection().addRange(r);rememberRange();command('foreColor','#123456');command('hiliteColor','#fff2cc')})()");
                Require(await BodyScript("serialize().includes('rgb(18, 52, 86)') && serialize().includes('rgb(255, 242, 204)')") == "true", "字体颜色和字体背景色写入正文");
                await BodyScript("command('hiliteColor','transparent')");
                Require(await BodyScript("!serialize().includes('rgb(255, 242, 204)')") == "true", "清除字体背景色");
                Require(_outline.ItemCount == 1 && _outline.GetItemText(0) == "海滨新城", "打开文档同步右侧段落导航");
                Require(_presets.ItemCount == 1 && _presets.GetItemText(0) == "正文", "右侧显示文档样式预设");
                Require(_outline.GetGlobalRect().Position.X >= _surface.GetGlobalRect().End.X && _presets.GetGlobalRect().Position.Y > _outline.GetGlobalRect().Position.Y, "导航和预设位于正文右侧并上下分区");
                await BodyScript("(()=>{const r=document.createRange();r.selectNodeContents(body);r.collapse(false);range=r;command('insertHTML','<h2>导航更新验证</h2>')})()");
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await Task.Delay(100);
                Require(_outline.ItemCount == 2, "编辑标题后自动更新右侧导航：" + _outline.ItemCount + " / " + await BodyScript("outline()"));
                await BodyScript("command('undo')");
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await Task.Delay(100);
                Require(_outline.ItemCount == 1, "撤销标题后同步导航");
                string beforeMenu = await BodyScript("body.innerHTML");
                ShowContextMenu(new Vector2(20, 20));
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Require(_context.Visible && _context.ForceNative && !HasPopup(GetTree().Root), "右键菜单使用原生覆盖层，不隐藏正文");
                Require(await BodyScript("body.innerHTML") == beforeMenu && _bodyView.Editing, "右键菜单打开时正文保持");
                _context.Hide();
                var popup = Dialog("弹窗验证", () => { }); popup.PopupCentered(new Vector2I(300, 130));
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Require(popup.Visible && popup.ForceNative && !HasPopup(GetTree().Root), "功能弹窗不隐藏正文");
                popup.Hide(); popup.QueueFree();
                Require(!_title.Visible && !_status.Visible && !_count.Visible && !_editStatus.Visible, "移除标题栏和上下状态提示");

                await BodyScript("command('insertText','主页面编辑验证')"); await CaptureBody(); Require(Dirty, "正文输入产生未保存状态");
                await SaveDocument(); Require(!Dirty, "主页面保存清除未保存状态");
                Require((await _backend.Request("getNote", id)).GetProperty("html").GetString()!.Contains("主页面编辑验证"), "正文控件内容保存至文档包");
                await BodyScript("(()=>{const r=document.createRange();r.selectNodeContents(body.querySelector('td'));const s=getSelection();s.removeAllRanges();s.addRange(r)})()");
                await BodyScript("table('row')"); Require(await BodyScript("body.querySelector('table').rows.length") == "2", "表格插入行");
                await BodyScript("command('undo')"); Require(await BodyScript("body.querySelector('table').rows.length") == "1", "表格操作支持撤销");
                await CaptureBody(); await SaveDocument();
                SetBrowserCollapsed(true); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); Require(!_browser.Visible && _rail.Size.X < 45, "收起后只保留边框和展开按钮");
                SetBrowserCollapsed(false);
                if (OS.GetCmdlineUserArgs().Contains("--documents-preview")) return;
                CloseDocument(); Require(!_editor.Visible && !_bodyView.Editing, "关闭主页面文档");
                await OpenEmbedded(id); Require(_editor.Visible, "重新打开主页面文档");
                _surface.Hide(); _bodyView.Update(false); Require(_backend.EditorOpen, "切页隐藏后仍保护编辑会话"); _surface.Show();
                CloseDocument();
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                RenderingServer.ForceDraw();
                string output = ProjectSettings.GlobalizePath("res://build/验证"); Directory.CreateDirectory(output);
                using var image = GetViewport().GetTexture().GetImage(); image.SavePng(Path.Combine(output, "文档工具.png"));
            }
            using (var duplicate = new DocumentBackend())
            {
                bool denied = false;
                try { await duplicate.Start(ExecutablePath, directory); } catch (IOException) { denied = true; }
                Require(denied, "并发目录锁");
            }
            await _backend.Request("saveNote", new { id, title = "海滨设计文档", html, categoryId = "default", password = "临时验证密码" });
            _backend.Dispose(); _backend = null;
            for (int attempt = 0; attempt < 50 && File.Exists(Path.Combine(directory, ".godot-backend.lock")); attempt++) await Task.Delay(100);
            await ConnectLibrary(directory);
            Require(_ids.Count == 1, "重新连接后目录保持");
            bool locked = false;
            try { await _backend!.Request("getNote", id); } catch (IOException) { locked = true; }
            Require(locked, "重启后密码文档重新锁定");
            var unlocked = _backend!.Read(id, "临时验证密码"); Require(unlocked["html"]!.GetValue<string>().Contains("海滨新城"), "AES 密码解锁兼容");
            string fixture = ProjectSettings.GlobalizePath("res://build/验证/旧密码兼容.DaDocH");
            if (File.Exists(fixture))
            {
                var legacy = DocumentPackage.Read(fixture, "临时验证密码"); Require(legacy["html"]!.GetValue<string>().Contains("旧版加密正文"), "读取旧版 AES 包与中文密码");
                File.WriteAllBytes(ProjectSettings.GlobalizePath("res://build/验证/新密码兼容.DaDocH"), DocumentPackage.Encode(legacy["html"]!.GetValue<string>(), legacy, "临时验证密码"));
            }
            bool badPassword = false; try { DocumentPackage.Read(package, "错误密码"); } catch (DocumentPasswordException) { badPassword = true; } Require(badPassword, "错误密码不被接受");
            await _backend!.Request("deleteNotes", (object)new[] { id }); await RefreshCatalog(); Require(_ids.Count == 0, "批量删除");
            GD.Print("PASS 文档：库内连接 / 原生列表与中文搜索 / 分类与移动 / DaDocH 图片和预设保存重读 / 并发锁 / 重启与密码锁 / 批量删除");
        }
        finally { if (!OS.GetCmdlineUserArgs().Contains("--documents-preview")) { _bodyView?.Dispose(); _backend?.Dispose(); _backend = null; } _busy = false; UpdateActions(); }
    }
}
