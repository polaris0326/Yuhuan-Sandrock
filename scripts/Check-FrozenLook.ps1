param([Parameter(Mandatory)][string]$Assembly,[Parameter(Mandatory)][string]$GamePath)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$lock=Get-Content -LiteralPath (Join-Path $root 'assets/yuhuan/approved-look.json') -Raw|ConvertFrom-Json -AsHashtable
$mapping=[ordered]@{
    'Yuhuan.Sleep.png'='portraits/sleep.png'
    'Yuhuan.Play.png'='portraits/play.png'
    'Yuhuan.Head.png'='portraits/head.png'
    'Yuhuan.Body.png'='portraits/sitting.png'
    'Yuhuan.Coat.png'='native-v1/coat.png'
    'Yuhuan.Iris.png'='native-v1/iris.png'
    'Yuhuan.Look17.bin'='native-v1/look17.bin'
}
Add-Type -Path (Join-Path $GamePath 'BepInEx/core/Mono.Cecil.dll')
$lib=[Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path -LiteralPath $Assembly).Path)
try{
    $resources=$lib.MainModule.Resources
    if($resources.Count -ne $mapping.Count -or $lock.Count -ne $mapping.Count){throw '精修资源集合已变化'}
    foreach($n in $mapping.Keys){
        $file='assets/yuhuan/'+$mapping[$n]
        $match=@($resources|Where-Object Name -CEQ $n)
        if($match.Count -ne 1 -or $match[0] -isnot [Mono.Cecil.EmbeddedResource]){throw "嵌入资源错误 $n"}
        $stream=$match[0].GetResourceStream()
        try{$hash=(Get-FileHash -InputStream $stream -Algorithm SHA256).Hash}finally{$stream.Dispose()}
        if($lock[$file] -ne $hash -or (Get-FileHash -LiteralPath (Join-Path $root $file)).Hash -ne $hash){
            throw "模型修正、贴图或立绘与冻结版本不一致 $n"
        }
    }
}finally{$lib.Dispose()}
'PASS: 7 项精修资源、冻结清单和插件内嵌内容一致。'
