$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$build=Join-Path $root 'work/build'
New-Item -ItemType Directory -Path $build -Force|Out-Null
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' /nologo /utf8output /target:exe /warn:4 "/out:$build/IdentityRuntimeTests.exe" (Join-Path $root 'src/SandrockCat.Identity/IdentityPolicy.cs') (Join-Path $root 'src/SandrockCat.Identity/CatProfile.cs') (Join-Path $root 'tests/IdentityRuntimeTests.cs')
if($LASTEXITCODE -ne 0){throw '身份运行策略测试编译失败'}
& (Join-Path $build 'IdentityRuntimeTests.exe') | Tee-Object -FilePath (Join-Path $build 'identity-runtime-tests.txt')
if($LASTEXITCODE -ne 0){throw '身份运行策略测试失败'}
