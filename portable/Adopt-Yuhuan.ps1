param([Parameter(Mandatory=$true)][string]$GamePath)
$ErrorActionPreference='Stop'
$game=(Resolve-Path -LiteralPath $GamePath).Path
$installed=Join-Path $game 'BepInEx/plugins/YuhuanPet'
for($item=Get-Item -LiteralPath $installed;$null -ne $item;$item=$item.Parent){if($item.Attributes -band [IO.FileAttributes]::ReparsePoint){throw '安装路径不能经过链接。'}}
if((Get-Content -LiteralPath (Join-Path $installed '.sandrockcat-owner') -Raw) -ne 'SandrockCat portable isolated v1'){throw '不是本包安装目录。'}
$running=@(Get-Process -Name Sandrock -ErrorAction SilentlyContinue)
if($running.Count -ne 1 -or $running[0].Path -ine (Join-Path $game 'Sandrock.exe')){throw '需要当前指定游戏正在运行且已载入独立档。'}
$process=$running[0]
$evidenceRoot=Join-Path $installed 'evidence'
$ready=@(Get-ChildItem -LiteralPath $evidenceRoot -Filter '*-identity-world-ready.json' -Recurse -File | ForEach-Object {
    if($_.Attributes -band [IO.FileAttributes]::ReparsePoint){throw '证据不能是链接。'}
    $event=Get-Content -LiteralPath $_.FullName -Raw|ConvertFrom-Json
    if($event.kind -eq 'identity-runtime' -and $event.phase -eq 'identity-world-ready' -and $event.processId -eq $process.Id -and ([DateTimeOffset]$event.processStartedUtc).UtcTicks -eq $process.StartTime.ToUniversalTime().Ticks){$event}
})
if(-not $ready.Count){throw '本轮独立世界尚未就绪；进入存档后再运行。'}
$event=$ready|Sort-Object { [DateTimeOffset]$_.utc } -Descending|Select-Object -First 1
$session=[Guid]::ParseExact($event.session,'N').ToString('N')
$control=Join-Path $installed 'state/control'
foreach($path in @((Join-Path $installed 'state'),$control)) {if((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint){throw '控制目录不能是链接。'}}
if((Get-Content -LiteralPath (Join-Path $control 'identity.enabled') -Raw).Trim() -ne 'SandrockCat identity experimental v1'){throw '身份模块未启用。'}
$path=Join-Path $control 'identity-command.json'
if(Test-Path -LiteralPath $path){if((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint){throw '命令文件不能是链接。'}}
$request=[ordered]@{session=$session;world=[Guid]::ParseExact($event.data.world,'N').ToString('N');requestId=[Guid]::NewGuid().ToString('N');action='recruit'}
$temporary=Join-Path $control ('command-'+$request.requestId+'.tmp')
[IO.File]::WriteAllText($temporary,($request|ConvertTo-Json -Compress))
[IO.File]::Move($temporary,$path,$true)
"已向当前独立档提交招募请求 $($request.requestId)。已有玉环时不重复招募；请查看宠物菜单和 evidence 中 recruit-completed/recruit-already-present 结果。保存仍须在游戏中正常操作。"
