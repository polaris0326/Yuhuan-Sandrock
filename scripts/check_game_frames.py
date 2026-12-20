"""检查隔离游戏的帧时间。缺少现场可比性证据时不签发整体验收。"""
import argparse
import json
import math
import re
from pathlib import Path


def require(ok, reason):
    if not ok:
        raise ValueError(reason)


def fields(line):
    pairs = re.findall(r"(\w+)=([^\s]+)", line)
    require(len(dict(pairs)) == len(pairs), "日志字段重复")
    return dict(pairs)


def verify_release(text):
    """校验 BepInEx 实际载入的插件，防止旧包或多进程串接。"""
    for label,version in (("Appearance Preview","0.4.26"),("Local Save Sandbox","0.4.4"),("Independent Identity","0.5.9")):
        loaded=re.findall(r"Loading \[Sandrock Cat "+label+r" ([^\]]+)\]",text)
        require(loaded==[version],"插件未加载、版本不符或出现重复加载 "+label)
    require(len(re.findall(r"SANDBOX_HOOKS_READY io=8 cloudWriteGuards=3\b",text))==1,
            "未确认完整隔离拦截")
    require(not any(x in text for x in ("SANDBOX_IO_DENIED","IDENTITY_BLOCKED","APPEARANCE_STOPPED",
            "YUH_TRACE_ABORT","YUH_LOAD_ABORT","SCENE_ABORT","AB_ABORT")),"诊断或隔离已中断")


def parse(text, mode, group=None):
    expected="near" if mode=="AB" else "scene"
    require(re.findall(r"\bYUH_COMPARE_MODE (\S+)",text)==[expected],"对照未在启动时单独启用或记录混用")
    present=group in ('native','custom')
    require(not any(k in text for k in ("APPEARANCE_STOPPED","SCENE_ABORT","AB_ABORT","IDENTITY_BLOCKED","SANDBOX_IO_DENIED")), "游戏记录有中断")
    require(not re.search(r"\b"+("SCENE" if mode=="AB" else "AB")+r"_(START|RESULT|END)\b",text), "对照日志混用")
    records = [s.split(mode + "_", 1)[1] for s in text.splitlines()
               if re.search(r"\b" + mode + "_(START|RESULT|END)", s)]
    require(len(records) == 6 and records[0].startswith("START ") and records[-1].strip() == "END", "采样未完整结束或重复")
    settings = fields(records[0])
    require(settings.get("path") == "native-paced-v26", "缺少原生材质版本标识或混入旧路线日志")
    require(settings.get("protocol")=="6","缺少慢帧同步记录或使用旧统计口径")
    if mode=="SCENE":
        require(group in ("absent","native","custom") and settings.get("group")==group,"场景组别错误")
    require(re.fullmatch("[a-f0-9]{32}",settings.get("world","")),"缺少独立读档编号")
    speed=float(settings["speed"])
    require(math.isfinite(speed) and speed>0, "游戏速度无效")
    config = tuple(int(settings[k]) for k in ("width","height","quality","vsync","cap"))+(speed,)
    require(config[0] > 0 and config[1] > 0, "屏幕尺寸无效")
    rows = []
    for i, line in enumerate(records[1:-1]):
        require(line.startswith("RESULT "), "记录顺序错误")
        raw = fields(line)
        native = i in (0,3)
        if mode == "AB":
            require(raw["native"] == str(native), "对照顺序错误")
        else:
            require(raw.get("group")==group and settings["present"] == raw["present"] == str(present), "场景身份不符")
        r = {k:int(raw[k]) for k in "block frames visible engine cpu cached held late maxAge over33 over50".split()}
        r.update({k:float(raw[k]) for k in "mean median p95 p99 max main95 mainMax".split()})
        require(all(k in raw for k in ("peakIndex","peakFrame","peakMain","peakGc","gcTotal")),"缺少最长帧关联信息")
        r.update({k:int(raw[k]) for k in ("peakIndex","peakFrame","peakGc","gcTotal")})
        r["peakMain"]=float(raw["peakMain"])
        require(all(math.isfinite(v) and v >= 0 for v in r.values()), "非法统计值")
        require(r["peakIndex"]<r["frames"] and r["peakFrame"]>=r["peakIndex"] and r["peakMain"]<=r["mainMax"]
                and r["peakGc"]<=r["gcTotal"],"最长帧关联值不一致")
        if rows:
            prev=rows[-1]
            require(r["peakFrame"]-r["peakIndex"]>=prev["peakFrame"]-prev["peakIndex"]+prev["frames"],
                    "分段帧号重叠或倒序")
        n = r["frames"]
        require(r["block"] == i and n >= 200 and 7900 <= r["mean"]*n <= 8500, "样本不足或时长错误")
        require(0 < r["median"] <= r["p95"] <= r["p99"] <= r["max"] and 0 < r["mean"] <= r["max"], "帧分位数错误")
        require(r["over50"] <= r["over33"] <= n and r["late"] <= n and r["main95"] <= r["mainMax"], "计数非法")
        for cutoff,key in ((33.333,"over33"),(50,"over50")):
            # 毫秒日志四舍五入到三位小数，恰好等于边界时两侧均可能。
            for index,metric in ((n//2,"median"),(int(n*.95),"p95"),(int(n*.99),"p99"),(n-1,"max")):
                if r[metric]>cutoff:
                    require(r[key]>=n-index,"慢帧计数低于分位数下界")
                elif r[metric]<cutoff:
                    require(r[key]<n-index,"慢帧计数高于分位数上界")
        require(.95*n <= r["visible"] <= n if mode == "AB" or present else r["visible"] == 0, "可见样本不足或基准被污染")
        if mode == "AB":
            require(all(r[k] == 0 for k in ("cpu","held","late","maxAge")), "原生材质路径出现自定义求解计数")
            require(r["engine"] + r["cached"] == n, "动画状态计数不一致")
            require(r["engine"] >= .8*n, "原生动画变化样本不足")
        else:
            require(all(r[k]==0 for k in ("engine","cpu","cached","held","late","maxAge")), "场景统计错误")
        rows.append(r)
    return config, rows


def assess(abba, before, native, after):
    cfg, a = parse(abba, "AB")
    cfg0, b = parse(before, "SCENE", "absent")
    cfg2, n = parse(native, "SCENE", "native")
    cfg1, c = parse(after, "SCENE", "custom")
    worlds=[fields(next(line for line in t.splitlines() if "SCENE_START " in line))["world"] for t in (before,native,after)]
    near=fields(next(line for line in abba.splitlines() if "AB_START " in line))["world"]
    require(len(set(worlds+[near]))==4,"近景与场景必须来自四次独立读档")
    require(cfg == cfg0 == cfg1 == cfg2, "分辨率或画质、垂直同步、帧率限制不一致")
    reasons = []
    for kind, ref, test in [("AB",a[0],a[1]),("BA",a[3],a[2])] + [
            (name+str(i),x,y) for name,left,right in (("native-absent",b,n),("custom-native",n,c),("custom-absent",b,c))
            for i,(x,y) in enumerate(zip(left,right))]:
        for key, limit in [("mean",.03*ref["mean"]),("median",.03*ref["median"]),("p95",1),("p99",2),("max",5)]:
            if test[key]-ref[key] > limit:
                reasons.append(kind+" "+key)
        if test["over50"]>ref["over50"] or test["over33"]>ref["over33"]+1:
            reasons.append(kind+" 新增慢帧")
        if test["main95"] > 1.0 or test["mainMax"] > 3.0:
            reasons.append(kind+" 主线程峰值")
    return {"screeningPassed":not reasons, "reasons":reasons, "settings":cfg, "path":"native-paced-v26",
            "abba":a, "before":b, "native":n, "after":c,"worlds":worlds,"nearWorld":near,
            "meanDeltaMs":{name:[round(y["mean"]-x["mean"],3) for x,y in zip(left,right)]
                           for name,left,right in (("native-absent",b,n),("custom-native",n,c),("custom-absent",b,c))}, "gameAccepted":False,
            "scope":"仅筛查给定日志的帧指标。还需独立核实档案身份、场景镜头、首次出现、实际流畅度和视觉表现。"}


def check_bindings(text, *, scene=False):
    """独立检查同一进程内首次出现、互动、返回世界。原始日志留在本机。"""
    require(not any(token in text for token in (
        "APPEARANCE_PREP_MISSED", "APPEARANCE_DISABLED", "APPEARANCE_STOPPED", "APPEARANCE_PORTRAITS: disabled",
        "SANDBOX_IO_DENIED", "IDENTITY_BLOCKED", "SCENE_ABORT", "AB_ABORT")),
        "绑定记录中有停用、异常或隔离失败")
    ready = False
    preloaded = False
    events = []
    preparations=[]
    wall={}
    outstanding=set()
    pending = None
    for raw in text.splitlines():
        if "APPEARANCE_PORTRAITS: ready" in raw:
            require(not ready and not preloaded, "头像初始化重复或记录混用")
            ready = True
        elif "APPEARANCE_PREVIEW:" in raw:
            require(ready and not preloaded, "预载前未就绪或混入其他进程")
            match = re.search(r"preloadMs=(\d+[.,]\d{2})\s*$",raw)
            require(match, "缺少有效预载用时")
            preload = float(match[1].replace(",","."))
            require(math.isfinite(preload),"预载用时无效")
            preloaded = True
        elif "APPEARANCE_PREP " in raw:
            info=fields(raw)
            frame=int(info["frame"])
            ms=float(info["ms"])
            require(preloaded and pending is None and math.isfinite(ms) and ms>0 and frame>=0 and
                    info["built"] in ("True","False") and ("prepare",frame) not in wall and ("prepare",frame) not in outstanding,"加载准备记录异常")
            preparations.append({"frame":frame,"ms":ms,"built":info["built"]=="True"})
            outstanding.add(("prepare",frame))
        elif "APPEARANCE_WALL " in raw:
            info=fields(raw)
            frame=int(info["frame"])
            key=info["kind"],frame
            ms=float(info["ms"])
            require(key in outstanding and info["focused"]=="True" and int(info["next"])==frame+1
                    and math.isfinite(ms) and ms>0,"整帧记录缺失、失焦或跳帧")
            outstanding.remove(key)
            wall[key]=ms
        elif "APPEARANCE_APPLIED:" in raw:
            require(preloaded and pending is None, "绑定事件不完整")
            line=raw.split("APPEARANCE_APPLIED:",1)[1].strip()
            match=re.fullmatch(r"NPC=980501; native-paced-v26; view=(world|interaction); native-paced-v26; staticFace=True; originalAnimator=True; customPoseJobs=0; dynamicUploads=0; nativeReference=False; visible=(?:True|False)",line)
            require(match,"绑定身份或外观版本不符")
            pending=match[1]
        elif "APPEARANCE_ATTACH_MS=" in raw:
            match=re.search(r"APPEARANCE_ATTACH_MS=(\d+[.,]\d{3}) frame=(\d+) hit=(True|False)\s*$",raw)
            require(pending and match,"孤立或无效绑定计时")
            ms=float(match[1].replace(",","."))
            require(math.isfinite(ms) and ms>0,"绑定用时无效")
            frame=int(match[2])
            require(not events or frame>events[-1]["frame"],"绑定帧号异常")
            require(preparations and preparations[0]["built"] and preparations[-1]["frame"]<frame,"未在独立帧完成模型预处理")
            events.append({"view":pending,"ms":ms,"frame":frame,"hit":match[3]=="True"})
            outstanding.add(("attach",frame))
            pending=None
    require(pending is None and events and events[0]["view"]=="world","首次世界绑定缺失")
    require(len(preparations)>=3 and not preparations[1]["built"] and not preparations[2]["built"] and
            preparations[0]["frame"]+2==preparations[1]["frame"]+1==preparations[2]["frame"]==events[0]["frame"]-1,"缺少连续的两批表情准备帧")
    if scene:
        require(len(events)==1 and len(preparations)==3,"场景组重复准备、重绑或进入互动")
    else:
        require(any(e["view"]=="interaction" for e in events) and events[-1]["view"]=="world","缺少互动或返回世界的计时")
    require(not outstanding and preparations,"缺少后续整帧")
    for i in events:
        i["frameMs"]=wall["attach",i["frame"]]
    totals={}
    for i in preparations:
        f=i["frame"]
        i["frameMs"]=wall["prepare",f]
        totals[f]=totals.get(f,0)+i["ms"]
    return {"preparations":preparations,"peakPrepareMs":max(totals.values()),
            "slowFrames":[list(k) for k,v in wall.items() if v>33.333],
            "cacheMisses":[i for i,e in enumerate(events) if not e["hit"]],
            "preloadMs":preload, "firstWorldMs":events[0]["ms"],"bindings":events,
            "overBudget":[i for i,event in enumerate(events) if event["ms"]>3.0]}


def combine(result,bindings):
    result["bindingEvidence"]=bindings
    if bindings:
        if bindings["cacheMisses"] or bindings["peakPrepareMs"]>3 or bindings["slowFrames"]:
            result["reasons"].append("缓存未命中、加载准备超 3 毫秒或出现慢帧")
            result["screeningPassed"]=False
        if bindings["overBudget"]:
            result["reasons"].append("首次或切换绑定超过 3 毫秒")
            result["screeningPassed"]=False
    result["combinedScreeningPassed"]=bool(result["screeningPassed"] and bindings)
    return result


if __name__ == "__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    for arg in ("abba","before","native","after"):
        parser.add_argument(arg,type=Path)
    parser.add_argument("--bindings",type=Path,help="同一轮从启动至互动返回的完整日志")
    args=parser.parse_args()
    try:
        result=assess(*(p.read_text(encoding="utf-8-sig") for p in (args.abba,args.before,args.native,args.after)))
        combine(result,check_bindings(args.bindings.read_text(encoding="utf-8-sig")) if args.bindings else None)
    except (OSError, KeyError, ValueError) as e:
        raise SystemExit("证据不足或不符合要求 "+str(e))
    print(json.dumps(result,ensure_ascii=False,indent=2))
    raise SystemExit(0 if result["combinedScreeningPassed"] else 1)
