"""从已退出的单次隔离进程归档核实一次原生喂食，不能证明入口来源或跨进程保存。"""
import argparse
import json, re
from pathlib import Path
from check_scene_identity import identity, read_json
from verify_roundtrip import require, timestamp


def verify_meal(events, audit, root, item, count):
    require(type(item) is int and item>0 and type(count) is int and count>0, "必须指定物品及数量")
    run=identity(events,audit,root,True,require_follow=False)
    records=[e for e in events if e["kind"]=="identity-runtime"]
    def one(phase):
        matches=[e for e in records if e["phase"]==phase]
        require(len(matches)==1, "必须且只能有一条 "+phase)
        return matches[0]
    start=one("gameplay-observer-ready")
    ready=one("identity-world-ready")
    meal=one("pet-meal")
    require(start["session"] and all(r["session"]==start["session"] for r in records),"混合身份会话")
    require(start["data"]["npc"]==980501 and timestamp(start["utc"])<=timestamp(ready["utc"])<timestamp(meal["utc"]),
            "诊断对象或时序不符")
    d=meal["data"]
    for k in ("owner","npc","id","count","before","after","level","newLevel","exp","newExp"):
        require(type(d[k]) is int and 0<=d[k]<=2147483647,"无效记录 "+k)
    require(d["world"]==run["world"] and d["owner"]==run["owner"] and d["npc"]==980501,"喂食对象不符")
    require(d["id"]==item and d["count"]==count and d["before"]-d["after"]==count,
            "物品或扣除数量不符")
    require(d["level"]>0 and (d["newLevel"],d["newExp"])>(d["level"],d["exp"]),"未确认成长")
    require(d["exact"] is True,"游戏内检查未通过")
    visit=d.get("visit")
    if visit is not None:
        require(isinstance(visit,str) and re.fullmatch("[a-f0-9]{32}",visit),"入口编号异常")
        pages=[r for r in records if r["phase"]=="pet-meal-page" and r["data"]["visit"]==visit]
        require(len(pages)==1 and timestamp(ready["utc"])<timestamp(pages[0]["utc"])<timestamp(meal["utc"]),
                "页签记录缺失、重复或时序错误")
        page=pages[0]["data"]
        require(page["pet"]==980502 and all(page[k]==d[k] for k in ("world","owner","npc")),"页签对象不一致")
    return dict(process=run["process"],world=run["world"],npc=980501,item=item,count=count,
                inventory=[d["before"],d["after"]],level=[d["level"],d["newLevel"]],
                experience=[d["exp"],d["newExp"]],observedMeal=True,
                shortcutVerified=visit is not None,persistenceVerified=False)


if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("archive",type=Path)
    parser.add_argument("--expected-root",required=True)
    parser.add_argument("--item",type=int,required=True)
    parser.add_argument("--count",type=int,required=True)
    args=parser.parse_args()
    try:
        events=[read_json(p) for p in args.archive.glob("*/*.json")]
        result=verify_meal(events,read_json(args.archive/"official.json"),args.expected_root,args.item,args.count)
    except (OSError,ValueError,KeyError,TypeError,AttributeError) as exc:
        raise SystemExit("未确认喂食 "+str(exc))
    print(json.dumps(result,indent=2))
