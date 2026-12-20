using System;
using System.Collections.Generic;
using SandrockCat.Probe;
using Pathea.PetNs;
namespace Pathea.PetNs {
    enum PetType{Npc,Other} enum PetOriginType{Npc,Other} enum PetState{Idle,Follow}
    enum PetFollowState{Attack,Watch} enum PetMode{A,B} enum PetQuality{Low,High} enum PetFlag{None,Active}
    class PetData {
        public PetType PetType;public PetOriginType origin;public PetState state;public PetFollowState followState;
        public PetMode mode;public PetQuality quality;public PetFlag flag;
        public int instId,petId,protoId,ownerId,level,dispatchId,dispatchCount;
        public long dispatchTime;
        public string replaceName,defaultName,homeUnit,homeBed;
        public int[] attrs;public List<int> skills;
    }
    class PetNpcData:PetData{public int npcId;}
    class PetMgr {
        public List<PetData> all=new List<PetData>();
        public bool fail;
        public void ForeachData(Action<PetData> visit){foreach(var d in all){visit(d);if(fail)throw new InvalidOperationException();}}
    }
}
class WatchTests {
    static int checks;
    static void Check(bool ok){if(!ok)throw new Exception("变化检查失败 "+checks);checks++;}
    static void Main(){
        var w=new GameplayWatch();var mgr=new PetMgr();
        Action changed=()=>{Check(w.NeedsCapture(mgr));Check(w.NeedsCapture(mgr));w.Commit();Check(!w.NeedsCapture(mgr));};
        changed();var d=new PetNpcData();mgr.all.Add(d);changed();
        d.npcId=980501;changed();d.PetType=PetType.Other;changed();d.origin=PetOriginType.Other;changed();
        d.state=PetState.Follow;changed();d.followState=PetFollowState.Watch;changed();d.mode=PetMode.B;changed();
        d.quality=PetQuality.High;changed();d.flag=PetFlag.Active;changed();d.instId=1;changed();
        d.petId=980502;changed();d.protoId=2;changed();d.ownerId=8000;changed();d.level=5;changed();
        d.dispatchId=21;changed();d.dispatchCount=1;changed();d.dispatchTime=1L<<45;changed();
        d.replaceName="玉环";changed();d.defaultName="默认";changed();d.homeUnit="1";changed();d.homeBed="2";changed();
        d.attrs=new int[0];changed();d.attrs=new int[]{1,2};changed();d.attrs[1]++;changed();
        d.skills=new List<int>();changed();d.skills.Add(1);changed();d.skills[0]++;changed();
        d.attrs=(int[])d.attrs.Clone();d.skills=new List<int>(d.skills);Check(!w.NeedsCapture(mgr));
        mgr.all.Add(new PetData());changed();mgr.all.Reverse();changed();mgr.all.RemoveAt(0);changed();
        w.Reset();changed();mgr.fail=true;bool caught=false;
        try{w.NeedsCapture(mgr);}catch(InvalidOperationException){caught=true;}
        Check(caught);mgr.fail=false;changed();
        var counter=typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread");
        Func<long> read=counter==null?null:(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),counter);
        long start=read==null?0:read();
        for(int i=0;i<100000;i++)if(w.NeedsCapture(mgr))throw new Exception("静止样本触发写入");
        long bytes=read==null?-1:read()-start;
        if(bytes>0)throw new Exception("稳定路径分配 "+bytes);
        Console.WriteLine("PASS watch checks="+checks+" idle=100000 capture=0 bytes="+bytes+" (模拟，-1 表示计数器不可用)");
    }
}
