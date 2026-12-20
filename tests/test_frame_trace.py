import json
from pathlib import Path
import tempfile
import unittest
from test_scene_identity import fixture, ROOT
from check_frame_trace import compare, parse_trace, MODES


def sample(mode,world):
    rows=["Loading [Sandrock Cat Independent Identity 0.5.9]","Loading [Sandrock Cat Appearance Preview 0.4.26]","Loading [Sandrock Cat Local Save Sandbox 0.4.4]",
          "SANDBOX_HOOKS_READY io=8 cloudWriteGuards=3","YUH_COMPARE_MODE load","YUH_LOAD_MODE "+mode]
    if mode=="custom":
        rows.extend(["APPEARANCE_PREP frame=105 built=True","APPEARANCE_PREP frame=106 built=False","APPEARANCE_PREP frame=107 built=False"])
    if mode!="native":
        rows.append("YUH_VIEW_SCHEDULE frame=100 prepare=105 reason=live")
        rows.extend(["APPEARANCE_APPLIED: NPC=980501; native-paced-v26; view=world; native-paced-v26; staticFace="+
                     str(mode=="custom")+"; originalAnimator=True; customPoseJobs=0; dynamicUploads=0; nativeReference=False; visible=True",
                     "APPEARANCE_ATTACH_MS=1 frame=108 hit=True"])
    rows.extend(["YUH_LOAD_SERIES mode="+mode+" start=100 width=2560 height=1440 quality=0 ms="+",".join(["12"]*180),
                 "YUH_TRACE_BEGIN mode="+mode+" world="+world+" start=1000 n=2400 hz=1000000 width=2560 height=1440 quality=0 vsync=0 cap=-1 speed=1"])
    rows.insert(-1,"YUH_STARTUP_BEGIN mode="+mode+" world=loading start=101 n=179 hz=1000000 width=2560 height=1440 quality=0 vsync=0 cap=-1 speed=0")
    for i in range(0,179,16):
        rows.insert(-1,"YUH_STARTUP_ROWS offset="+str(i)+" data="+";".join(["10000,100,50,0,4000,0,0,0,0,0"]*min(16,179-i)))
    rows.insert(-1,"YUH_STARTUP_END mode="+mode)
    for i in range(150):
        series=["11000,100,50,0,4000,0,1,0,0,0"]*16
        if i==90:
            series[6]="40461,600,97,320,15000,1,1,1,18,10"
        rows.append("YUH_TRACE_ROWS offset="+str(i*16)+" data="+";".join(series))
    return "\n".join(rows+["YUH_TRACE_END mode="+mode])


class TraceTests(unittest.TestCase):
    def test_correlate(self):
        s=sample("custom","b"*32)
        v=parse_trace(s,"custom","b"*32)
        self.assertEqual((v["frames"],v["over33"],v["over50"]),(2400,1,0))
        self.assertEqual(v["asyncTimingSamples"],1)
        self.assertEqual((v["guardFrames"],v["guardP95Ms"],v["guardTotalMs"]),(1,.32,.32))
        self.assertEqual(v["peakFrame"]["frame"],2446)
        hit,=v["framesAtLeast20ms"]
        self.assertEqual((hit["frame"],hit["ms"],hit["appearanceMs"],hit["guardMs"],hit["collections"]),(2446,40.461,.697,.32,1))

    def test_reject(self):
        s=sample("custom","b"*32)
        for a,b in [("offset=16 ","offset=0 "),("world=","world=d"),("YUH_TRACE_END","YUH_TRACE_ABORT"),
                    ("hz=1000000","hz=0"),("600,97,320","600,97,601"),("40461","20"),("speed=1","speed=nan"),
                    (",1,0,0,0",",0,0,0,0"),("11000,","-5,"),("n=2400","n=2399")]:
            with self.subTest(key=a),self.assertRaises(ValueError):
                parse_trace(s.replace(a,b),"custom","b"*32)

    def test_compare(self):
        with tempfile.TemporaryDirectory() as tmp:
            roots=[]
            for i,mode in enumerate(MODES,1):
                root=Path(tmp)/mode
                (root/"events").mkdir(parents=True)
                roots.append(root)
                events,audit,_,_=fixture(i)
                for j,e in enumerate(events):
                    (root/"events"/f"{j}.json").write_text(json.dumps(e),encoding="utf8")
                (root/"official.json").write_text(json.dumps(audit),encoding="utf8")
                (root/"LogOutput.log").write_text(sample(mode,events[-1]["data"]["world"]),encoding="utf8")
            r=compare(ROOT,roots)
            self.assertFalse(r["gameAccepted"])
            self.assertEqual(set(r["groups"]),set(MODES))
            with self.assertRaises(ValueError):compare(ROOT,roots[::-1])
            with self.assertRaises(ValueError):compare(ROOT,roots[:2])
            p=roots[1]/"LogOutput.log"
            log=p.read_text(encoding="utf8")
            for a,b in [("staticFace=False","staticFace=True"),("width=2560","width=1920"),("0.4.26","0.4.25"),("0.5.9","0.5.8"),
                        ("0.4.26","0.4.260"),("0.4.4","0.4.3"),("Guards=3","Guards=2"),("MODE load","MODE off"),
                        ("start=101","start=102"),("n=179","n=178")]:
                p.write_text(log.replace(a,b),encoding="utf8")
                with self.assertRaises(ValueError):compare(ROOT,roots)
