using Godot;
using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;

namespace GameDevTools;

/// <summary>内容块编辑器的真实浏览器与文档包往返验证。</summary>
public partial class MainUI
{
    /// <summary>所有编辑写入临时项目，截图读取真实 WebView 控件。</summary>
    private async Task CheckBlockEditor()
    {
        string parent = Path.Combine(Path.GetTempPath(), "BlockEditor-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(parent);
        OpenGame(GameProject.Create(parent, "内容块编辑验证"), false); ShowPage("documents");
        await _documentsStudio.CheckBlockEditor();
    }
}

/// <summary>逐项验证内容块、表格跨度、输入事件和旧格式兼容。</summary>
public partial class DocumentsPage
{
    /// <summary>通过编辑器公开动作和真实 DOM 事件验证，不使用替代渲染器。</summary>
    internal async Task CheckBlockEditor()
    {
        // 明确报告失败功能与浏览器返回值。
        async Task Require(string expression, string message)
        {
            string result = await BodyScript("Boolean(" + expression + ")");
            if (result != "true") throw new InvalidOperationException("内容块验证失败：" + message + " / " + result + " / " + await BodyScript("JSON.stringify({html:serialize().slice(0,1800),quickHidden:quickMenu.hidden,items:quickItems,anchor:getSelection().anchorNode?.textContent,offset:getSelection().anchorOffset,viewport:[innerWidth,innerHeight],toast:document.getElementById('editor-toast').textContent})"));
        }
        // 每组素材使用新编辑版本，避免旧输入事件影响后续断言。
        async Task Load(string html)
        {
            _editVersion++;
            string canonical = await BodyScript("load(" + JsonSerializer.Serialize(new { version = _editVersion, html, title = "海港城 · 玩法设计" }) + ")");
            _draftHtml = _baselineHtml = JsonSerializer.Deserialize<string>(canonical)!;
        }
        var saved = await _backend!.Request("saveNote", new { title = "内容块编辑验证", html = "<p>初始正文</p>", categoryId = "default" });
        string id = saved.GetProperty("id").GetString()!; await OpenEmbedded(id);
        for (int i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await Task.Delay(150);
        await Load("<p><br></p>");
        await BodyScript("caretEnd(body.firstElementChild);command('insertText','/todo');body.dispatchEvent(new InputEvent('input',{bubbles:true,inputType:'insertText'}))");
        await Require("!quickMenu.hidden && quickItems[0][0]==='task'", "斜杠菜单支持英文快捷搜索");
        await BodyScript("body.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',bubbles:true,cancelable:true}))");
        await Require("body.querySelector('ul[data-kind=task] li') && !body.textContent.includes('/todo')", "Enter 选择插入待办");
        await BodyScript("(()=>{const li=body.querySelector('li'),r=li.getBoundingClientRect();li.dispatchEvent(new MouseEvent('mousedown',{bubbles:true,cancelable:true,clientX:r.left+5,clientY:r.top+5}))})()");
        await Require("body.querySelector('li').dataset.checked==='true'", "点击复选位置切换待办状态");
        await BodyScript("command('undo')"); await Require("body.querySelector('li').dataset.checked==='false'", "待办切换可撤销");
        await BodyScript("command('redo')"); await Require("body.querySelector('li').dataset.checked==='true'", "待办切换可重做");

        await Load("<p>##</p>"); await BodyScript("caretEnd(body.firstElementChild);body.dispatchEvent(new KeyboardEvent('keydown',{key:' ',bubbles:true,cancelable:true}))");
        await Require("body.querySelector('h2') && outline()[0].level===2", "Markdown 标题快捷输入");
        await Load("<p>深层标题</p>"); await BodyScript("caretEnd(body.firstElementChild);block('h9',true)");
        await Require("outline()[0].level===9 && outline()[0].id", "九级标题和稳定目录标识");
        await BodyScript("showQuick('',body.firstElementChild.getBoundingClientRect(),'convert')");
        await Require("quickItems.some(([kind])=>kind==='quote') && !quickItems.some(([kind])=>['divider','columns2','columns3','table','image','link'].includes(kind))", "段落转换只列出能保留原文的样式");
        await BodyScript("hideMenus();block('columns2',true);block('divider',true);insertTable(2,2);block('quote')");
        await Require("body.firstElementChild.textContent==='深层标题' && body.querySelector('table + blockquote') && body.querySelectorAll('td').length===4", "插入表格和引用时保留原段落和空表格");
        await BodyScript("caretEnd(body.querySelector('td'));command('insertText','#');body.dispatchEvent(new KeyboardEvent('keydown',{key:' ',bubbles:true,cancelable:true}))");
        await Require("body.querySelectorAll('td').length===4 && body.querySelector('td').textContent==='#'", "单元格内的 Markdown 标记不替换整张表格");
        await Load("<h1>章节甲</h1><p>甲的正文</p><h2>小节</h2><p>小节正文</p><h1>章节乙</h1><p>乙的正文</p>");
        await BodyScript("blockAction('fold',body.firstElementChild.dataset.blockId)");
        await Require("body.children[1].hasAttribute('data-doc-fold-hidden') && !body.children[4].hasAttribute('data-doc-fold-hidden') && !serialize().includes('data-doc-fold')", "折叠范围及保存时保留完整正文");
        await BodyScript("blockAction('duplicate',body.firstElementChild.dataset.blockId)");
        await Require("body.children.length===10 && body.textContent.split('甲的正文').length===3", "折叠章节复制包含隐藏正文");
        await BodyScript("command('undo');blockAction('fold',body.firstElementChild.dataset.blockId);blockAction('down',body.firstElementChild.dataset.blockId)");
        await Require("body.children[0].textContent==='章节乙'&&body.children[1].textContent==='乙的正文'&&body.children[2].textContent==='章节甲'", "折叠章节整体移动不拆散正文");
        await BodyScript("command('undo')");
        await BodyScript("jumpHeading(1)"); await Require("!body.querySelector('[data-doc-fold-hidden]')", "目录跳转展开被折叠章节");
        await BodyScript("hoveredBlock=body.children[1];showBlockMenu();[...blockMenu.querySelectorAll('button')].find(b=>b.textContent==='复制内容块').click()");
        await Require("body.children.length===7", "内容块菜单复制正文"); await BodyScript("command('undo')"); await Require("body.children.length===6", "块复制作为一步撤销");
        await Require("(()=>{const event=new MouseEvent('mousedown',{bubbles:true,cancelable:true});document.getElementById('block-handle').dispatchEvent(event);return !event.defaultPrevented})()", "拖动手柄没有阻止浏览器拖放默认行为");
        await BodyScript("(()=>{hoveredBlock=body.children[1];const data=new DataTransfer(),handle=document.getElementById('block-handle'),target=body.lastElementChild,r=target.getBoundingClientRect();handle.dispatchEvent(new DragEvent('dragstart',{bubbles:true,dataTransfer:data}));target.dispatchEvent(new DragEvent('dragover',{bubbles:true,cancelable:true,dataTransfer:data,clientY:r.bottom-1}));target.dispatchEvent(new DragEvent('drop',{bubbles:true,cancelable:true,dataTransfer:data}))})()");
        await Require("body.lastElementChild.textContent==='甲的正文'", "拖放事件重排保留正文");
        await BodyScript("command('undo')"); await Require("body.children[1].textContent==='甲的正文'", "块重排撤销恢复位置");

        await Load("<table><tbody><tr><td>A</td><td>B</td><td>C</td></tr><tr><td>D</td><td>E</td><td>F</td></tr><tr><td>G</td><td>H</td><td>I</td></tr></tbody></table><p><br></p>");
        await BodyScript("(()=>{const t=body.querySelector('table');caretEnd(t.rows[0].cells[0]);cellAnchor=t.rows[0].cells[0];t.rows[1].cells[1].dispatchEvent(new MouseEvent('mousedown',{bubbles:true,cancelable:true,shiftKey:true}));table('merge')})()");
        await Require("(()=>{const c=body.querySelector('td');return c.rowSpan===2&&c.colSpan===2&&['A','B','D','E'].every(s=>c.textContent.includes(s))})()", "Shift 单元格区域合并且保留全部内容");
        await BodyScript("command('undo')"); await Require("body.querySelectorAll('td').length===9", "合并可撤销"); await BodyScript("command('redo')");
        await BodyScript("(()=>{const t=body.querySelector('table');caretEnd(t.rows[0].cells[1]);table('row');caretEnd(t.rows[3].cells[0]);table('column')})()");
        await Require("(()=>{const t=body.querySelector('table'),g=tableGrid(t),c=t.rows[0].cells[0];return c.rowSpan===3&&c.colSpan===3&&g.width===4&&t.rows.length===4&&g.grid.every(row=>row.length===4&&row.every(Boolean))})()", "插入行列正确扩展跨行跨列单元格");
        await BodyScript("caretEnd(body.querySelector('td'));clearCells();table('split')");
        await Require("body.querySelectorAll('td').length===16 && tableGrid(body.querySelector('table')).grid.every(row=>row.length===4&&row.every(Boolean))", "拆分合并单元格补齐完整网格");
        await BodyScript("table('background','#fff2cc');table('header')");
        await Require("body.querySelectorAll('th').length===4 && body.querySelector('th').style.backgroundColor==='rgb(255, 242, 204)'", "首行表头和单元格底色");
        await BodyScript("caretEnd(body.querySelector('table').rows[1].cells[0]);table('deleteRow');caretEnd(body.querySelector('table').rows[0].cells[1]);table('deleteColumn')");
        await Require("body.querySelector('table').rows.length===3 && tableGrid(body.querySelector('table')).width===3", "删除行列保持正确尺寸");

        await Load("<div data-heading-level=\"bad\">无效标题级别</div><div data-heading-level=\"2.5\">小数级别</div><h3>合法标题</h3>");
        await Require("outline().length===1&&outline()[0].level===3", "外部 HTML 的非法标题级别不会破坏目录");
        await Load("<p>港口<b>巡逻</b>安排</p><p>港口巡逻</p>");
        await BodyScript("showFind();document.getElementById('find-query').value='港口巡逻';refreshFind()");
        await Require("findMatches.length===2", "跨行内格式查找");
        await BodyScript("document.getElementById('replace-value').value='海岸警戒';replaceFound(true)");
        await Require("body.textContent==='海岸警戒安排海岸警戒'", "全部替换保留其他正文");
        await BodyScript("command('undo')"); await Require("body.querySelector('b').textContent==='巡逻'", "替换撤销保留原格式");
        await BodyScript("findBar.hidden=true");
        await Load("<p><br></p>");
        await BodyScript("(()=>{caretEnd(body.firstElementChild);const data=new DataTransfer();data.setData('text/html','<h2>粘贴标题</h2><p><b>粗体</b><img src=\"https://example.com/image.png\"><script>window.pasteExecuted=true</script></p>');body.dispatchEvent(new ClipboardEvent('paste',{bubbles:true,cancelable:true,clipboardData:data}))})()");
        await Require("body.querySelector('h2')&&body.querySelector('b')&&!body.querySelector('script,img[src^=http]')&&!window.pasteExecuted", "富文本粘贴保留排版并排除脚本和外部图片");

        await Load("<p><br></p>");
        using (var picture = Image.CreateEmpty(2, 2, false, Image.Format.Rgb8))
        {
            picture.Fill(new Color("5599cc")); string data = Convert.ToBase64String(picture.SavePngToBuffer());
            await BodyScript("(()=>{caretEnd(body.firstElementChild);const bytes=Uint8Array.from(atob(" + JsonSerializer.Serialize(data) + "),c=>c.charCodeAt(0)),clipboard=new DataTransfer();clipboard.items.add(new File([bytes],'截图.png',{type:'image/png'}));body.dispatchEvent(new ClipboardEvent('paste',{bubbles:true,cancelable:true,clipboardData:clipboard}))})()");
        }
        await CaptureBody(); await SaveDocument(); await OpenEmbedded(id);
        await Require("pendingImages===0&&body.querySelector('img')?.src.startsWith('data:image/png;base64,')", "剪贴板图片等待读取后保存，文档包重开仍可显示");

        const string finalHtml = "<h1>海港城玩法设计</h1><p>这里整理关卡目标、交互规则和制作清单。</p><aside data-kind=\"callout\"><p>设计重点：保持街区通透，用道路和商铺引导玩家。</p></aside><ul data-kind=\"task\"><li data-checked=\"true\">完成主路布局</li><li data-checked=\"false\">布置商店与对话角色</li></ul><div data-heading-level=\"7\" role=\"heading\" aria-level=\"7\">交互实现说明</div><pre data-language=\"cpp\"><code>float distance = 3.50;\nOpenDialogue();</code></pre><section data-kind=\"columns\"><div data-kind=\"column\"><p>左栏：街区功能</p></div><div data-kind=\"column\"><p>右栏：制作事项</p></div></section><table><tbody><tr><th colspan=\"2\" style=\"background-color:#fff2cc\">验收条件</th></tr><tr><td>主路</td><td>可连续通行</td></tr></tbody></table><p><a href=\"https://www.feishu.cn\">参考资料</a></p>";
        await Load(finalHtml); await CaptureBody(); await SaveDocument(); CloseDocument(); await OpenEmbedded(id);
        await Require("body.querySelector('[data-kind=task] li').dataset.checked==='true'&&body.querySelectorAll('[data-kind=column]').length===2&&body.querySelector('th').colSpan===2&&body.querySelector('pre').dataset.language==='cpp'&&outline().some(h=>h.level===7)", "新内容块、待办、代码语言和合并表格保存重开不丢失");
        var stored = await _backend.Request("getNote", id); string html = stored.GetProperty("html").GetString()!;
        if (html.Contains("quick-menu") || html.Contains("data-doc-selected") || html.Contains("data-doc-fold")) throw new InvalidOperationException("编辑器临时界面不应写入正文。");
        string output = ProjectSettings.GlobalizePath("res://build/验证/内容块"); Directory.CreateDirectory(output);
        await BodyScript("hideMenus();window.scrollTo(0,0)"); await Task.Delay(180);
        File.WriteAllBytes(Path.Combine(output, "正文排版.png"), await _bodyView!.Capture());
        await BodyScript("caretEnd(body.firstElementChild);quickAnchor=body.firstElementChild;showQuick('',body.firstElementChild.getBoundingClientRect())"); await Task.Delay(80);
        File.WriteAllBytes(Path.Combine(output, "快捷插入.png"), await _bodyView.Capture());
        CloseDocument();
        GD.Print("PASS 内容块：斜杠搜索与键盘插入 / 待办勾选 / Markdown 标题 / 九级目录与章节折叠 / 块复制重排及撤销 / 跨行跨列合并拆分 / 行列操作 / 单元格底色和表头 / 富文本粘贴 / 查找替换 / 文档包保存重开 / 实际正文截图");
    }
}
