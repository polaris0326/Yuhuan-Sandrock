using System;
using System.IO;
using SandrockCat.Sandbox;

public static class PathPolicyTests
{
    private static int count;
    private static void Match(PathPolicy.LiveRoot live,string root,bool expected){
        bool poll=false,strict=false;
        try{poll=live.ValidateOwnedRoot();}catch(IOException){}
        try{strict=PathPolicy.ValidateOwnedRoot(root)==root;}catch(IOException){}catch(InvalidOperationException){}
        if(poll!=expected||strict!=expected)throw new Exception("轮询与完整检查不符 "+count);
        count++;
    }
    public static int Main(string[] args)
    {
        string root = PathPolicy.ValidateRoot(args[0]);
        string isolated=Directory.CreateDirectory(Path.Combine(root,"fixture-"+Guid.NewGuid().ToString("N"))).FullName;
        string marker=Path.Combine(isolated,".sandbox-owner");
        var live=new PathPolicy.LiveRoot(isolated);
        foreach(string content in new[]{null,"outdated",new string('x',129)}){
            if(content!=null)File.WriteAllText(marker,content);
            Match(live,isolated,false);
            try {PathPolicy.ValidateOwnedRoot(isolated);}
            catch(InvalidOperationException){count++;continue;}
            throw new Exception("错误目录标记未拦截");
        }
        File.WriteAllText(marker,"SandrockCat sandbox v1");
        if(PathPolicy.ValidateOwnedRoot(isolated)!=isolated)throw new Exception("正确目录未通过");
        Match(live,isolated,true);
        using(File.Open(marker,FileMode.Open,FileAccess.ReadWrite,FileShare.None))Match(live,isolated,false);
        Match(live,isolated,true);
        foreach(string bad in new[]{"SandrockCat sandbox v2","SandrockCat sandbox v1\0","","SandrockCat sandbox v1".PadRight(129)}){
            File.WriteAllText(marker,bad);Match(live,isolated,false);
        }
        File.WriteAllText(marker,"SandrockCat sandbox v1".PadRight(128));Match(live,isolated,true);
        File.WriteAllText(marker,"SandrockCat sandbox v1\n",System.Text.Encoding.Unicode);Match(live,isolated,true);
        File.Delete(marker);Match(live,isolated,false);
        Directory.CreateDirectory(marker);Match(live,isolated,false);
        Directory.Delete(marker);Directory.Delete(isolated);Match(live,isolated,false);
        Directory.CreateDirectory(isolated);File.WriteAllText(marker,"SandrockCat sandbox v1");Match(live,isolated,true);
        count++;
        foreach(string name in new[]{".sandbox-owner",".SANDBOX-OWNER","CON .save","COM¹.save","LPT².txt","CONOUT$.save"}){
            try {PathPolicy.ValidateLeaf(root,name);}
            catch(InvalidOperationException){count++;continue;}
            throw new Exception("不应接受保留名称 "+name);
        }
        foreach (string invalid in new[] { "..", ".", "../formal.save", "..\\formal.save", "C:\\formal.save", "\\\\server\\share", "x.save:stream", "CON.save", "COM1.save", "LPT9", "file.", "file ", "a/b", "a\\b", "", " " })
        {
            bool rejected = false;
            try { PathPolicy.ValidateLeaf(root, invalid); } catch (InvalidOperationException) { rejected = true; }
            if (!rejected) throw new Exception("应拒绝：" + invalid);
            count++;
        }
        foreach (string valid in new[] { "测试猫.save", "0_1Y2M20D.save", "KeyBind.cfg" })
        {
            if (PathPolicy.ValidateLeaf(root, valid) != valid) throw new Exception("有效文件名被改变。");
            count++;
        }
        foreach (string invalid in new[] { "../*.save", "C:*.save", "a\\*", "", "a\0b" })
        {
            bool rejected=false;
            try { PathPolicy.ValidateFilter(invalid); } catch (InvalidOperationException) { rejected=true; }
            if (!rejected) throw new Exception("应拒绝过滤器。");
            count++;
        }
        PathPolicy.ValidateFilter("*.save"); count++;
        Console.WriteLine("PASS: " + count + " 项路径边界检查；未加载或运行游戏程序集。");
        return 0;
    }
}
