# 只核验进程归属；调用方仍须有本轮用户授权。本文件不启动或结束进程。
function Assert-TestProcessIdentity {
    param([Parameter(Mandatory)]$Record, [Parameter(Mandatory)]$Observed,
        [Parameter(Mandatory)][string]$ExpectedPath)
    if ($Record.Schema -ne 1 -or [int]$Record.Id -le 0) { throw '测试进程记录无效。' }
    $expected=[IO.Path]::GetFullPath($ExpectedPath)
    foreach($candidate in @($Record.Path,$Observed.Path)) {
        if ([string]::IsNullOrWhiteSpace($candidate) -or
            -not [string]::Equals([IO.Path]::GetFullPath($candidate),$expected,[StringComparison]::OrdinalIgnoreCase)) {
            throw '进程路径不是本轮指定的游戏。'
        }
    }
    if ([int]$Record.Id -ne [int]$Observed.Id) { throw '进程 PID 不匹配。' }
    # ConvertFrom-Json 可能产生 DateTime；不要先隐式转成本地格式字符串而丢失小数秒。
    $started=[DateTimeOffset]$Record.StartUtc
    $observedStart=[DateTimeOffset]$Observed.StartUtc
    $requested=[DateTimeOffset]$Record.RequestedUtc
    if ($started.UtcTicks -ne $observedStart.UtcTicks) { throw '进程启动时间变化，可能发生 PID 复用。' }
    if ($started -lt $requested) { throw '进程早于本轮启动请求，不能视为测试进程。' }
}
