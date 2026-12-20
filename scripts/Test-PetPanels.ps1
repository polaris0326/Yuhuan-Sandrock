$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$exe=Join-Path $root 'work/build/appearance/PetPanelsTests.exe'
$files=@('src/SandrockCat.Appearance/PetPanels.cs','tests/PetPanelsTests.cs')|ForEach-Object {Join-Path $root $_}
& C:/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe /nologo /utf8output /optimize+ /target:exe /warnaserror+ /platform:x64 ('/out:'+$exe) @files
if($LASTEXITCODE){throw '派遣与技能界面模拟编译失败'}
& $exe
if($LASTEXITCODE){throw '派遣与技能界面模拟失败'}
