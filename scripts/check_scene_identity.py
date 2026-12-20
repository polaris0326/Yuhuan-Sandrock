"""离线核对近景和三组隔离测试。仅读取已归档的 JSON 与日志，绝不回溯日志里的文件路径。"""
import argparse
import json
import re
from pathlib import Path
from verify_roundtrip import fingerprint, normalized_root, pet_identities, process, require, timestamp
from check_game_frames import assess, check_bindings, combine, verify_release

GROUPS=("absent","native","custom")


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def identity(events, audit, root, present, *, require_follow=True):
    def one(phase, kind, match=lambda e:True):
        rows=[e for e in events if e["phase"]==phase and e["kind"]==kind and match(e["data"])]
        require(len(rows)==1,"缺少唯一记录 "+phase)
        return rows[0]
    io=one("sandbox-io-loaded","sandbox-io")
    pid,start=process(io)
    require(all(process(e)==(pid,start) and start<=timestamp(e["utc"])<=timestamp(audit["CheckedUtc"]) for e in events),
            "证据混用进程或退出后审计时间错误")
    require(audit["Unchanged"] is True and audit["BackupFilesRechecked"] is True and
            all(audit[k]==[] for k in ("Changed","Added","Removed")) and
            audit["ExpectedFileCount"]==audit["ActualFileCount"]>0,"正式目录或备份核验未通过")
    require(normalized_root(root).endswith(r"\bepinex\plugins\yuhuanpet\state\saves"),"目录不符合独立测试布局")
    ready=one("ready","pet-probe",lambda d:bool(d.get("activeArchive")))
    def load(data):
        req=data["request"]
        return req["operation"]=="LoadFile" and req["handle"]==ready["data"]["activeArchiveHandle"] and req["filename"]==ready["data"]["activeArchive"]
    begin=one("io-begin","sandbox-io",load)
    response=one("io-response-observed","sandbox-io",load)
    result=response["data"]
    request=result["request"]
    require(request==begin["data"]["request"] and result["success"] is True and result["bytesMatch"] is True,
            "读取请求与响应不匹配")
    require(normalized_root(request["root"])==normalized_root(io["data"]["root"])==normalized_root(root),"存档路径不符")
    digest=fingerprint(request["before"])
    require(digest==fingerprint(result["file"])==fingerprint(result["responsePayload"]),"读档内容变化")
    def same(d):
        return d["activeArchiveHandle"]==request["handle"] and d["activeArchive"]==request["filename"]
    decoded=one("after-deserialize","pet-probe",same)
    require(request["filename"].lower().endswith(".save"),"读取目标不是存档")
    require(timestamp(begin["utc"])<=timestamp(response["utc"])<=timestamp(decoded["utc"])<=timestamp(ready["utc"]),
            "读取事件顺序错误")
    data=one("identity-world-ready","identity-runtime")["data"]
    require(data["alreadyPresent"] is present and re.fullmatch("[0-9a-f]{32}",data["world"]),"世界身份不符")
    expected=("Npc",980501,980502,980501,980501,data["ownerId"],"Npc")
    pets=pet_identities(ready)
    require(pets==pet_identities(decoded),"就绪时宠物身份变化")
    hits=[p for p in pets if p[1]==980501 or p[2]==980502 or 980501 in p[3:5]]
    require(hits==([expected] if present else []),"独立玉环身份异常")
    original=pets-{expected}
    require(original and data["ownerId"]>0,"缺少原有宠物对照")
    if present and require_follow:
        require(next(p["state"] for p in ready["data"]["pets"] if p["instId"]==980501)=="Follow","读取后未跟随")
    return dict(process=pid,started=start.isoformat(),world=data["world"],owner=data["ownerId"],
                game=io["data"]["gameHash"],save=digest[0],originals=sorted(original),audit=audit["Manifest"])


def compare(rows,worlds):
    require([r["world"] for r in rows]==worlds and len(set(worlds))==3,"采样与世界编号不符")
    require(len({(r["process"],r["started"]) for r in rows})==3 and len({r["audit"] for r in rows})==3,
            "需要独立启动和逐轮新备份")
    for k in ("game","owner","originals"):
        require(all(r[k]==rows[0][k] for r in rows),"组间信息不一致 "+k)
    require(rows[0]["save"]!=rows[1]["save"]==rows[2]["save"],"两个跟随组必须重载同一份隔离档")
    return rows


def complete(report, near, rows, logs):
    """近景和场景必须来自四次独立启动，三次跟随使用同一测试副本。"""
    report["isolatedRuns"]=compare(rows,report["worlds"])
    require(near["world"]==report["nearWorld"] and near["world"] not in report["worlds"],"近景读档编号不匹配")
    all_runs=rows+[near]
    require(len({(x["process"],timestamp(x["started"])) for x in all_runs})==4 and
            len({normalized_root(x["audit"]) for x in all_runs})==4,"近景复用了场景进程或备份")
    for k in ("game","save","owner","originals"):
        require(near[k]==rows[2][k],"近景与定制组不匹配 "+k)
    report["nearRun"]=near
    require(len(logs)==3 and not any(part in logs[0] for part in
            ("APPEARANCE_PREP ","APPEARANCE_APPLIED:","APPEARANCE_ATTACH_MS=","APPEARANCE_WALL ")),
            "无玉环组出现额外外观载入")
    report["sceneBindings"]={}
    for group, log in zip(GROUPS[1:],logs[1:]):
        before, sep, after=log.partition("SCENE_START ")
        require(sep and not any(part in after for part in ("APPEARANCE_PREP ","APPEARANCE_APPLIED:",
                "APPEARANCE_ATTACH_MS=","APPEARANCE_WALL ")),"场景采样期间或之后发生重绑")
        evidence=check_bindings(log,scene=True)
        report["sceneBindings"][group]=evidence
        trial=combine(dict(screeningPassed=True,reasons=[]),evidence)
        if not trial["combinedScreeningPassed"]:
            report["reasons"].extend(group+" "+r for r in trial["reasons"])
            report["screeningPassed"]=report["combinedScreeningPassed"]=False
    return report


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--expected-root",required=True)
    parser.add_argument("--abba",type=Path,required=True,help="近景归档目录里的 LogOutput.log，同目录须有 official.json 及事件子目录")
    for g in GROUPS:
        parser.add_argument("--"+g,nargs=2,metavar=("归档目录","退出后审计"),type=Path,required=True)
    args=parser.parse_args()
    report=inspect_runs(args.expected_root,args.abba,[getattr(args,g) for g in GROUPS])
    print(json.dumps(report,ensure_ascii=False,indent=2))
    return 0 if report["combinedScreeningPassed"] else 1


def inspect_runs(root,near_log,archives):
    require(len(archives)==3,"必须提供完整三组场景")
    rows=[]; logs=[]
    for g,(folder,audit) in zip(GROUPS,archives):
        events=[read_json(p) for p in folder.glob("*/*.json")]
        rows.append(identity(events,read_json(audit),root,g!="absent"))
        logs.append((folder/"LogOutput.log").read_text(encoding="utf-8-sig"))
    near_dir=near_log.parent
    require(near_log.name=="LogOutput.log","请传入近景归档目录里的 LogOutput.log")
    near=identity([read_json(p) for p in near_dir.glob("*/*.json")],read_json(near_dir/"official.json"),
                  root,True)
    abba=near_log.read_text(encoding="utf-8-sig")
    for log in [abba]+logs:
        verify_release(log)
    report=combine(assess(abba,*logs),check_bindings(abba))
    complete(report,near,rows,logs)
    return report


if __name__=="__main__":
    try:
        raise SystemExit(main())
    except (OSError,KeyError,ValueError,TypeError,AttributeError) as e:
        raise SystemExit("证据不足 "+str(e))
