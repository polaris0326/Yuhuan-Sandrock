using System;
using System.IO;
using UnityEngine;
using SandrockCat.Appearance;
namespace UnityEngine {
    static class Time { public static int frameCount; public static float timeScale=1; }
    static class Application { public static bool isFocused=true; public static int targetFrameRate=-1; }
    static class QualitySettings { public static int vSyncCount=0; public static int GetQualityLevel(){return 0;} }
    static class Screen { public static int width=2560,height=1440; }
    struct FrameTiming { public ulong cpuTimeFrameComplete;public double cpuFrameTime,gpuFrameTime; }
    static class FrameTimingManager {
        public static void CaptureFrameTimings(){}
        public static uint GetLatestTimings(uint n,FrameTiming[] a){
            if(Time.frameCount==110)return 0;
            if(Time.frameCount==120)throw new NotSupportedException();
            a[0]=new FrameTiming{cpuTimeFrameComplete=(ulong)Time.frameCount,cpuFrameTime=11,gpuFrameTime=8};
            return 1;
        }
    }
}
class TraceTest {
    static readonly string key=new string('a',32);
    static void Reject(Action<FrameTrace> test){
        var t=new FrameTrace("custom");Time.frameCount=90;t.Begin(1,key,true);Time.frameCount++;
        try{test(t);}catch(InvalidOperationException){return;}
        throw new Exception("没有拒绝错误输入");
    }
    public static void Main(string[] args){
        Reject(t=>t.Begin(11,key,true));
        Reject(t=>t.Dump(Console.WriteLine));
        Reject(t=>t.End(2,3,1,10));
        Reject(t=>{Time.frameCount--;t.End(2,3,1,10);Time.frameCount+=2;t.Begin(11,key,true);});
        Reject(t=>{Time.frameCount--;t.End(2,3,1,10);Time.frameCount++;t.Begin(11,"other",true);});
        Reject(t=>{Time.frameCount--;t.End(2,3,1,10);Time.frameCount++;Screen.width++;t.Begin(11,key,true);});
        Screen.width=2560;
        Reject(t=>{Time.frameCount--;t.End(1,3,2,10);});
        Reject(t=>{Application.isFocused=false;t.Begin(11,key,true);});
        Application.isFocused=true;
        var load=new FrameTrace("custom",true);
        for(int i=0;i<=179;i++){
            Time.frameCount=10+i;
            Time.timeScale=i<50?0:1;
            load.Begin(100*i+1,"loading",false);
            if(!load.Finished)load.End(3,4,2,100*i+10);
        }
        if(!load.Finished)throw new Exception("加载时钟");
        var trace=new FrameTrace("custom");
        long now=1000,ms=System.Diagnostics.Stopwatch.Frequency/1000;
        for(int i=0;i<=FrameTrace.Size;i++){
            Time.frameCount=100+i;
            trace.Begin(now,key,i!=1);
            if(!trace.Finished){
                trace.End(i==10?ms*4:1,1,i==10?ms*3:0,now+ms*5);
                now+=ms*(i==10?41:i==11?26:11);
            }
        }
        using(var file=File.CreateText(args[0])){load.Dump(file.WriteLine);trace.Dump(file.WriteLine);}
        Console.WriteLine("PASS 2400 consecutive frames; skipped, duplicate, focus, settings, owner, partial, invalid time rejected");
    }
}
