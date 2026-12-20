import unittest,sys
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/"scripts"))
from check_load_window import parse_window

class LoadWindow(unittest.TestCase):
    def fixture(self):
        return ("APPEARANCE_APPLIED: NPC=980501; native-paced-v26; view=world; native-paced-v26; staticFace=True; originalAnimator=True; customPoseJobs=0; dynamicUploads=0; nativeReference=False; visible=True\nAPPEARANCE_PREP frame=105 built=True\n"
                "APPEARANCE_PREP frame=106 built=False\nAPPEARANCE_PREP frame=107 built=False\nAPPEARANCE_ATTACH_MS=1 frame=108 hit=True\n"
                "YUH_VIEW_SCHEDULE frame=100 prepare=105 reason=live\n"
                "YUH_LOAD_SERIES mode=custom start=100 width=2560 height=1440 quality=0 ms="+
                ",".join(str(i+1) for i in range(180)))
    def test_all_frames(self):
        row=parse_window(self.fixture(),"custom")
        self.assertEqual(row["atPreparation"],[6,7,8,9])
        self.assertEqual((row["median"],row["over50"],row["peak"]),(90.5,130,180))
    def test_shifted_window(self):
        s=self.fixture().split(" ms=")[0]+" ms="+",".join(["12"]*180)
        def shift(age,reason):
            import re
            return re.sub(r"(frame|prepare)=(10[5-8])",lambda m:m[1]+"="+str(int(m[2])+age-5),s).replace("live",reason)
        self.assertEqual(parse_window(shift(20,"steady"),"custom")["prepareOffset"],20)
        for log in (shift(19,"steady"),shift(46,"live"),shift(20,"limit"),
                    shift(20,"steady").replace("prepare=120","prepare=119"),
                    s.replace("YUH_VIEW_SCHEDULE","missing"),
                    s.replace("frame=100","frame=101"),s.replace("live","unknown")):
            with self.assertRaises(ValueError):parse_window(log,"custom")
    def test_reject(self):
        s=self.fixture()
        for a,b in (("105","106"),("True","False"),("180","nan"),("180","0"),("custom","native"),(",180",""),
                    ("980501","8051"),("view=world","view=interaction"),("native-paced-v26","native-scan-v24")):
            with self.subTest(a=a,b=b),self.assertRaises(ValueError):
                parse_window(s.replace(a,b,1),"custom")
        for log in (s+"\n"+s,s+"\nYUH_LOAD_ABORT"):
            with self.assertRaises(ValueError):parse_window(log,"custom")
        with self.assertRaises(ValueError):parse_window(s.replace("custom","native"),"native")
