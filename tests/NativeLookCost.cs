// 仅比较同一替身上交替重建私有外观的开销。计时不含磁盘读取、Unity 原生资源或渲染。
using System;
using System.Diagnostics;
using System.Reflection;
using UnityEngine;
using SandrockCat.Appearance;
class NativeLookCost {
    static Mesh Fixture(){return new Mesh{vertexCount=3772,indices=16050,blendShapeCount=8};}
    static void Main(){
        var build=(Func<Mesh,bool,Mesh>)Delegate.CreateDelegate(typeof(Func<Mesh,bool,Mesh>),
            typeof(NativeLook).GetMethod("PrepareFace",BindingFlags.Static|BindingFlags.NonPublic));
        var a=Fixture();var b=Fixture();
        NativeLook.Preload();
        var t=new double[301];var bytes=new long[t.Length];
        double scale=1000.0/Stopwatch.Frequency;
        for(int i=-30;i<t.Length;i++){
            var src=i%2==0?a:b;
            long before=GC.GetAllocatedBytesForCurrentThread();
            long start=Stopwatch.GetTimestamp();
            var copy=build(src,false);
            long end=Stopwatch.GetTimestamp();
            long delta=GC.GetAllocatedBytesForCurrentThread()-before;
            if(copy==src||copy.blendShapeCount!=8||build(src,false)!=copy)throw new Exception("缓存错误");
            if(i<0)continue;
            t[i]=(end-start)*scale;bytes[i]=delta;
        }
        Array.Sort(t);Array.Sort(bytes);
        Console.WriteLine(System.String.Format(System.Globalization.CultureInfo.InvariantCulture,
            "{{\"samples\":301,\"medianBytes\":{0},\"medianMs\":{1:F5},\"p95Ms\":{2:F5} }}",bytes[150],t[150],t[285]));
        NativeLook.ClearCache();
    }
}
