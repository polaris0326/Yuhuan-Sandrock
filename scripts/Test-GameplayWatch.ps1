$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$build=Join-Path $root 'work/build'
New-Item -ItemType Directory -Path $build -Force | Out-Null
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' /nologo /optimize+ /target:exe "/out:$build/WatchTests.exe" (Join-Path $root 'src/SandrockCat.Probe/GameplayWatch.cs') (Join-Path $root 'tests/GameplayWatchTests.cs')
if($LASTEXITCODE){throw '宠物变化检查编译失败'}
& "$build/WatchTests.exe"
if($LASTEXITCODE){throw '宠物变化检查失败'}
