"""只用合成事件，不接触游戏或真实存档。"""
import unittest
from test_scene_identity import fixture
from check_pet_meal import verify_meal
from verify_roundtrip import EvidenceError


def sample():
    events,audit,root,_=fixture(1)
    audit["CheckedUtc"]="2026-12-15T00:00:06Z"
    ready=events[-1]
    ready["session"]="one"
    observer=dict(ready,phase="gameplay-observer-ready",data=dict(npc=980501))
    data=dict(world=ready["data"]["world"],npc=980501,owner=8000,id=91,count=2,
              before=12,after=10,level=1,newLevel=2,exp=80,newExp=5,exact=True)
    meal=dict(ready,phase="pet-meal",data=data,utc="2026-12-15T00:00:05Z")
    return events+[observer,meal],audit,root,91,2


class MealTests(unittest.TestCase):
    def test_positive(self):
        args=sample()
        self.assertEqual(verify_meal(*args)["inventory"],[12,10])
        args[0][-1]["data"].update(newLevel=1,newExp=90)
        result=verify_meal(*args)
        self.assertTrue(result["observedMeal"])
        self.assertFalse(result["shortcutVerified"] or result["persistenceVerified"])

    def test_false_claims(self):
        for key,value in (("npc",8052),("world","x"),("owner",1),("id",90),("count",1),
                          ("after",11),("before",True),("newExp",-1),("level",0),
                          ("newLevel",1),("newLevel",0),("exp",0.5),("exact",False)):
            args=sample()
            args[0][-1]["data"][key]=value
            with self.subTest(field=key),self.assertRaises(EvidenceError):
                verify_meal(*args)

    def test_missing_or_mixed(self):
        for changes in (dict(session="old"),dict(processId=90),dict(utc="2026-12-15T00:00:07Z"),
                        dict(utc="2026-12-15T00:00:00Z")):
            args=sample()
            args[0][-1].update(changes)
            with self.assertRaises(EvidenceError):verify_meal(*args)
        e,a,r,i,n=sample()
        for events in (e[:-1],e+[e[-1]],e[:-2]+[e[-1]]):
            with self.assertRaises(EvidenceError):verify_meal(events,a,r,i,n)
        with self.assertRaises(EvidenceError):verify_meal(e,dict(a,Unchanged=False),r,i,n)


if __name__=="__main__":
    unittest.main()
