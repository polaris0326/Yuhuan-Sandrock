import unittest
from test_pet_meal import sample
from check_pet_meal import verify_meal
from check_pet_activity import verify_activity


def activity():
    e,a,r,_,_=sample()
    old=e.pop()
    a["CheckedUtc"]="2026-12-15T00:00:15Z"
    for event in e:
        if event["phase"]=="gameplay-observer-ready":
            event["data"]["damageModel"]="hp-delta-v1"
    e.append(dict(e[-1],phase="rewards-observer-ready"))
    def add(sec,phase,**payload):
        e.append(dict(old,phase="pet-"+phase,utc=f"2026-12-15T00:00:{sec:02d}Z",
                      data=dict(npc=980501,owner=8000,world="b"*32,**payload)))
    for i,mood in enumerate(("Follow","Follow","Sleep","Home")):
        add(i+1,"activity",epoch=1,bedRevision=1,mood=mood,hasHome=True,hasBed=True,hits=min(i,1),damage=9.5 if i else 0,kills=0)
    item=dict(item=3,grade=0,yuhuan=2)
    add(6,"dispatch-reward",batch="a"*32,items=[item])
    add(7,"pickup",batch="a"*32,exact=True,singleDispatch=True,rows=[dict(item,total=5,listed=5,before=3,after=8)])
    return e,a,r


class Activity(unittest.TestCase):
    def test_legacy_hits_cannot_be_certified(self):
        e,a,r=activity()
        for event in e:
            if event["phase"]=="gameplay-observer-ready":
                event["data"].pop("damageModel")
        with self.assertRaises(ValueError):verify_activity(e,a,r)

    def test_sleep_needs_a_continuous_bed(self):
        e,a,r=activity()
        e[-3]["data"]["hasBed"]=False
        self.assertEqual(verify_activity(e,a,r)["sleepTransitionsSeconds"],[])
        e,a,r=activity()
        e[-3]["data"]["bedRevision"]=2
        self.assertEqual(verify_activity(e,a,r)["sleepTransitionsSeconds"],[])

    def test_positive(self):
        t=verify_activity(*activity())
        self.assertEqual(t["observedDirectHits"],1)
        self.assertEqual(t["sleepTransitionsSeconds"],[1])
        self.assertEqual(t["confirmedRewardBatches"],["a"*32])
        self.assertFalse(t["gameAccepted"])

    def test_uncollected(self):
        e,a,r=activity()
        t=verify_activity(e[:-1],a,r)
        self.assertFalse(t["confirmedRewardBatches"])
        self.assertEqual(t["pendingBatches"],["a"*32])

    def test_ambiguous(self):
        for index,key,value in [(-6,"epoch",0),(-4,"damage",3),(-5,"kills",2),(-5,"hits",False),
                                (-4,"owner",8001),(-5,"damage",float("nan")),(-4,"mood","unknown"),
                                (-1,"exact",False),(-1,"singleDispatch",False),(-1,"batch","b"*32)]:
            e,a,r=activity()
            e[index]["data"][key]=value
            with self.subTest(key=key),self.assertRaises(ValueError):verify_activity(e,a,r)
        e,a,r=activity()
        with self.assertRaises(ValueError):verify_activity(e+[e[-1]],a,r)
        with self.assertRaises(ValueError):verify_activity(e,dict(a,Unchanged=False),r)

    def test_split_sleep(self):
        for index,key,value in [(-3,"epoch",2),(-4,"hasBed",False),(-4,"hasHome",False)]:
            e,a,r=activity()
            e[index]["data"][key]=value
            self.assertFalse(verify_activity(e,a,r)["sleepTransitionsSeconds"])

    def test_reward_mismatch(self):
        for key,value in [("item",4),("grade",1),("yuhuan",5),("after",7),("listed",3),("before",-1)]:
            e,a,r=activity()
            e[-1]["data"]["rows"][0][key]=value
            with self.subTest(key=key),self.assertRaises(ValueError):verify_activity(e,a,r)

    def test_meal_page(self):
        e,a,r,i,n=sample()
        meal=e[-1]
        meal["data"]["visit"]="d"*32
        page=dict(meal,phase="pet-meal-page",utc="2026-12-15T00:00:02Z",
                  data=dict(visit="d"*32,pet=980502,npc=980501,owner=8000,world="b"*32))
        e.insert(-1,page)
        self.assertTrue(verify_meal(e,a,r,i,n)["shortcutVerified"])
        for key,value in [("npc",8051),("owner",1),("visit","a"*32),("pet",2),("world","x")]:
            wrong=dict(page,data={**page["data"],key:value})
            with self.assertRaises(ValueError):verify_meal(e[:-2]+[wrong,meal],a,r,i,n)
        with self.assertRaises(ValueError):verify_meal(e+[page],a,r,i,n)
