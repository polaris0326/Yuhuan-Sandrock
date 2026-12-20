$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$sample=Join-Path $root ('work/guard-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $sample | Out-Null
$exe=Join-Path $sample 'OwnedRootBench.exe'
& C:/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe /nologo /utf8output /optimize+ /warnaserror+ "/out:$exe" (Join-Path $root 'src/SandrockCat.Sandbox/PathPolicy.cs') (Join-Path $root 'tests/OwnedRootBench.cs')
if($LASTEXITCODE){throw '目录测量程序编译失败'}
& $exe $sample | Tee-Object -FilePath (Join-Path $sample 'measure.csv')
if($LASTEXITCODE){throw '目录检查失败'}
