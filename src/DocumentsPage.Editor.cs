using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>文档主页面原生编辑界面：标题、格式菜单、保存及未保存确认。</summary>
public partial class DocumentsPage
{
    /// <summary>当前文档的保存数据，空值代表欢迎页。</summary>
    private JsonElement? _document;
    /// <summary>原生编辑区容器。</summary>
    private VBoxContainer _editor = null!;
    /// <summary>标题输入框。</summary>
    private LineEdit _title = null!;
    /// <summary>保存状态及字数。</summary>
    private Label _editStatus = null!;
    /// <summary>当前富文本正文及保存基线。</summary>
    private string _draftHtml = "", _baselineHtml = "", _baselineTitle = "";
    /// <summary>文档实际归属，不随树中其他节点的选中而变化。</summary>
    private string _documentCategory = "default", _baselineCategory = "default";
    /// <summary>区分不同文档的异步正文事件。</summary>
    private int _editVersion;
    /// <summary>格式预设数据。</summary>
    private JsonElement _styles = JsonSerializer.SerializeToElement(Array.Empty<object>());
    /// <summary>保存时采用的新密码，空值表示保持原密码。</summary>
    private string? _newPassword;
    /// <summary>格式预设选择控件。</summary>
    private ItemList _presets = null!;
    /// <summary>右侧按正文顺序排列的标题导航。</summary>
    private ItemList _outline = null!;
    /// <summary>导航内容快照，正文普通输入时避免重复重建列表。</summary>
    private string _outlineSnapshot = "";
    /// <summary>没有标题或预设时的区域提示。</summary>
    private Label _outlineEmpty = null!, _presetsEmpty = null!;
    /// <summary>常用格式按钮，跟随正文选区同步高亮。</summary>
    private readonly Dictionary<string, Button> _formatButtons = new();
    /// <summary>预设变更需要保存。</summary>
    private bool _stylesChanged;
    /// <summary>防止多个未保存确认重叠。</summary>
    private bool _guarding;
    /// <summary>当前正文是否有尚未保存的修改。</summary>
    internal bool Dirty => _document != null && (_title.Text != _baselineTitle || _draftHtml != _baselineHtml || _documentCategory != _baselineCategory || _newPassword != null || _stylesChanged);

    /// <summary>创建跟随主程序主题和字号的文档编辑界面。</summary>
    private void BuildEditor(Node parent)
    {
        var workspace = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(380, 0) }; parent.AddChild(workspace);
        _empty = new Label { Text = "项目文档\n\n请先创建或打开游戏项目，再管理该项目的专属文档。", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, SizeFlagsVertical = SizeFlags.ExpandFill, AutowrapMode = TextServer.AutowrapMode.WordSmart }; workspace.AddChild(_empty);
        _editor = new VBoxContainer { Visible = false, SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill }; _editor.AddThemeConstantOverride("separation", 10); workspace.AddChild(_editor);
        _title = new LineEdit { Visible = false, MaxLength = 200 }; _editor.AddChild(_title);
        _title.TextChanged += _ => UpdateEditStatus();
        var formats = new HFlowContainer(); formats.AddThemeConstantOverride("h_separation", 5); formats.AddThemeConstantOverride("v_separation", 5); _editor.AddChild(formats);
        var paragraph = new OptionButton { TooltipText = "段落样式" }; foreach (string name in new[] { "正文", "一级标题", "二级标题", "三级标题", "四级标题", "五级标题", "六级标题", "七级标题", "八级标题", "九级标题", "引用" }) paragraph.AddItem(name); formats.AddChild(paragraph);
        paragraph.ItemSelected += n => Format("formatBlock", new[] { "p", "h1", "h2", "h3", "h4", "h5", "h6", "h7", "h8", "h9", "quote" }[(int)n]);
        var font = new OptionButton { TooltipText = "字体" }; foreach (string name in new[] { "微软雅黑", "宋体", "楷体", "Arial", "Consolas" }) font.AddItem(name); formats.AddChild(font); font.ItemSelected += n => Format("fontName", font.GetItemText((int)n));
        var size = new OptionButton { TooltipText = "正文字号" }; foreach (int n in new[] { 12, 14, 16, 18, 20, 24, 28, 32, 40 }) size.AddItem(n.ToString()); size.Select(2); formats.AddChild(size); size.ItemSelected += n => Run(async () => { await BodyScript("size(" + size.GetItemText((int)n) + ")"); await CaptureBody(); });
        foreach (var (label, command) in new[] { ("粗体", "bold"), ("斜体", "italic"), ("下划线", "underline"), ("删除线", "strikeThrough") })
        { var button = EditorButton(formats, label, () => Format(command)); button.ToggleMode = true; _formatButtons[command] = button; }
        EditorColorButton(formats, "字体颜色", "foreColor", UiTheme.Color("text"));
        EditorColorButton(formats, "字体背景色", "hiliteColor", new Color("#fff2cc"));
        EditorButton(formats, "清除背景色", () => Format("hiliteColor", "transparent"));
        var more = new MenuButton { Text = "排版", Flat = false }; formats.AddChild(more);
        string[] labels = ["左对齐", "居中", "右对齐", "两端对齐", "项目符号", "编号列表", "减少缩进", "增加缩进", "清除格式", "撤销", "重做"];
        string[] commands = ["justifyLeft", "justifyCenter", "justifyRight", "justifyFull", "insertUnorderedList", "insertOrderedList", "outdent", "indent", "removeFormat", "undo", "redo"];
        foreach (string label in labels) more.GetPopup().AddItem(label); more.GetPopup().IdPressed += n => Format(commands[(int)n]);
        var table = new MenuButton { Text = "表格", Flat = false }; formats.AddChild(table); foreach (string label in new[] { "插入表格", "下方插入行", "右侧插入列", "删除当前行", "删除当前列", "删除表格", "上方插入行", "左侧插入列", "合并选中单元格", "拆分当前单元格", "切换首行表头" }) table.GetPopup().AddItem(label);
        table.GetPopup().IdPressed += n => { if (n == 0) TableDialog(); else Run(async () => { await BodyScript("table(" + JsonSerializer.Serialize(new[] { "", "row", "column", "deleteRow", "deleteColumn", "deleteTable", "rowBefore", "columnBefore", "merge", "split", "header" }[(int)n]) + ")"); await CaptureBody(); }); };
        EditorButton(formats, "图片", ImageDialog);
        BuildBlockTools(formats);
        var content = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill }; _editor.AddChild(content);
        var panel = new PanelContainer { SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill }; content.AddChild(panel);
        var sidebar = _documentSidebar = new VSplitContainer { CustomMinimumSize = new Vector2(185, 0), SizeFlagsVertical = SizeFlags.ExpandFill, SplitOffsets = [320] }; content.AddChild(sidebar);
        var navigation = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill }; sidebar.AddChild(navigation);
        navigation.AddChild(new Label { Text = "段落导航" });
        _outlineEmpty = new Label { Text = "暂无标题", Modulate = new Color(1, 1, 1, .6f) }; navigation.AddChild(_outlineEmpty);
        _outline = new ItemList { AllowReselect = true, SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 110), TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis }; navigation.AddChild(_outline);
        _outline.ItemSelected += index => Run(async () => { await BodyScript("jumpHeading(" + index + ")"); });
        var styles = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill }; sidebar.AddChild(styles);
        styles.AddChild(new Label { Text = "样式预设" });
        _presetsEmpty = new Label { Text = "暂无预设", Modulate = new Color(1, 1, 1, .6f) }; styles.AddChild(_presetsEmpty);
        _presets = new ItemList { AllowReselect = true, SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 110), TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis }; styles.AddChild(_presets); _presets.ItemSelected += index => ApplyPreset(index + 1);
        EditorButton(styles, "存为样式", SavePreset);
        _surface = new Control { CustomMinimumSize = new Vector2(300, 180), SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill }; panel.AddChild(_surface);
        _editStatus = new Label { Visible = false }; _editor.AddChild(_editStatus);
    }
    /// <summary>创建不抢夺正文选区的原生编辑按钮。</summary>
    private Button EditorButton(Node parent, string text, Action action, string tooltip = "")
    { var button = new Button { Text = text, TooltipText = tooltip, FocusMode = FocusModeEnum.None }; parent.AddChild(button); button.Pressed += () => { if (!_busy && _document != null) action(); }; return button; }
    /// <summary>提前创建原生颜色盘，关闭后一次性应用颜色，避免正文夺取选色焦点。</summary>
    private void EditorColorButton(Node parent, string text, string command, Color initial)
    {
        var button = new ColorPickerButton { Text = text, TooltipText = text, CustomMinimumSize = new Vector2(90, 0), Color = initial, EditAlpha = false, FocusMode = FocusModeEnum.None };
        parent.AddChild(button);
        UiLocalization.ConfigureColorPicker(button);
        button.GetPopup().ForceNative = true;
        bool changed = false;
        int version = 0;
        button.PickerCreated += () => button.GetPopup().ForceNative = true;
        button.Pressed += () => { changed = false; version = _editVersion; };
        button.ColorChanged += _ => changed = true;
        button.PopupClosed += () =>
        {
            if (changed && !_busy && _document != null && version == _editVersion) Format(command, "#" + button.Color.ToHtml(false));
            changed = false;
        };
    }
    /// <summary>按需创建正文控件，自动化无界面验证不启动浏览器。</summary>
    private async Task<string> BodyScript(string script)
    {
        if (DisplayServer.GetName() == "headless") return "null";
        _bodyView ??= new DocumentBodyView(_surface, ProjectSettings.GlobalizePath("user://document-webview"));
        return await _bodyView.Script(script);
    }
    /// <summary>统一执行正文格式命令。</summary>
    private void Format(string command, string? value = null) => Run(async () => { await BodyScript("command(" + JsonSerializer.Serialize(command) + "," + JsonSerializer.Serialize(value) + ")"); await CaptureBody(); });
    /// <summary>在保存和确认前读取最新正文，避免事件队列延迟丢失最后输入。</summary>
    private async Task CaptureBody()
    {
        if (_document == null || _bodyView == null) return;
        for (int i = 0; int.TryParse(await BodyScript("pendingImages"), out int pending) && pending > 0; i++)
        { if (i >= 200) throw new InvalidOperationException("图片仍在读取，请稍后保存或切换标签。"); await Task.Delay(25); }
        _draftHtml = JsonSerializer.Deserialize<string>(await BodyScript("serialize()")) ?? throw new InvalidOperationException("无法读取正文内容，未覆盖当前草稿。"); UpdateEditStatus();
    }
    /// <summary>显示文档及预设，正文与主程序处于同一个工作区。</summary>
    private async Task LoadDocument(JsonElement document)
    {
        _document = document; _editVersion++; _newPassword = null; _stylesChanged = false; _outlineSnapshot = ""; _outline.Clear();
        _title.Text = McpText(document, "title"); _baselineTitle = _title.Text; _documentCategory = _baselineCategory = McpText(document, "categoryId", "default");
        _styles = document.TryGetProperty("styles", out var styles) && styles.ValueKind == JsonValueKind.Array ? styles.Clone() : JsonSerializer.SerializeToElement(Array.Empty<object>()); RefreshPresets();
        _draftHtml = _baselineHtml = McpText(document, "html");
        _editor.Show(); _empty.Hide();
        try
        {
            string canonical = await BodyScript("load(" + JsonSerializer.Serialize(new { version = _editVersion, html = _draftHtml, title = _title.Text }) + ")");
            if (_bodyView != null) { _draftHtml = _baselineHtml = JsonSerializer.Deserialize<string>(canonical) ?? _draftHtml; _bodyView.Editing = true; }
        }
        catch { CloseDocument(); throw; }
        using var headings = JsonDocument.Parse(await BodyScript("outline()")); UpdateOutline(headings.RootElement);
        UpdateEditStatus();
    }
    /// <summary>打开或新建文档，密码提示也使用主界面的原生控件。</summary>
    private async Task OpenEmbedded(string id, Action? opened = null)
    {
        if (id.Length == 0) { await LoadDocument(JsonSerializer.SerializeToElement(new { id = "", title = "未命名文档", html = "", categoryId = Category(), styles = Array.Empty<object>() })); return; }
        try { await LoadDocument(await _backend!.Request("getNote", id)); if (opened != null) CallDeferred(nameof(ContinueGuard), Callable.From(opened)); }
        catch (DocumentPasswordException) { PromptPassword("解锁文档", secret => Run(async () => { await LoadDocument(JsonSerializer.SerializeToElement(_backend!.Read(id, secret))); if (opened != null) CallDeferred(nameof(ContinueGuard), Callable.From(opened)); })); }
    }
    /// <summary>保存当前草稿并以实际存盘内容更新基线。</summary>
    private async Task SaveDocument()
    {
        if (_document == null) return; await CaptureBody();
        var input = new Dictionary<string, object> { ["id"] = McpText(_document.Value, "id"), ["title"] = _title.Text, ["html"] = _draftHtml, ["categoryId"] = _documentCategory, ["styles"] = _styles };
        if (_newPassword != null) input["password"] = _newPassword;
        var saved = await _backend!.Request("saveNote", input);
        _document = saved; _baselineTitle = _title.Text; _baselineHtml = _draftHtml; _baselineCategory = _documentCategory; _newPassword = null; _stylesChanged = false;
        await RefreshCatalog(); await BodyScript("setTitle(" + JsonSerializer.Serialize(_title.Text) + ")"); UpdateEditStatus(); _status.Text = "文档已保存";
    }
    /// <summary>关闭编辑会话，释放草稿和密码并显示欢迎提示。</summary>
    private void CloseDocument()
    { _document = null; _editVersion++; _newPassword = null; _stylesChanged = false; _draftHtml = _baselineHtml = ""; if (_bodyView != null) _bodyView.Editing = false; _editor.Hide(); _empty.Show(); }
    /// <summary>处理正文事件、快捷键和格式按钮状态。</summary>
    private void ProcessEditor()
    {
        while (_bodyView != null && _bodyView.Events.TryDequeue(out string? message))
        {
            using var json = JsonDocument.Parse(message); var value = json.RootElement; string kind = McpText(value, "kind");
            if (kind == "change" && _document != null && value.GetProperty("version").GetInt32() == _editVersion) { _draftHtml = McpText(value, "html"); if (value.TryGetProperty("headings", out var headings)) UpdateOutline(headings); UpdateEditStatus(); }
            if (kind == "error") ShowNotice("正文控件：" + McpText(value, "message"));
            if (kind == "save" && _document != null) Run(SaveDocument);
            if (kind == "selection") foreach (var (key, button) in _formatButtons) if (value.TryGetProperty(key, out var state)) button.SetPressedNoSignal(state.GetBoolean());
            if (kind == "editorAction" && _document != null && value.GetProperty("version").GetInt32() == _editVersion) HandleBlockEditorAction(McpText(value, "action"));
            if (kind == "openLink" && _document != null && value.GetProperty("version").GetInt32() == _editVersion)
            {
                string url = McpText(value, "url"); if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https") OS.ShellOpen(url);
            }
        }
    }
    /// <summary>原生控件获得焦点时仍可保存。</summary>
    public override void _UnhandledKeyInput(InputEvent @event)
    { if (IsVisibleInTree() && _document != null && @event is InputEventKey { Pressed: true, Echo: false, CtrlPressed: true, Keycode: Key.S }) { GetViewport().SetInputAsHandled(); Run(SaveDocument); } }
    /// <summary>更新文档状态，使用与外层一致的可读字号。</summary>
    private void UpdateEditStatus()
    { if (_document != null && _editStatus != null) _editStatus.Text = (Dirty ? "● 尚未保存" : "已保存") + "   ·   Ctrl+S 保存   ·   " + (_document.Value.TryGetProperty("locked", out var locked) && locked.GetBoolean() ? "已加密" : "未加密"); }
    /// <summary>离开、切换或关闭前提供保存、放弃和取消，保存失败保留草稿。</summary>
    internal async void Guard(Action next)
    {
        if (_guarding || _busy) return; _guarding = true;
        try
        {
            await CaptureBody();
            if (!Dirty) { _guarding = false; next(); return; }
            var dialog = new ConfirmationDialog { ForceNative = true, Title = "文档尚未保存", DialogText = "保存当前文档后继续？", OkButtonText = "保存并继续", CancelButtonText = "取消" }; AddChild(dialog);
            dialog.AddButton("放弃修改", false, "discard");
            dialog.Confirmed += () => { dialog.QueueFree(); _guarding = false; Run(async () => { await SaveDocument(); CallDeferred(nameof(ContinueGuard), Callable.From(next)); }); };
            dialog.Canceled += () => { _guarding = false; dialog.QueueFree(); };
            dialog.CustomAction += _ => { _guarding = false; dialog.QueueFree(); CloseDocument(); next(); };
            dialog.PopupCentered(new Vector2I(440, 150));
        }
        catch (Exception error) { _guarding = false; ShowNotice(error.Message); }
    }
    /// <summary>等待保存事务结束后继续页面动作。</summary>
    private void ContinueGuard(Callable next) => next.Call();
    /// <summary>创建系统原生文件选择器，显示前设置默认文件名，弹窗关闭后释放。</summary>
    private FileDialog ChooseFile(string title, FileDialog.FileModeEnum mode, string[] filters, Action<string> chosen, string currentFile = "")
    {
        var dialog = new FileDialog { Title = title, FileMode = mode, Access = FileDialog.AccessEnum.Filesystem, Filters = filters, UseNativeDialog = true, CurrentFile = currentFile }; AddChild(dialog);
        dialog.FileSelected += path => { dialog.QueueFree(); chosen(path); }; dialog.Canceled += dialog.QueueFree; dialog.PopupCenteredRatio(.7f); return dialog;
    }
    /// <summary>在原生页面提示密码，密码输入不出现在日志或状态栏。</summary>
    private void PromptPassword(string title, Action<string> confirmed)
    { var input = new LineEdit { Secret = true, PlaceholderText = "输入密码" }; var dialog = Dialog(title, () => confirmed(input.Text)); dialog.AddChild(input); dialog.PopupCentered(new Vector2I(400, 140)); input.GrabFocus(); }
    /// <summary>导入文档包作为新文档，不修改原文件。</summary>
    private void ImportDocument() => Guard(() => ChooseFile("导入文档", FileDialog.FileModeEnum.OpenFile, ["*.DaDocH ; 文档包"], path => ImportPackage(path, "")));
    /// <summary>读取外部包，验证密码后进入主页面草稿。</summary>
    private void ImportPackage(string path, string password) => Run(async () => {
        try { var data = DocumentPackage.Read(path, password); data["id"] = ""; data["categoryId"] = Category(); data["title"] ??= Path.GetFileNameWithoutExtension(path); await LoadDocument(JsonSerializer.SerializeToElement(data)); _baselineTitle = ""; _newPassword = password; UpdateEditStatus(); }
        catch (DocumentPasswordException) { PromptPassword("解锁导入文档", secret => ImportPackage(path, secret)); }
    });
    /// <summary>保存后导出兼容包，保留现有密码加密。</summary>
    private void ExportDocument() => Run(async () => {
        await SaveDocument(); string source = McpText(_document!.Value, "packagePath");
        var dialog = ChooseFile("导出文档", FileDialog.FileModeEnum.SaveFile, ["*.DaDocH ; 文档包"], path => Run(() => { string target = Path.GetFullPath(path); if (!target.EndsWith(".DaDocH", StringComparison.OrdinalIgnoreCase)) target += ".DaDocH"; if (target.StartsWith(_libraryDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new IOException("请导出到文档库以外的位置。"); DocumentBackend.AtomicBytes(target, File.ReadAllBytes(source)); _status.Text = "文档已导出"; return Task.CompletedTask; }), string.Concat(_title.Text.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)) + ".DaDocH");
    });
    /// <summary>修改密码在下次保存生效，空密码表示移除加密。</summary>
    private void PasswordDialog()
    {
        var fields = new VBoxContainer(); var first = new LineEdit { Secret = true, PlaceholderText = "新密码，留空移除密码" }; var second = new LineEdit { Secret = true, PlaceholderText = "再次输入新密码" }; fields.AddChild(first); fields.AddChild(second);
        var dialog = Dialog("文档密码", () => { if (first.Text != second.Text) { ShowNotice("两次密码不一致，未作更改。"); return; } _newPassword = first.Text; UpdateEditStatus(); Run(SaveDocument); }); dialog.AddChild(fields); dialog.PopupCentered(new Vector2I(420, 180)); first.GrabFocus();
    }
    /// <summary>插入指定行列数的表格。</summary>
    private void TableDialog()
    {
        var fields = new VBoxContainer(); var rows = new SpinBox { MinValue = 1, MaxValue = 30, Value = 3, Prefix = "行数 " }; var columns = new SpinBox { MinValue = 1, MaxValue = 12, Value = 3, Prefix = "列数 " }; fields.AddChild(rows); fields.AddChild(columns);
        var dialog = Dialog("插入表格", () => Run(async () => { await BodyScript($"insertTable({(int)rows.Value},{(int)columns.Value})"); await CaptureBody(); })); dialog.AddChild(fields); dialog.PopupCentered(new Vector2I(360, 180));
    }
    /// <summary>将图片作为内嵌资源插入正文，不依赖外部路径。</summary>
    private void ImageDialog() => ChooseFile("插入图片", FileDialog.FileModeEnum.OpenFile, ["*.png,*.jpg,*.jpeg,*.webp,*.gif,*.bmp ; 图片"], path => {
        if (new FileInfo(path).Length > 12 * 1024 * 1024) { ShowNotice("单张图片不能超过 12 MB。"); return; }
        string extension = Path.GetExtension(path)[1..].ToLowerInvariant(); if (extension == "jpg") extension = "jpeg"; Format("insertImage", "data:image/" + extension + ";base64," + Convert.ToBase64String(File.ReadAllBytes(path)));
    });
    /// <summary>刷新文档随附的样式预设菜单。</summary>
    private void RefreshPresets()
    { _presets.Clear(); _presetsEmpty.Visible = _styles.GetArrayLength() == 0; foreach (var style in _styles.EnumerateArray()) _presets.AddItem(McpText(style, "name", "未命名样式")); }
    /// <summary>应用兼容预设中的字体、字号和段落属性。</summary>
    private void ApplyPreset(long index)
    {
        if (index == 0) return; var style = _styles[(int)index - 1]; Run(async () => {
            if (style.TryGetProperty("fontFamily", out var family) || style.TryGetProperty("font", out family)) await BodyScript("command('fontName'," + family.GetRawText() + ")");
            if (style.TryGetProperty("fontSize", out var size) && size.TryGetDouble(out double pixels) && pixels is >= 8 and <= 96) await BodyScript("size(" + pixels.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")");
            else if (style.TryGetProperty("size", out var legacySize)) await BodyScript("command('fontSize'," + legacySize.GetRawText() + ")");
            foreach (string flag in new[] { "bold", "italic" }) if (style.TryGetProperty(flag, out var enabled)) await BodyScript("if(document.queryCommandState('" + flag + "')!==" + enabled.GetRawText() + ")command('" + flag + "')");
            if (style.TryGetProperty("color", out var color) && color.GetString()?.Length > 0) await BodyScript("command('foreColor'," + color.GetRawText() + ")");
            await CaptureBody();
        });
    }
    /// <summary>将选区的当前字体格式保存在文档预设中。</summary>
    private void SavePreset() => Run(async () => {
        string json = await BodyScript("JSON.stringify({font:document.queryCommandValue('fontName'),size:document.queryCommandValue('fontSize'),bold:document.queryCommandState('bold'),italic:document.queryCommandState('italic'),fontSize:parseFloat(getComputedStyle(getSelection().anchorNode?.parentElement||body).fontSize),color:document.queryCommandValue('foreColor')})");
        var style = System.Text.Json.Nodes.JsonNode.Parse(JsonSerializer.Deserialize<string>(json) ?? "{}")!.AsObject(); var name = new LineEdit { PlaceholderText = "样式名称" };
        var dialog = Dialog("保存样式预设", () => { if (string.IsNullOrWhiteSpace(name.Text)) return; style["name"] = name.Text.Trim(); var list = System.Text.Json.Nodes.JsonNode.Parse(_styles.GetRawText())!.AsArray(); list.Add(style); _styles = JsonSerializer.SerializeToElement(list); _stylesChanged = true; RefreshPresets(); UpdateEditStatus(); }); dialog.AddChild(name); dialog.PopupCentered(new Vector2I(360, 130));
    });
    /// <summary>同步右侧标题列表并保留当前选择，只在标题内容或层级变化时重建。</summary>
    private void UpdateOutline(JsonElement headings)
    {
        if (headings.ValueKind != JsonValueKind.Array) return;
        string snapshot = headings.GetRawText(); if (snapshot == _outlineSnapshot) return;
        _outlineSnapshot = snapshot; int selected = _outline.GetSelectedItems().FirstOrDefault(-1); _outline.Clear();
        foreach (var heading in headings.EnumerateArray())
        {
            string title = McpText(heading, "text"); int level = heading.GetProperty("level").GetInt32();
            int index = _outline.AddItem(new string(' ', (level - 1) * 3) + (string.IsNullOrWhiteSpace(title) ? "未命名标题" : title));
            _outline.SetItemTooltip(index, title);
        }
        _outlineEmpty.Visible = _outline.ItemCount == 0;
        if (selected >= 0 && selected < _outline.ItemCount) _outline.Select(selected);
    }
}
