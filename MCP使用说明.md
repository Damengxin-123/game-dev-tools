# MCP 服务与关卡设计

软件提供本机 Streamable HTTP MCP 服务。在左侧打开 **MCP 服务**，服务随软件默认自动开启，再点击 **复制连接配置**，将配置加入支持该传输方式的 AI 客户端。连接地址默认为 `http://127.0.0.1:38471/mcp`，需同时配置软件提供的 `Authorization: Bearer ...` 请求头。

服务需要软件保持运行。默认勾选“启动软件时自动开启”，也可取消并手动控制。确认退出软件时自动关闭 MCP 并释放端口；取消退出时服务继续运行。 若异常退出留下项目或资料锁，重新打开时只自动回收能确认属于本机已退出进程、且没有活动文件句柄的遗留锁；活动进程、其他电脑或信息不明的锁保留并提示，不需要手动删除已确认失效的锁。旧默认端口 `24680` 自动迁移为 `38471`，其他自定义端口保留。端口可以修改；修改前先停止服务。访问密钥可以重新生成，生成后需要更新客户端配置。仅监听本机回环地址，不需要管理员权限，不对局域网开放。

## 添加到 Codex

Codex 使用用户目录下的 `~/.codex/config.toml`。Windows 通常为 `C:\Users\用户名\.codex\config.toml`。在软件 MCP 页面点击 **复制 Codex 配置**，追加到该文件；已有同名条目时更新原条目，避免重复定义。

```toml
[mcp_servers.game_dev_tools]
url = "http://127.0.0.1:38471/mcp"
enabled = true
required = false
startup_timeout_sec = 10.00
tool_timeout_sec = 65.00
http_headers = { Authorization = "Bearer 替换为软件提供的实际访问密钥" }
```

按钮会带上当前真实端口及访问密钥，无需手工填写。先启动工具软件，再让 Codex 重新加载 MCP 配置；若当前聊天未出现工具，可重启 Codex 并新建聊天。可运行 `codex mcp get game_dev_tools` 检查条目；请勿公开带访问密钥的输出。配置后直接要求 AI 先用 `help.query` 查询关卡设计，再新建关卡把想法画出来。

`required=false` 允许在工具软件未运行时继续使用 Codex；软件关闭后该 MCP 暂时不可用，重新打开软件后再重新连接。端口或密钥改变后，重新复制 Codex 配置并更新条目。

配置依据：[官方 MCP 文档](https://developers.openai.com/codex/mcp)、[官方配置参考](https://learn.chatgpt.com/docs/config-file/config-reference)。

## 让 AI 自行查询说明并使用功能

在 **MCP 服务** 页面点击 **复制 AI 功能使用提示词**，软件会自动启动服务并复制包含连接地址、访问密钥、握手步骤和功能查询入口的中文提示词。将这一段提示词交给能够访问本机的 AI 客户端，再提出具体任务即可，无需逐项提供功能说明。没有具体任务时，AI 先查询索引并等待任务。

始终公开的只读接口 `help.query` 不依赖打开项目。空参数返回功能索引；传入 `query` 可按中文分类、关键词或完整工具名查询：

```json
{"name":"help.query","arguments":{}}
{"name":"help.query","arguments":{"query":"关卡设计"}}
{"name":"help.query","arguments":{"query":"词条"}}
{"name":"help.query","arguments":{"query":"level.apply"}}
```

以上均为 `tools/call` 的参数。结果中的 `categories` 为功能索引；`matches` 包含分类状态 `enabled`、前提条件 `prerequisites`、操作步骤 `workflow`、真实工具声明 `tool`（含 `inputSchema`）、约束 `usage` 和调用示例 `example`。完整工具名仅返回该接口，未匹配时返回 `found=false` 和索引，方便 AI 重查。示例中的版本号、ID、分类和路径须替换为实际读取值。

功能说明覆盖当前 MCP 的关卡设计、物品配置及说明查询本身。关闭分类后仍可查阅对应说明，结果标记 `enabled=false`，实际业务调用仍被拒绝；AI 应提示在软件中启用分类或打开对应数据。其他尚未提供 MCP 接口的页面不能直接调用。说明查询不会修改文档，也不会授予额外的修改权限；AI 仅按用户提出的任务执行。关卡绘图先更新内存，AI 可通过 `level.save` 显式保存，用户也可使用原有保存按钮；物品写入成功立即保存。

请保持软件和服务运行；AI 客户端需要能够访问运行软件的同一台电脑，远程云端仅收到提示词时无法直接访问本机回环地址。重新生成访问密钥或更换端口后，应重新复制提示词。

## 从关卡列表让 AI 读取

在当前游戏项目的关卡列表中右键目标关卡，选择 **让 AI 读取**。软件会按正常流程切换到该关卡（切换前保护未保存内容），开启“关卡设计”分类并在需要时启动 MCP，然后自动复制中文提示词。已有服务继续使用原连接。

提示词包含 Streamable HTTP 地址、带鉴权请求头的客户端连接配置、目标游戏项目和关卡路径，以及 `level.get_document` 的 `{"includeObjects":true}` 调用方式。此工具返回 `path`、`title`、`format`、`version`、`revision`、设置和完整对象数据，AI 应先核对关卡路径与名称。提示词也说明分页读取、按 ID 查询和获取 PNG 预览的方法。

粘贴给 AI 后保持软件运行，并保持目标关卡打开。提示词包含本机访问密钥，默认要求 AI 只读取和分析；未完成的绘图草稿通过 `hasDraft` 提示，正式对象的未保存修改可读取。

## 功能分类

目前提供“关卡设计”和“物品配置”分类，另有始终公开的 `help.query` 说明入口。关卡设计包括项目与关卡管理、读取、绘制编辑和预览。停用分类后不再公开这些工具，并拒绝调用。客户端可能缓存工具列表，切换分类后应重新连接。后续模块使用自己的前缀扩展工具目录。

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

验证使用真实 HTTP 覆盖协议初始化、认证、Origin、工具分类开关、无项目说明索引、中文与精确查询、真实参数模式、错误参数与未知功能、提示词自动启动、空工作空间创建项目与关卡、批量绘图与保存、重新打开、同名保护、项目边界、锁冲突、未保存切换保护、对象创建/读取/修改/删除、批次失败回滚、版本竞争、撤销重做和图形模式 PNG 内容。

协议依据：[官方传输规范](https://modelcontextprotocol.io/specification/2025-11-25/basic/transports)、[官方工具规范](https://modelcontextprotocol.io/specification/2025-11-25/server/tools)。

## 物品配置分类

同一 MCP 服务中增加独立“物品配置”开关，工具名称使用 `item.` 前缀。沿用套件服务的端口和访问令牌，不启动旧 ItemStudio 的 18765 服务。旧客户端需改用当前页面生成的连接配置和下表工具名称。

| 工具 | 用途 |
| --- | --- |
| `item.get_catalog` | 读取分类、稀有度、角色属性、效果类型和新建示例 |
| `item.get_snapshot` | 完整业务 JSON，包括扩展字段与来源信息 |
| `item.list_records` | 按 `kind`、`category`、`search` 搜索，支持 `offset`、`limit` 分页 |
| `item.get_record` | 按 `kind` 和 `id` 读取完整记录 |
| `item.save_record` | 新增或更新；新物品/词条自动分配标识，更新仅覆盖提供的字段 |
| `item.delete_record` | 删除未被其他记录引用的配置 |
| `item.edit_category` | `add`、`rename`、`delete` 分类操作，联动下级记录 |
| `item.import_resources` | 从本机绝对路径数组 `paths` 导入图标到 `category` |
| `item.get_image` | 以 MCP 图像内容返回已登记资源的缩略图 |

`kind` 为 `items`（物品）、`affixes`（词条）或 `assets`（图标）。写入必须提供读取结果中的 `expectedRevision` 整数；版本过期或人工草稿尚未保存时拒绝写入。成功写入立即保存到当前物品目录并刷新界面，关卡设计继续采用内存编辑，可由 AI 显式调用 `level.save` 或由用户保存。文件锁、外部改动检测、引用检查与原子备份均复用原生界面业务层。

物品 MCP 不直接修改虚幻资产；完整数据仍可用原 ItemStudio 打开。旧服务的 `studio://` 资源地址不作为本套件协议地址，图像使用 `item.get_image` 读取。