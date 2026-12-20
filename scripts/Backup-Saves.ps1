param([string]$SteamAppDirectory,[string]$SteamPath='C:/Program Files (x86)/Steam')
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
if (Get-Process -Name Sandrock -ErrorAction SilentlyContinue) { throw '游戏正在运行，拒绝制作可能不一致的存档备份。' }
if(-not $SteamAppDirectory){
    $roots=@(Get-ChildItem -LiteralPath (Join-Path $SteamPath 'userdata') -Directory | Where-Object {$_.Name -match '^\d+$'} | ForEach-Object {Join-Path $_.FullName '1084600'} | Where-Object {Test-Path -LiteralPath $_ -PathType Container})
    if($roots.Count -ne 1){throw '本机 Steam 存档目录不唯一，请用 -SteamAppDirectory 指定本次账号的 1084600 目录。'}
    $SteamAppDirectory=$roots[0]
}
$source = (Resolve-Path -LiteralPath $SteamAppDirectory).Path
$ancestor=$source
while($ancestor){
    if((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw '拒绝通过重解析点备份存档。'}
    $ancestor=Split-Path $ancestor -Parent
}
$target = Join-Path $projectRoot ('work\backups\' + [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssZ'))
New-Item -ItemType Directory -Path $target -ErrorAction Stop | Out-Null
$entries=@(Get-ChildItem -LiteralPath $source -Recurse -Force)
if(@($entries|Where-Object {$_.Attributes -band [IO.FileAttributes]::ReparsePoint}).Count){throw '存档目录包含重解析点。'}
$files = @($entries|Where-Object {-not $_.PSIsContainer})
if(-not $files.Count -or (Test-Path -LiteralPath (Join-Path $source 'manifest.json'))){throw '没有可备份文件或清单文件名冲突。'}
$rows = foreach ($file in $files) {
    $relative = $file.FullName.Substring($source.Length).TrimStart('\')
    $destination = Join-Path $target $relative
    New-Item -ItemType Directory -Path (Split-Path $destination -Parent) -Force | Out-Null
    $before = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
    Copy-Item -LiteralPath $file.FullName -Destination $destination
    $copyHash = (Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash
    $after = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
    if ($before -ne $copyHash -or $before -ne $after) { throw "备份期间文件变化或复制不一致：$relative" }
    [pscustomobject]@{ RelativePath=$relative; Length=$file.Length; SHA256=$copyHash }
}
# 第二遍检查整个源目录，拒绝将 Steam 同步期间的变化标记为已验证快照。
$finalFiles = @(Get-ChildItem -LiteralPath $source -File -Recurse -Force)
if ($files.Count -ne $finalFiles.Count) { throw '备份期间文件数量变化，快照未验证。' }
foreach ($row in $rows) {
    if ((Get-FileHash -LiteralPath (Join-Path $source $row.RelativePath)).Hash -ne $row.SHA256) { throw "最终核验失败：$($row.RelativePath)" }
}
[pscustomobject]@{ Source=$source; CreatedUtc=[DateTime]::UtcNow.ToString('o'); Files=$rows; Verified=$true; IsolatedForGame=$false } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $target 'manifest.json') -Encoding utf8
Write-Output "已验证备份：$target，$($rows.Count) 个文件。备份不是已实现游戏测试隔离。"
