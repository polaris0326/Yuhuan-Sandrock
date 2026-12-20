$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$build=Join-Path $root 'work\build'
New-Item -ItemType Directory -Path $build -Force | Out-Null
$compiler='C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $compiler /nologo /utf8output /target:exe /warnaserror+ "/out:$build\PathPolicyTests.exe" (Join-Path $root 'src\SandrockCat.Sandbox\PathPolicy.cs') (Join-Path $root 'tests\PathPolicyTests.cs')
if ($LASTEXITCODE -ne 0) { throw '路径检查程序编译失败。' }
& (Join-Path $build 'PathPolicyTests.exe') $build | Tee-Object -FilePath (Join-Path $build 'path-policy-tests.txt')
if ($LASTEXITCODE -ne 0) { throw '路径检查失败。' }
