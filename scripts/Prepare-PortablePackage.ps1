param([string]$GamePath='F:/SteamLibrary/steamapps/common/My Time at Sandrock')
$ErrorActionPreference='Stop';$root=Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'BuildEvidence.ps1')
$gameHash=(Get-FileHash -LiteralPath (Join-Path $GamePath 'Sandrock_Data/Managed/Assembly-CSharp.dll')).Hash
foreach($component in @('Probe','Sandbox','IdentityDraft','Identity','Appearance')){$proof=Assert-CurrentBuild $root $component;if($proof.AssemblySHA256 -ne $gameHash){throw '构建游戏版本不一致。'}}
& (Join-Path $PSScriptRoot 'Check-FrozenLook.ps1') -GamePath $GamePath -Assembly (Join-Path $root 'work/build/appearance/SandrockCat.Appearance.dll') | Out-Null
# 只允许用已检查过的接口生成本版清单，防止重建时误把另一版本标为已支持。
if($gameHash -ne 'CCE9397068061EF72D8F28B289EF7F63DBB1589E80EF681250CDA0D71A884826'){throw '尚未核对本游戏版本，不能生成隔离包。'}
$platformHashes=@{
    'Pathea.Platform.dll'='A1779C5185C1B3CA5696C5E0384D1093692E57EB3CB52DFE5632DB1C00AA1240'
    'com.rlabrecque.steamworks.net.dll'='8DA1282698E4FDFEAA11E23241658CFDCB4981A0FBB94AB678F8A893F4AABAF8'
}
foreach($file in $platformHashes.Keys){
    if((Get-FileHash -LiteralPath (Join-Path $GamePath "Sandrock_Data/Managed/$file")).Hash -ne $platformHashes[$file]){throw "存档隔离接口未核验 $file"}
}
$stage=Join-Path $root ('work/portable-'+[DateTime]::UtcNow.ToString('yyyyMMddTHHmmssZ'));$payload=Join-Path $stage 'payload'
New-Item -ItemType Directory -Path $payload | Out-Null
foreach($name in @('Probe','Sandbox','IdentityDraft','Identity')){[IO.File]::Copy((Join-Path $root "work/build/SandrockCat.$name.dll"),(Join-Path $payload "SandrockCat.$name.dll"),$false)}
[IO.File]::Copy((Join-Path $root 'work/build/appearance/SandrockCat.Appearance.dll'),(Join-Path $payload 'SandrockCat.Appearance.dll'),$false)
foreach($name in @('Install.ps1','Uninstall.ps1','Adopt-Yuhuan.ps1','Manage-Yuhuan.ps1','Yuhuan.cmd','cat-profile.json','使用说明.md')){[IO.File]::Copy((Join-Path $root ('portable/'+$name)),(Join-Path $stage $name),$false)}
$rows=@(Get-ChildItem -LiteralPath $payload -File -Recurse|ForEach-Object {@{path=[IO.Path]::GetRelativePath($payload,$_.FullName);bytes=$_.Length;sha256=(Get-FileHash -LiteralPath $_.FullName).Hash}})
$extras=@(foreach($name in 'Install.ps1','Uninstall.ps1','Adopt-Yuhuan.ps1','Manage-Yuhuan.ps1','Yuhuan.cmd','cat-profile.json','使用说明.md'){
    @{path=$name;sha256=(Get-FileHash -LiteralPath (Join-Path $stage $name)).Hash}
})
@{schema=1;product='SandrockCat portable isolated v1';version='0.8.26-native-preview';appearanceContract='native-paced-v26';gameAssemblySHA256=$gameHash;isolationLibraries=$platformHashes;validationStatus='offline-only-pending-game-performance-and-art';files=$rows;extras=$extras}|ConvertTo-Json -Depth 5|Set-Content -LiteralPath (Join-Path $stage 'package.json') -Encoding utf8
@{schema=1;directory=$stage;createdUtc=[DateTime]::UtcNow.ToString('o');gameStarted=$false}|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $root 'work/portable-current.json') -Encoding utf8
$stage
