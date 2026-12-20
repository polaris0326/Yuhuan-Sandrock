"""只读验证独立档的状态变化、伤害和派遣到账。单独报告各项证据，不宣称已经验收动画或整场战斗。"""
import argparse
import json
import math
import re
from pathlib import Path

from check_scene_identity import identity, read_json
from verify_roundtrip import require, timestamp


def integer(v,lo=0,hi=2147483647):
    require(type(v) is int and lo<=v<=hi,"数值缺失或越界")
    return v


def inventory(rows,receipt):
    require(type(rows) is list and rows,"物品为空")
    items={}
    for row in rows:
        key=(integer(row["item"],1),integer(row["grade"],0,3))
        require(key not in items,"重复的道具和品质")
        n=integer(row["yuhuan"],0 if receipt else 1)
        if receipt:
            total=integer(row["total"],1)
            require(n<=total==integer(row["listed"]) and
                    integer(row["after"])-integer(row["before"])==total,"领取清单与背包变化不符")
        items[key]=n
    return {k:v for k,v in items.items() if v}


def verify_activity(events,audit,root):
    run=identity(events,audit,root,True,require_follow=False)
    rows=sorted((r for r in events if r["kind"]=="identity-runtime"),key=lambda r:timestamp(r["utc"]))
    ready=next(r for r in rows if r["phase"]=="identity-world-ready")
    require(ready["session"] and all(e["session"]==ready["session"] for e in rows),"混合会话")
    start=timestamp(ready["utc"])
    def observer(name):
        found=[r for r in rows if r["phase"]==name+"-observer-ready"]
        require(len(found)==1 and found[0]["data"]["npc"]==980501 and
                timestamp(found[0]["utc"])<=start,"缺少有效观察器 "+name)
        if name=="gameplay":
            require(found[0]["data"].get("damageModel")=="hp-delta-v1","旧版正负号不可靠，不能认证命中")
    rewards={}
    received=[]
    previous=None
    elapsed=[]
    hit_count=0
    sleep_start=None
    last=start
    attempts=0
    for e in rows:
        phase=e["phase"]
        if phase not in ("pet-activity","pet-dispatch-reward","pet-pickup"):
            continue
        d=e["data"]
        t=timestamp(e["utc"])
        require(t>start and d["npc"]==980501 and d["world"]==run["world"] and
                d["owner"]==run["owner"],"时序或目标错误")
        if phase=="pet-activity":
            if previous is None:
                observer("gameplay")
            epoch=integer(d["epoch"],1)
            revision=integer(d.get("bedRevision"),1)
            hits=integer(d["hits"])
            integer(d["kills"],0,hits)
            damage=d["damage"]
            require(type(damage) in (int,float) and math.isfinite(damage) and damage>=0 and
                    (damage>0)==(hits>0),"命中数和伤害不匹配")
            require(d["mood"] in ("Other","Home","Follow","Stay","Dispatch","Sleep","Play") and
                    type(d["hasHome"]) is bool and type(d["hasBed"]) is bool,"未知状态")
            require(t>last,"状态时序不明确")
            last=t
            if previous:
                require(epoch>=previous["epoch"],"观察器编号倒退")
                if epoch==previous["epoch"]:
                    require(revision>=previous["bedRevision"],"小窝变更序号倒退")
                    if revision!=previous["bedRevision"] or not (d["hasHome"] and d["hasBed"]):
                        sleep_start=None
                    dh=hits-previous["hits"]
                    require(0<=d["kills"]-previous["kills"]<=dh and damage>=previous["damage"]
                            and (damage>previous["damage"])==(dh>0),"伤害或命中计数回退")
                    hit_count+=dh
                    if d["mood"]=="Sleep" and previous["mood"]!="Sleep" and d["hasHome"] and d["hasBed"]:
                        sleep_start=t
                    if sleep_start and d["mood"]!="Sleep":
                        elapsed.append((t-sleep_start).total_seconds())
                        sleep_start=None
                else:
                    sleep_start=None
            previous=d
            continue
        observer("rewards")
        batch=d["batch"]
        if phase=="pet-dispatch-reward":
            require(isinstance(batch,str) and re.fullmatch("[a-f0-9]{32}",batch) and batch not in rewards,"派遣编号无效")
            rewards[batch]=(t,inventory(d["items"],False))
        else:
            attempts+=1
            require(d["exact"] is True and d["singleDispatch"] is True and batch in rewards and
                    batch not in received and t>rewards[batch][0],"未能唯一归属派遣奖励")
            require(inventory(d["rows"],True)==rewards[batch][1],"派遣与玉环到账明细不相等")
            received.append(batch)
    require(previous is not None or rewards,"没有玩法记录")
    return dict(process=run["process"],world=run["world"],observedDirectHits=hit_count,
                sleepTransitionsSeconds=elapsed,confirmedRewardBatches=received,
                pendingBatches=sorted(set(rewards)-set(received)),pickupAttempts=attempts,
                gameAccepted=False,limitations="只统计同一观察期内命中增量和进入睡眠再退出的状态变化。自然入睡、动画和完整战斗须在游戏内核对。")


if __name__=="__main__":
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("archive",type=Path)
    p.add_argument("--expected-root",required=True)
    a=p.parse_args()
    events=[read_json(f) for f in a.archive.glob("*/*.json")]
    print(json.dumps(verify_activity(events,read_json(a.archive/"official.json"),a.expected_root),
                     ensure_ascii=False,indent=2))
