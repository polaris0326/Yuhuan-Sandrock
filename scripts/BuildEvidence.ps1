function Assert-CurrentBuild {
    param([Parameter(Mandatory)][string]$Root,[Parameter(Mandatory)][ValidateSet('Probe','Sandbox','IdentityDraft','Identity','Appearance')][string]$Component)
    $base=[IO.Path]::GetFullPath($Root).TrimEnd('\','/')
    $record=Get-Content -LiteralPath (Join-Path $base "work/build/$Component.build-evidence.json") -Raw -ErrorAction Stop | ConvertFrom-Json -ErrorAction Stop
    if($record.ExitCode -ne 0 -or -not $record.SourceFiles -or @($record.SourceFiles).Count -eq 0){throw [IO.InvalidDataException]::new('构建证据缺少成功状态或源码指纹，请重新构建。')}
    foreach($row in $record.SourceFiles){
        if(-not $row.RelativePath -or [IO.Path]::IsPathRooted($row.RelativePath)){throw [IO.InvalidDataException]::new('源码清单路径非法。')}
        $path=[IO.Path]::GetFullPath((Join-Path $base $row.RelativePath))
        if(-not $path.StartsWith($base+'\',[StringComparison]::OrdinalIgnoreCase)){throw [IO.InvalidDataException]::new('源码清单越出项目目录。')}
        if(-not (Test-Path -LiteralPath $path -PathType Leaf) -or (Get-FileHash -LiteralPath $path -ErrorAction Stop).Hash -ne $row.SHA256){throw [IO.InvalidDataException]::new('源码已变化，拒绝使用旧构建。')}
    }
    $binary=Join-Path $base "work/build/SandrockCat.$Component.dll"
    if($Component -eq 'Appearance'){$binary=Join-Path $base 'work/build/appearance/SandrockCat.Appearance.dll'}
    if(-not (Test-Path -LiteralPath $binary -PathType Leaf) -or (Get-FileHash -LiteralPath $binary -ErrorAction Stop).Hash -ne $record.PluginSHA256){throw [IO.InvalidDataException]::new('DLL 与构建记录不一致。')}
    return $record
}
