$ErrorActionPreference='Stop';$root=Split-Path $PSScriptRoot -Parent
. (Join-Path $root 'scripts/DesktopReadinessPolicy.ps1')
$baseline=@{IdentityMatched=$true;SameSession=$true;WindowPresent=$true;Responding=$true;Visible=$true;Minimized=$false;Cloaked=$false;ForegroundMatched=$true}
$cases=@(
    @{Field='IdentityMatched';Value=$false;Reason='process-identity-mismatch'},
    @{Field='SameSession';Value=$false;Reason='different-session'},
    @{Field='WindowPresent';Value=$false;Reason='window-missing'},
    @{Field='Responding';Value=$false;Reason='not-responding'},
    @{Field='Visible';Value=$false;Reason='window-not-visible'},
    @{Field='Minimized';Value=$true;Reason='window-minimized-or-unknown'},
    @{Field='Cloaked';Value=$true;Reason='desktop-cloaked-or-unknown'},
    @{Field='Cloaked';Value=$null;Reason='desktop-cloaked-or-unknown'},
    @{Field='ForegroundMatched';Value=$false;Reason='manual-foreground-needed'},
    @{Field='ForegroundMatched';Value=$null;Reason='manual-foreground-needed'}
)
foreach($case in $cases){$sample=$baseline.Clone();$sample[$case.Field]=$case.Value;$decision=Get-DesktopReadinessDecision ([pscustomobject]$sample);if($decision.Ready -or $decision.Reason -ne $case.Reason){throw "错误放行或错误原因：$($case.Field)"}}
$ready=Get-DesktopReadinessDecision ([pscustomobject]$baseline)
if(-not $ready.Ready -or $ready.GrantsControlPermission -or $ready.InputSent -or $ready.ForegroundChanged){throw '观察状态被误当成控制许可或输入结果'}
$empty=Get-DesktopReadinessDecision ([pscustomobject]@{})
if($empty.Ready){throw '缺少数据时不得放行'}
# 校验查询实现的原生API白名单，避免后续加入抢焦点或输入调用。
$script=Get-Content (Join-Path $root 'scripts/Get-DesktopReadiness.ps1') -Raw
$declared=[regex]::Matches($script,'extern\s+(?:IntPtr|bool|int)\s+(\w+)')|ForEach-Object {$_.Groups[1].Value}
$allowed=@('GetForegroundWindow','IsWindow','IsWindowVisible','IsIconic','DwmGetWindowAttribute')
if($declared.Count -ne 5 -or @($declared|Where-Object {$_ -notin $allowed}).Count){throw '出现非只读窗口API'}
@{schema=1;passed=13;nativeWindowCallsExecuted=$false;liveForegroundFixVerified=$false}|ConvertTo-Json|Set-Content (Join-Path $root 'outputs/前台就绪策略测试-20261211.json') -Encoding utf8
'PASS: 13项只读就绪判断/查询API边界检查；不是实机焦点修复证明。'
