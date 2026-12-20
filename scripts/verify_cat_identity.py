"""核验独立猫在原生反序列化阶段已经恢复，而不是就绪后重新生成。"""
import argparse
import json
from pathlib import Path
from verify_roundtrip import EvidenceError, pet_identities, require, verify, timestamp, process

def verify_cat_snapshots(baseline,before,decoded,ready,npc_id,pet_id,owner_id):
    require(type(npc_id) is int and npc_id>5000 and type(pet_id) is int and pet_id>0 and type(owner_id) is int and owner_id>0,'无效独立身份或所有者')
    original=pet_identities(baseline)
    expected=('Npc',npc_id,pet_id,npc_id,npc_id,owner_id,'Npc')
    def touches(row):return row[1]==npc_id or row[2]==pet_id or row[3]==npc_id or row[4]==npc_id
    require(not any(touches(row) for row in original),'新增身份已在初始快照中占用')
    for label,snapshot in [('保存前',before),('原生反序列化后',decoded),('就绪后',ready)]:
        rows=pet_identities(snapshot)
        require(rows==original|{expected},label+'必须保留全部原宠物并且只增加一只指定独立猫')
    return dict(independentCatCount=1,originalPetCount=len(original),npcId=npc_id,petId=pet_id,ownerId=owner_id)

def verify_cat_run(events,audit,root,npc_id,pet_id,owner_id):
    chain=verify(events,audit,root)
    def one_request(request_id):
        matches=[e for e in events if e.get('phase')=='io-begin' and e['data']['request']['requestId']==request_id]
        require(len(matches)==1,'存读档请求身份不唯一')
        return matches[0]
    save=one_request(chain['saveRequestId']);load=one_request(chain['loadRequestId'])
    sp,lp=process(save),process(load)
    snapshots=[e for e in events if e.get('kind')=='pet-probe' and process(e)==sp and e['phase']=='before-serialize' and timestamp(e['utc'])<=timestamp(save['utc'])]
    require(snapshots,'缺少保存前快照')
    before=max(snapshots,key=lambda e:timestamp(e['utc']))
    baselines=[e for e in events if e.get('kind')=='pet-probe' and process(e)==sp and e['phase']=='ready' and e['data'].get('activeArchive') and timestamp(e['utc'])<timestamp(before['utc'])]
    require(baselines,'缺少创建独立猫前的原宠物基线')
    baseline=min(baselines,key=lambda e:timestamp(e['utc']))
    request=load['data']['request']
    def same_read(e):
        return process(e)==lp and e['data'].get('activeArchiveHandle')==request['handle'] and (e['data'].get('activeArchive') or '').casefold()==request['filename'].casefold()
    decoded=[e for e in events if e.get('phase')=='after-deserialize' and same_read(e) and timestamp(e['utc'])>=timestamp(load['utc'])]
    ready=[e for e in events if e.get('phase')=='ready' and same_read(e) and timestamp(e['utc'])>=timestamp(load['utc'])]
    require(len(decoded)==1 and len(ready)==1,'需要同一读取的唯一原生反序列化快照与就绪快照')
    responses=[e for e in events if e.get('phase')=='io-response-observed' and process(e)==lp and e['data']['request']['requestId']==request['requestId']]
    completed=[e for e in events if e.get('phase')=='archive-deserialize-result' and process(e)==lp and e['data']['handle']==request['handle'] and e['data']['filename'].casefold()==request['filename'].casefold() and e['data']['success'] is True]
    require(len(responses)==1 and len(completed)==1,'读取响应或反序列化结果不唯一')
    require(timestamp(responses[0]['utc'])<=timestamp(decoded[0]['utc'])<=timestamp(completed[0]['utc'])<=timestamp(ready[0]['utc']),'原生恢复快照必须位于读取完成、反序列化返回和就绪之间')
    identity=verify_cat_snapshots(baseline,before,decoded[0],ready[0],npc_id,pet_id,owner_id)
    return dict(status='cat-evidence-pass',roundtrip=chain,identity=identity,
        limitation='仅核验一次重启的已提供证据；仍须第二次重启验证不重复及人工确认画面/清理。')

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--evidence',type=Path,required=True)
    parser.add_argument('--original-audit',type=Path,required=True)
    parser.add_argument('--expected-root',required=True)
    parser.add_argument('--npc-id',type=int,required=True)
    parser.add_argument('--pet-id',type=int,required=True)
    parser.add_argument('--owner-id',type=int,required=True)
    args=parser.parse_args()
    try:
        events=[json.loads(p.read_text(encoding='utf-8-sig')) for p in args.evidence.rglob('*.json')]
        audit=json.loads(args.original_audit.read_text(encoding='utf-8-sig'))
        print(json.dumps(verify_cat_run(events,audit,args.expected_root,args.npc_id,args.pet_id,args.owner_id),ensure_ascii=False,indent=2))
        return 0
    except (ValueError,OSError,KeyError,TypeError,AttributeError) as error:
        print(json.dumps(dict(status='not-proven',reason=str(error)),ensure_ascii=False,indent=2))
        return 1

if __name__=='__main__':raise SystemExit(main())
