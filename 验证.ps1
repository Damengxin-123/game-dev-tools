# 执行跨语言核心流程验证；Visual 额外检查实际图形渲染和 PNG 导出。
param([switch]$Visual, [switch]$Mcp, [switch]$Items, [switch]$Trees, [switch]$Timeline, [switch]$Lore, [switch]$Resources, [switch]$Themes, [switch]$Documents, [switch]$Layout, [switch]$UiDesign)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$engine = Get-ChildItem -LiteralPath '.tools' -Recurse -Filter '*mono*console.exe' | Select-Object -First 1
if (!$engine) { throw '请将 Godot 4.6 .NET 解压到 .tools。' }
if ($UiDesign) {
    if ($Visual) { & $engine.FullName --path $PSScriptRoot -- --ui-design-test --visual-test }
    else { & $engine.FullName --headless --path $PSScriptRoot -- --ui-design-test }
} elseif ($Layout) {
    # 关卡交互仅验证临时内存文档，图形模式额外检查连续网格像素。
    if ($Visual) { & $engine.FullName --path $PSScriptRoot -- --layout-test --visual-test }
    else { & $engine.FullName --headless --path $PSScriptRoot -- --layout-test }
} elseif ($Documents -and $Mcp) { & $engine.FullName --headless --path $PSScriptRoot -- --documents-test --mcp-test } elseif ($Documents) {
    if ($Visual) { & $engine.FullName --path $PSScriptRoot -- --documents-test --visual-test }
    else { & $engine.FullName --headless --path $PSScriptRoot -- --documents-test }
} elseif ($Themes) {
    if ($Visual) { & $engine.FullName --path $PSScriptRoot -- --themes-test --visual-test }
    else { & $engine.FullName --headless --path $PSScriptRoot -- --themes-test }
} elseif ($Resources) {
    if ($Visual) { & $engine.FullName --path $PSScriptRoot -- --resources-test --visual-test }
    else { & $engine.FullName --headless --path $PSScriptRoot -- --resources-test }
} elseif ($Lore) {
    if ($Visual) { & $engine.FullName --path $PSScriptRoot -- --lore-test --visual-test }
    else { & $engine.FullName --headless --path $PSScriptRoot -- --lore-test }
} elseif ($Timeline) {
    if ($Visual) { & $engine.FullName --path $PSScriptRoot -- --timeline-test --visual-test }
    else { & $engine.FullName --headless --path $PSScriptRoot -- --timeline-test }
} elseif ($Trees) {
    if ($Visual) { & $engine.FullName --path $PSScriptRoot -- --trees-test --visual-test }
    else { & $engine.FullName --headless --path $PSScriptRoot -- --trees-test }
} elseif ($Items) {
    if ($Visual) { & $engine.FullName --path $PSScriptRoot -- --items-test --visual-test }
    else { & $engine.FullName --headless --path $PSScriptRoot -- --items-test }
} elseif ($Mcp) {
    if ($Visual) { & $engine.FullName --path $PSScriptRoot -- --mcp-test }
    else { & $engine.FullName --headless --path $PSScriptRoot -- --mcp-test }
} elseif ($Visual) {
    & $engine.FullName --path $PSScriptRoot -- --visual-test
} else {
    & $engine.FullName --headless --path $PSScriptRoot -- --smoke
}
if ($LASTEXITCODE -ne 0) { throw '验证失败，请检查以上输出。' }
