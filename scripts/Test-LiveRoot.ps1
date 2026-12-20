$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$base=Join-Path $root ('work/guard-swap-'+[guid]::NewGuid().ToString('N'))
$parent=Join-Path $base 'state'
$target=Join-Path $base 'different'
$child=Join-Path $parent 'saves'
$src=Get-Content -Raw -LiteralPath (Join-Path $root 'src/SandrockCat.Sandbox/PathPolicy.cs')
Add-Type -TypeDefinition ($src+@'
public sealed class GuardTest {
    private readonly SandrockCat.Sandbox.PathPolicy.LiveRoot guard;
    public GuardTest(string root){guard=new SandrockCat.Sandbox.PathPolicy.LiveRoot(root);}
    public bool Valid(){return guard.ValidateOwnedRoot();}
}
'@)
foreach($place in @($child,(Join-Path $target 'saves'))){
    New-Item -ItemType Directory -Path $place |Out-Null
    [IO.File]::WriteAllText((Join-Path $place '.sandbox-owner'),'SandrockCat sandbox v1')
}
$guard=[GuardTest]::new($child)
if(!$guard.Valid()){throw '正常模拟目录未通过'}
if((Get-Item -LiteralPath $parent).FullName -cne [IO.Path]::GetFullPath((Join-Path $base 'state'))){throw '模拟目录路径异常'}
Rename-Item -LiteralPath $parent -NewName 'original'
if($guard.Valid()){throw '未发现父目录丢失'}
New-Item -ItemType Junction -Path $parent -Target $target|Out-Null
try{
    if($guard.Valid()){throw '未发现父目录被替换为重解析点'}
}finally{
    $link=Get-Item -LiteralPath $parent -Force
    if($link.LinkType -ne 'Junction' -or $link.Target -ne $target){throw '测试链接不匹配'}
    [IO.Directory]::Delete($parent,$false)
}
Rename-Item -LiteralPath (Join-Path $base 'original') -NewName 'state'
if(!$guard.Valid()){throw '未重新核验正常目录'}
'PASS: 已验证同一检查对象可识别父目录消失、连接点替换和恢复。'
