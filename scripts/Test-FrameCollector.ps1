$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$dir=Join-Path $root ('work/frame-test-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $dir|Out-Null
$exe=Join-Path $dir 'FrameTest.exe'
& C:/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe /nologo /utf8output /optimize+ /warnaserror+ "/out:$exe" (Join-Path $root 'tests/FrameComparisonTests.cs') (Join-Path $root 'src/SandrockCat.Appearance/FrameComparison.cs')
if($LASTEXITCODE){throw '采样器测试编译失败'}
& $exe $dir
if($LASTEXITCODE){throw '采样器运行断言失败'}
Push-Location $root
try{
    & rtk proxy python -B -X utf8 -c 'import sys,pathlib;sys.path.insert(0,"scripts");from check_game_frames import parse;print("blocks",len(parse(pathlib.Path(sys.argv[1]).read_text(encoding="utf8"),"AB")[1]))' (Join-Path $dir 'abba.log')
    if($LASTEXITCODE){throw '采样器与日志解析不一致'}
    & rtk proxy python -B -X utf8 -c 'import sys,pathlib;sys.path.insert(0,"scripts");from check_game_frames import assess;data=assess(*[(pathlib.Path(sys.argv[1])/(g+".log")).read_text(encoding="utf8") for g in ("abba","absent","native","custom")]);assert data["screeningPassed"] and not data["gameAccepted"];print("PASS synthetic groups",data["meanDeltaMs"])' $dir
    if($LASTEXITCODE){throw '三组虚拟时钟采样与日志解析不一致'}
}finally{Pop-Location}
