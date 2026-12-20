param([Parameter(Mandatory=$true)][string]$GamePath)
$ErrorActionPreference='Stop'
& (Join-Path $PSScriptRoot 'Build-Probe.ps1') -GamePath $GamePath -Component Probe
& (Join-Path $PSScriptRoot 'Build-Probe.ps1') -GamePath $GamePath -Component Sandbox
& (Join-Path $PSScriptRoot 'Build-IdentityDraft.ps1') -GamePath $GamePath
& (Join-Path $PSScriptRoot 'Build-Probe.ps1') -GamePath $GamePath -Component Identity
& (Join-Path $PSScriptRoot 'Build-Appearance.ps1') -GamePath $GamePath -NativeOnly
& (Join-Path $PSScriptRoot 'Test-IdentityRuntime.ps1')
& (Join-Path $PSScriptRoot 'Test-GameplayWatch.ps1')
& (Join-Path $PSScriptRoot 'Test-NativeLook.ps1')
& (Join-Path $PSScriptRoot 'Test-LoadPacing.ps1')
& (Join-Path $PSScriptRoot 'Test-AppearanceMarker.ps1')
& (Join-Path $PSScriptRoot 'Test-PetPanels.ps1')
& (Join-Path $PSScriptRoot 'Test-PathPolicy.ps1')
& (Join-Path $PSScriptRoot 'Prepare-PortablePackage.ps1') -GamePath $GamePath
$root=Split-Path $PSScriptRoot -Parent
if(Test-Path -LiteralPath (Join-Path $root 'source-manifest.json')){
    @{schema=1;sourceManifestSHA256=(Get-FileHash -LiteralPath (Join-Path $root 'source-manifest.json')).Hash;completedUtc=[DateTime]::UtcNow.ToString('o');gameAssemblySHA256=(Get-FileHash -LiteralPath (Join-Path $GamePath 'Sandrock_Data/Managed/Assembly-CSharp.dll')).Hash}|ConvertTo-Json|Set-Content (Join-Path $root 'work/source-rebuild-proof.json') -Encoding utf8
}
'源码重建完成；输出仅在本目录work下，未部署或启动游戏。'
