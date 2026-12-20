"""只读检查已拥有玉环的独立档在再次保存/重启后的连续性。"""
import argparse
import json
from pathlib import Path
from verify_roundtrip import EvidenceError, pet_identities, process, require, timestamp, verify

def verify_continuity(events, audit, root, npc_id, pet_id, owner_id, *, check_growth=False):
    try:
        return _verify(events, audit, root, npc_id, pet_id, owner_id,check_growth)
    except EvidenceError:
        raise
    except (KeyError, TypeError, ValueError, AttributeError) as error:
        raise EvidenceError('连续性证据字段缺失或无效：'+str(error)) from error

def growth(snapshot, *, decoding=False):
    pet_identities(snapshot)
    stats={}
    for p in snapshot['data']['pets']:
        level,quality,values=p['level'],p['quality'],p['attributes']
        require(type(level) is int and level>=(0 if decoding else 1) and isinstance(quality,str) and quality,'宠物等级或品质无效')
        require(isinstance(values,list) and len(values)==5 and all(type(v) is int for v in values),'天赋向量无效')
        stats[str(p['instId'])]=dict(level=level,quality=quality,attributes=values)
    require(len(stats)==len(snapshot['data']['pets']),'实例编号不唯一')
    return stats


def _verify(events, audit, root, npc_id, pet_id, owner_id,check_growth):
    require(all(type(v) is int and v>0 for v in (npc_id,pet_id,owner_id)), '独立身份必须为正整数')
    chain=verify(events,audit,root)
    def unique(rows, message):
        require(len(rows)==1,message)
        return rows[0]
    def request(request_id):
        return unique([e for e in events if e.get('kind')=='sandbox-io' and e['phase']=='io-begin'
                       and e['data']['request']['requestId']==request_id], '存读档请求不唯一')
    save=request(chain['saveRequestId']);load=request(chain['loadRequestId'])
    sp,lp=process(save),process(load)
    probes=[e for e in events if e.get('kind')=='pet-probe']
    before_rows=[e for e in probes if process(e)==sp and e['phase']=='before-serialize' and timestamp(e['utc'])<=timestamp(save['utc'])]
    require(before_rows,'缺少保存前快照')
    before=max(before_rows,key=lambda e:timestamp(e['utc']))
    baselines=[e for e in probes if process(e)==sp and e['phase']=='ready' and e['data'].get('activeArchive') and timestamp(e['utc'])<timestamp(before['utc'])]
    require(baselines,'缺少本次保存世界的已有宠物基线')
    baseline=max(baselines,key=lambda e:timestamp(e['utc']))
    req=load['data']['request']
    def same_read(e):
        return process(e)==lp and e['data'].get('activeArchiveHandle')==req['handle'] and (e['data'].get('activeArchive') or '').casefold()==req['filename'].casefold() and timestamp(e['utc'])>=timestamp(load['utc'])
    decoded=unique([e for e in probes if e['phase']=='after-deserialize' and same_read(e)],'缺少唯一原生反序列化快照')
    ready=unique([e for e in probes if e['phase']=='ready' and same_read(e)],'缺少唯一读取后就绪快照')
    response=unique([e for e in events if e.get('kind')=='sandbox-io' and e['phase']=='io-response-observed' and process(e)==lp and e['data']['request']['requestId']==req['requestId']], '读取响应不唯一')
    completed=unique([e for e in probes if e['phase']=='archive-deserialize-result' and process(e)==lp and e['data']['handle']==req['handle'] and e['data']['filename'].casefold()==req['filename'].casefold() and e['data']['success'] is True], '反序列化返回不唯一')
    require(timestamp(response['utc'])<=timestamp(decoded['utc'])<=timestamp(completed['utc'])<=timestamp(ready['utc']), '玉环必须在原生反序列化阶段恢复，不能就绪后补生成')
    expected=('Npc',npc_id,pet_id,npc_id,npc_id,owner_id,'Npc')
    original=pet_identities(baseline)
    touching=[row for row in original if row[1]==npc_id or row[2]==pet_id or row[3]==npc_id or row[4]==npc_id]
    require(touching==[expected], '基线必须包含且仅包含一个目标玉环身份')
    for label,snapshot in [('保存前',before),('原生反序列化后',decoded),('就绪后',ready)]:
        require(pet_identities(snapshot)==original,label+'的玉环或原有宠物身份变化')
    stats=growth(before) if check_growth else None
    if check_growth:
        # 实机存档在原生反序列化后所有等级暂为零，Ready 时已完成经验换算。
        early=growth(decoded,decoding=True)
        waiting={k:dict(v,level=0) for k,v in stats.items()}
        require(early in (waiting,stats),'读取阶段宠物品质、天赋或等级异常')
        require(growth(ready)==stats,'就绪后等级、品质或天赋变化')
    return dict(status='cat-continuity-evidence-pass',roundtrip=chain,checkedGrowth=stats,
                identity=dict(independentCatCount=1,originalPetCount=len(original)-1,npcId=npc_id,petId=pet_id,ownerId=owner_id),
                limitation='已有玉环再次保存重启的证据检查；不替代首次招募验收、实际画面或退出清理。')

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--evidence',type=Path,required=True)
    parser.add_argument('--original-audit',type=Path,required=True)
    parser.add_argument('--expected-root',required=True)
    parser.add_argument('--npc-id',type=int,default=980501)
    parser.add_argument('--pet-id',type=int,default=980502)
    parser.add_argument('--owner-id',type=int,required=True)
    parser.add_argument('--check-growth',action='store_true',help='同时检查玉环和原宠物等级、品质、五项天赋')
    args=parser.parse_args()
    try:
        events=[json.loads(path.read_text(encoding='utf-8-sig')) for path in args.evidence.rglob('*.json')]
        audit=json.loads(args.original_audit.read_text(encoding='utf-8-sig'))
        print(json.dumps(verify_continuity(events,audit,args.expected_root,args.npc_id,args.pet_id,args.owner_id,check_growth=args.check_growth),ensure_ascii=False,indent=2))
        return 0
    except (EvidenceError,OSError,json.JSONDecodeError) as error:
        print(json.dumps(dict(status='not-proven',reason=str(error)),ensure_ascii=False,indent=2))
        return 1

if __name__=='__main__':raise SystemExit(main())
