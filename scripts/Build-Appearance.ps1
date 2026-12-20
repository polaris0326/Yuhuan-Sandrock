param([switch]$NativeOnly,[switch]$ValidatorOnly,[switch]$OwnedOnly,[switch]$MatchedOnly,[string]$GamePath='F:/SteamLibrary/steamapps/common/My Time at Sandrock')
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$game=$GamePath
$managed=Join-Path $game 'Sandrock_Data/Managed'
$output=Join-Path $root 'work/build/appearance'
New-Item -ItemType Directory -Path $output -Force|Out-Null
$compiler='C:/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$inputPaths=@('scripts/Build-Appearance.ps1','src/Shared/RuntimeLayout.cs','work/build/SandrockCat.Identity.dll','work/build/SandrockCat.Sandbox.dll')
$inputPaths+=@('assets/yuhuan/portraits/sleep.png','assets/yuhuan/portraits/play.png','assets/yuhuan/portraits/head.png','assets/yuhuan/portraits/sitting.png')
$inputPaths+=@('assets/yuhuan/native-v1/coat.png','assets/yuhuan/native-v1/iris.png','assets/yuhuan/native-v1/look17.bin')
$nativeFiles=@('Plugin.cs','NativeLook.cs','LoadPacing.cs','FrameComparison.cs','FrameTrace.cs','PetPortraits.cs','PetPanels.cs','AppearanceMarker.cs')|ForEach-Object {'src/SandrockCat.Appearance/'+$_}
$inputPaths+=$nativeFiles
$inputPaths+=@('assets/yuhuan/approved-look.json','scripts/Check-FrozenLook.ps1')
$sourceRecords=@($inputPaths|ForEach-Object {[pscustomobject]@{RelativePath=$_;SHA256=(Get-FileHash -LiteralPath (Join-Path $root $_)).Hash}})
$common=@('/nologo','/noconfig','/utf8output','/platform:x64','/optimize+','/nostdlib+','/warn:4','/warnaserror+','/warnaserror-:1701')
$refs=@('mscorlib.dll','System.dll','System.Core.dll','Newtonsoft.Json.dll','netstandard.dll')|ForEach-Object { '/reference:'+(Join-Path $managed $_) }
if($NativeOnly -and ($MatchedOnly -or $OwnedOnly -or $ValidatorOnly)){throw 'NativeOnly不能与旧验证参数混用'}
if(!$NativeOnly){
$shared=@('src/SandrockCat.Appearance/Geometry.cs','src/SandrockCat.Appearance/AssetPackage.cs','src/SandrockCat.Appearance/RetargetPose.cs','src/SandrockCat.Appearance/ExpressionWeights.cs','src/SandrockCat.Appearance/OwnedRigDefinition.cs','src/SandrockCat.Appearance/OwnedAssetPackage.cs')|ForEach-Object {Join-Path $root $_}
$shared+=(Join-Path $root 'src/SandrockCat.Appearance/RigKinematics.cs')
$shared+=(Join-Path $root 'src/SandrockCat.Appearance/ReferenceLegSolver.cs')
$shared+=(Join-Path $root 'src/SandrockCat.Appearance/ReferencedSleepPose.cs')
$shared+=(Join-Path $root 'src/SandrockCat.Appearance/SleepCorrectionCurve.cs')
$shared+=(Join-Path $root 'src/SandrockCat.Appearance/StrandContact.cs')
$shared+=(Join-Path $root 'src/SandrockCat.Appearance/MatchedMotionData.cs')
$shared+=(Join-Path $root 'src/SandrockCat.Appearance/MatchedPoseSolver.cs')
$shared+=(Join-Path $root 'src/SandrockCat.Appearance/BlendSkinCache.cs')
$shared+=(Join-Path $root 'src/SandrockCat.Appearance/SkinClearance.cs')
$shared+=(Join-Path $root 'src/SandrockCat.Appearance/ContactPartition.cs')
$shared+=(Join-Path $root 'src/SandrockCat.Appearance/ContactSelection.cs')
$shared+=(Join-Path $root 'src/SandrockCat.Appearance/SeatedForeleg.cs')
$shared+=('/resource:'+(Join-Path $root 'assets/yuhuan/portraits/foreleg.bin')+',Yuhuan.Foreleg.bin')
$shared+=(Join-Path $root 'src/SandrockCat.Appearance/PoseJob.cs')
$shared+=(Join-Path $root 'src/SandrockCat.Appearance/AlphaCoverage.cs')
$shared+=(Join-Path $root 'src/SandrockCat.Appearance/ExactInputCache.cs')
$shared+=(Join-Path $root 'src/Shared/RuntimeLayout.cs')
$shared+=(@('FootContact.cs','SleepPose.cs','TailContact.cs','MotionCorrectionPipeline.cs')|ForEach-Object {Join-Path $root ('src/SandrockCat.Appearance/'+$_)})
& $compiler @common @refs '/target:exe' ('/out:'+(Join-Path $output 'ValidateAppearance.exe')) @shared (Join-Path $root 'src/SandrockCat.Appearance/ValidateMain.cs')
if($LASTEXITCODE -ne 0){throw '外观资产校验器编译失败'}
# 仅本项目工作目录内运行校验器；游戏依赖不进入交付包。
Copy-Item -LiteralPath (Join-Path $managed 'Newtonsoft.Json.dll') -Destination (Join-Path $output 'Newtonsoft.Json.dll') -Force
if(-not $OwnedOnly -and -not $MatchedOnly){
    & (Join-Path $output 'ValidateAppearance.exe') (Join-Path $root 'assets/yuhuan/export/runtime08')
    if($LASTEXITCODE -ne 0){throw '外观资产校验失败'}
}
& $compiler @common @refs '/target:exe' ('/out:'+(Join-Path $output 'ValidateOwnedAppearance.exe')) @shared (Join-Path $root 'src/SandrockCat.Appearance/ValidateOwnedMain.cs')
if($LASTEXITCODE -ne 0){throw '独立骨架资产校验器编译失败'}
if($MatchedOnly){
    & (Join-Path $output 'ValidateOwnedAppearance.exe') (Join-Path $root 'assets/yuhuan/export/matched376') --matched-v3
}else{
    & (Join-Path $output 'ValidateOwnedAppearance.exe') (Join-Path $root 'assets/yuhuan/export/owned337')
}
if($LASTEXITCODE -ne 0){throw '独立骨架资产校验失败'}
}
if(-not $ValidatorOnly){
    $pluginRefs=$refs+(@('UnityEngine.dll','UnityEngine.CoreModule.dll','UnityEngine.ImageConversionModule.dll','UnityEngine.AnimationModule.dll','Assembly-CSharp.dll','Pathea.Framework.dll','Pathea.DesignerConfig.dll')|ForEach-Object {'/reference:'+(Join-Path $managed $_)})
    $pluginRefs+=('/reference:'+(Join-Path $game 'BepInEx/core/BepInEx.dll'))
    $pluginRefs+=('/reference:'+(Join-Path $root 'work/build/SandrockCat.Identity.dll')),('/reference:'+(Join-Path $root 'work/build/SandrockCat.Sandbox.dll'))
    $pluginRefs+=('/reference:'+(Join-Path $game 'BepInEx/core/0Harmony.dll')),('/reference:'+(Join-Path $managed 'UnityEngine.UI.dll'))
    $pluginRefs+=('/reference:'+(Join-Path $managed 'Unity.TextMeshPro.dll')),('/reference:'+(Join-Path $managed 'UnityEngine.UIModule.dll'))
    $pluginRefs+=('/resource:'+(Join-Path $root 'assets/yuhuan/portraits/sleep.png')+',Yuhuan.Sleep.png'),('/resource:'+(Join-Path $root 'assets/yuhuan/portraits/play.png')+',Yuhuan.Play.png'),('/resource:'+(Join-Path $root 'assets/yuhuan/portraits/head.png')+',Yuhuan.Head.png'),('/resource:'+(Join-Path $root 'assets/yuhuan/portraits/sitting.png')+',Yuhuan.Body.png')
    $pluginRefs+=('/resource:'+(Join-Path $root 'assets/yuhuan/native-v1/coat.png')+',Yuhuan.Coat.png'),('/resource:'+(Join-Path $root 'assets/yuhuan/native-v1/iris.png')+',Yuhuan.Iris.png')
    $pluginRefs+=('/resource:'+(Join-Path $root 'assets/yuhuan/native-v1/look17.bin')+',Yuhuan.Look17.bin')
    $nativeSources=@($nativeFiles+'src/Shared/RuntimeLayout.cs' |ForEach-Object {Join-Path $root $_})
    & $compiler @common @pluginRefs '/target:library' ('/out:'+(Join-Path $output 'SandrockCat.Appearance.dll')) @nativeSources
    if($LASTEXITCODE -ne 0){throw '外观插件编译失败'}
    & (Join-Path $PSScriptRoot 'Check-FrozenLook.ps1') -GamePath $game -Assembly (Join-Path $output 'SandrockCat.Appearance.dll')
    foreach($row in $sourceRecords){if((Get-FileHash -LiteralPath (Join-Path $root $row.RelativePath)).Hash -ne $row.SHA256){throw '编译期间源码或引用发生变化。'}}
    @{Component='Appearance';ExitCode=0;SourceFiles=$sourceRecords;AssemblySHA256=(Get-FileHash -LiteralPath (Join-Path $managed 'Assembly-CSharp.dll')).Hash;PluginSHA256=(Get-FileHash -LiteralPath (Join-Path $output 'SandrockCat.Appearance.dll')).Hash;RuntimeTest='未运行';TimeUtc=[DateTime]::UtcNow.ToString('o')}|ConvertTo-Json -Depth 5|Set-Content -LiteralPath (Join-Path $root 'work/build/Appearance.build-evidence.json') -Encoding utf8
}
Write-Output 'PASS: 后台编译/资产校验；未部署、未运行游戏。'
