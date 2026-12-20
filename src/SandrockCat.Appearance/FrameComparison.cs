using System;
using System.IO;
using UnityEngine;
namespace SandrockCat.Appearance
{
    // 仅开发隔离安装手动放置标记后启用。记录相邻 LateUpdate 间真实墙钟时间。
    // 原生和自有外观交错，每段单独预热。禁止在菜单暂停或窗口后台时采集。
    internal sealed class FrameComparison
    {
        static readonly double ToMs=1000.0/System.Diagnostics.Stopwatch.Frequency;
        double[] sample,main;
        int width,height,quality,vsync,cap,frame;
        float speed;
        int held,late,maxAge;
        readonly Animator animator;readonly Action<string> report;readonly string marker;
        int block=-1,count,visible,engine,cpu,reused;long last;double elapsed;
        int priorGc,gcTotal,peakGc,peakIndex,peakFrame;
        double peakMs,peakMain;
        // 互动结束会重建外观组件。一次进程只接受一次启动，避免旧标记重复采样。
        static bool started;
        internal static string Mode(string token){
            if(token=="bench-near")return "near";
            if(token=="bench-scene")return "scene";
            if(token=="trace-native"||token=="trace-texture"||token=="trace-custom"||token=="native"||token=="custom")return "load";
            return "off";
        }
        internal static string ModeRecord(string mode){return "YUH_COMPARE_MODE "+mode;}
        bool finished;float nextCheck;
        readonly bool sceneOnly;
        bool present;
        string group,world;
        NativeLook tracked;
        bool AcceptGroup(){
            if(sceneOnly)return group=="absent"?!present:(group=="native"||group=="custom")&&present;
            return true;
        }
        internal bool Native{get;private set;}
        internal bool Running{get{return block>=0&&!finished;}}
        void Reset(){elapsed=peakMs=peakMain=0;count=visible=engine=cpu=reused=held=late=maxAge=gcTotal=peakGc=peakIndex=peakFrame=0;}
        static string Ms(double t){return t.ToString("F3",System.Globalization.CultureInfo.InvariantCulture);}
        internal FrameComparison(Animator source,Action<string> log,bool scene=false)
        {animator=source;report=log;sceneOnly=scene;marker=Path.Combine(SandrockCat.Runtime.RuntimeLayout.Control,scene?"scene-compare.enabled":"appearance-compare.enabled");}
        internal void MeasureScene(NativeLook visual,double cost)
        {
            if(finished||block<0&&Time.unscaledTime<nextCheck)return;
            if(block<0){
                present=visual!=null;
                if(present&&visual.Testing)return;
            }else if(tracked!=visual||present&&(!visual.IsWorld||visual.Testing||visual.IsNative!=(group=="native"))||
                     Identity.Plugin.ComparisonWorld(present)!=world){
                Abort("instance");return;
            }
            bool starting=block<0;
            Step(visual!=null&&visual.Rendered,false,false,false,0,cost);
            if(starting&&Running){
                tracked=visual;
                if(present){
                    if(!visual.IsWorld){Abort("interaction");return;}
                    visual.SceneMode(group=="native");
                }
            }
            if(finished)Restore();
        }
        void Restore(){
            var old=tracked;tracked=null;
            if(old!=null&&old.IsNative&&old.Intact)old.SceneMode(false);
        }
        void Abort(string reason){
            Restore();
            Native=false;finished=true;sample=main=null;
            report((sceneOnly?"SCENE_ABORT":"AB_ABORT")+" reason="+reason);
        }
        internal void Step(bool rendered,bool fast,bool cached,bool published,int age,double mainMs)
        {
            if(finished || (block<0&&Time.unscaledTime<nextCheck))return;
            Sample(System.Diagnostics.Stopwatch.GetTimestamp(),rendered,fast,cached,published,age,mainMs);
        }
        internal void Sample(long now,bool rendered,bool fast,bool cached,bool published,int age,double mainMs)
        {
            if(finished)return;
            if(block<0)
            {
                if(Time.unscaledTime<nextCheck)return;nextCheck=Time.unscaledTime+1;
                if(started){finished=true;return;}
                if(!File.Exists(marker)||new FileInfo(marker).Length>128)return;
                string token=File.ReadAllText(marker).Trim();
                if(sceneOnly){
                    const string prefix="Yuhuan isolated scene comparison v2 ";
                    if(!token.StartsWith(prefix,StringComparison.Ordinal)){Abort("token");return;}
                    group=token.Substring(prefix.Length);
                    if(!AcceptGroup()){Abort("group");return;}
                }else if(token!="Yuhuan isolated frame comparison v1")return;
                world=Identity.Plugin.ComparisonWorld(!sceneOnly||present);
                if(String.IsNullOrEmpty(world)){Abort("identity");return;}
                string other=Path.Combine(SandrockCat.Runtime.RuntimeLayout.Control,sceneOnly?"appearance-compare.enabled":"scene-compare.enabled");
                if(File.Exists(other)){Abort("conflict");return;}
                if(!Application.isFocused||Time.timeScale<=0||(!sceneOnly&&!animator.isActiveAndEnabled))return;
                // 只在显式开启诊断后申请数组，避免每次创建外观都在大对象堆上分配。
                sample=new double[8192];main=new double[8192];
                started=true;block=0;last=now;Native=!sceneOnly;frame=Time.frameCount;speed=Time.timeScale;
                width=Screen.width;height=Screen.height;quality=QualitySettings.GetQualityLevel();
                vsync=QualitySettings.vSyncCount;cap=Application.targetFrameRate;
                priorGc=GC.CollectionCount(0);
                report((sceneOnly?"SCENE_START present="+present+" group="+group :"AB_START")+" world="+world+" path=native-paced-v26 protocol=6 width="+width+" height="+height+
                    " quality="+quality+" vsync="+vsync+" cap="+cap+" speed="+speed.ToString("R",System.Globalization.CultureInfo.InvariantCulture));return;
            }
            if(!sceneOnly&&Identity.Plugin.ComparisonWorld(true)!=world){Abort("identity");return;}
            double dt=(now-last)*ToMs;last=now;
            if(!Application.isFocused||Time.timeScale!=speed||(!sceneOnly&&!animator.isActiveAndEnabled)||
                Time.frameCount!=unchecked(frame+1)||dt<=0){Abort("discontinuity");return;}
            frame=Time.frameCount;
            if(width!=Screen.width||height!=Screen.height||quality!=QualitySettings.GetQualityLevel()||
                vsync!=QualitySettings.vSyncCount||cap!=Application.targetFrameRate){Abort("settings");return;}
            elapsed+=dt;
            int gc=GC.CollectionCount(0),delta=unchecked(gc-priorGc);priorGc=gc;
            if(elapsed<2000)return;
            // 分别排序会丢失两个峰值的时间关系。排序前保留最长间隔对应的本帧开销。
            gcTotal+=delta;
            if(dt>peakMs){peakMs=dt;peakMain=mainMs;peakIndex=count;peakFrame=frame;peakGc=delta;}
            main[count]=mainMs;sample[count++]=dt;if(rendered)visible++;
            if(!sceneOnly){
                if(published){if(fast)engine++;else cpu++;}
                else if(cached)reused++;else held++;
                if(age>1)late++;maxAge=Math.Max(maxAge,age);
            }
            if(elapsed<10000&&count<sample.Length)return;
            Array.Sort(sample,0,count);Array.Sort(main,0,count);double total=0;int slow=0,stall=0;
            for(int i=0;i<count;i++){total+=sample[i];if(sample[i]>33.333)slow++;if(sample[i]>50)stall++;}
            report((sceneOnly?"SCENE_RESULT present="+present+" group="+group:"AB_RESULT native="+Native)+" block="+block+" frames="+count+" visible="+visible+" engine="+engine+" cpu="+cpu+" cached="+reused+
                " mean="+Ms(total/count)+" median="+Ms(sample[count/2])+" p95="+Ms(sample[(int)(count*.95)])+" p99="+Ms(sample[(int)(count*.99)])+" max="+Ms(sample[count-1])+" over33="+slow+" over50="+stall+
                " held="+held+" late="+late+" maxAge="+maxAge+" main95="+Ms(main[(int)(count*.95)])+" mainMax="+Ms(main[count-1])+
                " peakIndex="+peakIndex+" peakFrame="+peakFrame+" peakMain="+Ms(peakMain)+" peakGc="+peakGc+" gcTotal="+gcTotal);
            Reset();block++;
            if(block>=4){Native=false;finished=true;sample=main=null;report(sceneOnly?"SCENE_END":"AB_END");return;}
            Native=!sceneOnly&&block==3;
        }
    }
}
