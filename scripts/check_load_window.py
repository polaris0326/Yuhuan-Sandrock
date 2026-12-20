"""核验 180 帧读档对照与正式目录审计。只统计，不替代现场帧时间判定。"""
import json, sys, re, math, statistics
from pathlib import Path
from check_scene_identity import read_json, identity
from check_game_frames import fields, require, verify_release

def parse_window(log, mode):
    require("YUH_LOAD_ABORT" not in log and "APPEARANCE_STOPPED" not in log, "采集被中止")
    rows = [fields(s) for s in log.splitlines() if "YUH_LOAD_SERIES " in s]
    require(len(rows)==1 and rows[0]["mode"]==mode, "采集模式或数量异常")
    row=rows[0]
    frames=[float(x) for x in row["ms"].split(",")]
    require(len(frames)==180 and all(math.isfinite(x) and x>0 for x in frames),"无效帧时间")
    start=int(row["start"])
    require(start>0, "起点无效")
    actions=[fields(s) for s in log.splitlines() if "APPEARANCE_PREP " in s or "APPEARANCE_ATTACH_MS=" in s]
    require(mode in ("native","texture","custom"),"不支持的模式")
    schedules=[fields(s) for s in log.splitlines() if "YUH_VIEW_SCHEDULE " in s]
    require(len(schedules)==int(mode!="native"),"缺少调度或混入另一轮加载")
    offset=None
    reason=None
    if mode!="native":
        marker=schedules[0]
        offset=int(marker.get("prepare",-1))-start
        reason=marker.get("reason")
        require(int(marker.get("frame",-1))==start and 5<=offset<=45,"加载调度起点或等待超限")
        # 帧时间在 Unity 日志内保留三位小数。按记录精度做边界核对。
        elapsed=sum(frames[5:offset])
        require(reason in ("live","steady","limit"),"调度原因未知")
        require(offset==5 or sum(frames[5:offset-1])<500.021,"超过最大等待时间仍未开始")
        if reason=="steady":
            require(20<=offset<45 and elapsed<500.021 and max(frames[offset-3:offset])<=16.667,
                    "尚未连续三帧稳定")
        if reason=="limit":
            require(offset==45 or elapsed>=499.979,"未达等待上限")
        look=re.findall(r"APPEARANCE_APPLIED: ([^\r\n]+)",log)
        require(len(look)==1 and re.fullmatch(
            r"NPC=980501; native-paced-v26; view=world; native-paced-v26; staticFace="+str(mode=="custom")+
            r"; originalAnimator=True; customPoseJobs=0; dynamicUploads=0; nativeReference=False; visible=(True|False)",look[0]),
            "外观身份、版本或绑定次数不符")
    if mode=="native":
        require(not actions and "APPEARANCE_APPLIED" not in log,"原生组存在外观操作")
    elif mode=="texture":
        require(len(actions)==1 and "APPEARANCE_ATTACH_MS" in actions[0] and
                int(actions[0]["frame"])==start+offset+3 and "native-paced-v26; staticFace=False;" in log and
                "staticFace=True" not in log,"仅贴图组绑定或网格异常")
    else:
        require("native-paced-v26" in log and "staticFace=False" not in log and len(actions)==4 and
                [int(r["frame"])-start for r in actions[:4]]==list(range(offset,offset+4)) and
                actions[0]["built"]=="True" and actions[1]["built"]=="False" and actions[2]["built"]=="False" and actions[3]["hit"]=="True",
                "四步加载顺序或缓存异常")
    return dict(settings=[int(row[k]) for k in ("width","height","quality")],start=start,
                n=len(frames),mean=statistics.mean(frames),median=statistics.median(frames),
                p95=sorted(frames)[170],peak=max(frames),over33=sum(t>100/3 for t in frames),
                over50=sum(t>50 for t in frames),prepareOffset=offset,scheduleReason=reason,
                atPreparation=frames[offset:offset+4] if offset is not None else [],total=sum(frames))

def compare(root, paths):
    require(len(paths)==2,"需恰好两组加载证据")
    output={}
    for mode,folder in zip(("native","custom"), paths):
        meta=identity([read_json(f) for f in folder.glob("*/*.json")],read_json(folder/"official.json"),root,True)
        log=(folder/"LogOutput.log").read_text(encoding="utf-8-sig")
        verify_release(log)
        require(re.findall(r"YUH_COMPARE_MODE (\S+)",log)==["load"] and re.findall(r"YUH_LOAD_MODE (\S+)",log)==[mode],"版本或模式错误")
        output[mode]=dict(meta,**parse_window(log,mode))
    a,b=output.values()
    for k in ("settings","game","save","owner","originals"):
        require(a[k]==b[k],"对照不一致 "+k)
    for k in ("process","world","audit"):
        require(a[k]!=b[k],"需独立样本 "+k)
    output["differenceMs"]={k:round(b[k]-a[k],4) for k in ("mean","median","p95","peak","total")}
    return output

if __name__=="__main__":
    if len(sys.argv)!=4: raise SystemExit("输入独立档根目录、原生和定制的证据目录")
    print(json.dumps(compare(sys.argv[1],list(map(Path,sys.argv[2:]))),ensure_ascii=False,indent=2))
