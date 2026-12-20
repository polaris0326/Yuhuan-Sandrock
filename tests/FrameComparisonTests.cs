// 使用手动时钟驱动真实采样器，演练失焦、帧号断开、设置变化及正常结束。
using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using SandrockCat.Appearance;
namespace UnityEngine {
    public static class Time { public static float timeScale=1,unscaledTime=1;public static int frameCount; }
    public static class Application { public static bool isFocused=true;public static int targetFrameRate=60; }
    public static class Screen { public static int width=1920,height=1080; }
    public static class QualitySettings { public static int GetQualityLevel(){return 2;}public static int vSyncCount=1; }
    public sealed class Animator { public bool isActiveAndEnabled=true; }
}
namespace SandrockCat.Runtime { internal static class RuntimeLayout { internal static string Control; } }
namespace SandrockCat.Identity {
    public static class Plugin{
        public static string current="0123456789abcdef0123456789abcdef";
        public static string ComparisonWorld(bool present){return current;}
    }
}
namespace SandrockCat.Appearance {
    internal class NativeLook {
        internal bool IsWorld=true,Intact=true,IsNative;
        internal void SceneMode(bool original){IsNative=original;}
        internal bool Testing{get{return false;}}internal bool Rendered{get{return true;}}}
}
class FrameComparisonTests{
    static readonly List<string> log=new List<string>();
    static int checks;
    static string ab,scene;
    static void Assert(bool ok){if(!ok)throw new Exception("帧诊断断言失败 "+checks);checks++;}
    static FrameComparison Make(){
        typeof(FrameComparison).GetField("started",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static).SetValue(null,false);
        log.Clear();Time.frameCount=0;Time.timeScale=1;Application.isFocused=true;Screen.width=1920;
        return new FrameComparison(new Animator(),log.Add);
    }
    static void Step(FrameComparison test,int id){
        Time.frameCount=id;test.Sample((long)Math.Round(id*System.Diagnostics.Stopwatch.Frequency/60.0),true,true,false,true,0,.2);
    }
    static void Break(Action change,int next){
        var test=Make();Step(test,0);Assert(test.Native&&test.Running);
        change();Step(test,next);Assert(log.Count==2&&log[1].StartsWith("AB_ABORT")&&!test.Native&&!test.Running);
    }
    static FrameComparison Scene(string group,NativeLook pet){
        Make();
        File.WriteAllText(scene,"Yuhuan isolated scene comparison v2 "+group);
        var trial=new FrameComparison(null,log.Add,true);
        trial.MeasureScene(pet,0);return trial;
    }
    public static int Main(string[] args){
        try{
            SandrockCat.Runtime.RuntimeLayout.Control=args[0];
            ab=Path.Combine(args[0],"appearance-compare.enabled");scene=Path.Combine(args[0],"scene-compare.enabled");
            var trial=Make();Step(trial,0);Assert(!trial.Running&&log.Count==0);
            File.WriteAllText(ab,"Yuhuan isolated frame comparison v1");
            Break(delegate{Application.isFocused=false;},1);
            Break(delegate{Time.timeScale=0;},1);
            Break(delegate{Time.timeScale=.7f;},1);
            Break(delegate{Screen.width=800;},1);
            Break(delegate{},2);
            string saved=SandrockCat.Identity.Plugin.current;
            Break(delegate{SandrockCat.Identity.Plugin.current="ffffffffffffffffffffffffffffffff";},1);
            SandrockCat.Identity.Plugin.current=null;
            trial=Make();Step(trial,0);
            Assert(!trial.Running&&log.Count==1&&log[0].Contains("identity"));
            SandrockCat.Identity.Plugin.current=saved;
            trial=Make();Step(trial,0);
            for(int j=1;j<=2500&&trial.Running;j++)Step(trial,j);
            Assert(!trial.Running&&!trial.Native&&log.Count==6&&log[5]=="AB_END");
            for(int k=0;k<4;k++){
                Assert(log[k+1].Contains("native="+(k==0||k==3)+" block="+k+" "));
                Assert(log[k+1].Contains("main95=0.200 mainMax=0.200"));
                Assert(log[k+1].Contains("peakMain=0.200"));
            }
            Assert(log[0].Contains("world="+saved)&&log[0].Contains("protocol=6"));
            var returning=new FrameComparison(new Animator(),log.Add);
            Step(returning,0);
            Assert(!returning.Running&&!returning.Native&&log.Count==6);
            // 这里直接测试采样器，补上真实启动入口会写出的同一条模式记录。
            foreach(string token in new[]{"",null,"other","bench","bench-near-extra"})
                Assert(FrameComparison.Mode(token)=="off");
            Assert(FrameComparison.Mode("trace-custom")=="load");
            var nearLog=new List<string>(log);
            nearLog.Insert(0,FrameComparison.ModeRecord(FrameComparison.Mode("bench-near")));
            File.WriteAllLines(Path.Combine(args[0],"abba.log"),nearLog);
            trial=Make();Step(trial,0);
            for(int j=1;j<=610&&log.Count<2;j++){
                Time.frameCount=j;
                double t=j/60.0+(j>=222?.026:0);
                trial.Sample((long)Math.Round(t*System.Diagnostics.Stopwatch.Frequency),true,true,false,true,0,j==222?.125:j==224?2.5:.2);
            }
            Assert(log.Count==2&&log[1].Contains("peakFrame=222 peakMain=0.125")&&log[1].Contains("mainMax=2.500"));
            File.WriteAllText(scene,"Yuhuan isolated scene comparison v1");
            trial=Make();Step(trial,0);Assert(!trial.Running&&log.Count==1&&log[0].Contains("conflict"));
            File.Delete(ab);
            var pet=new NativeLook();
            foreach(string group in new[]{"absent","native","custom"}){
                trial=Scene(group,group=="absent"?null:pet);
                Assert(trial.Running&&pet.IsNative==(group=="native")&&log[0].Contains("group="+group));
                Time.frameCount=1;trial.MeasureScene(group=="absent"?null:pet,.1);
                Assert(trial.Running);
                Application.isFocused=false;Time.frameCount++;trial.MeasureScene(group=="absent"?null:pet,.1);
                Assert(!trial.Running&&!pet.IsNative&&log[1].Contains("ABORT"));
            }
            // 虚拟时钟回放三个完整场景。起始与结束仍经过真实 MeasureScene 路径。
            foreach(string group in new[]{"absent","native","custom"}){
                var current=group=="absent"?null:pet;
                SandrockCat.Identity.Plugin.current=new string(group=="absent"?'a':group=="native"?'b':'c',32);
                trial=Scene(group,current);
                var last=typeof(FrameComparison).GetField("last",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
                long tick=(long)last.GetValue(trial);
                for(int k=1;k<=2600&&trial.Running;k++){
                    if(pet.IsNative!=(group=="native"))throw new Exception("采样内外观改变");
                    Time.frameCount=k;
                    trial.Sample(tick+(long)Math.Round(k*System.Diagnostics.Stopwatch.Frequency/60.0),current!=null,false,false,false,0,.1);
                }
                Assert(!trial.Running&&log.Count==6&&log[5]=="SCENE_END");
                var sceneLog=new List<string>(log);
                sceneLog.Insert(0,FrameComparison.ModeRecord(FrameComparison.Mode("bench-scene")));
                File.WriteAllLines(Path.Combine(args[0],group+".log"),sceneLog);
                if(pet.IsNative)pet.SceneMode(false);
            }
            Assert(!Scene("absent",pet).Running&&!Scene("native",null).Running&&!Scene("bad",pet).Running);
            trial=Scene("native",pet);Time.frameCount++;trial.MeasureScene(new NativeLook(),0);
            Assert(!trial.Running&&!pet.IsNative);
            trial=Scene("native",pet);pet.IsNative=false;Time.frameCount++;trial.MeasureScene(pet,0);
            Assert(!trial.Running);
            pet.IsWorld=false;Assert(!Scene("custom",pet).Running);pet.IsWorld=true;
            trial=Scene("native",pet);SandrockCat.Identity.Plugin.current=null;Time.frameCount++;trial.MeasureScene(pet,0);
            Assert(!trial.Running&&!pet.IsNative&&!Scene("native",pet).Running);
            Console.WriteLine("PASS frame collector checks="+checks);return 0;
        }catch(Exception e){Console.WriteLine(e.Message);return 1;}
    }
}
