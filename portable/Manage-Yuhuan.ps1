#requires -Version 7.0
param(
    [Parameter(Mandatory)][ValidateSet('Locate','Check','Install','Export','Import','CheckTransfer','Uninstall','Menu')][string]$Action,
    [string]$GamePath,[string]$SteamPath,[string]$Backup,[string]$SaveName,[string]$Transfer
)
$ErrorActionPreference='Stop'
function Assert-Local([string]$Path){
    if($Path -notmatch '^[a-zA-Z]:[\\/]'){throw '只接受本地绝对路径。'}
    for($p=Get-Item -Force -LiteralPath $Path;$null -ne $p;$p=if($p.PSIsContainer){$p.Parent}else{$p.Directory}){
        if($p.Attributes -band [IO.FileAttributes]::ReparsePoint){throw '路径经过链接，已拒绝。'}
    }
}
function Find-Sandrock {
    if($GamePath){
        if($SteamPath){throw '不能同时指定游戏路径和 Steam 路径。'}
        return (Resolve-Path -LiteralPath $GamePath).Path
    }
    $steam=if($SteamPath){(Resolve-Path -LiteralPath $SteamPath).Path}else{Get-ItemPropertyValue -LiteralPath 'HKCU:\Software\Valve\Steam' -Name SteamPath -ErrorAction SilentlyContinue}
    if(!$steam){throw '找不到 Steam，请明确指定 -GamePath。'}
    Assert-Local $steam
    $roots=@($steam)
    $vdf=Join-Path $steam 'steamapps/libraryfolders.vdf'
    if(Test-Path -LiteralPath $vdf){
        Assert-Local $vdf
        foreach($line in Get-Content -LiteralPath $vdf){
            if($line -match '^\s*"path"\s+"([a-zA-Z]:[\\/][^"]+)"\s*$'){$roots+=$Matches[1].Replace('\\','\')}
        }
    }
    $found=@(foreach($library in $roots){
        $acf=Join-Path $library 'steamapps/appmanifest_1084600.acf'
        $dir=Join-Path $library 'steamapps/common/My Time at Sandrock'
        if(!(Test-Path -LiteralPath $acf -PathType Leaf)){continue}
        Assert-Local $acf
        $app=Get-Content -LiteralPath $acf -Raw
        if($app -match '(?m)^\s*"appid"\s+"1084600"\s*$' -and $app -match '(?m)^\s*"installdir"\s+"My Time at Sandrock"\s*$' -and
           (Test-Path -LiteralPath "$dir/Sandrock_Data/Managed/Assembly-CSharp.dll" -PathType Leaf)){
            (Resolve-Path -LiteralPath $dir).Path
        }
    })
    $found=@($found|Sort-Object -Unique)
    if($found.Count -ne 1){throw '未唯一定位游戏，请明确指定 -GamePath。'}
    return $found[0]
}
function Check-Name([string]$Name){
    if($Name -notmatch '^([0-9]+|Auto)_[^\\/:*?"<>|\x00-\x1f]+\.save\z'){throw '独立档名称非法。'}
}
function Check-Owner([string]$Path,[string]$Expected){
    Assert-Local $Path
    if((Get-Content -LiteralPath $Path -Raw) -cne $Expected){throw '独立档目录归属不符。'}
}
if(($Backup -or $SaveName) -and $Action -ne 'Export'){throw '备份与档名只用于导出。'}
if(($Action -in 'Import','CheckTransfer') -ne [bool]$Transfer){throw '仅导入或核验迁移时须明确指定迁移目录。'}
$game=Find-Sandrock
Assert-Local $game
if($Action -eq 'Locate'){return $game}
if($game -match '[\\/]userdata([\\/]|$)' -or $PSScriptRoot -match '[\\/]userdata([\\/]|$)'){throw '拒绝在 Steam 用户数据目录内操作。'}
if(Get-Process -Name Sandrock -ErrorAction SilentlyContinue){throw '游戏运行中，未执行。'}
Assert-Local $PSScriptRoot
$meta=Get-Content -LiteralPath "$PSScriptRoot/package.json" -Raw|ConvertFrom-Json
foreach($name in 'Manage-Yuhuan.ps1','Install.ps1','Uninstall.ps1'){
    $scriptFile=Join-Path $PSScriptRoot $name
    Assert-Local $scriptFile
    $row=@($meta.extras|Where-Object path -CEQ $name)
    if($row.Count -ne 1 -or (Get-FileHash -LiteralPath $scriptFile).Hash -ne $row[0].sha256){throw '管理脚本校验失败。'}
}
if($Action -eq 'Menu'){
    Write-Host "玉环 · 0.8.26 独立档预览   $game"
    Write-Host '游戏必须已退出。安装后将只显示独立档。请先确认备份，不会启动游戏。'
    Write-Host '1  只读检查     2  新装空白独立档     3  导出独立档'
    Write-Host '4  安装并导入迁移目录     5  撤销并保留进度     6  只读核验迁移包     回车退出'
    switch(Read-Host '选择操作编号'){
        '1' {$Action='Check'}
        '2' {$Action='Install'}
        '3' {
            $Action='Export'
            $folder=Join-Path $game 'BepInEx/plugins/YuhuanPet'
            if(!(Test-Path -LiteralPath $folder)){
                $base=Join-Path $game 'BepInEx/YuhuanBackups'
                Assert-Local $base
                Get-ChildItem -LiteralPath $base -Directory|ForEach-Object {Write-Host $_.Name}
                $Backup=Read-Host '输入需导出的备份目录名'
                if($Backup -cnotmatch '^\d{8}T\d{6}Z-[a-f0-9]{32}\z'){throw '备份目录名非法。'}
                $folder=Join-Path $base $Backup
            }
            Check-Owner "$folder/.sandrockcat-owner" 'SandrockCat portable isolated v1'
            Check-Owner "$folder/state/saves/.sandbox-owner" 'SandrockCat sandbox v1'
            $list=@(Get-ChildItem -LiteralPath "$folder/state/saves" -Filter '*.save' -File|Sort-Object Name)
            if(!$list.Count){throw '没有可导出的独立档。'}
            for($i=0;$i -lt $list.Count;$i++){Write-Host ($i+1) $list[$i].Name}
            $choice=Read-Host '输入要导出的存档序号'
            if($choice -notmatch '^[1-9][0-9]{0,5}$' -or [int]$choice -gt $list.Count){throw '无效序号，未导出。'}
            $SaveName=$list[([int]$choice-1)].Name
        }
        {$_ -in '4','6'} {
            $Action=if($_ -eq '6'){'CheckTransfer'}else{'Import'}
            $Transfer=(Read-Host '输入迁移目录完整路径').Trim().Trim('"')
            if(!$Transfer){throw '没有选择迁移目录，未安装。'}
        }
        '5' {$Action='Uninstall'}
        default {return}
    }
}
if($Action -eq 'Check'){& "$PSScriptRoot/Install.ps1" -GamePath $game -CheckOnly;return}
if($Action -eq 'Install'){& "$PSScriptRoot/Install.ps1" -GamePath $game;return}
if($Action -eq 'Uninstall'){& "$PSScriptRoot/Uninstall.ps1" -GamePath $game;return}
if($Action -in 'Import','CheckTransfer'){
    $folder=(Resolve-Path -LiteralPath $Transfer).Path
    if($folder -match '[\\/](userdata|Pathea Games)([\\/]|$)'){throw '禁止将正式存档路径用作迁移目录。'}
    if(!(Test-Path -LiteralPath $folder -PathType Container)){throw '必须选择迁移目录。'}
    Assert-Local $folder
    $manifest=Join-Path $folder 'transfer.json'
    if(@(Get-ChildItem -LiteralPath $folder -Force).Count -ne 2){throw '迁移目录应恰有两个文件。'}
    Assert-Local $manifest
    if((Get-Item -LiteralPath $manifest).Length -gt 4096){throw '迁移清单过大。'}
    $row=Get-Content -LiteralPath $manifest -Raw|ConvertFrom-Json
    if($row -isnot [PSCustomObject] -or $row.format -isnot [string] -or $row.assembly -isnot [string] -or
       $row.sha256 -isnot [string] -or $row.sha256 -notmatch '^[a-f0-9]{64}\z' -or
       ($row.bytes -isnot [long] -and $row.bytes -isnot [int]) -or $row.bytes -le 0){throw '迁移清单字段非法。'}
    if($row.format -cne 'Yuhuan isolated copy v1' -or $row.assembly -ne $meta.gameAssemblySHA256 -or $row.name -isnot [string] -or $row.sha256 -isnot [string]){throw '迁移格式或游戏版本不匹配。'}
    Check-Name $row.name
    $file=Join-Path $folder $row.name
    Assert-Local $file
    $info=Get-Item -LiteralPath $file
    if($info.PSIsContainer -or $info.Name -cne $row.name -or $info.Length -ne $row.bytes -or (Get-FileHash -LiteralPath $file).Hash -ne $row.sha256){throw '迁移档校验失败。'}
    if($Action -eq 'CheckTransfer'){
        if(Test-Path -LiteralPath "$game/BepInEx/plugins/YuhuanPet"){throw '玉环安装目录已存在。导入前须先撤销并保留现有进度。'}
        & "$PSScriptRoot/Install.ps1" -GamePath $game -CheckOnly | Out-Null
        return "迁移预检通过。$($info.Name) 共 $($info.Length) 字节。游戏版本、依赖、包与文件哈希匹配，未安装或写入。"
    }
    & "$PSScriptRoot/Install.ps1" -GamePath $game -ImportSave $file -ExpectedImportHash $row.sha256
    return
}
if($PSScriptRoot -match '[\\/](userdata|steamapps|BepInEx|Pathea Games)([\\/]|$)' -or $PSScriptRoot.StartsWith($game+'\',[StringComparison]::OrdinalIgnoreCase) -or $PSScriptRoot -eq $game){throw '请将工具解压到游戏与存档之外的普通目录再导出。'}
$base=Join-Path $game 'BepInEx/plugins/YuhuanPet'
if($Backup){
    if($Backup -cnotmatch '^\d{8}T\d{6}Z-[a-f0-9]{32}\z'){throw '备份目录名非法。'}
    $base=Join-Path $game "BepInEx/YuhuanBackups/$Backup"
}
Check-Owner "$base/.sandrockcat-owner" 'SandrockCat portable isolated v1'
Assert-Local "$base/package.json"
$installed=Get-Content -LiteralPath "$base/package.json" -Raw|ConvertFrom-Json
if($installed.product -cne 'SandrockCat portable isolated v1' -or $installed.gameAssemblySHA256 -ne $meta.gameAssemblySHA256){throw '独立档来源版本不匹配。'}
$saves=Join-Path $base 'state/saves'
Check-Owner "$saves/.sandbox-owner" 'SandrockCat sandbox v1'
if($SaveName){Check-Name $SaveName}
$items=@(Get-ChildItem -LiteralPath $saves -Filter '*.save' -File|Where-Object {!$SaveName -or $_.Name -ceq $SaveName})
if($items.Count -ne 1){throw '请用 -SaveName 指定唯一独立档。'}
$item=$items[0]
Check-Name $item.Name
Assert-Local $item.FullName
if(!$item.Length){throw '拒绝空档。'}
$hash=(Get-FileHash -LiteralPath $item.FullName).Hash
$dir=Join-Path $PSScriptRoot ('Yuhuan-transfer-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $dir|Out-Null
$copy=Join-Path $dir $item.Name
[IO.File]::Copy($item.FullName,$copy,$false)
if((Get-FileHash -LiteralPath $copy).Hash -ne $hash -or (Get-FileHash -LiteralPath $item.FullName).Hash -ne $hash -or (Get-Process -Name Sandrock -ErrorAction SilentlyContinue)){throw '导出中断，未生成迁移清单。'}
@{format='Yuhuan isolated copy v1';assembly=$meta.gameAssemblySHA256;name=$item.Name;bytes=$item.Length;sha256=$hash}|ConvertTo-Json|Out-File -LiteralPath "$dir/transfer.json" -NoClobber -Encoding utf8
$dir
