import copy
import sys
import unittest
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'scripts'))
from verify_roundtrip import verify, EvidenceError

ROOT = r'G:\test\isolated'
HASH = 'A' * 64
GAME = 'B' * 64

def fixture():
    events = []
    seq = {}
    def add(kind, pid, utc, phase, data):
        session = kind + str(pid)
        seq[session] = seq.get(session, 0) + 1
        events.append(dict(schema=1 if kind=='sandbox-io' else 3, kind=kind,
            session=session, sequence=seq[session], processId=pid,
            processStartedUtc='2026-12-02T10:%02d:00Z' % (0 if pid==1 else 2),
            utc='2026-12-02T10:'+utc+'Z', phase=phase, data=copy.deepcopy(data)))
    fp = dict(exists=True, length=3, sha256=HASH, error=None)
    for pid, minute in [(1, '00'), (2, '02')]:
        add('sandbox-io',pid,minute+':01','sandbox-io-loaded',dict(root=ROOT,gameHash=GAME,version='0.3.0'))
        add('pet-probe',pid,minute+':01','probe-loaded',dict(gameHash=GAME,version='0.3.0'))
    save = dict(requestId='save1',handle=11,operation='SaveFile',filename='test.save',root=ROOT,before=None,payload=fp)
    pet=dict(petType='Npc',instId=8050,petId=6,protoId=8050,npcId=8050,ownerId=1,origin='Npc')
    pets=dict(count=1,duplicateIds=[],pets=[pet],activeArchive='test.save',activeArchiveHandle=2)
    add('pet-probe',1,'00:59','before-serialize',pets)
    add('sandbox-io',1,'01:00','io-begin',dict(request=save))
    add('sandbox-io',1,'01:01','io-response-observed',dict(request=save,result='Successful',success=True,file=fp,responsePayload=None,bytesMatch=True))
    add('sandbox-io',1,'01:02','io-request-returned',dict(request=save,result='Successful',success=True))
    add('pet-probe',1,'01:03','archive-save-io-result',dict(handle=11,result='Successful',success=True))
    load = dict(requestId='load1',handle=2,operation='LoadFile',filename='test.save',root=ROOT,before=fp,payload=None)
    add('pet-probe',2,'03:00','archive-load-requested',dict(filename='test.save'))
    add('pet-probe',2,'03:01','archive-load-request-result',dict(filename='test.save',accepted=True))
    add('sandbox-io',2,'03:02','io-begin',dict(request=load))
    add('sandbox-io',2,'03:03','io-response-observed',dict(request=load,result='Successful',success=True,file=fp,responsePayload=fp,bytesMatch=True))
    add('sandbox-io',2,'03:04','io-request-returned',dict(request=load,result='Successful',success=True))
    add('pet-probe',2,'03:05','archive-deserialize-result',dict(filename='test.save',handle=2,success=True))
    add('pet-probe',2,'03:06','ready',pets)
    audit=dict(Unchanged=True,ExpectedFileCount=76,ActualFileCount=76,Added=[],Removed=[],Changed=[],CheckedUtc='2026-12-02T10:04:00Z')
    return events,audit

class RoundtripTests(unittest.TestCase):
    def setUp(self): self.events,self.audit=fixture()
    def check(self): return verify(self.events,self.audit,ROOT)
    def reject(self):
        with self.assertRaises(EvidenceError): self.check()
    def find(self,phase,pid=None): return next(e for e in self.events if e['phase']==phase and (pid is None or e['processId']==pid))
    def test_full_chain(self): self.assertEqual(self.check()['filename'],'test.save')
    def test_same_process_is_not_restart(self):
        for e in self.events:
            if e['processId']==2: e['processId']=1; e['processStartedUtc']='2026-12-02T10:00:00Z'
        self.reject()
    def test_reload_process_must_start_after_save(self):
        for e in self.events:
            if e['processId']==2: e['processStartedUtc']='2026-12-02T10:00:30Z'
        self.reject()
    def test_saved_file_missing(self): self.find('io-response-observed',1)['data']['file']['exists']=False; self.reject()
    def test_no_trust_in_bytes_match_flag(self): self.find('io-response-observed',1)['data']['file']['sha256']='C'*64; self.reject()
    def test_reload_bytes_differ(self): self.find('io-response-observed',2)['data']['responsePayload']['sha256']='D'*64; self.reject()
    def test_callback_required(self): self.events.remove(self.find('archive-save-io-result')); self.reject()
    def test_callback_failure(self): self.find('archive-save-io-result')['data']['success']=False; self.reject()
    def test_main_menu_read_is_not_game_load(self): self.events.remove(self.find('archive-deserialize-result')); self.reject()
    def test_deserializer_failure(self): self.find('archive-deserialize-result')['data']['success']=False; self.reject()
    def test_rejected_load(self): self.find('archive-load-request-result')['data']['accepted']=False; self.reject()
    def test_wrong_file(self): self.find('archive-deserialize-result')['data']['filename']='another.save'; self.reject()
    def test_wrong_root(self): self.find('io-response-observed',1)['data']['request']['root']=r'C:\formal'; self.reject()
    def test_original_changed(self): self.audit['Changed']=['user.save']; self.reject()
    def test_original_audit_too_early(self): self.audit['CheckedUtc']='2026-12-02T10:01:00Z'; self.reject()
    def test_missing_begin(self): self.events.remove(self.find('io-begin',1)); self.reject()
    def test_rejected_save_request(self): self.find('io-request-returned',1)['data']['success']=False; self.reject()
    def test_mismatched_game_build(self): self.find('probe-loaded',2)['data']['gameHash']='E'*64; self.reject()
    def test_duplicate_event(self): self.events.append(copy.deepcopy(self.events[0])); self.reject()
    def test_no_evidence_fails(self): self.events=[]; self.reject()
    def test_ready_required(self): self.events.remove(self.find('ready')); self.reject()
    def test_original_pet_identity_changed(self): self.find('ready')['data']['pets'][0]['instId']=9999; self.reject()
    def test_duplicate_pet_rejected(self): self.find('ready')['data']['duplicateIds']=['Npc:8050']; self.reject()
    def test_other_load_handle_is_not_this_read(self): self.find('archive-deserialize-result')['data']['handle']=99; self.reject()
    def test_unrelated_ready_is_not_this_read(self): self.find('ready')['data']['activeArchiveHandle']=99; self.reject()
    def test_ready_for_other_file(self): self.find('ready')['data']['activeArchive']='other.save'; self.reject()
    def test_ready_before_decode_is_not_completion(self): self.find('ready')['utc']='2026-12-02T10:03:04Z'; self.reject()

if __name__=='__main__': unittest.main()
