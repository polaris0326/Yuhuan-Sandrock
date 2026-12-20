using System;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace SandrockCat.Appearance
{
    // 仅 trace-* 隔离诊断。每一行从 Update 入点到下一次 Update 入点，包含本帧 LateUpdate。
    // Unity 的 FrameTiming 可能缺失或滞后，保留返回标识，不把 GPU 时间认作同帧。
    internal sealed class FrameTrace
    {
        internal const int Size=2400;
        internal struct Row {
            internal long wall,update,late,guard,span;
            internal int gc;
            internal bool visible;
            internal ulong stamp;
            internal double cpu,gpu;
        }
        readonly Row[] rows;
        readonly bool loading;
        readonly FrameTiming[] timings=new FrameTiming[1];
        readonly string mode;
        int first=-1,index,collections,w,h,q,vs,cap;
        float speed;
        long previous;
        bool finished,ended,timingDisabled;
        string world;
        internal FrameTrace(string mode,bool loading=false){
            this.mode=mode;this.loading=loading;
            // 视图回调可能晚于该帧 Update，首个完整区间从通知的下一帧开始。
            rows=new Row[loading?179:Size];
        }
        internal bool Started{get{return first>=0;}}
        internal bool Finished{get{return finished;}}
        internal void Begin(long now,string key,bool visible){
            int frame=Time.frameCount;
            if(finished||String.IsNullOrEmpty(key)||!Application.isFocused||(!loading&&!(Time.timeScale>0)))
                throw new InvalidOperationException("focus-or-world");
            int gc=GC.CollectionCount(0);
            if(first<0){
                first=frame;world=key;w=Screen.width;h=Screen.height;q=QualitySettings.GetQualityLevel();
                vs=QualitySettings.vSyncCount;cap=Application.targetFrameRate;speed=Time.timeScale;
            }else{
                if(!ended||world!=key||frame!=first+index+1||now<=previous||gc<collections||
                   w!=Screen.width||h!=Screen.height||q!=QualitySettings.GetQualityLevel()||
                   vs!=QualitySettings.vSyncCount||cap!=Application.targetFrameRate||(!loading&&speed!=Time.timeScale))
                    throw new InvalidOperationException("sequence-or-settings");
                rows[index].wall=now-previous;
                rows[index].gc=gc-collections;
                if(++index==rows.Length){finished=true;return;}
            }
            ended=false;previous=now;collections=gc;rows[index].visible=visible;
        }
        internal void End(long update,long late,long guard,long end){
            if(finished||first<0||ended||Time.frameCount!=first+index||end<previous||
               update<guard||guard<0||late<0||update+late>end-previous)
                throw new InvalidOperationException("interval");
            ended=true;
            rows[index].update=update;rows[index].late=late;rows[index].guard=guard;
            rows[index].span=end-previous;
            if(timingDisabled)return;
            try{
                FrameTimingManager.CaptureFrameTimings();
                if(FrameTimingManager.GetLatestTimings(1,timings)==1){
                    rows[index].stamp=timings[0].cpuTimeFrameComplete;
                    rows[index].cpu=timings[0].cpuFrameTime;
                    rows[index].gpu=timings[0].gpuFrameTime;
                }
            }catch(Exception){timingDisabled=true;}
        }
        internal void Dump(Action<string> output){
            if(!finished)throw new InvalidOperationException("partial");
            var format=CultureInfo.InvariantCulture;
            string prefix=loading?"YUH_STARTUP_":"YUH_TRACE_";
            output(prefix+"BEGIN mode="+mode+" world="+world+" start="+first+" n="+rows.Length+
                " hz="+System.Diagnostics.Stopwatch.Frequency+" width="+w+" height="+h+" quality="+q+
                " vsync="+vs+" cap="+cap+" speed="+speed.ToString("R",format));
            var s=new StringBuilder(2048);
            for(int i=0;i<rows.Length;i++){
                if(i%16==0)s.Append(prefix).Append("ROWS offset=").Append(i).Append(" data=");
                else s.Append(';');
                var r=rows[i];
                s.Append(r.wall).Append(',').Append(r.update).Append(',').Append(r.late).Append(',')
                 .Append(r.guard).Append(',').Append(r.span).Append(',').Append(r.gc).Append(',')
                 .Append(r.visible?1:0).Append(',').Append(r.stamp).Append(',')
                 .Append(r.cpu.ToString("R",format)).Append(',').Append(r.gpu.ToString("R",format));
                if(i%16==15||i==rows.Length-1){output(s.ToString());s.Length=0;}
            }
            output(prefix+"END mode="+mode);
        }
    }
}
