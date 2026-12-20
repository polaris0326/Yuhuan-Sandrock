$ErrorActionPreference='Stop'
& rtk proxy python (Join-Path $PSScriptRoot '../tests/test_game_frames.py')
if($LASTEXITCODE -ne 0){throw '帧时间日志筛查测试未通过'}
& rtk proxy python -B -X utf8 (Join-Path $PSScriptRoot '../tests/test_scene_identity.py')
if($LASTEXITCODE -ne 0){throw '场景身份或时序核验失败'}
& rtk proxy python -B -X utf8 -m unittest discover -s (Join-Path $PSScriptRoot '../tests') -p test_performance_pair.py
if($LASTEXITCODE){throw '正反序测试证据核验失败'}
'PASS: 仿真日志和场景读档检查通过，未运行游戏。' 
