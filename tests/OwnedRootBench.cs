using System;
using System.IO;
using System.Diagnostics;
using System.Globalization;
using SandrockCat.Sandbox;

// 只使用本次新建的项目内模拟目录。旧实现仍用于正式的隔离 I/O 入口。
static class OwnedRootBench
{
    static string root;
    static void Measure(string label,Action action,int count){
        var times=new long[count];
        long startAlloc=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<count;i++){
            long start=Stopwatch.GetTimestamp();
            action();
            times[i]=Stopwatch.GetTimestamp()-start;
        }
        long alloc=GC.GetAllocatedBytesForCurrentThread()-startAlloc;
        Array.Sort(times);
        double us=1000000.0/Stopwatch.Frequency;
        Console.WriteLine(String.Format(CultureInfo.InvariantCulture,"{0},{1},{2},{3:F3},{4:F3},{5:F3}",
            label,count,alloc/count,us*times[count/2],us*times[count*95/100],us*times[count*99/100]));
    }
    public static void Main(string[] args){
        root=Directory.CreateDirectory(Path.Combine(args[0],"BepInEx","plugins","YuhuanPet","state","saves")).FullName;
        using(var s=new StreamWriter(new FileStream(Path.Combine(root,".sandbox-owner"),FileMode.CreateNew,FileAccess.Write)))
            s.Write("SandrockCat sandbox v1");
        Action check=delegate{PathPolicy.ValidateOwnedRoot(root);};
        Action chain=delegate{PathPolicy.ValidateRoot(root);};
        Console.WriteLine("variant,count,bytes,medianUs,p95Us,p99Us");
        Measure("initial",check,100);
        Measure("directory",chain,1000);
        var probe=new PathPolicy.LiveRoot(root);
        Action live=delegate{if(!probe.ValidateOwnedRoot())throw new InvalidDataException();};
        Measure("warm",live,100);
        Measure("original",check,2000);
        Measure("live",live,2000);
        Measure("live",live,2000);
        Measure("original",check,2000);
    }
}
