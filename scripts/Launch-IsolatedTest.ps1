param([Parameter(Mandatory=$true)][string]$BackupManifest,[Parameter(Mandatory=$true)][DateTimeOffset]$DeadlineUtc,[string]$GamePath='F:/SteamLibrary/steamapps/common/My Time at Sandrock',[string]$SteamPath='C:/Program Files (x86)/Steam')
$ErrorActionPreference='Stop';$root=Split-Path $PSScriptRoot -Parent
if([DateTimeOffset]::UtcNow -gt $DeadlineUtc.AddMinutes(-10)){throw '接管时间不足，不启动新的测试进程。'}
if(Get-Process -Name Sandrock -ErrorAction SilentlyContinue){throw '游戏已运行，拒绝新启动请求。'}
. (Join-Path $PSScriptRoot 'SaveSnapshot.ps1')
. (Join-Path $PSScriptRoot 'SteamLaunchGuard.ps1')
Assert-SandrockCloudPaths
$cloudLog=Join-Path $SteamPath 'logs/cloud_log.txt'
$logLength=(Get-Item -LiteralPath $cloudLog -ErrorAction Stop).Length
$audit=Get-SaveSnapshotComparison $BackupManifest -VerifyBackup
$steamExe=(Get-Item -LiteralPath (Join-Path $SteamPath 'steam.exe')).FullName
$client=@(Get-Process -Name Steam -ErrorAction SilentlyContinue)
if($client.Count -ne 1 -or $client[0].Path -ne $steamExe){throw '现有 Steam 客户端与指定路径不符。'}
$userdata=(Get-Item -LiteralPath (Join-Path $SteamPath 'userdata')).FullName
if((Split-Path $audit.Source -Leaf) -ne '1084600' -or (Split-Path (Split-Path $audit.Source -Parent) -Parent) -ne $userdata){throw '备份与当前 Steam 游戏路径不符。'}
if(-not $audit.Unchanged){throw '正式存档自备份后发生变化，禁止启动；不会自动还原。'}
$installed=Join-Path $GamePath 'BepInEx/plugins/YuhuanPet';$manifest=Get-Content (Join-Path $installed 'package.json') -Raw|ConvertFrom-Json
if((Get-Content (Join-Path $installed '.sandrockcat-owner') -Raw) -ne 'SandrockCat portable isolated v1'){throw '部署归属不符。'}
foreach($file in $manifest.files){if((Get-FileHash -LiteralPath (Join-Path $installed $file.path)).Hash -ne $file.sha256){throw '部署文件与安装清单不一致。'}}
if((Get-Content (Join-Path $installed 'state/saves/.sandbox-owner') -Raw).Trim() -ne 'SandrockCat sandbox v1'){throw '隔离目录未初始化。'}
if((Get-FileHash (Join-Path $GamePath 'Sandrock_Data/Managed/Assembly-CSharp.dll')).Hash -ne $manifest.gameAssemblySHA256){throw '游戏版本变化。'}
$requested=[DateTimeOffset]::UtcNow
@{RequestedUtc=$requested.ToString('o');DeadlineUtc=$DeadlineUtc.ToString('o');GamePath=$GamePath;BackupManifest=$BackupManifest}|ConvertTo-Json|Set-Content (Join-Path $root 'work/launch-request-current.json') -Encoding utf8
# 已验证的Steam启动路径；桌面工具不支持-applaunch参数，不能直接启动Sandrock.exe替代。
Start-Process -FilePath $steamExe -ArgumentList @('-applaunch','1084600','-screen-fullscreen','0','-screen-width','1280','-screen-height','720') -WindowStyle Hidden
$limit=[DateTime]::UtcNow.AddSeconds(45);$process=$null
$pending=$false
do{
    $found=@(Get-Process -Name Sandrock -ErrorAction SilentlyContinue)
    if($found.Count -gt 1){throw '出现多个游戏进程，停止自动操作。'}
    if($found.Count -eq 1 -and -not [string]::IsNullOrWhiteSpace($found[0].Path)){$process=$found[0];break}
    $log=Get-Item -LiteralPath $cloudLog -ErrorAction SilentlyContinue
    if($log -and $log.Length -ne $logLength){
        $lines=Get-Content -LiteralPath $cloudLog -Tail 200 -ErrorAction SilentlyContinue
        if($lines){
            $logLength=$log.Length
            $pending=Test-SandrockRemotePending -Lines $lines -RequestedUtc $requested
            if($pending){break}
        }
    }
    Start-Sleep -Milliseconds 250
}while([DateTime]::UtcNow -lt $limit)
if(-not $process){
    $reason=if($pending){'remote-pending'}else{'launch-unconfirmed'}
    $receipt=Join-Path $root ('work/launch-incomplete-'+[Guid]::NewGuid().ToString('N')+'.json')
    @{RequestedUtc=$requested.ToString('o');Reason=$reason;BackupManifest=$BackupManifest;ProcessConfirmed=$false}|ConvertTo-Json|Set-Content -LiteralPath $receipt -Encoding utf8
    if($pending){throw 'Steam 报告另一台设备的云进度待处理。请取消启动，确认进程未出现后撤销插件并核验。此脚本没有自动取消。'}
    throw '启动请求后45秒没有确认游戏进程。检查待处理窗口并取消，不得盲目重发。'
}
$record=@{Schema=1;Id=$process.Id;Path=$process.Path;StartUtc=$process.StartTime.ToUniversalTime().ToString('o');RequestedUtc=$requested.ToString('o');DeadlineUtc=$DeadlineUtc.ToString('o');Installed=$installed;BackupManifest=[IO.Path]::GetFullPath($BackupManifest)}
. (Join-Path $PSScriptRoot 'TestProcessIdentity.ps1')
Assert-TestProcessIdentity $record @{Id=$process.Id;Path=$process.Path;StartUtc=$record.StartUtc} (Join-Path $GamePath 'Sandrock.exe')
$recordPath=Join-Path $root ('work/test-process-'+[DateTime]::UtcNow.ToString('yyyyMMddTHHmmssZ')+'.json');$record|ConvertTo-Json|Set-Content $recordPath -Encoding utf8
$record|ConvertTo-Json|Set-Content (Join-Path $root 'work/test-process-current.json') -Encoding utf8
$audit|ConvertTo-Json -Depth 4|Set-Content ($recordPath -replace '\.json$','-formal-audit.json') -Encoding utf8
"测试进程已确认 PID=$($process.Id)，记录：$recordPath；尚未确认主菜单和运行隔离。"
