$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$dir=Join-Path $root ('work/trace-test-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $dir | Out-Null
$exe=Join-Path $dir 'FrameTraceTests.exe'
& C:/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe /nologo /utf8output /optimize+ /warnaserror+ "/out:$exe" (Join-Path $root 'tests/FrameTraceTests.cs') (Join-Path $root 'src/SandrockCat.Appearance/FrameTrace.cs')
if($LASTEXITCODE){throw '逐帧测试编译失败'}
& $exe (Join-Path $dir 'trace.log')
if($LASTEXITCODE){throw '逐帧测试失败'}
& python -B -X utf8 (Join-Path $root 'scripts/check_frame_trace.py') --fixture (Join-Path $dir 'trace.log')
if($LASTEXITCODE){throw '逐帧 C# 与 Python 交叉回放失败'}
