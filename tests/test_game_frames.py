import sys
import unittest
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/"scripts"))
from check_game_frames import assess,check_bindings


class Bindings(unittest.TestCase):
    def fixture(self):
        lines=["APPEARANCE_PORTRAITS: ready","APPEARANCE_PREVIEW: 隔离外观验证模式 preloadMs=22.24"]
        frame=11
        lines+=["APPEARANCE_PREP frame=8 built=True ms=2.500","APPEARANCE_WALL kind=prepare frame=8 next=9 focused=True ms=11.111",
                "APPEARANCE_PREP frame=9 built=False ms=1.000","APPEARANCE_WALL kind=prepare frame=9 next=10 focused=True ms=12.123",
                "APPEARANCE_PREP frame=10 built=False ms=0.900","APPEARANCE_WALL kind=prepare frame=10 next=11 focused=True ms=11.100"]
        for view,ms in (("world","2.001"),("interaction","0.750"),("world","1.003")):
            lines.append("[Info] APPEARANCE_APPLIED: NPC=980501; native-paced-v26; view="+view+"; native-paced-v26; staticFace=True; originalAnimator=True; customPoseJobs=0; dynamicUploads=0; nativeReference=False; visible=False")
            lines.append("[Info] APPEARANCE_ATTACH_MS="+ms+f" frame={frame} hit=True")
            lines.append(f"APPEARANCE_WALL kind=attach frame={frame} next={frame+1} focused=True ms=13.000")
            frame+=10
        return "\n".join(lines)

    def test_clean_and_slow(self):
        self.assertEqual(check_bindings(self.fixture())["overBudget"],[])
        for i,ms in enumerate(["2.001","0.750","1.003"]):
            self.assertEqual(check_bindings(self.fixture().replace(ms,"3,001"))["overBudget"],[i])

    def test_load(self):
        raw=self.fixture()
        self.assertEqual(check_bindings(raw)["peakPrepareMs"],2.5)
        self.assertEqual(check_bindings(raw.replace("hit=True","hit=False",1))["cacheMisses"],[0])
        self.assertEqual(check_bindings(raw.replace("12.123","33.334"))["slowFrames"],[["prepare",9]])
        for a,b in [("next=10","next=11"),("built=True","built=False"),("built=False","built=True"),("frame=8","frame=7"),("focused=True","focused=False"),
                    ("ms=2.500","ms=nan"),("kind=prepare","kind=attach"),("native-paced-v26","native-block-v7")]:
            with self.assertRaises(ValueError):check_bindings(raw.replace(a,b))
    def test_incomplete_or_wrong_session(self):
        log=self.fixture()
        for sample in [log+log,log+"\nAPPEARANCE_STOPPED",log.rsplit("\n",1)[0],log.rsplit("\n",2)[0],
                       log.replace("interaction","world"),log.replace("980501","8052"),log.replace("2.001","NaN"),
                       log.replace("native-paced-v26","native-light-v18"),log.replace("native-paced-v26","native-snout-v16"),log.replace("native-paced-v26","native-arc-v15"),log.replace("native-paced-v26","native-pad-v14"),log.replace("native-paced-v26","native-muzzle-v13b"),log.replace("native-paced-v26","native-lean-v11"),log.replace("native-paced-v26","native-fit-v6"),log.replace("native-paced-v26","native-rest-v5"),log.replace("native-paced-v26","native-seal-v4"),log.replace("native-paced-v26","native-ruff-v3"),log.replace("staticFace=True","staticFace=False")]:
            with self.subTest(sample=sample[-20:]),self.assertRaises(ValueError):
                check_bindings(sample)


def log(scene=None):
    group={False:"absent",True:"custom","native":"native",None:""}[scene]
    world={"absent":"a","native":"b","custom":"c","":"d"}[group]*32
    if scene=="native":scene=True
    name="AB" if scene is None else "SCENE"
    lines=["YUH_COMPARE_MODE "+("near" if scene is None else "scene"),name+"_START path=native-paced-v26 protocol=6 speed=1 width=1920 height=1080 quality=2 vsync=1 cap=60"+(f" world={world}" if scene is None else f" present={scene} group={group} world={world}")]
    for i in range(4):
        dynamic=scene is None and i in (1,2)
        visible=480 if scene is not False else 0
        flag=f"native={not dynamic}" if scene is None else f"present={scene} group={group}"
        counts="engine=480 cpu=0 cached=0 held=0 late=0 maxAge=0 main95=0.3 mainMax=1" if scene is None else "engine=0 cpu=0 cached=0 held=0 late=0 maxAge=0 main95=0.1 mainMax=0.5"
        lines.append(f"{name}_RESULT {flag} block={i} frames=480 visible={visible} {counts} mean=16.667 median=16.6 p95=17 p99=19 max=31 over33=0 over50=0 peakIndex=47 peakFrame={i*600+500} peakMain=0.02 peakGc=0 gcTotal=1")
    return "\n".join(lines+[name+"_END"])


class Check(unittest.TestCase):
    def test_launch_modes(self):
        for candidate in ("off","scene","load","near\nYUH_COMPARE_MODE near"):
            with self.assertRaisesRegex(ValueError,"启动"):
                assess(log().replace("MODE near","MODE "+candidate),log(False),log("native"),log(True))
        with self.assertRaisesRegex(ValueError,"版本"):
            assess(log().replace("native-paced-v26","native-split-v22"),log(False),log("native"),log(True))

    def test_conflicting_evidence(self):
        for bad in (log().replace("max=31", "max=51"),log().replace("over33=0","over33=3"),
                    log().replace("frames=480","frames=480.9"),log()+"\nAB_ABORT",
                    log().replace("protocol=6",""),log().replace("protocol=6","protocol=4"),
                    log().replace("d"*32,"a"*32),log().replace("world=","other="),log().replace("speed=1","speed=2"),
                    log()+"\nSCENE_START",log()+"\nIDENTITY_BLOCKED",
                    log().replace("engine=480 cpu=0 cached=0","engine=0 cpu=0 cached=480",1)):
            with self.subTest(bad=bad[:60]), self.assertRaises(ValueError):
                assess(bad,log(False),log("native"),log(True))

    def test_scope(self):
        result=assess(log(),log(False),log("native"),log(True))
        self.assertTrue(result["screeningPassed"])
        self.assertFalse(result["gameAccepted"])

    def test_overlapping_blocks(self):
        with self.assertRaisesRegex(ValueError,"重叠"):
            assess(log().replace("peakFrame=1100","peakFrame=501"),log(False),log("native"),log(True))

    def test_invalid(self):
        for a,b in [("AB_END",""),("block=3","block=2"),("visible=480","visible=0"),("mean=16.667","mean=nan"),
                    ("width=1920","width=800"),("frames=480","frames=6"),("engine=480","cached=480"),
                    ("engine=480 cpu=0 cached=0","engine=0 cpu=0 cached=480"),("native=False","native=True"),("AB_END","AB_END\nAPPEARANCE_STOPPED")]:
            with self.subTest(a=a,b=b),self.assertRaises(ValueError):
                assess(log().replace(a,b),log(False),log("native"),log(True))
        with self.assertRaises(ValueError):
            assess(log(),log(True),log("native"),log(True))

    def test_native_contract(self):
        for before,after in (("peakIndex=47","peakIndex=480"),("peakGc=0","peakGc=2"),("peakMain=0.02","peakMain=2"),("peakMain=0.02",""),("protocol=6","protocol=5"),("native-paced-v26","native-quiet-v23")):
            with self.subTest(before=before),self.assertRaises(ValueError):
                assess(log().replace(before,after),log(False),log("native"),log(True))
        for i in range(4):
            for path in ("", "path=native-load-v8","path=native-lean-v11","path=native-snout-v16","path=native-arc-v15","path=native-pad-v14","path=native-muzzle-v13","path=native-muzzle-v13b", "path=legacy","path=native-smile-v2","path=native-ruff-v3"):
                logs=[log(),log(False),log("native"),log(True)]
                logs[i]=logs[i].replace("path=native-paced-v26",path)
                with self.subTest(i=i,path=path),self.assertRaises(ValueError):
                    assess(*logs)
        for a,b in [("maxAge=0 main95=0.3","maxAge=1 main95=0.3"),("late=0","late=1"),
                    ("engine=480 cpu=0","engine=479 cpu=1"),
                    ("engine=480 cpu=0 cached=0 held=0","engine=479 cpu=0 cached=0 held=1")]:
            with self.subTest(a=a,b=b),self.assertRaises(ValueError):
                assess(log().replace(a,b),log(False),log("native"),log(True))

    def test_group(self):
        for native in (log(True),log(False),log("native").replace("b"*32,"a"*32),log("native").replace("group=native","group=custom",1)):
            with self.assertRaises(ValueError):assess(log(),log(False),native,log(True))
        result=assess(log(),log(False),log("native").replace("p95=17","p95=18.5"),log(True))
        self.assertIn("native-absent0 p95",result["reasons"])
        self.assertFalse(result["screeningPassed"])
    def test_regression(self):
        for a,b in [("main95=0.3 mainMax=1","main95=2 mainMax=4")]:
            self.assertFalse(assess(log().replace(a,b),log(False),log("native"),log(True))["screeningPassed"])
        for a,b in [("median=16.6 p95=17","median=17.2 p95=18"),("p95=17","p95=18.1"),("p99=19","p99=22"),("max=31 over33=0 over50=0","max=65 over33=1 over50=1")]:
            self.assertFalse(assess(log(),log(False),log("native"),log(True).replace(a,b))["screeningPassed"])


if __name__=="__main__":
    unittest.main()
