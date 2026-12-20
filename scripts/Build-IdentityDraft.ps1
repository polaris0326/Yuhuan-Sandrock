param([string]$GamePath='F:\SteamLibrary\steamapps\common\My Time at Sandrock')
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$managed=Join-Path $GamePath 'Sandrock_Data/Managed'
$build=Join-Path $root 'work/build'
New-Item -ItemType Directory -Path $build -Force | Out-Null
$compiler='C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$references=@('mscorlib.dll','System.dll','System.Core.dll','netstandard.dll','Assembly-CSharp.dll','UnityEngine.dll','UnityEngine.CoreModule.dll','Pathea.Framework.dll','Pathea.DesignerConfig.dll')
$arguments=@('/nologo','/noconfig','/utf8output','/target:library','/platform:x64','/nostdlib+','/warn:4','/warnaserror+',('/out:'+(Join-Path $build 'SandrockCat.IdentityDraft.dll')))
$arguments+= $references | ForEach-Object { '/reference:'+(Join-Path $managed $_) }
$arguments+= (Join-Path $root 'src/SandrockCat.IdentityDraft/CatalogDraft.cs'),(Join-Path $root 'src/SandrockCat.IdentityDraft/CatConfigurationDraft.cs')
$inputPaths=@('scripts/Build-IdentityDraft.ps1','src/SandrockCat.IdentityDraft/CatalogDraft.cs','src/SandrockCat.IdentityDraft/CatConfigurationDraft.cs')
$sourceRecords=@($inputPaths | ForEach-Object {[pscustomobject]@{RelativePath=$_;SHA256=(Get-FileHash -LiteralPath (Join-Path $root $_)).Hash}})
$output=& $compiler @arguments 2>&1
$code=$LASTEXITCODE
Set-Content -LiteralPath (Join-Path $build 'IdentityDraft.compiler.log') -Value (@($output) -join [Environment]::NewLine) -Encoding utf8
$output | Write-Output
if($code -ne 0){throw "候选数据模块编译失败：$code"}
foreach($row in $sourceRecords){if((Get-FileHash -LiteralPath (Join-Path $root $row.RelativePath)).Hash -ne $row.SHA256){throw '构建期间源码发生变化，请重试。'}}
@{Component='IdentityDraft';ExitCode=$code;Compiler=$compiler;SourceFiles=$sourceRecords;AssemblySHA256=(Get-FileHash -LiteralPath (Join-Path $managed 'Assembly-CSharp.dll')).Hash;PluginSHA256=(Get-FileHash -LiteralPath (Join-Path $build 'SandrockCat.IdentityDraft.dll')).Hash;RuntimeTest='未运行；非自动加载插件';TimeUtc=[DateTime]::UtcNow.ToString('o')} |
    ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $build 'IdentityDraft.build-evidence.json') -Encoding utf8
'候选配置模块编译通过；不会由部署脚本安装，尚未接入游戏。'
