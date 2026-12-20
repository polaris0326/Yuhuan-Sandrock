param([string]$GamePath = 'F:\SteamLibrary\steamapps\common\My Time at Sandrock', [ValidateSet('Probe','Sandbox','Identity')][string]$Component = 'Probe')
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
$managed = Join-Path $GamePath 'Sandrock_Data\Managed'
$core = Join-Path $GamePath 'BepInEx\core'
$compiler = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$build = Join-Path $projectRoot 'work\build'
New-Item -ItemType Directory -Path $build -Force | Out-Null
$hash = (Get-FileHash -LiteralPath (Join-Path $managed 'Assembly-CSharp.dll') -Algorithm SHA256).Hash
$source = Get-Content -LiteralPath (Join-Path $projectRoot "src\SandrockCat.$Component\Plugin.cs") -Raw
$source.Replace('GAME_HASH', $hash) | Set-Content -LiteralPath (Join-Path $build "$Component.Plugin.cs") -Encoding utf8
$refs = @('mscorlib.dll','System.dll','System.Core.dll','Assembly-CSharp.dll','UnityEngine.dll','UnityEngine.CoreModule.dll','Pathea.Framework.dll','Pathea.DesignerConfig.dll','Pathea.Platform.dll','Newtonsoft.Json.dll','netstandard.dll') | ForEach-Object { Join-Path $managed $_ }
$refs += @('BepInEx.dll','0Harmony.dll') | ForEach-Object { Join-Path $core $_ }
if ($Component -eq 'Sandbox') { $refs += @('com.rlabrecque.steamworks.net.dll','UnityEngine.IMGUIModule.dll','UnityEngine.TextRenderingModule.dll') | ForEach-Object {Join-Path $managed $_} }
if ($Component -eq 'Identity') { $refs += (Join-Path $build 'SandrockCat.Sandbox.dll'),(Join-Path $build 'SandrockCat.IdentityDraft.dll'),(Join-Path $managed 'UnityEngine.InputLegacyModule.dll') }
foreach ($ref in $refs) { if (-not (Test-Path -LiteralPath $ref)) { throw "缺少引用：$ref" } }
# 游戏自带 Newtonsoft.Json 引用 netstandard 2.0，游戏实际提供 2.1 facade。
# 保留 CS1701 警告供审阅，其他警告仍视为错误；运行兼容性尚待游戏验证。
$argsList = @('/nologo','/noconfig','/utf8output','/target:library','/platform:x64','/optimize+','/nostdlib+','/warn:4','/warnaserror+','/warnaserror-:1701',('/out:' + (Join-Path $build "SandrockCat.$Component.dll")))
$argsList += $refs | ForEach-Object { '/reference:' + $_ }
$argsList += Join-Path $build "$Component.Plugin.cs"
if($Component -in @('Sandbox','Identity')){$argsList += Join-Path $projectRoot 'src/Shared/RuntimeLayout.cs'}
if ($Component -eq 'Probe') { $argsList += Join-Path $projectRoot 'src\SandrockCat.Probe\ArchiveReadScope.cs' }
if ($Component -eq 'Probe') { $argsList += Join-Path $projectRoot 'src/SandrockCat.Probe/GameplayWatch.cs' }
if ($Component -eq 'Probe') { $argsList += Join-Path $projectRoot 'src\SandrockCat.Probe\PatchDiagnostics.cs' }
if ($Component -eq 'Probe') { $argsList += Join-Path $projectRoot 'src\SandrockCat.Probe\ProcessPatchLifetime.cs' }
if ($Component -eq 'Sandbox') { $argsList += Join-Path $projectRoot 'src\SandrockCat.Sandbox\PathPolicy.cs' }
if ($Component -eq 'Sandbox') { $argsList += Join-Path $projectRoot 'src\SandrockCat.Sandbox\IoJournal.cs' }
if ($Component -eq 'Identity') { $argsList += Join-Path $projectRoot 'src\SandrockCat.Identity\IdentityPolicy.cs' }
if ($Component -eq 'Identity') { $argsList += Join-Path $projectRoot 'src/SandrockCat.Identity/CatProfile.cs' }
if ($Component -eq 'Sandbox') { $argsList += Join-Path $projectRoot 'src/SandrockCat.Sandbox/SandboxNotice.cs' }
$inputPaths=@('scripts/Build-Probe.ps1',"src/SandrockCat.$Component/Plugin.cs")
if($Component -in @('Sandbox','Identity')){$inputPaths+='src/Shared/RuntimeLayout.cs'}
if($Component -eq 'Probe'){$inputPaths+='src/SandrockCat.Probe/ArchiveReadScope.cs'}
if($Component -eq 'Probe'){$inputPaths+='src/SandrockCat.Probe/GameplayWatch.cs'}
if($Component -eq 'Sandbox'){$inputPaths+='src/SandrockCat.Sandbox/PathPolicy.cs'}
if($Component -eq 'Probe'){$inputPaths+='src/SandrockCat.Probe/PatchDiagnostics.cs'}
if($Component -eq 'Probe'){$inputPaths+='src/SandrockCat.Probe/ProcessPatchLifetime.cs'}
if($Component -eq 'Sandbox'){$inputPaths+='src/SandrockCat.Sandbox/IoJournal.cs'}
if($Component -eq 'Identity'){$inputPaths+='src/SandrockCat.Identity/IdentityPolicy.cs'; $inputPaths+='work/build/SandrockCat.Sandbox.dll'; $inputPaths+='work/build/SandrockCat.IdentityDraft.dll'}
if($Component -eq 'Identity'){$inputPaths+='src/SandrockCat.Identity/CatProfile.cs'}
if($Component -eq 'Sandbox'){$inputPaths+='src/SandrockCat.Sandbox/SandboxNotice.cs'}
$sourceRecords=@($inputPaths | ForEach-Object { [pscustomobject]@{RelativePath=$_;SHA256=(Get-FileHash -LiteralPath (Join-Path $projectRoot $_)).Hash} })
$output = & $compiler @argsList 2>&1
$code = $LASTEXITCODE
Set-Content -LiteralPath (Join-Path $build "$Component.compiler.log") -Value (@($output) -join [Environment]::NewLine) -Encoding utf8
$output | Write-Output
if ($code -ne 0) { throw "编译失败，退出码 $code" }
foreach($row in $sourceRecords){if((Get-FileHash -LiteralPath (Join-Path $projectRoot $row.RelativePath)).Hash -ne $row.SHA256){throw '构建期间源码发生变化，请重试。'}}
[pscustomobject]@{ Component=$Component; AssemblySHA256=$hash; Compiler=$compiler; ExitCode=$code; SourceFiles=$sourceRecords; PluginSHA256=(Get-FileHash -LiteralPath (Join-Path $build "SandrockCat.$Component.dll")).Hash; RuntimeTest='未运行'; TimeUtc=[DateTime]::UtcNow.ToString('o') } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $build "$Component.build-evidence.json") -Encoding utf8
Write-Output '编译通过（不代表游戏运行或独立猫持久化通过）。'
