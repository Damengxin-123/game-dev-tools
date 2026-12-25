# 执行跨语言核心流程验证；Visual 额外检查实际图形渲染和 PNG 导出。
param(
    [switch]$Visual, [switch]$Mcp, [switch]$Items, [Alias('Graph')][switch]$Trees,
    [switch]$Timeline, [switch]$Lore, [switch]$Resources, [switch]$Themes,
    [switch]$Documents, [switch]$Layout, [switch]$UiDesign, [switch]$Explorer,
    [switch]$Tabs, [switch]$Dialogs, [switch]$Blocks, [switch]$Interactables
)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$engine = Get-ChildItem -LiteralPath '.tools' -Recurse -Filter '*mono*console.exe' | Select-Object -First 1
if (!$engine) { throw '请将 Godot 4.6 .NET 解压到 .tools。' }

# 同时指定多个专项时保持原有优先级，只启动一次引擎。
$suites = [ordered]@{
    'interactables' = $Interactables
    'blocks'        = $Blocks
    'dialogs'       = $Dialogs
    'tabs'          = $Tabs
    'explorer'      = $Explorer
    'ui-design'     = $UiDesign
    'layout'        = $Layout
    'documents'     = $Documents
    'themes'        = $Themes
    'resources'     = $Resources
    'lore'          = $Lore
    'timeline'      = $Timeline
    'trees'         = $Trees
    'items'         = $Items
}
$suite = $suites.Keys | Where-Object { $suites[$_] } | Select-Object -First 1
$testArgs = @()
if ($suite) { $testArgs += "--$suite-test" }
if ($Mcp -and (!$suite -or $suite -in 'interactables', 'documents')) { $testArgs += '--mcp-test' }

# 内容块检查依赖原生 WebView。可交互单位和文档协议检查只用无界面模式。
$headlessOnly = $suite -eq 'interactables' -or ($suite -eq 'documents' -and $Mcp)
$useWindow = $suite -eq 'blocks' -or ($Visual -and !$headlessOnly)
$engineArgs = @('--path', $PSScriptRoot)
if (!$useWindow) { $engineArgs += '--headless' }
elseif ($testArgs -notcontains '--mcp-test') { $testArgs += '--visual-test' }
if (!$testArgs.Count) { $testArgs += '--smoke' }

& $engine.FullName @engineArgs -- @testArgs
if ($LASTEXITCODE -ne 0) { throw '验证失败，请检查以上输出。' }
