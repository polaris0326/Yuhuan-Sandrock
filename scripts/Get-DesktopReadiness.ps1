param([Parameter(Mandatory)][string]$ProcessRecord,[string]$OutputPath='')
$ErrorActionPreference='Stop';. (Join-Path $PSScriptRoot 'DesktopReadinessPolicy.ps1')
if($OutputPath){
    $destination=[IO.Path]::GetFullPath($OutputPath);$project=Split-Path $PSScriptRoot -Parent
    $allowed=@('work','outputs')|Where-Object {$destination.StartsWith((Join-Path $project $_)+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)}
    if(-not $allowed){throw '诊断报告只允许写入本项目work或outputs目录。'}
    for($entry=Get-Item -LiteralPath (Split-Path $destination -Parent);$null -ne $entry;$entry=$entry.Parent){if($entry.Attributes -band [IO.FileAttributes]::ReparsePoint){throw '诊断报告路径不能经过链接。'}}
    if(Test-Path -LiteralPath $destination){if((Get-Item -LiteralPath $destination).Attributes -band [IO.FileAttributes]::ReparsePoint){throw '诊断报告不能覆盖链接。'}}
}
$record=Get-Content -LiteralPath $ProcessRecord -Raw|ConvertFrom-Json
$process=Get-Process -Id $record.Id -ErrorAction SilentlyContinue
$snapshot=[ordered]@{Utc=[DateTime]::UtcNow.ToString('o');ProcessId=$record.Id;IdentityMatched=$false;SameSession=$false;WindowPresent=$false;Responding=$false;Visible=$null;Minimized=$null;Cloaked=$null;ForegroundMatched=$null}
if($process -and $process.Path -ieq $record.Path -and $process.ProcessName -ieq 'Sandrock' -and $process.StartTime.ToUniversalTime().Ticks -eq ([DateTimeOffset]$record.StartUtc).UtcTicks){
    $snapshot.IdentityMatched=$true;$snapshot.SameSession=$process.SessionId -eq [Diagnostics.Process]::GetCurrentProcess().SessionId
    $snapshot.Responding=$process.Responding;$handle=$process.MainWindowHandle
    if($snapshot.SameSession -and $handle -ne [IntPtr]::Zero){
        # 全部为查询API：没有SetForegroundWindow、ShowWindow、SendInput或截图。
        if(-not ('Yuhuan.ReadOnlyWindowState' -as [type])){Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
namespace Yuhuan { public static class ReadOnlyWindowState {
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
 [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
 [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
 [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h,int a,out int v,int size);
}}
'@}
        $snapshot.WindowPresent=[Yuhuan.ReadOnlyWindowState]::IsWindow($handle)
        $snapshot.Visible=[Yuhuan.ReadOnlyWindowState]::IsWindowVisible($handle)
        $snapshot.Minimized=[Yuhuan.ReadOnlyWindowState]::IsIconic($handle)
        $cloak=0;$status=[Yuhuan.ReadOnlyWindowState]::DwmGetWindowAttribute($handle,14,[ref]$cloak,4)
        if($status -eq 0){$snapshot.Cloaked=$cloak -ne 0}
        $snapshot.ForegroundMatched=[Yuhuan.ReadOnlyWindowState]::GetForegroundWindow() -eq $handle
    }
}
$result=[ordered]@{schema=1;observation=$snapshot;decision=Get-DesktopReadinessDecision ([pscustomobject]$snapshot)}
if($OutputPath){$result|ConvertTo-Json -Depth 4|Set-Content -LiteralPath $OutputPath -Encoding utf8}
$result|ConvertTo-Json -Depth 4
