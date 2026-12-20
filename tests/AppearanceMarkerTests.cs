using System;
using System.IO;
using System.Text;
using SandrockCat.Appearance;

class AppearanceMarkerTests
{
    const string Value="SandrockCat appearance native lean v11";
    static int count;
    static void Check(string path,bool expected){
        ++count;
        if(AppearanceMarker.Enabled(path)!=expected)throw new Exception("标记检查失败 "+count);
    }
    public static void Main(string[] args){
        string path=Path.Combine(args[0],"sample.enabled");
        Check(path,false);
        File.WriteAllText(path,Value);Check(path,true);
        using(var f=File.Open(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None))Check(path,false);
        Check(path,true);
        for(int i=0;i<Value.Length;i++){
            var bytes=Encoding.ASCII.GetBytes(Value);
            bytes[i]^=1;File.WriteAllBytes(path,bytes);Check(path,false);
        }
        File.WriteAllText(path,Value+"\n",Encoding.UTF8);Check(path,true);
        File.WriteAllText(path,Value,Encoding.Unicode);Check(path,true);
        File.WriteAllText(path,Value.PadRight(127));Check(path,true);
        File.WriteAllText(path,Value.PadRight(128));Check(path,false);
        File.WriteAllText(path,Value+"\0");Check(path,false);
        File.WriteAllText(path,"");Check(path,false);
        File.WriteAllText(path,Value);Check(path,true);
        Console.WriteLine("PASS marker checks="+count);
    }
}
