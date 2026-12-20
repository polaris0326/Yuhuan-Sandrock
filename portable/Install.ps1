param([Parameter(Mandatory=$true)][string]$GamePath,[string]$ImportSave='',[string]$ExpectedImportHash='',[switch]$CheckOnly)
$ErrorActionPreference='Stop'
if(Get-Process -Name Sandrock -ErrorAction SilentlyContinue){throw '请先退出沙石镇时光，安装器不会结束正在运行的游戏。'}
$package=(Resolve-Path -LiteralPath $PSScriptRoot).Path
$game=(Resolve-Path -LiteralPath $GamePath).Path
function Assert-RealDirectory([string]$Path){
    for($item=Get-Item -LiteralPath $Path;$null -ne $item;$item=$item.Parent){if($item.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "拒绝重解析目录：$Path"}}
}
Assert-RealDirectory $game
Assert-RealDirectory $package
if($game -match '[\\/]userdata([\\/]|$)' -or $package -match '[\\/]userdata([\\/]|$)'){throw '拒绝在 Steam 用户数据目录内操作。'}
if($ExpectedImportHash -and !$ImportSave){throw '提供迁移哈希时必须同时指定导入档。'}
if($CheckOnly -and ($ImportSave -or $ExpectedImportHash)){throw '只读检查不能同时导入存档。'}
$manifestPath=Join-Path $package 'package.json'
if((Get-Item -LiteralPath $manifestPath).Attributes -band [IO.FileAttributes]::ReparsePoint){throw '清单不能是链接。'}
$manifestHash=(Get-FileHash -LiteralPath $manifestPath).Hash
$manifest=Get-Content -LiteralPath (Join-Path $package 'package.json') -Raw | ConvertFrom-Json
if($manifest.schema -ne 1 -or $manifest.product -ne 'SandrockCat portable isolated v1'){throw '安装包清单不匹配。'}
if($manifest.appearanceContract -ne 'native-paced-v26'){throw '此安装器只接受当前原生骨架隔离包，禁止混装旧外观。'}
if($manifest.version -cne '0.8.26-native-preview'){throw '安装器与包版本不一致。'}
$extras=@('Install.ps1','Uninstall.ps1','Adopt-Yuhuan.ps1','Manage-Yuhuan.ps1','Yuhuan.cmd','cat-profile.json','使用说明.md')
if(@($manifest.extras).Count -ne $extras.Count -or @(Compare-Object $extras @($manifest.extras.path) -CaseSensitive).Count){throw '安装辅助文件清单不完整。'}
foreach($name in $extras){
    $item=Get-Item -LiteralPath (Join-Path $package $name)
    $expected=$manifest.extras|Where-Object path -CEQ $name
    if($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
       (Get-FileHash -LiteralPath $item.FullName).Hash -ne $expected.sha256){throw "辅助文件校验失败 $name"}
}
$assembly=Join-Path $game 'Sandrock_Data/Managed/Assembly-CSharp.dll'
if((Get-FileHash -LiteralPath $assembly).Hash -ne $manifest.gameAssemblySHA256){throw '游戏版本不在本包验证范围内，未安装。'}
$bep=Join-Path $game 'BepInEx';$plugins=Join-Path $bep 'plugins'
if(-not(Test-Path -LiteralPath (Join-Path $bep 'core/BepInEx.dll'))){throw '请先安装BepInEx 5 x64并运行一次游戏初始化，然后退出游戏。'}
Assert-RealDirectory $bep;Assert-RealDirectory $plugins
Assert-RealDirectory (Join-Path $bep 'core')
Assert-RealDirectory (Split-Path $assembly -Parent)
foreach($name in 'Pathea.Platform.dll','com.rlabrecque.steamworks.net.dll'){
    $file=Join-Path $game "Sandrock_Data/Managed/$name"
    $expectedHash=$manifest.isolationLibraries.$name
    if($expectedHash -isnot [string] -or $expectedHash -notmatch '^[0-9a-f]{64}$' -or
       !(Test-Path -LiteralPath $file -PathType Leaf) -or
       ((Get-Item -LiteralPath $file).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
       (Get-FileHash -LiteralPath $file).Hash -ne $expectedHash){throw "存档隔离依赖不匹配 $name"}
}
$harmony=Join-Path $bep 'core/0Harmony.dll'
try{
    $lib=[Reflection.AssemblyName]::GetAssemblyName($harmony)
    if($lib.Name -cne '0Harmony' -or $lib.Version.Major -ne 2 -or
       ((Get-Item -LiteralPath $harmony).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'incompatible'}
}catch{throw '缺少兼容的 0Harmony.dll，无法核验隔离拦截依赖。'}
$bepVersion=[Reflection.AssemblyName]::GetAssemblyName((Join-Path $bep 'core/BepInEx.dll')).Version
if($bepVersion.Major -ne 5 -or $bepVersion -lt [Version]'5.4.23.2'){throw '需要BepInEx 5.4.23.2或更高的5.x版本。'}
$target=Join-Path $plugins 'YuhuanPet'
$present=Test-Path -LiteralPath $target
if($present -and !$CheckOnly){throw '玉环安装目录已存在。先运行本包Uninstall.ps1，旧独立档会完整保留。'}
if($present){Assert-RealDirectory $target}
$other=@(Get-ChildItem -LiteralPath $plugins -Filter 'SandrockCat.*.dll' -Recurse -File -Force |Where-Object {!$present -or $_.DirectoryName -ne $target})
if($other.Count){throw '检测到另一份SandrockCat插件；先撤销旧测试插件，避免重复身份和隔离路径冲突。'}
$payload=Join-Path $package 'payload';Assert-RealDirectory $payload
$files=@($manifest.files);$allowed=@('Probe','Sandbox','IdentityDraft','Identity','Appearance')|ForEach-Object {"SandrockCat.$_.dll"}
if($files.Count -ne $allowed.Count -or @(Compare-Object $allowed @($files.path) -CaseSensitive).Count){throw '安装包文件清单不完整。'}
$seen=@{}
foreach($file in $files){
    $relative=[string]$file.path
    if([IO.Path]::IsPathRooted($relative) -or $relative -match '(^|[\\/])\.\.([\\/]|$)|:' -or $seen.ContainsKey($relative)){throw '包内路径非法或重复。'}
    $seen[$relative]=$true;$source=[IO.Path]::GetFullPath((Join-Path $payload $relative))
    if(-not $source.StartsWith($payload+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw '文件越过包边界。'}
    $info=Get-Item -LiteralPath $source
    if($info.Attributes -band [IO.FileAttributes]::ReparsePoint){throw '包内文件不允许链接。'}
    Assert-RealDirectory $info.DirectoryName
    if($info.Length -ne $file.bytes -or (Get-FileHash -LiteralPath $source).Hash -ne $file.sha256){throw "包校验失败：$relative"}
}
if($CheckOnly){
    if(!$present){return '预检通过，当前未安装。未创建任何文件。'}
    function Check-LocalFile([string]$Relative,[string]$Hash,[string]$Text){
        $file=Join-Path $target $Relative
        $entry=Get-Item -LiteralPath $file -Force
        if($entry.PSIsContainer -or ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "安装文件异常 $Relative"}
        Assert-RealDirectory $entry.DirectoryName
        if($Hash -and (Get-FileHash -LiteralPath $file).Hash -ne $Hash){throw "已安装文件不匹配 $Relative"}
        if($Text -and (Get-Content -LiteralPath $file -Raw) -cne $Text){throw "安装标记不匹配 $Relative"}
    }
    Check-LocalFile '.sandrockcat-owner' '' 'SandrockCat portable isolated v1'
    Check-LocalFile 'state/saves/.sandbox-owner' '' 'SandrockCat sandbox v1'
    Check-LocalFile 'state/control/identity.enabled' '' 'SandrockCat identity experimental v1'
    Check-LocalFile 'state/control/appearance.enabled' '' 'SandrockCat appearance native lean v11'
    Check-LocalFile 'package.json' $manifestHash ''
    Check-LocalFile 'state/control/cat-profile.json' ($manifest.extras|Where-Object path -CEQ 'cat-profile.json').sha256 ''
    foreach($file in $files){Check-LocalFile $file.path $file.sha256 ''}
    if(@(Get-ChildItem -LiteralPath $target -Filter '*.dll' -File -Force -Recurse).Count -ne $files.Count){throw '安装目录混入额外 DLL。'}
    $flags=@(Get-ChildItem -LiteralPath (Join-Path $target 'state/control') -Filter '*.enabled' -File -Force | Where-Object Name -NotIn 'identity.enabled','appearance.enabled')
    if($flags.Count){throw "存在额外诊断标记，请先核实本轮用途 $($flags.Name -join ', ')"}
    return '本版本插件、资料及隔离标记校验通过。游戏内隔离效果仍需单独确认。'
}
$import=$null
if($ImportSave){
    $import=Get-Item -LiteralPath $ImportSave
    if($import.FullName -match '[\\/]userdata([\\/]|$)'){throw '禁止直接从 Steam 用户数据目录导入，请使用独立测试档副本。'}
    if($import.FullName -match '[\\/]Pathea Games([\\/]|$)'){throw '禁止直接从游戏用户数据目录导入。'}
    if(!$import.PSIsContainer -and $import.Length -eq 0){throw '不能导入空存档。'}
    if($import.PSIsContainer -or $import.Extension -ne '.save' -or ($import.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw '导入必须是普通.save文件。'}
    if($import.Name -notmatch '^(\d+|Auto)_.+\.save$'){throw '请选择游戏创建的单机存档文件。'}
    Assert-RealDirectory $import.DirectoryName
    $importHash=(Get-FileHash -LiteralPath $import.FullName).Hash
    if($ExpectedImportHash -and $ExpectedImportHash -ne $importHash){throw '迁移档在安装前发生变化。'}
}
$stage=Join-Path $bep ('.yuhuan-stage-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $stage | Out-Null
foreach($file in $files){$destination=Join-Path $stage $file.path;New-Item -ItemType Directory -Path (Split-Path $destination -Parent) -Force|Out-Null;[IO.File]::Copy((Join-Path $payload $file.path),$destination,$false)}
$state=Join-Path $stage 'state';$saves=Join-Path $state 'saves';$control=Join-Path $state 'control'
New-Item -ItemType Directory -Path $saves,$control | Out-Null
[IO.File]::WriteAllText((Join-Path $stage '.sandrockcat-owner'),'SandrockCat portable isolated v1')
[IO.File]::Copy((Join-Path $package 'package.json'),(Join-Path $stage 'package.json'),$false)
[IO.File]::WriteAllText((Join-Path $saves '.sandbox-owner'),'SandrockCat sandbox v1')
[IO.File]::WriteAllText((Join-Path $control 'identity.enabled'),'SandrockCat identity experimental v1')
[IO.File]::WriteAllText((Join-Path $control 'appearance.enabled'),'SandrockCat appearance native lean v11')
[IO.File]::Copy((Join-Path $package 'cat-profile.json'),(Join-Path $control 'cat-profile.json'),$false)
$profileRow=$manifest.extras|Where-Object path -CEQ 'cat-profile.json'
if((Get-FileHash -LiteralPath (Join-Path $control 'cat-profile.json')).Hash -ne $profileRow.sha256 -or
   (Get-FileHash -LiteralPath (Join-Path $stage 'package.json')).Hash -ne $manifestHash){throw '暂存资料或清单发生变化，未激活。'}
if($import){
    $archive=Join-Path $state 'import-backup';New-Item -ItemType Directory -Path $archive|Out-Null
    [IO.File]::Copy($import.FullName,(Join-Path $archive $import.Name),$false)
    [IO.File]::Copy((Join-Path $archive $import.Name),(Join-Path $saves $import.Name),$false)
    foreach($path in @($import.FullName,(Join-Path $archive $import.Name),(Join-Path $saves $import.Name))){if((Get-FileHash -LiteralPath $path).Hash -ne $importHash){throw '导入期间源文件变化或复制不一致，尚未激活插件。'}}
}
foreach($file in $files){if((Get-FileHash -LiteralPath (Join-Path $stage $file.path)).Hash -ne $file.sha256){throw '复制后校验失败，尚未激活插件。'}}
@{schema=1;version=$manifest.version;installedUtc=[DateTime]::UtcNow.ToString('o');gameAssemblySHA256=$manifest.gameAssemblySHA256;importedSave=if($import){$import.Name}else{$null};importedSHA256=if($import){$importHash}else{$null};formalSavesModified=$false}|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $stage 'installation.json') -Encoding utf8
if(Get-Process -Name Sandrock -ErrorAction SilentlyContinue){throw "游戏已启动，未激活。暂存包保留在 $stage"}
# 同卷原子重命名；明确核验源、目标都在用户指定游戏的BepInEx下。
foreach($path in @($stage,$target)){if(-not [IO.Path]::GetFullPath($path).StartsWith($bep+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw '安装目标越界。'}}
[IO.Directory]::Move($stage,$target)
"已安装至 $target。运行时只显示独立档；原存档没有被改写。"
