$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
. (Join-Path $root 'scripts/SteamLaunchGuard.ps1')
$start=[DateTimeOffset]::new([DateTime]::new(2026,12,16,0,6,52,850,[DateTimeKind]::Local))
$sample='[2026-12-16 00:06:53] [AppID 1084600] BYieldingAppLaunchIntent returned 1 pending remote operations:'
$other='[2026-12-16 00:07:37] [AppID 1084600] Currently already synced to global change number'
function Assert-Detection([string[]]$lines,[bool]$expected){
    if((Test-SandrockRemotePending $lines $start $start.AddSeconds(45)) -ne $expected){throw '云启动冲突识别误判'}
}
Assert-Detection @($sample,$other) $true
Assert-Detection @($sample.Replace('1 pending','12 pending')) $true
Assert-Detection @($sample.Replace('53]','52]')) $true
Assert-Detection @($sample.Replace('operations','operation')) $true
Assert-Detection @($sample.Replace('53]','51]')) $false
Assert-Detection @($sample.Replace('00:06','00:07')) $false
Assert-Detection @($sample.Replace('1084600','10846000')) $false
Assert-Detection @($sample.Replace('1 pending','0 pending')) $false
Assert-Detection @($other) $false
Assert-Detection @() $false
$dir=Join-Path $root ('work/cloud-test-'+[Guid]::NewGuid().ToString('N'))
Assert-SandrockCloudPaths $dir
New-Item -Path $dir -ItemType Directory|Out-Null
$samplePath=Join-Path $dir 'fixture.save'
try{
    Assert-SandrockCloudPaths $dir
    [IO.File]::WriteAllText($samplePath,'fixture')
    $blocked=$false
    try{Assert-SandrockCloudPaths $dir}catch{if($_.Exception.Message -like 'LocalLow*'){$blocked=$true}else{throw}}
    if(-not $blocked -or [IO.File]::ReadAllText($samplePath) -ne 'fixture'){throw '未备份位置保护失败'}
}finally{
    if(Test-Path -LiteralPath $samplePath){Remove-Item -LiteralPath $samplePath}
    [IO.Directory]::Delete($dir)
}
$path=Join-Path $root 'scripts/Launch-IsolatedTest.ps1'
[void][scriptblock]::Create([IO.File]::ReadAllText($path))
'PASS 10 个日志场景、3 个存档路径场景、启动脚本语法。未调用 Steam。'
