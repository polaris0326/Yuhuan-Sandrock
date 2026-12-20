using System;
using System.Collections.Generic;
using Pathea.PetNs;
namespace SandrockCat.Probe
{
    // 与 Capture 的每个记录字段逐项比较，不依赖哈希。只保存值，不持有游戏对象。
    internal sealed class GameplayWatch
    {
        sealed class Row
        {
            PetType type;
            PetOriginType origin;
            PetState state;
            PetFollowState follow;
            PetMode mode;
            PetQuality quality;
            PetFlag flags;
            int instance,pet,proto,owner,level,dispatch,count;
            int? npc;
            long time;
            string name,original,unit,bed;
            int[] skills,attrs;
            static bool Equal(int[] a,IList<int> b)
            {
                if(a==null||b==null)return a==null&&b==null;
                if(a.Length!=b.Count)return false;
                for(int i=0;i<a.Length;i++)if(a[i]!=b[i])return false;
                return true;
            }
            static void Copy(ref int[] a,IList<int> b){
                if(b==null){a=null;return;}
                if(a==null||a.Length!=b.Count)a=new int[b.Count];
                for(int i=0;i<a.Length;i++)a[i]=b[i];
            }
            internal bool Refresh(PetData d)
            {
                var n=d as PetNpcData;
                int? id=n==null?(int?)null:n.npcId;
                if(type==d.PetType&&origin==d.origin&&state==d.state&&follow==d.followState&&mode==d.mode&&
                    quality==d.quality&&flags==d.flag&&instance==d.instId&&pet==d.petId&&proto==d.protoId&&
                    npc==id&&owner==d.ownerId&&level==d.level&&dispatch==d.dispatchId&&count==d.dispatchCount&&
                    time==d.dispatchTime&&name==d.replaceName&&original==d.defaultName&&unit==d.homeUnit&&
                    bed==d.homeBed&&Equal(attrs,d.attrs)&&Equal(skills,d.skills))return false;
                type=d.PetType;origin=d.origin;state=d.state;follow=d.followState;mode=d.mode;quality=d.quality;
                flags=d.flag;instance=d.instId;pet=d.petId;proto=d.protoId;npc=id;owner=d.ownerId;level=d.level;
                dispatch=d.dispatchId;count=d.dispatchCount;time=d.dispatchTime;name=d.replaceName;
                original=d.defaultName;unit=d.homeUnit;bed=d.homeBed;Copy(ref attrs,d.attrs);Copy(ref skills,d.skills);
                return true;
            }
        }
        readonly List<Row> rows=new List<Row>();
        readonly Action<PetData> visit;
        int seen;
        bool dirty=true;
        internal GameplayWatch(){visit=Visit;}
        internal void Reset(){rows.Clear();dirty=true;}
        void Visit(PetData d){
            if(seen==rows.Count){rows.Add(new Row());dirty=true;}
            if(rows[seen++].Refresh(d))dirty=true;
        }
        internal bool NeedsCapture(PetMgr mgr){
            seen=0;
            try{mgr.ForeachData(visit);}
            catch{Reset();throw;}
            if(seen<rows.Count){rows.RemoveRange(seen,rows.Count-seen);dirty=true;}
            return dirty;
        }
        // 只有日志成功写入后才允许抑制下次相同样本。
        internal void Commit(){dirty=false;}
    }
}
