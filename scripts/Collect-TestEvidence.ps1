param([Parameter(Mandatory)][DateTimeOffset]$StartedUtc,[Parameter(Mandatory)][string]$OutputDirectory,[string]$GamePath='F:/SteamLibrary/steamapps/common/My Time at Sandrock')
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=[IO.Path]::GetFullPath((Join-Path $root 'work')).TrimEnd('\')
$destination=[IO.Path]::GetFullPath($(if([IO.Path]::IsPathRooted($OutputDirectory)){$OutputDirectory}else{Join-Path $root $OutputDirectory}))
if(-not $destination.StartsWith($work+'\',[StringComparison]::OrdinalIgnoreCase)){throw '证据归档必须位于本项目work子目录。'}
$source=[IO.Path]::GetFullPath((Join-Path $GamePath 'BepInEx/plugins/YuhuanPet/evidence'))
if(Test-Path -LiteralPath $destination){throw '证据输出目录已存在，拒绝覆盖或混合轮次。'}
foreach($path in @($source,(Split-Path $destination -Parent))){
    for($entry=Get-Item -LiteralPath $path;$null -ne $entry;$entry=$entry.Parent){if($entry.Attributes -band [IO.FileAttributes]::ReparsePoint){throw '证据路径不能经过重解析点'}}
}
New-Item -ItemType Directory -Path $destination | Out-Null
$copied=[Collections.Generic.List[object]]::new()
foreach($folder in Get-ChildItem -LiteralPath $source -Directory){
    if($folder.Attributes -band [IO.FileAttributes]::ReparsePoint){throw '证据目录含重解析点'}
    $files=@(Get-ChildItem -LiteralPath $folder.FullName -File -Filter *.json | Sort-Object Name)
    if(-not $files.Count){continue}
    $first=Get-Content -LiteralPath $files[0].FullName -Raw | ConvertFrom-Json
    if(-not $first.utc){continue}
    $time=[DateTimeOffset]$first.utc
    if($time -lt $StartedUtc){continue}
    $target=Join-Path $destination $folder.Name
    New-Item -ItemType Directory -Path $target | Out-Null
    $hashes=[Collections.Generic.List[object]]::new()
    foreach($file in $files){
        if($file.Attributes -band [IO.FileAttributes]::ReparsePoint){throw '证据文件含重解析点'}
        $to=Join-Path $target $file.Name
        $beforeHash=(Get-FileHash -LiteralPath $file.FullName).Hash
        [IO.File]::Copy($file.FullName,$to,$false)
        if((Get-FileHash -LiteralPath $to).Hash -ne $beforeHash -or (Get-FileHash -LiteralPath $file.FullName).Hash -ne $beforeHash){throw '归档哈希不一致或复制期间源证据变化'}
        $hashes.Add([pscustomobject]@{Name=$file.Name;SHA256=$beforeHash})
    }
    $copied.Add([pscustomobject]@{Session=$folder.Name;FirstUtc=$time.ToUniversalTime().ToString('o');Files=$files.Count;ProcessId=$first.processId;Hashes=@($hashes)})
}
[pscustomobject]@{kind='evidence-collection';source=$source;startedUtc=$StartedUtc.ToUniversalTime().ToString('o');sessions=@($copied)} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $destination 'collection.json')
$copied | ConvertTo-Json -Depth 5
