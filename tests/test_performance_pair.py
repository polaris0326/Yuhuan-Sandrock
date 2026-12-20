import copy
import json
from pathlib import Path
import tempfile
import unittest
from test_scene_identity import fixture,ROOT,make_bindings,log
from check_performance_pair import binding_details,inspect,pair


class PerformancePair(unittest.TestCase):
    def sample(self,base,backwards):
        folders=[]
        for i,scene in enumerate((False,"native",True,None)):
            events,audit,_,_=fixture(i)
            j=(2-i if backwards and i<3 else i)+(4 if backwards else 0)
            world="01234567"[j]*32
            path=base/str(j)
            (path/"events").mkdir(parents=True)
            folders.append(path)
            time=f"2026-12-16T00:0{j}:00Z"
            events[-1]["data"]["world"]=world
            for n,event in enumerate(events):
                event.update(processId=100+j,utc=time,processStartedUtc=time)
                (path/"events"/f"{n}.json").write_text(json.dumps(event))
            audit.update(Manifest=f"D:/backups/{j}",CheckedUtc=time)
            (path/"official.json").write_text(json.dumps(audit))
            binding=make_bindings()
            if i==0:binding=""
            elif i!=3:binding="\n".join(binding.splitlines()[:11])
            text=("Loading [Sandrock Cat Independent Identity 0.5.9]\nLoading [Sandrock Cat Appearance Preview 0.4.26]\nLoading [Sandrock Cat Local Save Sandbox 0.4.4]\n"
                  "SANDBOX_HOOKS_READY io=8 cloudWriteGuards=3\n"+binding+"\n"+log(scene).replace("abcd"[i]*32,world))
            (path/"LogOutput.log").write_text(text,encoding="utf8")
        return inspect(ROOT,[folders[3],*folders[:3]])

    def test_binding_attribution(self):
        with tempfile.TemporaryDirectory() as tmp:
            a=self.sample(Path(tmp),False)
            self.assertEqual(binding_details(a),[])
            a["bindingEvidence"]["preparations"][0].update(ms=3,frameMs=33.333)
            a["bindingEvidence"]["bindings"][1].update(ms=.5,frameMs=48)
            a["sceneBindings"]["native"]["preparations"][0].update(ms=3.1,frameMs=11)
            a["sceneBindings"]["custom"]["bindings"][0].update(hit=False,ms=4,frameMs=41)
            issues=binding_details(a)
            self.assertEqual([(r["process"],r["issues"]) for r in issues],
                             [(103,["frame"]),(101,["code"]),(102,["code","frame","cache"])])
            self.assertEqual(issues[0]["codeMs"],.5)
            self.assertEqual(issues[0]["frameMs"],48)

    def test_pair(self):
        with tempfile.TemporaryDirectory() as tmp:
            a=self.sample(Path(tmp),False)
            b=self.sample(Path(tmp),True)
            result=pair(a,b)
            self.assertTrue(result["screeningPassed"])
            self.assertFalse(result["gameAccepted"])
            self.assertEqual(result["rounds"][0]["native"]["frames"],1920)
            for x,y in ((a,a),(b,a)):
                with self.assertRaises(ValueError):pair(x,y)
            for field in ("audit","started","save","originals","owner","world"):
                bad=copy.deepcopy(b)
                bad["isolatedRuns"][1][field]=a["isolatedRuns"][1][field] if field in ("audit","started","world") else None
                with self.subTest(field=field),self.assertRaises(ValueError):pair(a,bad)
            bad=copy.deepcopy(b)
            first,last=bad["isolatedRuns"][::2]
            first["started"],last["started"]=last["started"],first["started"]
            with self.assertRaisesRegex(ValueError,"反序"):pair(a,bad)
            b.update(combinedScreeningPassed=False,reasons=["一次超限"])
            self.assertFalse(pair(a,b)["screeningPassed"])
