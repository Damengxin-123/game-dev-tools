# MCP 服务与全部功能接口

软件提供本机 Streamable HTTP MCP 服务。在顶部打开 **工具(Tools) → MCP 服务**，服务随软件默认自动开启，再点击 **复制连接配置**，将配置加入支持该传输方式的 AI 客户端。连接地址默认为 `http://127.0.0.1:38471/mcp`，客户端使用该地址即可连接。

服务需要软件保持运行。默认勾选“启动软件时自动开启”，也可取消并手动控制。确认退出软件时自动关闭 MCP 并释放端口；取消退出时服务继续运行。 若异常退出留下项目或资料锁，重新打开时只自动回收能确认属于本机已退出进程、且没有活动文件句柄的遗留锁；活动进程、其他电脑或信息不明的锁保留并提示，不需要手动删除已确认失效的锁。旧默认端口 `24680` 自动迁移为 `38471`，其他自定义端口保留。端口可以修改；修改前先停止服务。仅监听本机回环地址，不需要管理员权限，不对局域网开放。

## 添加到 Codex

Codex 使用用户目录下的 `~/.codex/config.toml`。Windows 通常为 `C:\Users\用户名\.codex\config.toml`。在软件 MCP 页面点击 **复制 Codex 配置**，追加到该文件；已有同名条目时更新原条目，避免重复定义。

```toml
[mcp_servers.game_dev_tools]
url = "http://127.0.0.1:38471/mcp"
enabled = true
required = false
startup_timeout_sec = 10.00
tool_timeout_sec = 65.00
```

按钮会带上当前真实端口，无需手工填写。先启动工具软件，再让 Codex 重新加载 MCP 配置；若当前聊天未出现工具，可重启 Codex 并新建聊天。可运行 `codex mcp get game_dev_tools` 检查条目。配置后直接要求 AI 先用 `help.query` 查询关卡设计，再新建关卡把想法画出来。

`required=false` 允许在工具软件未运行时继续使用 Codex；软件关闭后该 MCP 暂时不可用，重新打开软件后再重新连接。端口改变后，重新复制 Codex 配置并更新条目。

配置依据：[官方 MCP 文档](https://developers.openai.com/codex/mcp)、[官方配置参考](https://learn.chatgpt.com/docs/config-file/config-reference)。

## 让 AI 自行查询说明并使用功能

在 **MCP 服务** 页面点击 **复制 AI 功能使用提示词**，软件会自动启动服务并复制包含连接地址、握手步骤和功能查询入口的中文提示词。将这一段提示词交给能够访问本机的 AI 客户端，再提出具体任务即可，无需逐项提供功能说明。没有具体任务时，AI 先查询索引并等待任务。

始终公开的只读接口 `help.query` 不依赖打开项目。空参数返回功能索引；传入 `query` 可按中文分类、关键词或完整工具名查询：

```json
{"name":"help.query","arguments":{}}
{"name":"help.query","arguments":{"query":"关卡设计"}}
{"name":"help.query","arguments":{"query":"词条"}}
{"name":"help.query","arguments":{"query":"level.apply"}}
```

以上均为 `tools/call` 的参数。结果中的 `categories` 为功能索引；`matches` 包含分类状态 `enabled`、前提条件 `prerequisites`、操作步骤 `workflow`、真实工具声明 `tool`（含 `inputSchema`）、约束 `usage` 和调用示例 `example`。完整工具名仅返回该接口，未匹配时返回 `found=false` 和索引，方便 AI 重查。示例中的版本号、ID、分类和路径须替换为实际读取值。

功能说明覆盖当前 MCP 注册的全部接口。查询“节点图”可查看 `graph.*` 的参数和流程。关闭分类后仍可查阅对应说明，结果标记 `enabled=false`，实际业务调用仍被拒绝；AI 应提示在软件中启用分类或打开对应数据。其他尚未提供 MCP 接口的页面不能直接调用。说明查询不会修改文档，也不会授予额外的修改权限；AI 仅按用户提出的任务执行。关卡绘图先更新内存，AI 可通过 `level.save` 显式保存，用户也可使用原有保存按钮；物品写入成功立即保存。

请保持软件和服务运行；AI 客户端需要能够访问运行软件的同一台电脑，远程云端仅收到提示词时无法直接访问本机回环地址。更换端口后，应重新复制提示词。

## 从关卡列表让 AI 读取

在当前游戏项目的关卡列表中右键目标关卡，选择 **让 AI 读取**。软件会按正常流程切换到该关卡（切换前保护未保存内容），开启“关卡设计”分类并在需要时启动 MCP，然后自动复制中文提示词。已有服务继续使用原连接。

提示词包含 Streamable HTTP 地址、客户端连接配置、目标游戏项目和关卡路径，以及 `level.get_document` 的 `{"includeObjects":true}` 调用方式。此工具返回 `path`、`title`、`format`、`version`、`revision`、设置和完整对象数据，AI 应先核对关卡路径与名称。提示词也说明分页读取、按 ID 查询和获取 PNG 预览的方法。

粘贴给 AI 后保持软件运行，并保持目标关卡打开。提示词默认要求 AI 只读取和分析；未完成的绘图草稿通过 `hasDraft` 提示，正式对象的未保存修改可读取。

## 功能分类

服务页可按分类启用项目与关卡、物品、可交互单位、人物、背景、文档，以及节点图等编辑器。`help.query` 始终开放。关卡设计包括项目与关卡管理、读取、绘制编辑和预览。停用分类后不再公开这些工具，并拒绝调用。客户端可能缓存工具列表，切换分类后应重新连接。后续模块使用自己的前缀扩展工具目录。

| 工具 | 功能 |
| --- | --- |
| `project.get_workspace` | 查询当前项目、关卡、版本、未保存内容、关卡列表、最近项目和默认新建位置 |
| `project.create` | 创建并打开独立空项目，支持默认存放位置，不覆盖同名项目 |
| `project.open` | 打开已有游戏项目，复用项目独占锁 |
| `level.create` | 在当前项目新建并打开空白关卡，支持相对分类，同名自动加序号 |
| `level.open` | 打开当前项目内已有关卡，拒绝外部旧工程和链接 |
| `level.save` | 核对当前路径和版本，以原子替换保存正式图形，保留编辑锁与历史 |
| `level.get_document` | 当前标题、文档版本、对象总数、范围、单位、草稿及未保存状态；可选全部对象 |
| `level.list_objects` | 按名称、预设、类型查找，分页返回 ID、图层、节点数量和边界 |
| `level.get_objects` | 按 ID 获取完整顶点、颜色、尺寸和预设 |
| `level.get_presets` | 查询全部预设及默认样式 |
| `level.apply` | 原子批量创建、修改、删除；一次调用对应一次撤销 |
| `level.history` | 撤销或重做完整操作 |
| `level.view` | 选中对象、查看完整关卡 |
| `level.capture` | 返回完整关卡的 PNG 图像内容，AI 可以直接看图 |

## 人物设计与背景设定 MCP

在 MCP 服务页分别启用 **人物设计** 和 **背景设定**，刷新客户端工具列表。两个功能复用现有连接地址，分别使用 `characters.*` 与 `background.*` 前缀。需要先创建或打开游戏项目，无需创建或打开关卡。游戏项目的创建、打开可复用“关卡设计”分类下的 `project.*`；功能左侧“项目列表”中的多级目录通过 `edit_category` 管理，文本条目通过条目接口管理。

以下接口对两个前缀均可用：

| 接口后缀 | 功能 |
| --- | --- |
| `get_document` | 返回项目名称与路径、资料文件、格式版本、字符串 revision、dirty、多级分类及条目数量；`includeEntries=true` 附带全部条目 |
| `list_entries` | 通过 `search` 全文搜索，可按 `category` 分类及其后代筛选；`offset`、`limit` 分页，返回 total 和 nextOffset |
| `get_entry` | 按 `id` 读取完整的名称、人物类型、简介、正文和分类 |
| `save_entry` | `entry` 省略 id 新建，提供真实 id 修改；只覆盖提供字段；修改 category 可移动条目 |
| `delete_entry` | 删除指定 id 的条目 |
| `duplicate_entry` | 复制条目，自动分配新 ID；可选 name、category，保留正文 |
| `edit_category` | `action=add` 新建，`update` 重命名或移动，`delete` 删除空分类；拒绝同级重名、缺失父分类和循环嵌套 |

先查询功能说明，再读取真实目标和版本。例如以下是 `tools/call` 参数：

```json
{"name":"help.query","arguments":{"query":"人物设计"}}
{"name":"characters.get_document","arguments":{"includeEntries":true}}
{"name":"characters.edit_category","arguments":{"action":"add","name":"港口居民","parent":"","expectedRevision":"替换为当前人物资料库的revision"}}
{"name":"characters.save_entry","arguments":{"entry":{"name":"港口向导","category":"替换为新建分类返回的id","role":"NPC","summary":"为旅人介绍海滨新城","description":"性格开朗。\n与灯塔守卫共同引导旅人。"},"expectedRevision":"替换为新建分类后返回的revision"}}
{"name":"background.list_entries","arguments":{"search":"潮汐","offset":0,"limit":50}}
```

分类的 `parent`、条目的 `category` 均为稳定 ID；空字符串表示根目录。`edit_category` 的 add 必须有 name，parent 可省略；update 必须有 id，可只提供 name 或 parent；delete 只能删除空目录。条目的字段为 `id/name/category/role/summary/description`，正文保留空格和换行，更新时未提供的字段及已有扩展字段保持原样。

所有写入须传入该功能当前资料库最新的字符串 `expectedRevision`，不能跨项目或混用两个功能的版本。成功后立即原子保存、刷新页面并返回最新 revision，保留原有编辑锁及撤销历史；在界面撤销后需要再次保存。存在人工未保存修改、资料弹窗、外部文件修改、版本过期或非法参数时拒绝写入，不自动丢弃或保存人工草稿，失败不会提交部分修改。只读查询可以读取人工草稿，以 dirty 标记其未保存状态。

## 从零把 AI 的想法画出来

复制新的 **AI 功能使用提示词** 给 AI 后，可以直接说：

> 把你对海滨新城入口广场的想法画给我。新建一张关卡布局，画出主路、商铺、花园和 NPC 位置，检查布局后保存，并解释设计思路。

AI 可自行完成以下流程，无需用户先创建项目或手动选择文件：

1. 用 `help.query` 查询“关卡设计”，再调用 `project.get_workspace`。
2. 选择合适的当前项目，或调用 `project.create` 新建独立项目；只需提供 `name` 和最新 `expectedWorkspaceRevision`。省略 `parent` 时默认保存在系统文档目录下的 **游戏设计项目**（无法取得文档目录时使用软件用户数据目录）。若指定 `parent`，必须是本机已存在父目录的绝对路径。
3. 重新查询工作空间，调用 `level.create`，提供中文 `title` 和最新工作空间版本；可选 `category` 为 `主城/街区` 等相对分类。同名关卡自动添加序号。
4. 读取 `level.get_document` 和 `level.get_presets`，通过 `level.apply` 绘图，必要时分批执行。
5. 调用 `level.view` 显示全图，用 `level.capture` 获取图像检查；最后用当前关卡的绝对 `path` 和最新 `expectedRevision` 调用 `level.save`，向用户说明保存位置。

`project.open` 的 `path` 是包含 `游戏项目.game.json` 的项目目录；`level.open` 的 `path` 来自工作空间关卡列表，也支持相对关卡根目录的路径。创建或切换前必须重新获取 `workspaceRevision`，传入 `expectedWorkspaceRevision`。项目或关卡变化、任意页面有未保存内容、人工草稿、拖动或确认弹窗都会拒绝切换，不自动丢弃内容，也不让 AI 请求一直等待弹窗。关卡的正式修改可在核对目标和版本后调用 `level.save`；其他人工草稿由用户先处理。

保存只作用于当前关卡，不能指定其他文件作为保存目标，也不自动完成草稿。保存后保留绘图撤销历史与 Qt 兼容侧车锁。单个批次的修改不会自动保存，`level.save` 才会写入磁盘。

## 让 AI 绘图

可以向已连接的 AI 说：

> 读取当前关卡，找到冒险者公会，在其南侧画一个宽 12.00 米、长 18.00 米的绿化花园，并添加 NPC 接待员；完成后获取关卡图像检查布局。

AI 应先调用 `level.get_document` 获取 `revision`，需要预设时查询 `level.get_presets`，再调用 `level.apply`。绘图参数例子：

```json
{
  "expectedRevision": "从当前文档读取的 revision",
  "operations": [
    {
      "action": "create",
      "object": {
        "preset": "建筑",
        "name": "新建商铺",
        "points": [[10.00, 10.00], [22.00, 10.00], [22.00, 18.00], [10.00, 18.00]]
      }
    }
  ]
}
```

坐标是米制世界坐标，X 向右、Y 向下，界面显示两位小数、文件保留双精度。颜色可用 `#RRGGBB`，含透明度时使用旧工程的 **`#AARRGGBB`** 顺序。

`create` 从预设默认样式开始，ID 由软件分配并返回。`update` 必须指定 `id`，只覆盖提供的字段；修改 `points` 会替换该对象全部节点。`delete` 的 `object` 只包含 `id`。批量操作按顺序应用，任何一项失败，整个批次均不生效。最多128项操作，单对象最多2048个节点，整个批次最多8192个节点。

文档版本不一致、用户正在绘制草稿或拖动时，AI 修改会被拒绝，应重新读取并等待用户完成操作。AI 的修改直接反映到当前画布并进入撤销历史，**不会自动覆盖磁盘工程**；AI 可调用 `level.save` 显式保存，也可由用户使用原有保存入口。

`level.capture` 接受 `width`（256至2048，默认1280），返回标准 MCP image 内容及对应文档版本。截图包含完整正式图形，不含网格和控制点；软件必须运行在图形模式下。图像生成使用内部临时文件，请求完成后清理。

## 协议与验证

实现无状态 JSON-RPC MCP Streamable HTTP；协商支持 `2025-11-25`、`2025-06-18` 和 `2025-03-26`。POST 使用 JSON 响应，通知返回202；不提供服务器主动 SSE 消息，GET 返回405。请求带 `Accept: application/json, text/event-stream` 和 `Content-Type: application/json`。不需要会话 ID。

网络处理与 Godot 主线程分离，功能说明查询在服务端直接生成，所有业务文档操作在主线程串行执行；服务停止会取消尚未执行的请求。页面显示最近调用状态。AI 输入只按工具参数解释，不执行代码，也不开放任意路径文件操作。

```powershell
./验证.ps1 -Mcp
./验证.ps1 -Mcp -Visual
```

验证使用真实 HTTP 覆盖协议初始化、无凭证直连、带来源头请求、工具分类开关、无项目说明索引、中文与精确查询、真实参数模式、错误参数与未知功能、提示词自动启动、空工作空间创建项目与关卡、批量绘图与保存、重新打开、同名保护、项目边界、锁冲突、未保存切换保护、对象创建/读取/修改/删除、批次失败回滚、版本竞争、撤销重做和图形模式 PNG 内容。

协议依据：[官方传输规范](https://modelcontextprotocol.io/specification/2025-11-25/basic/transports)、[官方工具规范](https://modelcontextprotocol.io/specification/2025-11-25/server/tools)。

## 物品配置分类

同一 MCP 服务中增加独立“物品配置”开关，工具名称使用 `item.` 前缀。沿用套件服务的端口，不启动旧 ItemStudio 的 18765 服务。旧客户端需改用当前页面生成的连接配置和下表工具名称。

| 工具 | 用途 |
| --- | --- |
| `item.edit_collection` | 创建、配置、复制或删除集合；`kind` 为 `items`、`affixes`、`assets` 或 `interactables`，`action` 为 `add`、`rename`、`configure`、`duplicate`、`delete`，写入携带 `expectedRevision` |
| `item.get_catalog` | 读取物品集合 `collections`、分类、稀有度、角色属性、效果类型和新建示例 |
| `item.get_snapshot` | 完整业务 JSON，包括扩展字段与来源信息 |
| `item.list_records` | 按 `kind`、`collectionId`（物品、词条、图标或可交互单位集合）、`category`、`search` 搜索，支持 `offset`、`limit` 分页 |
| `item.get_record` | 按 `kind` 和 `id` 读取完整记录 |
| `item.save_record` | 新增或更新；新增物品、词条或可交互单位时自动分配标识，更新仅覆盖提供的字段 |
| `item.delete_record` | 删除未被其他记录引用的配置 |
| `item.edit_category` | `add`、`rename`、`delete` 分类操作，联动下级记录 |
| `item.import_resources` | 从本机绝对路径数组 `paths` 导入图标到 `collectionId`；未提供分类时采用集合类型 |
| `item.get_image` | 以 MCP 图像内容返回已登记资源的缩略图 |

物品与词条集合位于“物品配置”，图标集合位于“项目资源 → 图标”。每个集合包含多个成员。集合可通过 `defaultIconCollectionId` 设置默认图标集合（传空字符串清除），选择图标时优先显示该集合，仍可切换全部。物品与词条在 `record.collectionId` 中指定集合 ID；省略 `category` 时继承集合默认类型；旧接口省略集合时按物品类型兼容归组。`get_catalog` 和 `get_snapshot` 可读取集合 ID。集合删除受外部配方引用保护，复制集合会重新映射成员之间的配方引用。

`kind` 可为 `items`（物品）、`affixes`（词条）、`assets`（图标）或 `interactables`（可交互单位）。写入必须提供读取结果中的 `expectedRevision` 整数；版本过期或人工草稿尚未保存时拒绝写入。成功写入立即保存到当前物品目录并刷新界面，关卡设计继续采用内存编辑，可由 AI 显式调用 `level.save` 或由用户保存。文件锁、外部改动检测、引用检查与原子备份均复用原生界面业务层。

物品 MCP 不直接修改虚幻资产；保留 ItemStudio v1 业务字段，集合目录与归属由当前工具维护。旧服务的 `studio://` 资源地址不作为本套件协议地址，图像使用 `item.get_image` 读取。
## 文档 MCP

在“MCP 服务”中启用“文档”，刷新客户端工具列表即可使用 `documents.*`。与其他功能共用连接地址；需要先创建或打开游戏项目，操作的是当前项目“文档”目录中的专属文档库。切换项目后必须重新读取 `documents.get_library` 的路径和 revision，不得复用上一项目的版本。可调用 `help.query`，参数 `{"query":"文档"}` 获取完整参数和示例。

| 接口 | 功能 |
| --- | --- |
| `documents.get_library` | 读取文档库路径、分类、数量、revision 和编辑窗口状态 |
| `documents.list_documents` | 按标题、categoryId 搜索与分页，limit 为 1 至 200 |
| `documents.get_document` | 按 id 读取已保存的 HTML 和样式预设 |
| `documents.save_document` | document 省略 id 新建；提供 id 时仅更新指定字段 |
| `documents.move_document` | 指定 categoryId 移动，可用 beforeId 调整排序 |
| `documents.delete_document` | 按 id 删除文档记录 |
| `documents.edit_category` | action 为 add、rename、delete；只允许删除空分类 |

所有写操作需要最新字符串 `expectedRevision`，成功后返回新 revision 并立即保存、刷新页面。新建 document 必须包含 title 和 html，可选 categoryId、styles；更新时省略的字段保留。默认分类标识为 `default`。

读取仅返回已保存内容，不包含主页面中的草稿。文档在主页面处于编辑状态时，MCP 写入会拒绝；请先保存并使用“文件 → 关闭当前文档”结束编辑。切换功能页不会解除编辑保护。锁定文档读取会返回错误，MCP 不接收密码，也不提供密码锁修改及原生导入导出弹窗接口。HTML 图片只允许显式内嵌 data URL，不能借 HTML 读取本地文件。

```json
{"name":"documents.save_document","arguments":{"expectedRevision":"刚读取的revision","document":{"title":"港口设计","html":"<h1>海滨新城</h1><p>设计正文</p>","categoryId":"default"}}}
```

验证：`./验证.ps1 -Documents -Mcp`，通过真实 HTTP 与临时文档库检查分类开关、说明查询、读写、版本冲突、页面同步和页面编辑保护。

## 功能与接口

| 功能 | 接口 | 编辑能力 |
| --- | --- | --- |
| 项目与关卡 | `project.*`、`level.*` | 创建/打开、读取、批量绘图、保存、历史、定位与截图；`level.configure` 补充标题、网格/吸附/辅助显示及图层排序 |
| 物品、词条、图标、可交互单位 | `item.*` | 集合、分类、记录、图片导入；`kind=interactables` 使用现有完整业务校验，模板见 `item.get_catalog.interactableExample` |
| 可交互单位 | `interactables.*` | 独立开关，支持集合、单位和效果图，使用与物品配置相同的项目数据 |
| 人物与背景 | `characters.*`、`background.*` | 查询、分类、条目新增/修改/移动/复制/删除 |
| 项目文档 | `documents.*` | 文档库、富文本、分类、排序、移动及删除 |
| 节点图 | `graph.*` | 文件与分类管理、节点名称和颜色、引脚数量与名称、连线、画布布局、撤销重做 |
| 时间线 | `timeline.*` | 时间点、时间段、时代、纪年零点与刻度，卡片位置及说明；撤销重做 |
| UI 设计 | `ui.*` | 界面、控件、层级、组合、共享预设、图片与字体导入、正式 PNG 导出；撤销重做 |
| 通用资源管理 | `resources.*` | 完整资源目录、导入导出、元数据、分类、回收站与恢复 |
| 软件设置 | `app.get_document`、`app.configure` | 读取/切换主题、默认文字大小、空闲 CPU 降耗；无需打开项目 |
| 功能帮助 | `help.query` | 实际工具参数、前提、工作流程及示例；关闭分类后仍可查阅 |

编辑器使用服务页“节点图、时间线、UI 设计、资源管理、软件设置”开关。连接仍使用现有本机服务，不增加鉴权或密钥。

### 编辑器通用流程

1. 先 `help.query` 查询完整接口名，再调用对应 `get_document`，读取当前 `revision`、`path`、`dirty`、`document`。节点图目录在 `catalog` 中，`example` 展示两个节点及它们之间的连线。
2. 节点图尚未打开时，调用 `graph.manage`，`action=create` 或 `open`。`path`、`parent` 使用本项目目录中的真实绝对路径。新建/打开复用工作区标签，不丢弃其他标签内容。
3. 对节点图、时间线和 UI 使用 `apply`，参数为 `expectedRevision` 和 `patch`。对象递归合并，省略字段保留；数组整段替换，调用方须基于刚读取的完整数组保留未涉及成员及稳定 ID。删除数组成员即删除该对象，复制时为新成员分配独立 ID；格式、版本、类型及文档身份不可改写。
4. 成功后立即原子保存并记入一次历史，返回最新完整文档与版本。`history` 的 `action=undo/redo` 撤销或重做并保存。人工未保存内容、正在拖动、输入字段未完成、弹窗、旧版本或磁盘冲突均拒绝写入；保存失败恢复原内存及历史。
5. `graph.manage` 支持 `create/open/copy/move/delete/add_category/move_category/delete_category`。分类只能删除空目录；移动或删除仍被其他会话占用的文件会被拒绝。
6. `ui.import_asset` 接收绝对路径和可选 `font`，返回项目内相对素材路径；将该路径用于 UI 图片/字体字段。`ui.export_png` 接收最新版本、`screenId` 和尚不存在的绝对 `.png` 路径，使用正式渲染器，需要图形模式运行。
7. `resources.manage` 的动作是 `import/export/update/trash/restore/save_category/delete_category`；`update` 只改提供的资料字段，导出拒绝覆盖已有文件。回收站操作保留原始资源文件。

时间线沿用现有“故事纪年（年）”数据语义，不将纪年换算为运行时间；UI 几何以米保存、颜色为 `#RRGGBBAA`，关卡保持 Qt `#AARRGGBB`。各接口具体参数以 `help.query` 返回的实时声明为准。

文档密码锁、原生文件选择器、打开系统目录等交互不通过 MCP 模拟点击；业务内容通过对应数据接口处理。服务启停和连接参数在 MCP 服务页管理，避免调用中途断开自身连接。

### 节点图连线

`graph.get_document` 返回当前图的 `nodes`（节点）和 `edges`（连线）。节点的 `title` 为显示名称，`color` 为 `#RRGGBB`，`x` 和 `y` 是画布像素坐标。`inputs` 和 `outputs` 分别保存输入、输出引脚的名称，各可包含 0 至 64 项。

假设判断节点有两个输出 `["通过", "未通过"]`，提示节点有一个输入 `["显示"]`。下面这条连线从“未通过”连到“显示”，下标从 0 开始。

```json
{"from": "判断节点的实际ID", "output": 1, "to": "提示节点的实际ID", "input": 0}
```

把连线追加到读出的完整 `edges` 数组，再用 `graph.apply` 提交 `expectedRevision` 和 `patch.edges`。引脚改名不会改变下标。若删除节点、删减引脚或调整顺序，在同一补丁中同步更新 `nodes` 和 `edges`。无效节点 ID、越界下标或完全重复的连线会导致整个补丁被拒绝。分支、汇合和循环均可保存。

## 可交互单位 MCP

在“MCP 服务”页启用独立的“可交互单位”分类。使用 `interactables.*`，无需启用物品分类，也无需打开关卡，但必须已创建或打开游戏项目。先调用 `help.query`，`query` 为“可交互单位”或完整接口名；说明包含实际参数模式和示例。

| 接口 | 用途 |
| --- | --- |
| `interactables.get_document` | 读取保存位置、整数 revision、hasDraft、全部单位集合、单位及可选图片 |
| `interactables.list_units` | 按 collectionId 筛选，按名称、功能、设定搜索并分页 |
| `interactables.get_unit` | 按真实单位 id 读取完整属性 |
| `interactables.save_unit` | 新增或局部更新单位，collectionId 可用于移动到另一单位集合 |
| `interactables.duplicate_unit` | 复制单位，collectionId 可指定目标集合，省略为原集合 |
| `interactables.delete_unit` | 删除指定单位 |
| `interactables.edit_collection` | action 支持 add、rename、duplicate、delete；删除集合同时删除全部成员 |
| `interactables.import_image` | 从本机绝对 path 导入效果图，返回图片 id 和新 revision |
| `interactables.get_image` | 按图片 id 返回 PNG 缩略图内容 |

`save_unit` 的 `unit` 对象使用以下字段：`name`（名称）、`function`（功能文字）、`description`（设定文字）、`destructible`（是否可破坏）、`iconId`（效果图资源标识）。新增必须提供 `name` 和 `collectionId`，不提供 `id`；更新必须提供实际 `id`，仅修改传入字段。`iconId` 设为空字符串可移除图片。

所有写入传入最新整数 `expectedRevision`，成功立即保存并返回新版本。此版本与物品、词条、图标共享，因此其他配置保存后应重新读取。共享库的活动或停放标签存在人工草稿、正在处理弹窗、版本过期或磁盘文件被外部修改时拒绝写入，保留用户内容。

效果图导入与单位绑定分为两次保存：先 `import_image` 获取图片 `id` 和新 `revision`，再将该 `id` 作为 `iconId` 调用 `save_unit`。导入支持 PNG/JPG/WebP/BMP，限制为 20 MiB、3200 万像素；原图保存到项目内。取消后续绑定不会自动删除已导入图片。

验证命令：`./验证.ps1 -Interactables -Mcp`，使用临时项目与临时端口进行真实 HTTP 验证。
