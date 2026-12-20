$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$exe=Join-Path $root 'work/build/appearance/NativeLookTests.exe'
$files=@('src/SandrockCat.Appearance/NativeLook.cs','tests/NativeLookTests.cs')|ForEach-Object {Join-Path $root $_}
$data=@(('/resource:'+(Join-Path $root 'assets/yuhuan/native-v1/look17.bin')+',Yuhuan.Look17.bin'),('/resource:'+(Join-Path $root 'assets/yuhuan/native-v1/coat.png')+',Yuhuan.Coat.png'),('/resource:'+(Join-Path $root 'assets/yuhuan/native-v1/iris.png')+',Yuhuan.Iris.png'))
& C:/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe /nologo /utf8output /optimize+ /target:exe /warnaserror+ /platform:x64 ('/out:'+$exe) @data @files
if($LASTEXITCODE){throw '原生外观模拟编译失败'}
& $exe
if($LASTEXITCODE){throw '原生外观模拟未通过'}
