import copy
import sys
import unittest
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'scripts'))
from verify_cat_identity import verify_cat_snapshots, verify_cat_run
from verify_roundtrip import EvidenceError
from test_roundtrip_evidence import fixture, ROOT

class CatIdentityTests(unittest.TestCase):
    def setUp(self):
        original=dict(petType='Npc',instId=8050,petId=6,protoId=8050,npcId=8050,ownerId=1,origin='Npc')
        self.cat=dict(petType='Npc',instId=980501,petId=980502,protoId=980501,npcId=980501,ownerId=1,origin='Npc')
        self.baseline=dict(data=dict(count=1,duplicateIds=[],pets=[original]))
        self.before=copy.deepcopy(self.baseline)
        self.before['data']['pets'].append(self.cat); self.before['data']['count']=2
        self.decoded=copy.deepcopy(self.before); self.ready=copy.deepcopy(self.before)
    def check(self): return verify_cat_snapshots(self.baseline,self.before,self.decoded,self.ready,980501,980502,1)
    def reject(self):
        with self.assertRaises(EvidenceError):self.check()
    def test_independent_native_recovery(self):self.assertEqual(self.check()['independentCatCount'],1)
    def test_respawn_after_deserialize_rejected(self):self.decoded=copy.deepcopy(self.baseline);self.reject()
    def test_missing_original_rejected(self):self.decoded['data']['pets'].pop(0);self.decoded['data']['count']=1;self.reject()
    def test_replacement_of_original_rejected(self):self.ready['data']['pets'][0]['petId']=980502;self.reject()
    def test_duplicate_cat_rejected(self):self.ready['data']['pets'].append(copy.deepcopy(self.cat));self.ready['data']['count']=3;self.reject()
    def test_changed_identity_after_load_rejected(self):self.ready['data']['pets'][1]['instId']=980503;self.reject()
    def test_wrong_owner_rejected(self):self.decoded['data']['pets'][1]['ownerId']=0;self.reject()
    def test_preexisting_candidate_is_collision(self):self.baseline=copy.deepcopy(self.before);self.reject()
    def test_unrelated_extra_pet_rejected(self):
        extra=copy.deepcopy(self.cat);extra.update(instId=980600,protoId=980600,npcId=980600,petId=980601)
        self.decoded['data']['pets'].append(extra);self.decoded['data']['count']=3;self.reject()
    def test_foreign_pet_type_rejected(self):self.before['data']['pets'][1]['petType']='Monster';self.reject()
    def run_fixture(self):
        events,audit=fixture()
        before=next(e for e in events if e['phase']=='before-serialize')
        ready=next(e for e in events if e['phase']=='ready')
        baseline=copy.deepcopy(before);baseline.update(sequence=900,phase='ready',utc='2026-12-02T10:00:30Z')
        events.append(baseline)
        for e in (before,ready):e['data']['pets'].append(copy.deepcopy(self.cat));e['data']['count']=2
        decoded=copy.deepcopy(ready);decoded.update(sequence=901,phase='after-deserialize',utc='2026-12-02T10:03:04Z')
        events.append(decoded)
        return events,audit
    def test_full_roundtrip_linked_to_native_cat(self):
        events,audit=self.run_fixture()
        self.assertEqual(verify_cat_run(events,audit,ROOT,980501,980502,1)['status'],'cat-evidence-pass')
    def test_complete_roundtrip_without_native_cat_snapshot_fails(self):
        events,audit=self.run_fixture();events=[e for e in events if e['phase']!='after-deserialize']
        with self.assertRaises(EvidenceError):verify_cat_run(events,audit,ROOT,980501,980502,1)
    def test_complete_roundtrip_without_original_baseline_fails(self):
        events,audit=self.run_fixture();events=[e for e in events if e['sequence']!=900]
        with self.assertRaises(EvidenceError):verify_cat_run(events,audit,ROOT,980501,980502,1)
    def test_cat_snapshot_before_read_response_is_not_native_restore(self):
        events,audit=self.run_fixture()
        next(e for e in events if e['phase']=='after-deserialize')['utc']='2026-12-02T10:03:02.5Z'
        with self.assertRaises(EvidenceError):verify_cat_run(events,audit,ROOT,980501,980502,1)

if __name__=='__main__':unittest.main()
