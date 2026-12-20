function Get-SaveSnapshotComparison {
    param([Parameter(Mandatory)][string]$ManifestPath,[switch]$VerifyBackup)
    $manifest=Get-Content -LiteralPath $ManifestPath -Raw -ErrorAction Stop | ConvertFrom-Json -ErrorAction Stop
    if ($manifest.Verified -ne $true -or -not $manifest.Source -or @($manifest.Files).Count -eq 0) {
        throw [IO.InvalidDataException]::new('清单必须是有文件的已验证备份。')
    }
    $source=[IO.Path]::GetFullPath($manifest.Source).TrimEnd('\')
    if (-not (Test-Path -LiteralPath $source -PathType Container)) { throw [IO.InvalidDataException]::new('原目录不存在。') }
    $ancestor=$source
    while ($ancestor) {
        if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw [IO.InvalidDataException]::new('源路径经过重解析点。')
        }
        $ancestor=Split-Path $ancestor -Parent
    }
    $expected=@{}
    foreach ($row in $manifest.Files) {
        $relative=[string]$row.RelativePath
        if (-not $relative -or [IO.Path]::IsPathRooted($relative) -or $relative.Contains(':') -or
            $relative.Contains('/') -or @($relative.Split('\') | Where-Object { $_ -in @('','.','..') -or $_ -ne $_.TrimEnd(' ','.') }).Count -or
            $row.SHA256 -notmatch '^[0-9A-Fa-f]{64}$' -or $expected.ContainsKey($relative)) {
            throw [IO.InvalidDataException]::new('清单存在非法路径、重复路径或无效 SHA256。')
        }
        $expected[$relative]=$row.SHA256
    }
    if($VerifyBackup){
        $backup=Split-Path ([IO.Path]::GetFullPath($ManifestPath)) -Parent
        if($source -eq $backup -or $backup.StartsWith($source+'\',[StringComparison]::OrdinalIgnoreCase)){
            throw [IO.InvalidDataException]::new('备份与源目录重叠。')
        }
        $visited=@{}
        foreach($name in $expected.Keys){
            $path=Join-Path $backup $name
            $node=$path
            while($node -and -not $visited.ContainsKey($node)){
                if(-not (Test-Path -LiteralPath $node) -or ((Get-Item -LiteralPath $node -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){
                    throw [IO.InvalidDataException]::new('备份文件缺失或经过重解析点。')
                }
                $visited[$node]=$true
                $node=Split-Path $node -Parent
            }
            if((Get-FileHash -LiteralPath $path -Algorithm SHA256 -ErrorAction Stop).Hash -ne $expected[$name]){
                throw [IO.InvalidDataException]::new('备份文件与清单不一致。')
            }
        }
    }
    $actual=@{}
    $pending=[Collections.Generic.Stack[string]]::new()
    $pending.Push($source)
    while ($pending.Count) {
        foreach ($item in Get-ChildItem -LiteralPath $pending.Pop() -Force -ErrorAction Stop) {
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw [IO.InvalidDataException]::new('源目录包含重解析点。') }
            if ($item.PSIsContainer) { $pending.Push($item.FullName) }
            else { $actual[$item.FullName.Substring($source.Length+1)]=(Get-FileHash -LiteralPath $item.FullName -Algorithm SHA256 -ErrorAction Stop).Hash }
        }
    }
    $added=@($actual.Keys | Where-Object { -not $expected.ContainsKey($_) } | Sort-Object)
    $removed=@($expected.Keys | Where-Object { -not $actual.ContainsKey($_) } | Sort-Object)
    $changed=@($expected.Keys | Where-Object { $actual.ContainsKey($_) -and $actual[$_] -ne $expected[$_] } | Sort-Object)
    [pscustomobject]@{
        CheckedUtc=[DateTime]::UtcNow.ToString('o'); Source=$source
        Manifest=[IO.Path]::GetFullPath($ManifestPath)
        ExpectedFileCount=$expected.Count; ActualFileCount=$actual.Count
        BackupFilesRechecked=[bool]$VerifyBackup
        Added=$added; Removed=$removed; Changed=$changed
        Unchanged=($added.Count+$removed.Count+$changed.Count -eq 0)
    }
}
