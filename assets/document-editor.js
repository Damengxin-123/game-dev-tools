'use strict';

// 将正文脚本异常报告给原生页面，避免编辑操作静默失败。
window.addEventListener('error',event=>window.chrome.webview.postMessage({kind:'error',message:event.message}));

// 正文、选区、文档版本和输入法状态；所有交互只访问本地正文。
const body = document.getElementById('body');
let version = 0, range = null, composing = false, applying = false, hoveredBlock = null;
// 撤销记录同时保存正文和光标，最多保留一百步并限制累计快照大小。
let states = [], stateIndex = 0, lastInputAt = 0, lastHistoryKind = '';
// 浮动工具及菜单都位于正文之外，不进入保存内容。
const blockTools = document.getElementById('block-tools'), quickMenu = document.getElementById('quick-menu');
const selectionTools = document.getElementById('selection-tools'), blockMenu = document.getElementById('block-menu');
const tableTools = document.getElementById('table-tools'), colorMenu = document.getElementById('color-menu');
const findBar = document.getElementById('find-bar'), titleView = document.getElementById('document-title');
// 快捷插入记录触发选区、当前过滤结果和键盘选择位置。
let quickRange = null, quickAnchor = null, quickItems = [], quickIndex = 0, quickMode = 'insert';
// 表格多选与拖动内容块的状态，不写入文档包。
let cellAnchor = null, selectedCells = [], draggedBlock = null;
// 查找结果使用浏览器选区定位，替换仅修改文本节点。
let findMatches = [], findIndex = -1;
// 保存或切换标签时等待剪贴板图片读取完成，避免最后一张图片遗漏。
let pendingImages = 0;

// 获取唯一内容块标识，保留已有合法标识以支持保存后的定位。
function blockId() { return 'b-' + (crypto.randomUUID ? crypto.randomUUID() : Date.now().toString(36) + Math.random().toString(36).slice(2)); }
// 转义用户文字，禁止把普通输入解释成 HTML。
function escapeText(text) { return String(text).replace(/[&<>"']/g, c => ({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c])); }
// 取得节点所属的元素。
function element(node) { return node && (node.nodeType === 1 ? node : node.parentElement); }
// 取得可独立移动的内容块，表格内部单元格保持在同一个表格块中。
function blockOf(node) {
  let item = element(node); if (!item || !body.contains(item) || item === body) return null;
  while (item.parentElement && item.parentElement !== body && item.parentElement.dataset.kind !== 'column') item = item.parentElement;
  return item;
}
// 从稳定标识读取内容块。
function byBlock(id) { return body.querySelector('[data-block-id="' + CSS.escape(id) + '"]'); }
// 读取一至九级标题，七至九级使用标准的可访问性标题声明。
function headingLevel(node) { const level=Number(node.dataset.headingLevel);return /^H[1-6]$/.test(node.tagName)?Number(node.tagName[1]):Number.isInteger(level)&&level>=1&&level<=9?level:0; }
// 为旧文档补齐块身份，不重建原有格式和表格。
function normalize() {
  if (!body.childNodes.length) body.innerHTML = '<p><br></p>';
  const ids = new Set();
  for (const node of body.querySelectorAll(':scope > *, [data-kind="column"] > *, h1,h2,h3,h4,h5,h6,[data-heading-level]')) {
    let id = node.dataset.blockId;
    if (!id || !/^[\w-]{1,80}$/.test(id) || ids.has(id)) id = blockId();
    node.dataset.blockId = id; ids.add(id);
    if (node.tagName === 'PRE' && !node.dataset.language) node.dataset.language = 'text';
  }
  for (const item of body.querySelectorAll('ul[data-kind="task"] > li')) item.dataset.checked = item.dataset.checked === 'true' ? 'true' : 'false';
  body.dataset.empty = !body.textContent.trim() && !body.querySelector('img,table,hr,[data-kind="columns"]') ? 'true' : 'false';
}
// 序列化时剔除折叠、拖动与单元格高亮，避免把临时界面状态写入正式文档。
function serialize() {
  const copy = body.cloneNode(true);
  for (const node of copy.querySelectorAll('*')) {
    for (const name of [...node.attributes].map(a => a.name)) if (name.startsWith('data-doc-') || name === 'contenteditable') node.removeAttribute(name);
  }
  return copy.innerHTML;
}
// 将光标位置记录成节点路径，撤销或重做后仍能继续在原位置输入。
function bookmark() {
  const selection = getSelection(); if (!selection.rangeCount || !body.contains(selection.anchorNode) || !body.contains(selection.focusNode)) return null;
  // 路径只包含节点索引，不保存 DOM 对象引用。
  function path(node) { const result = []; while (node && node !== body) { result.unshift([...node.parentNode.childNodes].indexOf(node)); node = node.parentNode; } return result; }
  return {anchor:path(selection.anchorNode), focus:path(selection.focusNode), a:selection.anchorOffset, f:selection.focusOffset};
}
// 恢复光标路径；节点变化时安全地落到文档末尾。
function restoreBookmark(value) {
  if (!value) { caretEnd(body.lastElementChild || body); return; }
  // 逐级解析路径并限制偏移，避免历史版本中的节点长度变化导致异常。
  function nodeAt(path) { let node = body; for (const i of path) { if (!node.childNodes[i]) return null; node = node.childNodes[i]; } return node; }
  const anchor = nodeAt(value.anchor), focus = nodeAt(value.focus);
  if (!anchor || !focus) { caretEnd(body); return; }
  const limit = node => node.nodeType === 3 ? node.data.length : node.childNodes.length;
  body.focus(); getSelection().setBaseAndExtent(anchor, Math.min(value.a, limit(anchor)), focus, Math.min(value.f, limit(focus)));
  rememberRange();
}
// 保存当前正文选区，外层原生工具栏获得焦点后仍可对原选区操作。
function rememberRange() { const s = getSelection(); if (s.rangeCount && body.contains(s.anchorNode) && body.contains(s.focusNode)) range = s.getRangeAt(0).cloneRange(); }
// 将光标放到指定节点末尾。
function caretEnd(node) { const r = document.createRange(); r.selectNodeContents(node); r.collapse(false); body.focus(); const s = getSelection(); s.removeAllRanges(); s.addRange(r); range = r.cloneRange(); }
// 恢复工具操作前的选区。
function restore() {
  body.focus(); const s = getSelection();
  if (range && body.contains(range.startContainer) && body.contains(range.endContainer)) { s.removeAllRanges(); s.addRange(range); }
  else caretEnd(body.lastElementChild || body);
}
// 历史记录合并连续输入；结构和格式操作独立成一步。
function recordHistory(kind, html) {
  const selection = bookmark(), now = Date.now();
  if (states[stateIndex]?.html === html) { states[stateIndex].selection = selection; return; }
  states.splice(stateIndex + 1);
  if (kind === 'typing' && lastHistoryKind === kind && now - lastInputAt < 600 && stateIndex > 0) states[stateIndex] = {html, selection};
  else { states.push({html, selection}); stateIndex = states.length - 1; }
  let bytes = states.reduce((n, s) => n + s.html.length * 2, 0);
  while (states.length > 2 && (states.length > 101 || bytes > 24 * 1024 * 1024)) { bytes -= states.shift().html.length * 2; stateIndex--; }
  lastHistoryKind = kind; lastInputAt = now;
}
// 提取标题文本、级别和稳定锚点，用于原生目录导航。
function outline() { return [...body.querySelectorAll('h1,h2,h3,h4,h5,h6,[data-heading-level]')].filter(n=>headingLevel(n)>0).map(n => ({text:n.textContent, level:headingLevel(n), id:n.dataset.blockId})); }
// 将最新正文发送给原生页面，不触发网络请求或自动覆盖文件。
function changed(kind = 'command') {
  if (applying || composing) return;
  // 折叠标记不参与保存，历史和原生编辑器共用同一份正文快照。
  normalize();
  const html = serialize();
  recordHistory(kind, html); applyFolding();
  window.chrome.webview.postMessage({kind:'change', version, html, text:body.innerText.length, headings:outline()});
  updateSelectionTools();
}
// 结构操作作为一个可撤销事务，失败时恢复原正文和选区。
function transaction(action) {
  const before = serialize(), position = bookmark();
  if (states[stateIndex]?.html === before) states[stateIndex].selection = position;
  applying = true;
  try { action(); normalize(); }
  catch (error) { body.innerHTML = before; restoreBookmark(position); toast(error.message); return false; }
  finally { applying = false; }
  changed(); return true;
}
// 撤销和重做同时恢复正文、块结构与光标，不把界面装饰作为编辑内容。
function editorHistory(redo) {
  const next = stateIndex + (redo ? 1 : -1); if (next < 0 || next >= states.length) return;
  hideMenus(); applying = true; stateIndex = next; body.innerHTML = states[next].html; normalize(); restoreBookmark(states[next].selection); applying = false;
  selectedCells = []; cellAnchor = null; lastHistoryKind = '';
  window.chrome.webview.postMessage({kind:'change', version, html:serialize(), text:body.innerText.length, headings:outline()}); updateSelectionTools();
}
// 加载经过主程序验证的 HTML；旧文档无需迁移格式。
function load(value) {
  version = value.version; range = null; hideMenus(); selectedCells = []; cellAnchor = null; hoveredBlock = null;
  body.innerHTML = value.html || '<p><br></p>';
  for (const node of body.querySelectorAll('*')) for (const attr of [...node.attributes]) if (attr.name.startsWith('data-doc-')) node.removeAttribute(attr.name);
  normalize(); setTitle(value.title || ''); states = [{html:serialize(), selection:null}]; stateIndex = 0; lastHistoryKind = '';
  body.blur(); return states[0].html;
}
// 文档标题仍由原生重命名操作维护，正文标题不重复进入内容包。
function setTitle(value) { titleView.textContent = value; }
// 同步主程序明暗配色和实际渲染字号。
function theme(value) {
  const style = document.documentElement.style;
  style.setProperty('--paper', value.background); style.setProperty('--canvas', value.canvas || value.background); style.setProperty('--ink', value.ink); style.setProperty('--line', value.border); style.fontSize = value.pixels + 'px';
}
// 使用浏览器排版能力执行格式操作，再纳入统一的撤销历史。
function command(name, value) {
  if (name === 'undo' || name === 'redo') { editorHistory(name === 'redo'); return; }
  restore();
  if (name === 'formatBlock') { block(String(value).replace(/[<>]/g, '').toLowerCase(), true); return; }
  transaction(() => { document.execCommand('styleWithCSS', false, true); document.execCommand(name, false, value ?? null); rememberRange(); });
}
// 精确字号保留现有功能，不改变文字本身。
function size(value) {
  restore(); transaction(() => { document.execCommand('fontSize', false, '7'); body.querySelectorAll('font[size="7"]').forEach(n => { n.removeAttribute('size'); n.style.fontSize = Math.max(8, Math.min(96, Number(value))) + 'px'; }); rememberRange(); });
}
// 查询工具栏操作对应的当前块。
function currentBlock() { restore(); return blockOf(getSelection().anchorNode) || body.lastElementChild; }
// 创建与 HTML 文档包兼容的内容块。
function blockHtml(kind, content = '<br>') {
  if (/^h[1-9]$/.test(kind)) { const level = Number(kind[1]); return level <= 6 ? `<${kind}>${content}</${kind}>` : `<div role="heading" aria-level="${level}" data-heading-level="${level}">${content}</div>`; }
  if (kind === 'bullet' || kind === 'ordered') { const tag = kind === 'bullet' ? 'ul' : 'ol'; return `<${tag}><li>${content}</li></${tag}>`; }
  if (kind === 'task') return `<ul data-kind="task"><li data-checked="false">${content}</li></ul>`;
  if (kind === 'quote') return `<blockquote><p>${content}</p></blockquote>`;
  if (kind === 'callout') return `<aside data-kind="callout"><p>${content}</p></aside>`;
  if (kind === 'code') return `<pre data-language="text"><code>${content}</code></pre>`;
  if (kind === 'divider') return '<hr>';
  if (kind === 'columns2' || kind === 'columns3') return `<section data-kind="columns">${'<div data-kind="column"><p><br></p></div>'.repeat(kind === 'columns2' ? 2 : 3)}</section>`;
  return `<p>${content}</p>`;
}
// 将列表或引用转换为普通段落时展开块级包装，保留原文字和行内格式。
function inlineMarkup(node) {
  const copy=node.cloneNode(true);
  for(const child of [...copy.querySelectorAll('p,div,li,blockquote,ul,ol')].reverse()) {
    const br=document.createElement('br');child.replaceWith(...child.childNodes,br);
  }
  return copy.innerHTML;
}
// 只允许将段落转换为会接收原文的块类型，分割线和分栏等仅支持插入。
function canConvertTo(kind) {
  return /^(p|h[1-9]|bullet|ordered|task|quote|callout|code)$/.test(kind);
}
// 表格、分栏和独立图片本身也属于正文，不能按空段落替换或触发快捷转换。
function hasBlockStructure(node) {
  return node.matches('table,section,hr,img') || !!node.querySelector('table,section,hr');
}
// 插入新块或转换段落；转换引用和清单时保留原文字格式。
function block(kind, convert = false) {
  if (convert && !canConvertTo(kind)) return;
  if (kind === 'image' || kind === 'link') { request(kind); return; }
  if (kind === 'table') { insertTable(3, 3); return; }
  const current = currentBlock(); if (!current) return;
  const structured = hasBlockStructure(current), hasImage = !!current.querySelector('img');
  if (convert && (structured || (hasImage && kind === 'code'))) { toast('请选择文字段落后转换样式。'); return; }
  clearCells(); cellAnchor = null;
  transaction(() => {
    const content = convert ? (kind === 'code' ? escapeText(current.innerText) : inlineMarkup(current)) : '<br>';
    const holder = document.createElement('div'); holder.innerHTML = blockHtml(kind, content);
    const created = holder.firstElementChild;
    const empty = !structured && !hasImage && !current.textContent.trim();
    if (convert || empty) current.replaceWith(created); else current.after(created);
    normalize();
    if (kind === 'divider') { const next = document.createElement('p'); next.innerHTML = '<br>'; created.after(next); caretEnd(next); }
    else caretEnd(created.querySelector('li,p,code') || created);
    hoveredBlock = created;
  });
}
// 折叠章节作为一个整体移动、复制或删除，避免隐藏正文留在旧位置。
function blockGroup(node, expanded=false) {
  const level=headingLevel(node), nodes=[node];
  if(level && (expanded || node.hasAttribute('data-doc-collapsed'))) {
    for(let next=node.nextElementSibling;next;next=next.nextElementSibling){const current=headingLevel(next);if(current&&current<=level)break;nodes.push(next);}
  }
  return nodes;
}
// 操作整块内容，不因当前光标位于其内部而误删其他块。
function blockAction(action, id = hoveredBlock?.dataset.blockId) {
  const node = id ? byBlock(id) : currentBlock(); if (!node) return;
  id = node.dataset.blockId;
  if (action === 'fold') { if (headingLevel(node)) { node.toggleAttribute('data-doc-collapsed'); applyFolding(); } return; }
  const group=blockGroup(node);
  if(action==='up'){let previous=node.previousElementSibling;while(previous?.hasAttribute('data-doc-fold-hidden'))previous=previous.previousElementSibling;if(previous)moveBlock(id,previous.dataset.blockId,false);return;}
  if(action==='down'){const next=group[group.length-1].nextElementSibling;if(next)moveBlock(id,next.dataset.blockId,true);return;}
  transaction(() => {
    if (action === 'duplicate') {
      const copies=group.map(item=>{const copy=item.cloneNode(true);copy.removeAttribute('data-block-id');for(const child of copy.querySelectorAll('[data-block-id]'))child.removeAttribute('data-block-id');return copy;});
      group[group.length-1].after(...copies);normalize();caretEnd(copies[0]);
    }
    else if (action === 'delete') {
      const next=group[group.length-1].nextElementSibling||node.previousElementSibling;group.forEach(item=>item.remove());normalize();caretEnd(next&&body.contains(next)?next:body.lastElementChild);
    }
    else caretEnd(node);
  });
}
// 拖动内容块到目标前后，禁止把父块拖进自身后代。
function moveBlock(id, targetId, after) {
  const node=byBlock(id),target=byBlock(targetId);if(!node||!target)return false;
  const group=blockGroup(node);if(group.some(item=>item===target||item.contains(target)))return false;
  return transaction(()=>{
    const targets=blockGroup(target,group.length>1&&headingLevel(target)>0&&headingLevel(target)<=headingLevel(node));
    if(after)targets[targets.length-1].after(...group);else target.before(...group);caretEnd(node);
  });
}
// 折叠仅影响显示，保存和撤销快照仍保留完整正文。
function applyFolding() {
  for (const node of body.querySelectorAll('[data-doc-fold-hidden]')) node.removeAttribute('data-doc-fold-hidden');
  for (const parent of [body, ...body.querySelectorAll('[data-kind="column"]')]) {
    let foldedLevel = 0;
    for (const node of parent.children) {
      const level = headingLevel(node);
      if (foldedLevel && level && level <= foldedLevel) foldedLevel = 0;
      if (foldedLevel) node.setAttribute('data-doc-fold-hidden', '');
      else if (level && node.hasAttribute('data-doc-collapsed')) foldedLevel = level;
    }
  }
}
// 目录定位会展开阻挡目标的章节，不修改正文内容。
function jumpHeading(value) {
  const headings = outline(); const id = typeof value === 'number' ? headings[value]?.id : value;
  const target = id && byBlock(id); if (!target) return;
  for (const node of body.querySelectorAll('[data-doc-collapsed]')) node.removeAttribute('data-doc-collapsed'); applyFolding();
  target.scrollIntoView({block:'center', behavior:'smooth'}); caretEnd(target);
}
// 将选中文字转换为行内代码。
function inlineCode() { restore(); const selected = getSelection().toString(); if (!selected) return; command('insertHTML', '<code>' + escapeText(selected) + '</code>'); }
// 链接只允许网页地址或文档内锚点。
function setLink(url) { if (!/^(https?:\/\/|#)/i.test(url)) { toast('请输入 http、https 或文档内锚点链接。'); return false; } command('createLink', url); return true; }
// 读取当前选区所在的链接供原生输入框编辑。
function selectedLink() { restore(); return element(getSelection().anchorNode)?.closest('a')?.getAttribute('href') || ''; }
// 请求由原生页面完成文件选择或对话框操作。
function request(action) { rememberRange(); window.chrome.webview.postMessage({kind:'editorAction', version, action}); }
// 显示不会写入文档的短提示。
function toast(message) { const node = document.getElementById('editor-toast'); node.textContent = message; node.hidden = false; clearTimeout(toast.timer); toast.timer = setTimeout(() => node.hidden = true, 2500); }

// 构造表格逻辑网格，行列操作使用跨度坐标而不是易出错的 cellIndex。
function tableGrid(tableNode) {
  const rows = [...tableNode.rows]; if (rows.length > 100) throw new Error('当前表格过大，最多编辑 100 行。');
  const grid = [], positions = new Map(); let width = 0;
  rows.forEach((row, r) => {
    grid[r] ||= []; let c = 0;
    for (const cell of row.cells) {
      while (grid[r][c]) c++;
      const rs = Math.max(1, Math.min(cell.rowSpan || rows.length - r, rows.length - r));
      const cs = Math.max(1, Math.min(cell.colSpan || 1, 30));
      if (c + cs > 30) throw new Error('当前表格最多编辑 30 列。');
      positions.set(cell, {r,c,rs,cs});
      for (let y = r; y < r + rs; y++) for (let x = c; x < c + cs; x++) { grid[y] ||= []; if (grid[y][x]) throw new Error('表格包含重叠单元格，无法执行此操作。'); grid[y][x] = cell; }
      c += cs; width = Math.max(width, c);
    }
  });
  return {rows, grid, positions, width};
}
// 获取光标所在单元格或上一次明确的表格多选目标。
function currentCell() {
  const cell = element(getSelection().anchorNode)?.closest('td,th');
  return cell && body.contains(cell) ? cell : selectedCells.find(c => body.contains(c)) || (cellAnchor && body.contains(cellAnchor) ? cellAnchor : null);
}
// 清理临时单元格高亮。
function clearCells() { for (const cell of body.querySelectorAll('[data-doc-selected]')) cell.removeAttribute('data-doc-selected'); selectedCells = []; }
// 按起止单元格选择矩形区域，合并后的单元格按实际覆盖范围计入。
function selectCells(first, last) {
  const tableNode = first?.closest('table'); if (!tableNode || last?.closest('table') !== tableNode) return;
  const {grid, positions} = tableGrid(tableNode), a = positions.get(first), b = positions.get(last); if (!a || !b) return;
  const top = Math.min(a.r,b.r), left = Math.min(a.c,b.c), bottom = Math.max(a.r+a.rs,b.r+b.rs), right = Math.max(a.c+a.cs,b.c+b.cs);
  clearCells(); const cells = new Set();
  for (let r = top; r < bottom; r++) for (let c = left; c < right; c++) if (grid[r]?.[c]) cells.add(grid[r][c]);
  selectedCells = [...cells]; cellAnchor = first; selectedCells.forEach(c => c.setAttribute('data-doc-selected','')); updateTableTools();
}
// 将跨单元格的文字选区转换为结构化单元格选择。
function cellsForAction(cell) {
  if (selectedCells.length > 1 && selectedCells.every(c => c.isConnected && c.closest('table') === cell.closest('table'))) return selectedCells;
  const s = getSelection(); const first = element(s.anchorNode)?.closest('td,th'), last = element(s.focusNode)?.closest('td,th');
  if (first && last && first !== last && first.closest('table') === last.closest('table')) { selectCells(first,last); return selectedCells; }
  return [cell];
}
// 插入可编辑表格，并为表格之后保留继续输入的位置。
function insertTable(rows, columns) {
  rows = Math.max(1, Math.min(100, Number(rows) || 3)); columns = Math.max(1, Math.min(30, Number(columns) || 3));
  if (rows * columns > 1500) { toast('表格最多插入 1500 个单元格。'); return; }
  const current = currentBlock();
  transaction(() => {
    const tableNode = document.createElement('table');
    for (let r = 0; r < rows; r++) { const row = tableNode.insertRow(); for (let c = 0; c < columns; c++) row.insertCell().innerHTML = '<br>'; }
    if (current) current.after(tableNode); else body.append(tableNode);
    const next = document.createElement('p'); next.innerHTML = '<br>'; tableNode.after(next);
    caretEnd(tableNode.rows[0].cells[0]); cellAnchor = tableNode.rows[0].cells[0]; clearCells();
  });
}
// 合并矩形选择，保留所有单元格正文并拒绝跨越选区边缘的跨度。
function mergeCells(tableNode, cells) {
  if (cells.length < 2) throw new Error('按住 Shift 点击首尾单元格，选中区域后再合并。');
  const {grid, positions} = tableGrid(tableNode), set = new Set(cells), values = cells.map(c => positions.get(c));
  if (values.some(v => !v)) throw new Error('请选择同一张表格内的单元格。');
  const top = Math.min(...values.map(v=>v.r)), left = Math.min(...values.map(v=>v.c));
  const bottom = Math.max(...values.map(v=>v.r+v.rs)), right = Math.max(...values.map(v=>v.c+v.cs));
  for (let r = top; r < bottom; r++) for (let c = left; c < right; c++) if (!set.has(grid[r]?.[c])) throw new Error('只能合并完整的矩形区域。');
  const target = grid[top][left];
  const ordered = [...cells].sort((a,b)=>positions.get(a).r-positions.get(b).r || positions.get(a).c-positions.get(b).c);
  target.innerHTML = ordered.filter(c => c.textContent.trim() || c.querySelector('img,table')).map(c=>'<div>'+c.innerHTML+'</div>').join('') || '<br>';
  target.rowSpan = bottom-top; target.colSpan = right-left;
  cells.filter(c=>c!==target).forEach(c=>c.remove()); return target;
}
// 拆分跨度单元格，原内容保留在左上角，其余位置补空白单元格。
function splitCell(tableNode, cell) {
  const {rows, positions} = tableGrid(tableNode), position = positions.get(cell); if (!position) return cell;
  cell.rowSpan = 1; cell.colSpan = 1;
  for (let r = position.r; r < position.r+position.rs; r++) for (let c = position.c; c < position.c+position.cs; c++) {
    if (r === position.r && c === position.c) continue;
    const created = document.createElement(cell.tagName.toLowerCase()); created.innerHTML = '<br>';
    const before = [...rows[r].cells].find(item => positions.has(item) && positions.get(item).c > c);
    if (before) before.before(created); else rows[r].append(created);
  }
  return cell;
}
// 在指定逻辑位置插入行，跨越插入位置的合并单元格同步延长。
function insertRow(tableNode, index) {
  const {positions, width} = tableGrid(tableNode); if (tableNode.rows.length >= 100) throw new Error('表格最多编辑 100 行。');
  const covered = new Set();
  for (const [cell,p] of positions) if (p.r < index && p.r+p.rs > index) { cell.rowSpan = p.rs+1; for (let c=p.c;c<p.c+p.cs;c++) covered.add(c); }
  const row = tableNode.insertRow(index); for (let c=0;c<width;c++) if (!covered.has(c)) row.insertCell().innerHTML = '<br>';
  return row.cells[0];
}
// 插入列时保留其他单元格的跨度和内容。
function insertColumn(tableNode, index) {
  const {rows, grid, positions, width} = tableGrid(tableNode); if (width >= 30) throw new Error('表格最多编辑 30 列。');
  const crossing = new Set();
  for (const [cell,p] of positions) if (p.c < index && p.c+p.cs > index) { cell.colSpan = p.cs+1; crossing.add(cell); }
  for (let r=0;r<rows.length;r++) {
    if (crossing.has(grid[r]?.[index])) continue;
    const cell = document.createElement('td'); cell.innerHTML = '<br>';
    const before = [...rows[r].cells].find(n => positions.get(n)?.c >= index);
    if (before) before.before(cell); else rows[r].append(cell);
  }
}
// 删除行时将跨行单元格的剩余内容移入下一行。
function deleteRow(tableNode, index) {
  const {rows, positions} = tableGrid(tableNode);
  for (const [cell,p] of positions) {
    if (p.r < index && p.r+p.rs > index) cell.rowSpan = p.rs-1;
    else if (p.r === index && p.rs > 1 && rows[index+1]) {
      cell.rowSpan = p.rs-1; const before = [...rows[index+1].cells].find(n=>positions.get(n)?.c > p.c);
      if (before) before.before(cell); else rows[index+1].append(cell);
    }
  }
  tableNode.deleteRow(index);
}
// 删除列时收缩合并单元格，而不是误删相邻单元格。
function deleteColumn(tableNode, index) {
  for (const [cell,p] of tableGrid(tableNode).positions) if (p.c <= index && p.c+p.cs > index) { if (p.cs > 1) cell.colSpan = p.cs-1; else cell.remove(); }
}
// 统一表格命令，旧版行列接口继续可用。
function table(action, value) {
  restore(); const cell = currentCell(), tableNode = cell?.closest('table'); if (!cell || !tableNode) { toast('请先将光标放入表格。'); return false; }
  const cells = cellsForAction(cell);
  return transaction(() => {
    const matrix = tableGrid(tableNode), p = matrix.positions.get(cell); let focus = cell;
    if (action === 'row' || action === 'rowBefore') focus = insertRow(tableNode, action === 'row' ? p.r+p.rs : p.r) || cell;
    else if (action === 'column' || action === 'columnBefore') insertColumn(tableNode, action === 'column' ? p.c+p.cs : p.c);
    else if (action === 'deleteRow') deleteRow(tableNode,p.r);
    else if (action === 'deleteColumn') deleteColumn(tableNode,p.c);
    else if (action === 'merge') focus = mergeCells(tableNode,cells);
    else if (action === 'split') focus = splitCell(tableNode,cell);
    else if (action === 'background') { if (value && !/^#[a-f0-9]{6}$/i.test(value)) throw new Error('无效颜色。'); cells.forEach(c=>c.style.backgroundColor=value || ''); }
    else if (action === 'header') {
      const tag = [...tableNode.rows[0].cells].every(c=>c.tagName==='TH') ? 'td' : 'th';
      for (const old of [...tableNode.rows[0].cells]) { const node=document.createElement(tag); for (const a of old.attributes) node.setAttribute(a.name,a.value); node.innerHTML=old.innerHTML; old.replaceWith(node); if (old===cell) focus=node; }
    }
    if (action === 'deleteTable' || !tableNode.rows.length || !tableNode.querySelector('td,th')) {
      const paragraph=document.createElement('p'); paragraph.innerHTML='<br>'; tableNode.replaceWith(paragraph); focus=paragraph;
    }
    else if (!body.contains(focus)) focus=tableNode.querySelector('td,th');
    clearCells(); cellAnchor=focus?.matches('td,th') ? focus : null; if (focus) caretEnd(focus);
  });
}

// 插入菜单的内容类型、中文名称与可搜索的拼音和英文别名。
const insertTypes = [
  ['p','正文','zw text'],['h1','一级标题','h1 yjbt'],['h2','二级标题','h2 ejbt'],['h3','三级标题','h3 sjbt'],
  ['task','待办清单','todo rw task'],['table','表格','bg table'],['image','图片','tp image'],
  ['bullet','无序列表','wxlb bullet'],['ordered','有序列表','yxlb numbered'],['quote','引用','yy quote'],
  ['callout','高亮块','glk callout'],['code','代码块','dmk code'],['divider','分割线','fgx divider'],
  ['columns2','两栏布局','fl columns'],['columns3','三栏布局','fl3 columns3'],['link','链接','lj url link'],
  ['h4','四级标题','h4'],['h5','五级标题','h5'],['h6','六级标题','h6'],['h7','七级标题','h7'],['h8','八级标题','h8'],['h9','九级标题','h9']
];
// 将浮动面板限制在正文视口中，避免窄窗口下菜单越界。
function place(panel,x,y) { panel.hidden=false; const width=panel.offsetWidth,height=panel.offsetHeight; panel.style.left=Math.max(6,Math.min(x,innerWidth-width-6))+'px'; panel.style.top=Math.max(6,Math.min(y,innerHeight-height-6))+'px'; }
// 关闭临时菜单，不改变正文选区。
function hideMenus() { quickMenu.hidden=true; blockMenu.hidden=true; colorMenu.hidden=true; selectionTools.hidden=true; tableTools.hidden=true; blockTools.hidden=true; quickRange=null; }
// 展示可搜索的快捷插入列表。
function showQuick(query='', rect=null, mode='insert') {
  quickMode=mode; quickIndex=0;
  const converting = mode === 'convert', filter = query.toLowerCase();
  if (converting) quickRange = null;
  quickItems = insertTypes.filter(([kind, title, keywords]) =>
    (!converting || canConvertTo(kind)) && (title + ' ' + keywords).toLowerCase().includes(filter));
  quickMenu.innerHTML='<div class="menu-hint">'+(converting ? '转换段落样式' : '插入内容')+' · ↑↓ 选择 · Enter 确认</div>';
  quickItems.forEach((item,index)=>{
    const button=document.createElement('button'); button.type='button'; button.innerHTML='<span>'+escapeText(item[1])+'</span><small>'+escapeText(item[2].split(' ')[0])+'</small>';
    button.dataset.index=String(index); button.addEventListener('mousedown',e=>e.preventDefault()); button.addEventListener('click',()=>chooseQuick(index)); quickMenu.append(button);
  });
  if (!quickItems.length) { const hint=document.createElement('div'); hint.className='menu-hint'; hint.textContent='没有匹配的内容类型'; quickMenu.append(hint); }
  const at=rect || range?.getBoundingClientRect() || body.getBoundingClientRect(); place(quickMenu,at.left,at.bottom+6); paintQuick();
}
// 更新键盘选择样式，并保持选中命令可见。
function paintQuick() { quickMenu.querySelectorAll('button').forEach((button,i)=>{button.classList.toggle('chosen',i===quickIndex);if(i===quickIndex)button.scrollIntoView({block:'nearest'});}); }
// 应用快捷插入，并且只删除触发的斜杠文字。
function chooseQuick(index) {
  const item=quickItems[index]; if (!item) return;
  const trigger=quickRange, anchor=quickAnchor, mode=quickMode;
  quickMenu.hidden=true; quickRange=null;
  if (trigger && body.contains(trigger.startContainer)) { applying=true; const s=getSelection();s.removeAllRanges();s.addRange(trigger);trigger.deleteContents();range=trigger.cloneRange();applying=false; }
  else if (anchor && body.contains(anchor)) caretEnd(anchor);
  if (item[0]==='image'||item[0]==='link') changed();
  block(item[0],mode==='convert');
}
// 识别行首或空格后的斜杠命令，输入法候选期间不抢占 Enter。
function detectSlash() {
  if (composing) return;
  const s=getSelection(); if (!s.isCollapsed || !s.rangeCount || s.anchorNode?.nodeType!==3 || !body.contains(s.anchorNode)) { quickMenu.hidden=true; return; }
  if (element(s.anchorNode)?.closest('pre,code')) return;
  const text=s.anchorNode.data.slice(0,s.anchorOffset), match=text.match(/(?:^|\s)\/([^\s/]*)$/u);
  if (!match) { quickMenu.hidden=true; quickRange=null; return; }
  const start=s.anchorOffset-match[1].length-1; quickRange=s.getRangeAt(0).cloneRange(); quickRange.setStart(s.anchorNode,start); quickRange.setEnd(s.anchorNode,s.anchorOffset);
  quickAnchor=blockOf(s.anchorNode); showQuick(match[1],s.getRangeAt(0).getBoundingClientRect());
}
// 内容块菜单仅显示能在当前块上执行的操作。
function showBlockMenu() {
  if (!hoveredBlock || !body.contains(hoveredBlock)) return;
  const id=hoveredBlock.dataset.blockId; blockMenu.innerHTML='';
  const actions=[['转换段落样式','convert'],['上移','up'],['下移','down'],['复制内容块','duplicate'],['删除内容块','delete']];
  if (headingLevel(hoveredBlock)) actions.push([hoveredBlock.hasAttribute('data-doc-collapsed')?'展开章节':'折叠章节','fold']);
  if (hoveredBlock.tagName==='PRE') actions.push(['代码语言：纯文本','lang:text'],['代码语言：C#','lang:csharp'],['代码语言：C++','lang:cpp'],['代码语言：JavaScript','lang:javascript'],['代码语言：JSON','lang:json']);
  for (const [title,action] of actions) {
    const button=document.createElement('button'); button.textContent=title; button.addEventListener('mousedown',e=>e.preventDefault());
    button.addEventListener('click',()=>{
      blockMenu.hidden=true; const node=byBlock(id); if(!node)return;
      if(action==='convert'){quickAnchor=node;caretEnd(node);showQuick('',node.getBoundingClientRect(),'convert');}
      else if(action.startsWith('lang:'))transaction(()=>node.dataset.language=action.slice(5));
      else blockAction(action,id);
    }); blockMenu.append(button);
  }
  const rect=blockTools.getBoundingClientRect();place(blockMenu,rect.left,rect.bottom+4);
}
// 显示文字和表格共用的常用颜色面板。
function showColors(kind, anchor) {
  colorMenu.innerHTML='';
  for (const color of ['', '#263238','#3370ff','#e34d59','#f59e0b','#16835d','#7c4dff','#7b8490','#fff2cc','#e8f0ff','#e5f5ed','#fde8e8']) {
    const button=document.createElement('button');button.title=color||'恢复默认';button.style.background=color||'transparent';if(!color)button.textContent='×';
    button.addEventListener('mousedown',e=>e.preventDefault());button.addEventListener('click',()=>{colorMenu.hidden=true;if(kind==='cell')table('background',color);else command(kind==='text'?'foreColor':'hiliteColor',color||(kind==='text'?getComputedStyle(body).color:'transparent'));});colorMenu.append(button);
  }
  const rect=anchor.getBoundingClientRect(); place(colorMenu,rect.left,rect.bottom+4);
}
// 选中文字后显示浮动排版栏，同时同步外层原生按钮状态。
function updateSelectionTools() {
  const s=getSelection(); const inside=s.rangeCount&&body.contains(s.anchorNode)&&body.contains(s.focusNode);
  if (inside) {
    window.chrome.webview.postMessage({kind:'selection',version,bold:document.queryCommandState('bold'),italic:document.queryCommandState('italic'),underline:document.queryCommandState('underline'),strikeThrough:document.queryCommandState('strikeThrough')});
    if (!s.isCollapsed && s.toString().trim() && quickMenu.hidden) {const rect=s.getRangeAt(0).getBoundingClientRect();selectionTools.hidden=false;place(selectionTools,rect.left+rect.width/2-selectionTools.offsetWidth/2,rect.top-42);}
    else selectionTools.hidden=true;
  } else selectionTools.hidden=true;
  updateTableTools();
}
// 表格结构工具在视口底部显示，避免挡住正在编辑的单元格。
function updateTableTools() {
  const cell=currentCell(); if(!cell || !body.contains(cell) || !findBar.hidden){tableTools.hidden=true;return;}
  const rect=cell.closest('table').getBoundingClientRect(); if(rect.bottom<0||rect.top>innerHeight){tableTools.hidden=true;return;}
  place(tableTools,Math.max(6,rect.left),Math.min(rect.bottom+6,innerHeight-42));
}

// 构造文本位置映射，支持跨粗体、链接等行内样式查找同一句文字。
function searchText() {
  const walker=document.createTreeWalker(body,NodeFilter.SHOW_TEXT), segments=[];let text='',previous=null,node;
  while((node=walker.nextNode())) {
    const unit=element(node).closest('p,li,h1,h2,h3,h4,h5,h6,[data-heading-level],pre,td,th,blockquote,aside') || blockOf(node);
    if(previous && unit!==previous) text+='\n'; previous=unit;
    segments.push({node,start:text.length,end:text.length+node.data.length}); text+=node.data;
  }
  return {text,segments};
}
// 更新查找结果，不把搜索标记写入正文。
function refreshFind() {
  const query=document.getElementById('find-query').value, data=searchText();findMatches=[];
  if(query) {
    const pattern=new RegExp(query.replace(/[.*+?^${}()|[\]\\]/g,'\\$&'),'giu'); let match;
    while((match=pattern.exec(data.text)) && findMatches.length<1000) {
      const index=match.index, length=match[0].length;
      const start=data.segments.find(s=>s.start<=index&&s.end>index), end=data.segments.find(s=>s.start<index+length&&s.end>=index+length);
      if(start&&end){const r=document.createRange();r.setStart(start.node,index-start.start);r.setEnd(end.node,index+length-end.start);findMatches.push(r);}
    }
  }
  findIndex=findMatches.length?Math.min(Math.max(findIndex,0),findMatches.length-1):-1;
  document.getElementById('find-count').textContent=(findIndex+1)+' / '+findMatches.length;
  return findMatches.length;
}
// 显示查找替换栏，保留正文选区用于后续返回。
function showFind() { rememberRange(); hideMenus(); findBar.hidden=false; document.getElementById('find-query').focus(); document.getElementById('find-query').select(); refreshFind(); }
// 定位前一个或后一个匹配，自动展开隐藏的章节。
function findNext(direction=1) {
  if(!findMatches.length){refreshFind();if(!findMatches.length)return;}
  findIndex=(findIndex+direction+findMatches.length)%findMatches.length;
  for(const heading of body.querySelectorAll('[data-doc-collapsed]'))heading.removeAttribute('data-doc-collapsed');applyFolding();
  const r=findMatches[findIndex],s=getSelection();s.removeAllRanges();s.addRange(r);range=r.cloneRange();element(r.startContainer).scrollIntoView({block:'center'});
  document.getElementById('find-count').textContent=(findIndex+1)+' / '+findMatches.length;
}
// 替换文字使用一次事务，不破坏匹配范围以外的格式和表格结构。
function replaceFound(all=false) {
  refreshFind(); if(!findMatches.length)return;
  const text=document.getElementById('replace-value').value, matches=all?[...findMatches].reverse():[findMatches[Math.max(0,findIndex)]];
  transaction(()=>{for(const r of matches){const node=document.createTextNode(text);r.deleteContents();r.insertNode(node);} });
  refreshFind();
}
// 粘贴富文本只保留正文标签和静态样式，外部图片不会自动联网加载。
function pasteHtml(source) {
  const parsed=new DOMParser().parseFromString(source,'text/html');
  const allowed=new Set('p div span br b strong i em u s strike del a h1 h2 h3 h4 h5 h6 blockquote ul ol li pre code table tbody thead tfoot tr td th hr img section aside figure figcaption details summary'.split(' '));
  const styles=new Set(['color','background-color','font-family','font-size','font-weight','font-style','text-decoration','text-align','vertical-align']);
  for(const node of [...parsed.body.querySelectorAll('*')]) {
    if(['script','style','iframe','object','embed','form','link','meta','svg','math','video','audio'].includes(node.localName)){node.remove();continue;}
    if(!allowed.has(node.localName)){node.replaceWith(...node.childNodes);continue;}
    for(const attribute of [...node.attributes]) {
      const name=attribute.name.toLowerCase(),value=attribute.value;
      if(name==='style') {
        for(const property of [...node.style]) if(!styles.has(property)||/url\s*\(|expression|@import/i.test(node.style.getPropertyValue(property))) node.style.removeProperty(property);
      } else if(name==='href'){if(!/^(https?:\/\/|#)/i.test(value))node.removeAttribute(name);}
      else if(name==='src'){if(node.localName!=='img'||!/^data:image\/(png|jpeg|gif|webp|bmp);base64,[a-z0-9+/=]+$/i.test(value))node.removeAttribute(name);}
      else if(!['colspan','rowspan','title','alt','start','data-kind','data-checked','data-heading-level','data-language','role','aria-level'].includes(name))node.removeAttribute(name);
    }
    if(node.localName==='img'&&!node.getAttribute('src'))node.replaceWith(document.createTextNode(node.getAttribute('alt')||'[外部图片未载入]'));
  }
  return parsed.body.innerHTML;
}
// 图片读取只接受受支持的本地剪贴板内容，不进行网络访问。
function pasteImage(file) {
  if(!/^image\/(png|jpeg|gif|webp|bmp)$/.test(file.type)||file.size>12*1024*1024){toast('图片格式不受支持，或超过 12 MB。');return;}
  const reader=new FileReader(), readingVersion=version, insertion=range?.cloneRange(); pendingImages++;
  reader.onload=()=>{try{if(version===readingVersion){if(insertion&&body.contains(insertion.startContainer))range=insertion;command('insertImage',reader.result);}}finally{pendingImages--;}};
  reader.onerror=reader.onabort=()=>{pendingImages--;toast('图片读取失败，请重新粘贴。');};reader.readAsDataURL(file);
}
// Markdown 行首快捷输入使用内容块事务，可一步撤销回原始文本。
function markdownShortcut(event) {
  const node=blockOf(getSelection().anchorNode);
  if (!node || node.closest('pre') || hasBlockStructure(node) || node.querySelector('img')) return false;
  const text=node.textContent.trim();let kind=null,checked=false;
  if(event.key===' '){if(/^#{1,9}$/.test(text))kind='h'+text.length;else if(/^[-*]$/.test(text))kind='bullet';else if(/^1[.)]$/.test(text))kind='ordered';else if(text==='>')kind='quote';else if(/^\[[ xX]\]$/.test(text)){kind='task';checked=/x/i.test(text);}}
  if(event.key==='Enter'&&text==='```')kind='code';if(event.key==='Enter'&&text==='---')kind='divider';
  if(!kind)return false;
  event.preventDefault(); transaction(()=>{
    const holder=document.createElement('div');holder.innerHTML=blockHtml(kind);const created=holder.firstElementChild;node.replaceWith(created);
    if(checked)created.querySelector('li').dataset.checked='true';
    if(kind==='divider'){const next=document.createElement('p');next.innerHTML='<br>';created.after(next);caretEnd(next);}else caretEnd(created.querySelector('li,p,code')||created);
  }); return true;
}

// 保存输入开始前的选区；输入法组合过程中不重排 DOM。
body.addEventListener('beforeinput',()=>{if(!applying&&states[stateIndex])states[stateIndex].selection=bookmark();});
body.addEventListener('compositionstart',()=>composing=true);
body.addEventListener('compositionend',()=>{composing=false;changed('typing');detectSlash();});
body.addEventListener('input',event=>{if(!composing){if(event.inputType==='insertParagraph'){const task=element(getSelection().anchorNode)?.closest('ul[data-kind="task"] > li');if(task)task.dataset.checked='false';}changed('typing');detectSlash();}});
// 文字选择栏不改变原选区，键盘和鼠标均可继续使用正文。
document.addEventListener('selectionchange',()=>{
  if(applying||composing)return;rememberRange();
  if(states[stateIndex]&&getSelection().rangeCount&&body.contains(getSelection().anchorNode))states[stateIndex].selection=bookmark();
  updateSelectionTools();
});
// 鼠标悬停只更新块工具位置，不提交文档历史。
body.addEventListener('mousemove',event=>{
  if(!quickMenu.hidden||!blockMenu.hidden||draggedBlock)return;
  const node=blockOf(event.target);if(!node)return;hoveredBlock=node;const rect=node.getBoundingClientRect();
  place(blockTools,rect.left-48,Math.max(rect.top,2));
});
document.getElementById('add-block').addEventListener('mousedown',event=>event.preventDefault());
document.getElementById('add-block').addEventListener('click',()=>{if(hoveredBlock){quickAnchor=hoveredBlock;quickRange=null;caretEnd(hoveredBlock);showQuick('',hoveredBlock.getBoundingClientRect());}});
// 拖动手柄保留鼠标默认行为，阻止 mousedown 会导致原生拖放无法启动。
document.getElementById('block-handle').addEventListener('mousedown',rememberRange);
document.getElementById('block-handle').addEventListener('click',showBlockMenu);
// 内容块拖放使用明确的源和目标，不接受外部 HTML 拖入。
document.getElementById('block-handle').addEventListener('dragstart',event=>{if(!hoveredBlock)return;draggedBlock=hoveredBlock.dataset.blockId;event.dataTransfer.setData('text/plain',draggedBlock);event.dataTransfer.effectAllowed='move';});
body.addEventListener('dragover',event=>{
  if(!draggedBlock)return;event.preventDefault();body.querySelectorAll('[data-doc-drop]').forEach(n=>n.removeAttribute('data-doc-drop'));
  const target=blockOf(event.target);if(!target||target.dataset.blockId===draggedBlock)return;const rect=target.getBoundingClientRect();target.dataset.docDrop=event.clientY>rect.top+rect.height/2?'after':'before';
});
body.addEventListener('drop',event=>{event.preventDefault();const target=blockOf(event.target);if(draggedBlock&&target)moveBlock(draggedBlock,target.dataset.blockId,target.dataset.docDrop==='after');draggedBlock=null;body.querySelectorAll('[data-doc-drop]').forEach(n=>n.removeAttribute('data-doc-drop'));});
document.addEventListener('dragend',()=>{draggedBlock=null;body.querySelectorAll('[data-doc-drop]').forEach(n=>n.removeAttribute('data-doc-drop'));});
// 待办勾选和单元格多选都保留原文字，只有明确勾选才修改正文。
body.addEventListener('mousedown',event=>{
  const cell=element(event.target)?.closest('td,th');
  if(cell){if(event.shiftKey&&cellAnchor&&cellAnchor.closest('table')===cell.closest('table')){event.preventDefault();selectCells(cellAnchor,cell);return;}clearCells();cellAnchor=cell;}
  else {clearCells();cellAnchor=null;}
  const task=element(event.target)?.closest('ul[data-kind="task"] > li');
  if(task&&event.clientX<task.getBoundingClientRect().left+28){event.preventDefault();transaction(()=>task.dataset.checked=task.dataset.checked==='true'?'false':'true');}
});
// 链接默认可编辑，按 Ctrl 单击才交给系统打开。
body.addEventListener('click',event=>{
  const anchor=element(event.target)?.closest('a');if(!anchor)return;event.preventDefault();
  const href=anchor.getAttribute('href')||'';
  if(href.startsWith('#')){const target=body.querySelector('[data-block-id="'+CSS.escape(href.slice(1))+'"]')||document.getElementById(href.slice(1));target?.scrollIntoView({block:'center'});}
  else if((event.ctrlKey||event.metaKey)&&/^https?:\/\//i.test(href))window.chrome.webview.postMessage({kind:'openLink',version,url:href});
});
body.addEventListener('paste',event=>{
  event.preventDefault();rememberRange();const clipboard=event.clipboardData;
  const image=[...clipboard.items].find(i=>/^image\/(png|jpeg|gif|webp|bmp)$/.test(i.type));
  if(image){pasteImage(image.getAsFile());return;}
  const html=clipboard.getData('text/html');command(html?'insertHTML':'insertText',html?pasteHtml(html):clipboard.getData('text/plain'));
});
// 普通输入、快捷插入和格式快捷键共享同一套撤销机制。
body.addEventListener('keydown',event=>{
  if(event.isComposing||composing)return;
  const modifier=event.ctrlKey||event.metaKey,key=event.key.toLowerCase();
  if(modifier&&key==='s'){event.preventDefault();request('save');return;}
  if(modifier&&(key==='z'||key==='y')){event.preventDefault();editorHistory(key==='y'||event.shiftKey);return;}
  if(modifier&&key==='f'){event.preventDefault();showFind();return;}
  if(modifier&&key==='k'){event.preventDefault();request('link');return;}
  if(modifier&&['b','i','u'].includes(key)){event.preventDefault();command({b:'bold',i:'italic',u:'underline'}[key]);return;}
  if(!quickMenu.hidden){
    if(event.key==='ArrowDown'||event.key==='ArrowUp'){event.preventDefault();if(quickItems.length)quickIndex=(quickIndex+(event.key==='ArrowDown'?1:-1)+quickItems.length)%quickItems.length;paintQuick();return;}
    if(event.key==='Enter'){event.preventDefault();chooseQuick(quickIndex);return;}
    if(event.key==='Escape'){event.preventDefault();quickMenu.hidden=true;quickRange=null;return;}
  }
  if(event.key==='Escape'){hideMenus();findBar.hidden=true;return;}
  if(markdownShortcut(event))return;
  const code=element(getSelection().anchorNode)?.closest('pre');
  if(code&&event.key==='Tab'){event.preventDefault();command('insertText','  ');}
  if(code&&event.key==='Enter'&&(modifier||event.shiftKey&&event.ctrlKey)){event.preventDefault();caretEnd(code);block('p');}
  const cell=currentCell();
  if(cell&&event.key==='Tab'&&!modifier){
    event.preventDefault();const tableNode=cell.closest('table'),cells=[...tableNode.querySelectorAll('td,th')].filter(c=>c.closest('table')===tableNode);let index=cells.indexOf(cell)+(event.shiftKey?-1:1);
    if(index>=cells.length){table('row');return;}if(index>=0)caretEnd(cells[index]);
  }
});
// 浮动工具按钮不抢走正文选择。
for(const panel of [selectionTools,tableTools]) {
  panel.addEventListener('mousedown',event=>event.preventDefault());
  panel.addEventListener('click',event=>{
    const button=event.target.closest('button');if(!button)return;
    if(button.dataset.command)command(button.dataset.command);
    if(button.dataset.editorAction==='inlineCode')inlineCode();
    if(button.dataset.hostAction)request(button.dataset.hostAction);
    if(button.dataset.table)table(button.dataset.table);
    if(button.dataset.palette)showColors(button.dataset.palette,button);
  });
}
titleView.addEventListener('dblclick',()=>request('rename'));
document.getElementById('find-query').addEventListener('input',()=>{findIndex=-1;refreshFind();if(findMatches.length)findNext(0);});
document.getElementById('find-query').addEventListener('keydown',event=>{if(event.key==='Enter'){event.preventDefault();refreshFind();findNext(event.shiftKey?-1:1);}if(event.key==='Escape'){findBar.hidden=true;restore();}});
document.getElementById('find-prev').addEventListener('click',()=>{refreshFind();findNext(-1);});
document.getElementById('find-next').addEventListener('click',()=>{refreshFind();findNext(1);});
document.getElementById('replace-one').addEventListener('click',()=>replaceFound(false));
document.getElementById('replace-all').addEventListener('click',()=>replaceFound(true));
document.getElementById('close-find').addEventListener('click',()=>{findBar.hidden=true;restore();});
document.addEventListener('mousedown',event=>{if(!event.target.closest('.panel,#block-tools')){quickMenu.hidden=true;blockMenu.hidden=true;colorMenu.hidden=true;}});
window.addEventListener('blur',hideMenus);
window.addEventListener('resize',hideMenus);
window.addEventListener('scroll',()=>{blockTools.hidden=true;selectionTools.hidden=true;blockMenu.hidden=true;quickMenu.hidden=true;colorMenu.hidden=true;updateTableTools();},{passive:true});
document.execCommand('defaultParagraphSeparator',false,'p');
