$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$dir=Join-Path $root ('work/marker-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $dir | Out-Null
$exe=Join-Path $dir 'MarkerTests.exe'
& C:/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe /nologo /utf8output /optimize+ /warnaserror+ "/out:$exe" (Join-Path $root 'src/SandrockCat.Appearance/AppearanceMarker.cs') (Join-Path $root 'tests/AppearanceMarkerTests.cs')
if($LASTEXITCODE){throw '标记测试编译失败'}
& $exe $dir
if($LASTEXITCODE){throw '标记测试失败'}
