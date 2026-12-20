"""只读核验隔离保存与重启读取证据；不启动游戏、不修改存档。"""
import argparse
import datetime as dt
import json
import ntpath
import re
from pathlib import Path

class EvidenceError(ValueError):
    pass

def verify(events, original_audit, expected_root):
    try:
        return _verify(events, original_audit, expected_root)
    except EvidenceError:
        raise
    except (KeyError, TypeError, ValueError, AttributeError) as error:
        raise EvidenceError('证据字段缺失或类型无效：'+str(error)) from error

def require(ok, message):
    if not ok:
        raise EvidenceError(message)

def timestamp(value):
    result = dt.datetime.fromisoformat(value.replace('Z', '+00:00'))
    require(result.tzinfo is not None, '证据时间缺少时区')
    return result

def process(event):
    require(type(event['processId']) is int and event['processId'] > 0, '无效进程身份')
    return event['processId'], timestamp(event['processStartedUtc'])

def normalized_root(value):
    require(isinstance(value,str) and ntpath.isabs(value), '根目录必须为绝对路径')
    return ntpath.normcase(ntpath.normpath(value))

def fingerprint(value):
    require(value and value['exists'] is True and value.get('error') is None, '文件/内存指纹缺失或读取失败')
    require(type(value['length']) is int and value['length'] > 0, '无效存档长度')
    require(re.fullmatch(r'[0-9a-fA-F]{64}', value['sha256']) is not None, '无效 SHA256')
    return value['sha256'].upper(), value['length']

def pet_identities(event):
    data=event['data']
    require(data['duplicateIds']==[] and data['count']==len(data['pets']), '宠物快照重复或数量不一致')
    fields=('petType','instId','petId','protoId','npcId','ownerId','origin')
    rows=[tuple(p[field] for field in fields) for p in data['pets']]
    identities=[(p['petType'],p['instId']) for p in data['pets']]
    require(len(identities)==len(set(identities)), '宠物身份重复')
    return set(rows)

def _verify(events, audit, expected_root):
    root=normalized_root(expected_root)
    records=[e for e in events if e.get('kind') in ('sandbox-io','pet-probe')]
    require(records, '没有 0.3.0 存读档关联证据')
    seen=set()
    for e in records:
        require(e['schema']==(1 if e['kind']=='sandbox-io' else 3), '证据 schema 不匹配')
        key=e['kind'],e['session'],e['sequence']
        require(key not in seen, '重复事件，不能重复计数或混合复制的证据目录')
        seen.add(key)
        require(timestamp(e['utc'])>=process(e)[1], '事件早于进程启动')
    require(audit['Unchanged'] is True and audit['Added']==[] and audit['Removed']==[] and audit['Changed']==[], '正式存档存在变化或未核验')
    require(type(audit['ExpectedFileCount']) is int and audit['ExpectedFileCount']>0 and audit['ExpectedFileCount']==audit['ActualFileCount'], '正式存档核验数量不一致')

    def find(phase, proc, predicate=lambda e:True):
        return [e for e in records if e['phase']==phase and process(e)==proc and predicate(e)]

    def game_build(proc):
        io=find('sandbox-io-loaded',proc)
        probe=find('probe-loaded',proc)
        require(len(io)==1 and len(probe)==1, '缺少唯一的插件加载证据')
        require(normalized_root(io[0]['data']['root'])==root, '插件测试根目录不匹配')
        hashes=[e['data']['gameHash'] for e in io+probe]
        require(hashes[0]==hashes[1] and re.fullmatch(r'[0-9a-fA-F]{64}',hashes[0]), '插件记录的游戏构建不一致')
        return hashes[0].upper()

    def transaction(response):
        data=response['data']; req=data['request']; proc=process(response)
        require(data['success'] is True and data['result']=='Successful' and data['bytesMatch'] is True, 'I/O 响应未成功匹配字节')
        require(normalized_root(req['root'])==root, 'I/O 路由不在指定测试根目录')
        filename=req['filename']
        require(ntpath.basename(filename)==filename and ':' not in filename and filename.lower().endswith('.save'), '不是安全的存档文件名')
        related=lambda e:e['data']['request']['requestId']==req['requestId']
        begins=find('io-begin',proc,related); returns=find('io-request-returned',proc,related)
        require(len(begins)==1 and len(returns)==1, '请求起点或返回证据不唯一/缺失')
        begin=begins[0]; returned=returns[0]
        require(begin['data']['request']==req and returned['data']['request']==req, '请求关联字段被混用')
        require(returned['data']['success'] is True and returned['data']['result']=='Successful', 'I/O 请求被拒绝')
        require(timestamp(begin['utc'])<=timestamp(response['utc']) and timestamp(begin['utc'])<=timestamp(returned['utc']), '请求事件顺序错误')
        disk=fingerprint(data['file'])
        if req['operation']=='SaveFile':
            require(fingerprint(req['payload'])==disk, '保存输入与落盘内容不一致')
        elif req['operation']=='LoadFile':
            require(fingerprint(req['before'])==disk==fingerprint(data['responsePayload']), '读取前后或返回字节不一致')
        else:
            raise EvidenceError('未知存读档操作')
        return req,proc,disk,begin

    responses=[e for e in records if e['kind']=='sandbox-io' and e['phase']=='io-response-observed']
    failures=[]
    for save in responses:
        if save['data']['request']['operation']!='SaveFile': continue
        try:
            sr,sp,sf,sbegin=transaction(save)
            build=game_build(sp)
            callbacks=find('archive-save-io-result',sp,lambda e:e['data']['handle']==sr['handle'] and e['data']['success'] is True and e['data']['result']=='Successful' and timestamp(e['utc'])>=timestamp(save['utc']))
            require(callbacks, '缺少原生保存完成回调')
            snapshots=find('before-serialize',sp,lambda e:timestamp(e['utc'])<=timestamp(sbegin['utc']))
            require(snapshots, '缺少保存前宠物快照')
            before=max(snapshots,key=lambda e:timestamp(e['utc']))
            for load in responses:
                if load['data']['request']['operation']!='LoadFile': continue
                try:
                    lr,lp,lf,lbegin=transaction(load)
                    require(lp!=sp and lp[1]>max(timestamp(e['utc']) for e in callbacks), '不是保存完成后重启的新进程')
                    require(game_build(lp)==build, '两次启动的游戏构建不同')
                    require(lr['filename'].casefold()==sr['filename'].casefold() and lf==sf, '重启后读取的文件或字节不一致')
                    same_name=lambda e:e['data']['filename'].casefold()==lr['filename'].casefold()
                    requests=find('archive-load-requested',lp,lambda e:same_name(e) and timestamp(e['utc'])<=timestamp(lbegin['utc']))
                    accepted=find('archive-load-request-result',lp,lambda e:same_name(e) and e['data']['accepted'] is True and timestamp(e['utc'])<=timestamp(lbegin['utc']))
                    require(requests and accepted, '缺少原生读档请求或接受结果')
                    decoded=find('archive-deserialize-result',lp,lambda e:same_name(e) and e['data']['handle']==lr['handle'] and e['data']['success'] is True and timestamp(e['utc'])>=timestamp(load['utc']))
                    require(decoded, '只有文件预读，没有成功反序列化证据')
                    decode=min(decoded,key=lambda e:timestamp(e['utc']))
                    ready=find('ready',lp,lambda e:e['data'].get('activeArchiveHandle')==lr['handle'] and (e['data'].get('activeArchive') or '').casefold()==lr['filename'].casefold() and timestamp(e['utc'])>=timestamp(decode['utc']))
                    require(ready, '读取后宠物模块尚未就绪')
                    after=min(ready,key=lambda e:timestamp(e['utc']))
                    require(pet_identities(before)==pet_identities(after), '保存前后原有宠物身份不同')
                    require(timestamp(audit['CheckedUtc'])>=timestamp(after['utc']), '正式存档核验早于本轮完成')
                    return dict(status='evidence-pass', filename=sr['filename'], sha256=sf[0], length=sf[1],
                        saveProcessId=sp[0], reloadProcessId=lp[0], saveRequestId=sr['requestId'], loadRequestId=lr['requestId'],
                        originalPetCount=len(pet_identities(before)), limitation='仅核验已提供的证据链；仍须人工确认实际游戏状态和退出清理，不证明独立猫已实现。')
                except EvidenceError as error: failures.append(str(error))
        except EvidenceError as error: failures.append(str(error))
    raise EvidenceError('没有完整的保存重启证据链。'+'；'.join(dict.fromkeys(failures)))

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--evidence',type=Path,required=True)
    parser.add_argument('--original-audit',type=Path,required=True)
    parser.add_argument('--expected-root',required=True)
    args=parser.parse_args()
    try:
        events=[json.loads(p.read_text(encoding='utf-8-sig')) for p in args.evidence.rglob('*.json')]
        audit=json.loads(args.original_audit.read_text(encoding='utf-8-sig'))
        print(json.dumps(verify(events,audit,args.expected_root),ensure_ascii=False,indent=2))
        return 0
    except (EvidenceError,OSError,json.JSONDecodeError) as error:
        print(json.dumps(dict(status='not-proven',reason=str(error)),ensure_ascii=False,indent=2))
        return 1

if __name__=='__main__':
    raise SystemExit(main())
