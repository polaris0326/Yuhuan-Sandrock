$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$implementation=Join-Path $root 'scripts/SaveSnapshot.ps1'
if (Test-Path -LiteralPath $implementation) { . $implementation }
$fixture=Join-Path $root ('work/snapshot-tests-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $fixture | Out-Null
$results=[Collections.Generic.List[object]]::new()
function Case([string]$Name,[scriptblock]$Body) {
    try { & $Body; $results.Add([pscustomobject]@{Name=$Name;Passed=$true;Error=$null}) }
    catch { $results.Add([pscustomobject]@{Name=$Name;Passed=$false;Error=$_.Exception.Message}) }
}
function Setup([string]$Name) {
    $source=Join-Path $fixture $Name
    New-Item -ItemType Directory -Path (Join-Path $source 'remote') | Out-Null
    Set-Content -LiteralPath (Join-Path $source 'remote/original.save') -Value 'original bytes'
    $manifest=Join-Path $fixture ($Name+'.json')
    @{Source=$source;Verified=$true;Files=@(@{RelativePath='remote\original.save';SHA256=(Get-FileHash -LiteralPath (Join-Path $source 'remote/original.save')).Hash})} |
        ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $manifest
    return @{Source=$source;Manifest=$manifest}
}
Case '原文件未变化时通过' {
    $f=Setup 'same'
    if (-not (Get-SaveSnapshotComparison $f.Manifest).Unchanged) { throw '一致文件被判定变化。' }
}
Case '发现新增文件' {
    $f=Setup 'added'
    Set-Content -LiteralPath (Join-Path $f.Source 'new.save') -Value 'new'
    $r=Get-SaveSnapshotComparison $f.Manifest
    if ($r.Unchanged -or $r.Added.Count -ne 1 -or $r.Added[0] -ne 'new.save') { throw '未准确发现新增文件。' }
}
Case '发现丢失文件' {
    $f=Setup 'removed'
    # 测试临时文件位于已创建的 fixture 内，只移除此单文件。
    Remove-Item -LiteralPath (Join-Path $f.Source 'remote/original.save')
    $r=Get-SaveSnapshotComparison $f.Manifest
    if ($r.Unchanged -or $r.Removed.Count -ne 1 -or $r.Removed[0] -ne 'remote\original.save') { throw '未准确发现丢失文件。' }
}
Case '发现同名内容变化且不修复源文件' {
    $f=Setup 'changed'
    $path=Join-Path $f.Source 'remote/original.save'
    Set-Content -LiteralPath $path -Value 'user progress'
    $r=Get-SaveSnapshotComparison $f.Manifest
    if ($r.Unchanged -or $r.Changed.Count -ne 1 -or $r.Changed[0] -ne 'remote\original.save') { throw '未准确发现内容变化。' }
    if ((Get-Content -LiteralPath $path) -ne 'user progress') { throw '检查器修改了源文件。' }
}
Case '拒绝未验证备份' {
    $f=Setup 'unverified'
    $m=Get-Content $f.Manifest -Raw | ConvertFrom-Json
    $m.Verified=$false
    $m | ConvertTo-Json -Depth 4 | Set-Content $f.Manifest
    $rejected=$false; try { Get-SaveSnapshotComparison $f.Manifest | Out-Null } catch [IO.InvalidDataException] { $rejected=$true }
    if (-not $rejected) { throw '未验证备份被接受。' }
}
Case '拒绝穿越清单项' {
    $f=Setup 'traversal'
    $m=Get-Content $f.Manifest -Raw | ConvertFrom-Json
    $m.Files[0].RelativePath='..\outside.save'
    $m | ConvertTo-Json -Depth 4 | Set-Content $f.Manifest
    $rejected=$false; try { Get-SaveSnapshotComparison $f.Manifest | Out-Null } catch [IO.InvalidDataException] { $rejected=$true }
    if (-not $rejected) { throw '穿越路径被接受。' }
}
Case '拒绝重复身份的清单项' {
    $f=Setup 'duplicate'
    $m=Get-Content $f.Manifest -Raw | ConvertFrom-Json
    $m.Files=@($m.Files[0],$m.Files[0])
    $m | ConvertTo-Json -Depth 4 | Set-Content $f.Manifest
    $rejected=$false; try { Get-SaveSnapshotComparison $f.Manifest | Out-Null } catch [IO.InvalidDataException] { $rejected=$true }
    if (-not $rejected) { throw '重复路径被接受。' }
}
Case '备份副本本身被修改和缺失均拒绝' {
    $f=Setup 'backupbytes'
    $folder=Join-Path $fixture 'copy'
    Copy-Item -LiteralPath $f.Source -Destination $folder -Recurse
    $manifest=Join-Path $folder 'manifest.json'
    Copy-Item -LiteralPath $f.Manifest -Destination $manifest
    $result=Get-SaveSnapshotComparison $manifest -VerifyBackup
    if(-not ($result.BackupFilesRechecked -and $result.Unchanged)){throw '完整备份未通过。'}
    $file=Join-Path $folder 'remote/original.save'
    foreach($change in 'damage','missing'){
        if($change -eq 'damage'){Set-Content -LiteralPath $file -Value 'broken'}else{Rename-Item -LiteralPath $file -NewName 'missing.test'}
        $failed=$false
        try{Get-SaveSnapshotComparison $manifest -VerifyBackup | Out-Null}catch [IO.InvalidDataException]{$failed=$true}
        if(-not $failed){throw "损坏副本漏检 $change"}
    }
}
$results | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $fixture 'results.json')
$results | Format-Table -AutoSize
if (@($results | Where-Object { -not $_.Passed }).Count) { throw "存档核验测试失败。证据：$fixture" }
$results | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $root 'work/build/snapshot-tests.json')
"PASS $($results.Count) snapshot tests; fixture=$fixture"
