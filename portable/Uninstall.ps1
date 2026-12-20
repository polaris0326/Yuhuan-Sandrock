param([Parameter(Mandatory=$true)][string]$GamePath)
$ErrorActionPreference='Stop'
if(Get-Process -Name Sandrock -ErrorAction SilentlyContinue){throw '请先退出游戏；运行中禁止撤销存档隔离。'}
$game=(Resolve-Path -LiteralPath $GamePath).Path;$bep=Join-Path $game 'BepInEx';$target=Join-Path $bep 'plugins/YuhuanPet'
if($game -match '[\\/]userdata([\\/]|$)'){throw '拒绝在 Steam 用户数据目录内操作。'}
if(-not(Test-Path -LiteralPath $target)){throw '没有找到本包的YuhuanPet安装目录。'}
for($item=Get-Item -LiteralPath $target;$null -ne $item;$item=$item.Parent){if($item.Attributes -band [IO.FileAttributes]::ReparsePoint){throw '安装目录不能经过重解析点。'}}
$marker=Get-Item -LiteralPath (Join-Path $target '.sandrockcat-owner') -Force
if($marker.PSIsContainer -or ($marker.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw '安装目录归属标记异常。'}
if((Get-Content -LiteralPath $marker.FullName -Raw) -cne 'SandrockCat portable isolated v1'){throw '目录归属不符，拒绝移动。'}
if(@(Get-ChildItem -LiteralPath $target -Recurse -Force|Where-Object {$_.Attributes -band [IO.FileAttributes]::ReparsePoint}).Count){throw '目录内存在链接，拒绝自动移动。'}
# 对卸载前后的独立进度做逐字节哈希复核，仅在本插件自有目录内读取。
function Get-YuhuanProgress([string]$Folder){
    $saveRoot=Join-Path $Folder 'state/saves'
    if(!(Test-Path -LiteralPath $saveRoot)){return}
    foreach($entry in Get-ChildItem -LiteralPath $saveRoot -File -Force -Filter '*.save' | Sort-Object Name){
        if($entry.Attributes -band [IO.FileAttributes]::ReparsePoint){throw '独立档含链接，停止校验。'}
        $entry.Name+'|'+(Get-FileHash -LiteralPath $entry.FullName -Algorithm SHA256).Hash
    }
}
$before=@(Get-YuhuanProgress $target)
$backups=Join-Path $bep 'YuhuanBackups';New-Item -ItemType Directory -Path $backups -Force|Out-Null
$destination=Join-Path $backups ([DateTime]::UtcNow.ToString('yyyyMMddTHHmmssZ')+'-'+[Guid]::NewGuid().ToString('N'))
foreach($path in @($target,$destination)){if(-not [IO.Path]::GetFullPath($path).StartsWith($bep+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw '撤销路径越界。'}}
if((Get-Item -LiteralPath $backups).Attributes -band [IO.FileAttributes]::ReparsePoint){throw '备份目录不能是链接。'}
if(Get-Process -Name Sandrock -ErrorAction SilentlyContinue){throw '游戏已启动，保持隔离安装不变。'}
[IO.Directory]::Move($target,$destination)
$after=@(Get-YuhuanProgress $destination)
if(($before -join [Environment]::NewLine) -cne ($after -join [Environment]::NewLine)){throw "已撤销，独立进度校验不一致。保留原目录于 $destination ，请勿覆盖。"}
"插件已撤销，已核对 $($after.Count) 个独立档。独立档和日志保留在 $destination。正式存档未修改；下次启动恢复原存档视图。"
