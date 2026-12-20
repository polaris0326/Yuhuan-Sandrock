import copy
import sys
import unittest
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'scripts'))
from verify_cat_continuity import verify_continuity
from verify_roundtrip import EvidenceError
import test_cat_identity_evidence as identity_fixtures
from test_roundtrip_evidence import ROOT

class CatContinuityTests(unittest.TestCase):
    def setUp(self):
        original = identity_fixtures.CatIdentityTests(); original.setUp()
        self.events, self.audit = original.run_fixture()
        self.baseline = next(e for e in self.events if e['sequence'] == 900)
        self.baseline['data']['pets'].append(copy.deepcopy(original.cat))
        self.baseline['data']['count'] = 2

    def check(self):
        return verify_continuity(self.events, self.audit, ROOT, 980501, 980502, 1)

    def reject(self):
        with self.assertRaises(EvidenceError): self.check()

    def test_existing_cat_survives_native_restore(self):
        self.assertEqual(self.check()['status'], 'cat-continuity-evidence-pass')

    def test_growth_all_pets(self):
        for event in self.events:
            for p in event['data'].get('pets',[]):
                p.update(level=6,quality='Grade_3',attributes=[500,500,500,50,100])
        def strict():
            return verify_continuity(self.events,self.audit,ROOT,980501,980502,1,check_growth=True)
        self.assertEqual(strict()['checkedGrowth']['980501']['level'],6)
        decoded=next(e for e in self.events if e['phase']=='after-deserialize')
        for pet in decoded['data']['pets']:
            for field,wrong in [('level',5),('quality','Grade_2'),('attributes',[0]*5),('attributes',[500])]:
                saved=pet[field]
                pet[field]=wrong
                with self.subTest(field=field),self.assertRaises(EvidenceError):strict()
                pet[field]=saved
        for pet in decoded['data']['pets']:pet['level']=0
        self.assertEqual(strict()['checkedGrowth']['980501']['level'],6)
        for event in self.events:
            if event['phase']=='ready':
                for pet in event['data']['pets']:pet['level']=0
        with self.assertRaises(EvidenceError):strict()

    def test_respawn_only_after_native_decode_rejected(self):
        event=next(e for e in self.events if e['phase']=='after-deserialize')
        event['data']['pets'].pop(); event['data']['count']=1
        self.reject()

    def test_initial_cat_missing_is_not_continuity(self):
        self.baseline['data']['pets'].pop(); self.baseline['data']['count']=1; self.reject()

    def test_original_removed_during_decode_rejected(self):
        event=next(e for e in self.events if e['phase']=='after-deserialize')
        event['data']['pets'].pop(0); event['data']['count']=1; self.reject()

    def test_duplicate_native_cat_rejected(self):
        event=next(e for e in self.events if e['phase']=='after-deserialize')
        event['data']['pets'].append(copy.deepcopy(event['data']['pets'][-1]));event['data']['count']=3;self.reject()

    def test_owner_changed_rejected(self):
        next(e for e in self.events if e['phase']=='after-deserialize')['data']['pets'][-1]['ownerId']=2;self.reject()

    def test_decode_before_io_response_rejected(self):
        next(e for e in self.events if e['phase']=='after-deserialize')['utc']='2026-12-02T10:03:02Z';self.reject()

    def test_wrong_archive_handle_rejected(self):
        next(e for e in self.events if e['phase']=='after-deserialize')['data']['activeArchiveHandle']=9;self.reject()

    def test_wrong_root_rejected(self):
        for event in self.events:
            if event.get('kind')=='sandbox-io' and 'request' in event['data']:
                event['data']['request']['root']=r'C:\formal'
        self.reject()

    def test_formal_save_change_rejected(self):
        self.audit['Changed']=['old.save'];self.reject()

    def test_unrelated_extra_pet_is_not_hidden(self):
        extra=copy.deepcopy(self.baseline['data']['pets'][0]);extra['instId']=9000
        self.baseline['data']['pets'].append(extra);self.baseline['data']['count']=3;self.reject()

if __name__=='__main__':unittest.main()
