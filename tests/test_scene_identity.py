"""使用合成事件检查三组读档、身份与性能证据。"""
import copy
import sys
import unittest
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/"scripts"))
from check_scene_identity import identity, compare, complete
from check_game_frames import assess, combine, check_bindings
from test_game_frames import Bindings as _Fixture, log
make_bindings=_Fixture().fixture
del _Fixture

ROOT=r"D:\Game\BepInEx\plugins\YuhuanPet\state\saves"


def fixture(index):
    events=[]
    time="2026-12-15T00:00:00Z"
    def add(kind,phase,**data):
        events.append(dict(processId=index+1,processStartedUtc=time,utc=time,kind=kind,phase=phase,data=data))
    audit=dict(Unchanged=True,Added=[],Removed=[],Changed=[],ExpectedFileCount=4,ActualFileCount=4,
               BackupFilesRechecked=True,Manifest="D:/backups/"+str(index),CheckedUtc=time)
    add("sandbox-io","sandbox-io-loaded",root=ROOT,gameHash="a"*64)
    fp=dict(sha256=("a" if index==0 else "b")*64,length=8,exists=True)
    req=dict(before=fp,operation="LoadFile",root=ROOT,handle=4,filename="game.save")
    add("sandbox-io","io-begin",request=dict(req,handle=2))
    add("sandbox-io","io-begin",request=dict(req,handle=3,filename="KeyBind.cfg"))
    add("sandbox-io","io-begin",request=req)
    add("sandbox-io","io-response-observed",request=req,file=fp,responsePayload=fp,success=True,bytesMatch=True)
    pets=[dict(petType="Npc",instId=8051,petId=1,protoId=8051,npcId=8051,ownerId=8000,origin="Npc",state="Dispatch")]
    if index:
        pets.append(dict(pets[0],instId=980501,petId=980502,protoId=980501,npcId=980501,state="Follow"))
    for phase in ("after-deserialize","ready"):
        add("pet-probe",phase,activeArchive="game.save",activeArchiveHandle=4,pets=copy.deepcopy(pets),count=len(pets),duplicateIds=[])
    add("identity-runtime","identity-world-ready",alreadyPresent=index!=0,world="abcd"[index]*32,ownerId=8000)
    return events,audit,ROOT,index!=0


class Evidence(unittest.TestCase):
    def test_groups(self):
        rows=[identity(*fixture(i)) for i in range(3)]
        report=assess(log(),log(False),log("native"),log(True))
        self.assertEqual(compare(rows,report["worlds"]),rows)
        self.assertTrue(combine(report,check_bindings(make_bindings()))["combinedScreeningPassed"])
        for k in ("process","world","game","audit","save","owner","originals"):
            bad=copy.deepcopy(rows)
            bad[2][k]=bad[1][k] if k in ("process","world","audit") else "bad"
            with self.subTest(k=k),self.assertRaises(ValueError):compare(bad,report["worlds"])

    def test_all_runs(self):
        rows=[identity(*fixture(i)) for i in range(3)]
        near=identity(*fixture(3))
        def report():
            return combine(assess(log(),log(False),log("native"),log(True)),check_bindings(make_bindings()))
        first="\n".join(make_bindings().splitlines()[:11])+"\n"
        logs=[log(False),first+log("native"),first+log(True)]
        self.assertTrue(complete(report(),near,rows,logs)["combinedScreeningPassed"])
        for key in ("save","game","world","audit","owner","originals","process"):
            bad=dict(near)
            bad[key]=rows[0][key] if key in ("world","audit","process","save") else "bad"
            with self.subTest(key=key),self.assertRaises(ValueError):complete(report(),bad,rows,logs)
        for i in (1,2):
            changed=logs.copy()
            changed[i]=logs[i].replace("2.001","3.001")
            self.assertFalse(complete(report(),near,rows,changed)["combinedScreeningPassed"])
            for invalid in (make_bindings()+logs[i],logs[i].replace(first,""),logs[i].replace(first,"")+first):
                changed[i]=invalid
                with self.assertRaises(ValueError):complete(report(),near,rows,changed)
        with self.assertRaises(ValueError):complete(report(),near,rows,[first+logs[0],*logs[1:]])

    def test_malformed(self):
        for idx,key,value in [(0,"root",r"D:\Other"),(4,"bytesMatch",False),(4,"responsePayload",None),
                              (5,"activeArchiveHandle",2),(6,"duplicateIds",[980501]),(7,"alreadyPresent",False)]:
            e,a,r,p=fixture(1)
            e[idx]["data"][key]=value
            with self.subTest(key=key),self.assertRaises(ValueError):identity(e,a,r,p)
        e,a,r,p=fixture(1)
        e[6]["data"]["pets"][-1]["state"]="Default"
        with self.assertRaises(ValueError):identity(e,a,r,p)
        e,a,r,p=fixture(1)
        with self.assertRaises(ValueError):identity(e,dict(a,BackupFilesRechecked=False),r,p)
        with self.assertRaises(ValueError):identity(e+e[-1:],a,r,p)

    def test_performance_rejections(self):
        for a,b in [("ms=2.500","ms=3.001"),("ms=12.123","ms=33.334"),("2.001","3.002"),("hit=True","hit=False")]:
            run=assess(log(),log(False),log("native"),log(True))
            self.assertFalse(combine(run,check_bindings(make_bindings().replace(a,b)))["combinedScreeningPassed"])
        run=assess(log(),log(False),log("native"),log(True))
        self.assertFalse(combine(run,None)["combinedScreeningPassed"])


if __name__=="__main__":
    unittest.main()
