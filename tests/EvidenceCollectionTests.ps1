$ErrorActionPreference='Stop';$root=Split-Path $PSScriptRoot -Parent
$fixture=Join-Path $root ('work/evidence-test-'+[Guid]::NewGuid().ToString('N'))
$game=Join-Path $fixture '游戏路径';$source=Join-Path $game 'BepInEx/plugins/YuhuanPet/evidence/session-test'
New-Item -ItemType Directory -Path $source -Force|Out-Null
$event=@{kind='pet-probe';schema=3;session='test';sequence=1;processId=123;utc='2026-12-11T00:00:01Z';phase='probe-loaded'}
$file=Join-Path $source '0001-probe-loaded.json';$event|ConvertTo-Json|Set-Content $file -Encoding utf8
$before=(Get-FileHash $file).Hash
$destination=Join-Path $fixture 'collected'
& (Join-Path $root 'scripts/Collect-TestEvidence.ps1') -GamePath $game -StartedUtc '2026-12-11T00:00:00Z' -OutputDirectory $destination|Out-Null
if((Get-FileHash (Join-Path $destination 'session-test/0001-probe-loaded.json')).Hash -ne $before -or (Get-FileHash $file).Hash -ne $before){throw '证据复制不一致或修改源文件'}
$proof=Get-Content (Join-Path $destination 'collection.json') -Raw|ConvertFrom-Json
if($proof.sessions[0].Files -ne 1 -or $proof.source -ne (Split-Path $source -Parent)){throw '归档清单不匹配'}
$rejected=$false
try{& (Join-Path $root 'scripts/Collect-TestEvidence.ps1') -GamePath $game -StartedUtc '2026-12-11T00:00:00Z' -OutputDirectory $destination|Out-Null}catch{if($_ -notlike '*已存在*'){throw};$rejected=$true}
if(-not $rejected){throw '不得静默覆盖或混合旧证据目录'}
$empty=Join-Path $fixture 'future'
& (Join-Path $root 'scripts/Collect-TestEvidence.ps1') -GamePath $game -StartedUtc '2026-12-12T00:00:00Z' -OutputDirectory $empty|Out-Null
if(@((Get-Content (Join-Path $empty 'collection.json') -Raw|ConvertFrom-Json).sessions).Count){throw '起点前的旧证据混入当前轮次'}
$outside=Join-Path $root 'outputs/evidence-test-must-not-create'
$rejected=$false
try{& (Join-Path $root 'scripts/Collect-TestEvidence.ps1') -GamePath $game -StartedUtc '2026-12-11T00:00:00Z' -OutputDirectory $outside|Out-Null}catch{if($_ -notlike '*work子目录*'){throw};$rejected=$true}
if(-not $rejected -or (Test-Path $outside)){throw '归档越过允许目录'}
@{passed=4;sourceModified=$false;gameStarted=$false;fixture=$fixture}|ConvertTo-Json|Set-Content (Join-Path $root 'outputs/证据归档测试-20261211.json')
'PASS: 4项可移植证据归档测试，未接触正式存档。'
