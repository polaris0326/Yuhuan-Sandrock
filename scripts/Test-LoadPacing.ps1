$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$build=Join-Path $root 'work/build'
New-Item -ItemType Directory -Path $build -Force|Out-Null
$exe=Join-Path $build 'LoadPacingTests.exe'
& C:/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe /nologo /utf8output /optimize+ /warnaserror+ "/out:$exe" (Join-Path $root 'tests/LoadPacingTests.cs') (Join-Path $root 'src/SandrockCat.Appearance/LoadPacing.cs')
if($LASTEXITCODE){throw '加载策略编译失败'}
& $exe
if($LASTEXITCODE){throw '加载策略断言失败'}
