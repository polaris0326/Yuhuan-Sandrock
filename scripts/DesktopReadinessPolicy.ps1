function Get-DesktopReadinessDecision {
    param([Parameter(Mandatory)][object]$Snapshot)
    # 仅解释只读观察。Ready不是用户许可，也不保证下一帧焦点不会变化。
    $reason=if($Snapshot.IdentityMatched -ne $true){'process-identity-mismatch'}
    elseif($Snapshot.SameSession -ne $true){'different-session'}
    elseif($Snapshot.WindowPresent -ne $true){'window-missing'}
    elseif($Snapshot.Responding -ne $true){'not-responding'}
    elseif($Snapshot.Visible -ne $true){'window-not-visible'}
    elseif($Snapshot.Minimized -ne $false){'window-minimized-or-unknown'}
    elseif($Snapshot.Cloaked -ne $false){'desktop-cloaked-or-unknown'}
    elseif($Snapshot.ForegroundMatched -ne $true){'manual-foreground-needed'}
    else{'ready-at-observation'}
    [pscustomobject]@{Ready=($reason -eq 'ready-at-observation');Reason=$reason;GrantsControlPermission=$false;InputSent=$false;ForegroundChanged=$false}
}
