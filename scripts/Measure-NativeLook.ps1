param([Parameter(Mandatory=$true)][string]$PreviousSource)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$dir=Join-Path $root ('work/look-cost-'+[guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $dir | Out-Null
# 两版使用同一套 Unity 替身，排除旧测试和新版接口区别。
$stub=(Get-Content (Join-Path $root 'tests/NativeLookTests.cs') -Raw).Split('class NativeLookTests {',[StringSplitOptions]::None)
if($stub.Count -ne 2){throw '替身定义不唯一'}
$stub[0]|Set-Content "$dir/Stubs.cs" -Encoding utf8
$resources=@(foreach($name in 'Look17.bin','Coat.png','Iris.png'){'/resource:'+(Join-Path $root ('assets/yuhuan/native-v1/'+$name.ToLowerInvariant()))+',Yuhuan.'+$name})
$current=Join-Path $root 'src/SandrockCat.Appearance/NativeLook.cs'
foreach($group in 'previous','current'){
    $src=if($group -eq 'current'){$current}else{$PreviousSource}
    $src=(Resolve-Path -LiteralPath $src).Path
    $stubs=Join-Path $dir 'Stubs.cs'
    $cost=Join-Path $root 'tests/NativeLookCost.cs'
    $exe=Join-Path $dir "$group.exe"
    & C:/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe /nologo /optimize+ /utf8output /platform:x64 /nowarn:0649 /target:exe "/out:$exe" @resources $stubs $cost $src
    if($LASTEXITCODE){throw '对照编译失败'}
}
$rows=@(foreach($group in 'previous','current','current','previous','current','previous','previous','current'){
    $r=& "$dir/$group.exe"
    if($LASTEXITCODE){throw '对照执行失败'}
    $r|ConvertFrom-Json|Add-Member -NotePropertyName 'group' -NotePropertyValue $group -PassThru
})
$out=[ordered]@{sourceBefore=(Get-FileHash $PreviousSource).Hash;sourceAfter=(Get-FileHash $current).Hash;rows=$rows;gameAccepted=$false}
$out|ConvertTo-Json -Depth 4|Set-Content "$dir/result.json"
$rows|Format-Table
"$dir/result.json"
