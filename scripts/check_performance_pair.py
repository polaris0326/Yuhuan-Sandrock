"""复核两轮相反顺序的实测。只读归档，不启动游戏，不用平均值抵消失败项。"""
import argparse
import json
from pathlib import Path
from check_game_frames import require
from check_scene_identity import inspect_runs
from verify_roundtrip import normalized_root,timestamp


def summarize(rows):
    n=sum(r["frames"] for r in rows)
    slowest=max(rows,key=lambda x:x["max"])
    return dict(frames=n,meanMs=round(sum(r["mean"]*r["frames"] for r in rows)/n,5),
                over33=sum(r["over33"] for r in rows),over50=sum(r["over50"] for r in rows),
                worst={k:slowest[k] for k in ("max","peakFrame","peakMain","peakGc")})


def binding_details(trial):
    """分开列出代码耗时和同一整帧耗时。场景采样前的准备不代表采样期外观。"""
    out=[]
    for label,run,info in [
        ("near",trial["nearRun"],trial["bindingEvidence"]),
        ("native",trial["isolatedRuns"][1],trial["sceneBindings"]["native"]),
        ("custom",trial["isolatedRuns"][2],trial["sceneBindings"]["custom"]),
    ]:
        for kind,entries in (("prepare",info["preparations"]),("attach",info["bindings"])):
            for entry in entries:
                issues=[]
                if entry["ms"]>3:
                    issues.append("code")
                if entry["frameMs"]>33.333:
                    issues.append("frame")
                if entry.get("hit") is False:
                    issues.append("cache")
                if issues:
                    out.append(dict(group=label,process=run["process"],kind=kind,
                                    frame=entry["frame"],codeMs=entry["ms"],
                                    frameMs=entry["frameMs"],issues=issues))
    return out


def pair(a,b):
    require(a["settings"]==b["settings"],"两轮画质或游戏速度不同")
    left=a["isolatedRuns"]+[a["nearRun"]]
    right=b["isolatedRuns"]+[b["nearRun"]]
    both=left+right
    require(len(both)==8 and len({(r["process"],timestamp(r["started"])) for r in both})==8
            and len({normalized_root(r["audit"]) for r in both})==8
            and len({r["world"] for r in both})==8,"两轮复用进程、备份或世界")
    require(max(timestamp(r["started"]) for r in left)<min(timestamp(r["started"]) for r in right),"两轮交叉或倒序")
    for x,y in zip(left,right):
        for k in ("game","save","owner","originals"):
            require(x[k]==y[k],"两轮不同 "+k)
    def order(group):
        times=[timestamp(r["started"]) for r in group[:3]]
        require(len(set(times))==3,"启动时间不唯一")
        return sorted(range(3),key=times.__getitem__)
    require(order(left)==list(reversed(order(right))),"没有反序复测")
    rows=[]
    for trial in (a,b):
        row={k:summarize(trial[k]) for k in ("before","native","after","abba")}
        row["customMinusNativeMs"]=round(row["after"]["meanMs"]-row["native"]["meanMs"],5)
        # 原生、精修、精修、原生。两种顺序的差值分别保留，不抵消现有判据。
        row["nearCustomMinusNativeMs"]=[round(trial["abba"][i]["mean"]-trial["abba"][j]["mean"],5)
                                         for i,j in ((1,0),(2,3))]
        row["bindingIssues"]=binding_details(trial)
        row["reasons"]=trial["reasons"]
        rows.append(row)
    return dict(rounds=rows,screeningPassed=all(x["combinedScreeningPassed"] for x in (a,b)),gameAccepted=False,
                limits="仅核验同档对照。需另查首次加载、长时间跑图、实景镜头与实际流畅度。")


def inspect(root,runs):
    return inspect_runs(root,runs[0]/"LogOutput.log",[(p,p/"official.json") for p in runs[1:]])


if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--expected-root",required=True)
    for name in ("first","second"):
        parser.add_argument("--"+name,required=True,type=Path,nargs=4,metavar=("AB","ABSENT","NATIVE","CUSTOM"))
    args=parser.parse_args()
    result=pair(inspect(args.expected_root,args.first),inspect(args.expected_root,args.second))
    print(json.dumps(result,ensure_ascii=False,indent=2))
    raise SystemExit(0 if result["screeningPassed"] else 1)
