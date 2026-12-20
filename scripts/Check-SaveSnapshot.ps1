param([Parameter(Mandatory)][string]$ManifestPath)
$ErrorActionPreference='Stop'
if (Get-Process -Name Sandrock -ErrorAction SilentlyContinue) { throw '游戏正在运行，拒绝将游玩中的变化作为测试前后核验。' }
. (Join-Path $PSScriptRoot 'SaveSnapshot.ps1')
$result=Get-SaveSnapshotComparison $ManifestPath
$root=Split-Path $PSScriptRoot -Parent
$output=Join-Path $root ('work/save-audit-'+[Guid]::NewGuid().ToString('N')+'.json')
$result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $output -Encoding utf8
$result | ConvertTo-Json -Depth 5
"核验报告：$output"
if (-not $result.Unchanged) { throw '正式存档与本轮快照不同。只报告，绝不自动还原或覆盖。' }
