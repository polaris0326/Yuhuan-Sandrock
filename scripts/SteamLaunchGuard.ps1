# 仅报告本次启动后的明确冲突。没有匹配项不能证明云端同步成功。
function Test-SandrockRemotePending {
    param([string[]]$Lines,[DateTimeOffset]$RequestedUtc,[DateTimeOffset]$Now=[DateTimeOffset]::UtcNow)
    $lower=$RequestedUtc.LocalDateTime.ToString('yyyy-MM-dd HH:mm:ss',[Globalization.CultureInfo]::InvariantCulture)
    $upper=$Now.LocalDateTime.ToString('yyyy-MM-dd HH:mm:ss',[Globalization.CultureInfo]::InvariantCulture)
    foreach($row in $Lines){
        if($row -cmatch '^\[(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d)\]\s+\[AppID 1084600\]\s+BYieldingAppLaunchIntent returned [1-9]\d* pending remote operations?:\s*$'){
            $time=$Matches[1]
            if([string]::CompareOrdinal($time,$lower) -ge 0 -and [string]::CompareOrdinal($time,$upper) -le 0){return $true}
        }
    }
    return $false
}
function Assert-SandrockCloudPaths {
    param([string]$OtherRoot=(Join-Path $env:USERPROFILE 'AppData/LocalLow/Pathea Games/My Time at Sandrock'))
    if(Test-Path -LiteralPath $OtherRoot -ErrorAction Stop){
        $dir=Get-Item -LiteralPath $OtherRoot -Force -ErrorAction Stop
        if(-not $dir.PSIsContainer -or ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw '备用云目录类型异常。'}
        if(@(Get-ChildItem -LiteralPath $OtherRoot -Filter '*.save' -File -Force -ErrorAction Stop).Count){
            throw 'LocalLow 中存在未纳入本次 Steam 备份的存档，停止启动。'
        }
    }
}
