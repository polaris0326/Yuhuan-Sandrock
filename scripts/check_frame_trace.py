"""核对同档三轮时间线。每行是 Update 到下次 Update，图形计时可能异步，禁止据此认定因果。"""
import argparse
import json
import math
import statistics
import re
from pathlib import Path

from check_game_frames import fields, require, verify_release
from check_load_window import parse_window
from check_scene_identity import read_json, identity

MODES=("native","texture","custom")


def parse_trace(log,mode,world,*,loading=False):
    require(mode in MODES and (world=="loading" if loading else re.fullmatch("[a-f0-9]{32}",world)),"请求组别或世界无效")
    require(not any(x in log for x in ("YUH_TRACE_ABORT","YUH_LOAD_ABORT","AB_START","SCENE_START",
            "APPEARANCE_STOPPED","IDENTITY_BLOCKED","SANDBOX_IO_DENIED")),"并行采样或诊断中断")
    prefix="YUH_STARTUP_" if loading else "YUH_TRACE_"
    n=179 if loading else 2400
    lines=[s.split(prefix,1)[1] for s in log.splitlines() if prefix in s]
    require(len(lines)==2+math.ceil(n/16) and lines[0].startswith("BEGIN ") and lines[-1]=="END mode="+mode,"记录不完整")
    b=fields(lines[0])
    require(b["mode"]==mode and b["world"]==world and int(b["n"])==n,"组别、读档或长度不符")
    hz,first=int(b["hz"]),int(b["start"])
    settings=[int(b[k]) for k in ("width","height","quality","vsync","cap")]+[float(b["speed"])]
    require(hz>0 and first>0 and min(settings[:2])>0 and math.isfinite(settings[-1]) and (settings[-1]>=0 if loading else settings[-1]>0),"环境不符")
    times=[]
    slow=[]
    visible=collections=timed=0
    last_stamp=0
    guard_peak=plugin_peak=0
    guard_times=[]
    plugin_total=guard_total=0
    peak_frame=None
    for line in lines[1:-1]:
        chunk=fields(line)
        require(line.startswith("ROWS ") and int(chunk["offset"])==len(times),"记录乱序或重叠")
        group=chunk["data"].split(";")
        require(len(group)==min(16,n-len(times)),"帧组截断")
        for record in group:
            row=record.split(",")
            require(len(row)==10,"帧字段数错误")
            wall,update,late,guard,span,gc,seen,stamp=map(int,row[:8])
            cpu,gpu=map(float,row[8:])
            require(wall>0 and 0<=guard<=update and late>=0 and update+late<=span<=wall
                    and gc>=0 and seen in (0,1) and stamp>=0,"帧计时或计数异常")
            fresh=stamp>last_stamp and all(math.isfinite(x) and x>0 for x in (cpu,gpu))
            last_stamp=max(last_stamp,stamp)
            timed+=fresh
            visible+=seen
            collections+=gc
            ms,plugin,gate,span_ms=[round(x*1000/hz,6) for x in (wall,update+late,guard,span)]
            guard_peak=max(guard_peak,gate)
            plugin_peak=max(plugin_peak,plugin)
            plugin_total+=update+late
            guard_total+=guard
            if guard:
                guard_times.append(gate)
            if peak_frame is None or ms>peak_frame["ms"]:
                peak_frame=dict(frame=first+len(times),ms=ms,appearanceMs=plugin,guardMs=gate,
                                collections=gc,updateThroughLateMs=span_ms)
            if ms>=20:
                slow.append(dict(frame=first+len(times),ms=ms,appearanceMs=plugin,guardMs=gate,
                                 updateThroughLateMs=span_ms,collections=gc,visible=None if loading else bool(seen),
                                 asyncCpuGpuMs=[cpu,gpu] if fresh else None))
            times.append(ms)
    require(len(times)==n and (visible==0 if loading else visible>=2280),"猫在画面中的比例低于 95%")
    return dict(start=first,settings=settings,frames=len(times),visible=None if loading else visible,mean=statistics.mean(times),
                p99=sorted(times)[math.ceil(len(times)*.99)-1],peak=max(times),over33=sum(t>33.333 for t in times),
                over50=sum(t>50 for t in times),collections=collections,asyncTimingSamples=timed,
                guardPeak=guard_peak,appearancePeak=plugin_peak,framesAtLeast20ms=slow,
                peakFrame=peak_frame,guardFrames=len(guard_times),guardTotalMs=guard_total*1000/hz,
                appearanceTotalMs=plugin_total*1000/hz,
                guardMedianMs=statistics.median(guard_times) if guard_times else None,
                guardP95Ms=sorted(guard_times)[math.ceil(len(guard_times)*.95)-1] if guard_times else None)


def compare(root,paths):
    require(len(paths)==3,"需原生、贴图和完整外观各一份")
    output={}
    for mode,path in zip(MODES,paths):
        sample=identity([read_json(p) for p in path.glob("*/*.json")],read_json(path/"official.json"),root,True)
        log=(path/"LogOutput.log").read_text(encoding="utf-8-sig")
        verify_release(log)
        require(re.findall(r"YUH_COMPARE_MODE (\S+)",log)==["load"] and
                re.findall(r"YUH_LOAD_MODE (\S+)",log)==[mode],"版本或加载组别不符")
        load=parse_window(log,mode)
        early=parse_trace(log,mode,"loading",loading=True)
        require(early["start"]==load["start"]+1,"加载起点不匹配")
        series=parse_trace(log,mode,sample["world"])
        require(early["settings"][:5]==series["settings"][:5],"加载与场景画质不一致")
        require(series["settings"][:3]==load["settings"] and series["start"]>load["start"]+180,"加载与跟随窗口异常")
        output[mode]=dict(**sample,**series,load=load,startup=early)
    for key in ("settings","game","owner","originals","save"):
        require(all(x[key]==output["native"][key] for x in output.values()),"对照不一致 "+key)
    for key in ("process","audit","world"):
        require(len({x[key] for x in output.values()})==3,"对照必须各自备份和独立运行 "+key)
    return dict(groups=output,gameAccepted=False,
                limitations="外观插件耗时不含其他插件或游戏自身。异步图形计时、垃圾回收与慢帧同时出现不能证明因果。")


if __name__=="__main__":
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("--fixture",type=Path)
    p.add_argument("--root")
    p.add_argument("paths",type=Path,nargs="*")
    a=p.parse_args()
    if a.fixture:
        load=parse_trace(a.fixture.read_text(encoding="utf-8-sig"),"custom","loading",loading=True)
        require(load["frames"]==179 and load["start"]==10 and load["visible"] is None,"加载边界异常")
        t=parse_trace(a.fixture.read_text(encoding="utf-8-sig"),"custom","a"*32)
        peaks=t["framesAtLeast20ms"]
        require([x["frame"] for x in peaks]==[110,111] and peaks[0]["guardMs"]>2.9
                and peaks[1]["guardMs"]==0 and peaks[0]["asyncCpuGpuMs"] is None and
                t["asyncTimingSamples"]==19 and t["over33"]==1,"异常帧未对齐")
        print("PASS 模拟慢帧、保护耗时与图形计时缺失")
    elif a.root:
        print(json.dumps(compare(a.root,a.paths),ensure_ascii=False,indent=2))
    else:
        p.error("请提供 --root 和三个证据目录")
