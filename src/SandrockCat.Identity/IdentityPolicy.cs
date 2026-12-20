using System;
using System.Collections.Generic;

namespace SandrockCat.Identity
{
    // 只修改玉环本次对话的两个重名标题，不重排选项或替换原生交互列表。
    internal sealed class FeedShortcut
    {
        private string menu,request;
        private float expires;
        internal bool Direct{get;private set;}
        // 通过本机 GetControl 分支验证，索引 1 映射到 levelUpControl。
        internal const int MealPage=1;
        internal static bool CanOpen(int buttons,int pages,bool active,bool levelUp){
            return buttons>MealPage&&pages>MealPage&&active&&levelUp;
        }
        internal void Reset(){menu=request=null;Direct=false;}
        // 本机跟随状态只有 Pet_Look。保留按钮和回调，在管理入口打开原生喂养页。
        internal bool Manager(string world,int npc,int index,int textId,List<string> titles){
            Reset();
            if(npc!=980501||String.IsNullOrEmpty(world)||index<0||titles==null||index>=titles.Count||textId!=1104)return false;
            var title=titles[index];
            if(title!="观察"&&title!="查看"&&title!="管理"&&title!="喂养与管理")return false;
            titles[index]="喂养与管理";
            menu=world;Direct=true;return true;
        }
        internal bool Label(string world,int npc,int look,int feed,List<string> titles){
            Reset();
            if(npc!=980501||String.IsNullOrEmpty(world)||titles==null||look<0||feed<0||look==feed||
               look>=titles.Count||feed>=titles.Count||titles[look]!="观察"||
               (titles[feed]!="观察"&&titles[feed]!="喂养"))return false;
            titles[look]="管理";titles[feed]="喂养";
            menu=world;return true;
        }
        internal bool Select(string world,int actor,bool feed,float now){
            bool allowed=menu!=null&&world==menu&&actor==980501&&feed&&now>=0&&now<float.PositiveInfinity;
            Reset();
            if(allowed){request=world;expires=now+4;}
            return allowed;
        }
        internal bool Consume(string world,int focus,int actor,int pet,float now){
            bool allowed=request!=null&&request==world&&focus==980501&&actor==980501&&pet==980502&&
                now>=expires-4&&now<=expires;
            Reset();return allowed;
        }
        internal bool Requested{get{return request!=null;}}
    }

    // 玩法诊断只记录已发生的结果，不调用喂食、战斗或状态切换接口。
    internal sealed class GameplaySample
    {
        internal static bool Ate(int before,int after,int count,int level,int newLevel,int exp,int newExp){
            return before>=count&&count>0&&after>=0&&before-after==count&&level>0&&exp>=0&&newExp>=0&&
                (newLevel>level||(newLevel==level&&newExp>exp));
        }
        internal int hits,kills;
        internal double damage;
        internal void Hit(int caster,float value,bool reflected,bool killed){
            // ApplyHpChange 把有符号的生命变化写入 damage。只在累计时转为正值。
            if(caster!=980501||reflected||!(value<0)||float.IsInfinity(value)||hits==int.MaxValue)return;
            hits++;if(killed)kills++;damage-=value;
        }
    }

    public enum PetKeyAction { Ignore, Ask, Confirm, Manage }
    public sealed class PetKey
    {
        private string pending;
        private int player;
        private double at;
        public void Cancel(){pending=null;}
        public bool Armed {get{return pending!=null;}}
        public bool Expired(double now){return Armed&&(now<at||now-at>=6);}
        public PetKeyAction Press(string world,int owner,double now,bool present)
        {
            if(String.IsNullOrEmpty(world)||owner<=0||Double.IsNaN(now)||Double.IsInfinity(now)){
                Cancel();return PetKeyAction.Ignore;
            }
            if(present){Cancel();return PetKeyAction.Manage;}
            if(world==pending&&owner==player&&now>=at&&now-at<6) {
                if(now-at<0.35)return PetKeyAction.Ignore;
                Cancel();return PetKeyAction.Confirm;
            }
            pending=world;player=owner;at=now;return PetKeyAction.Ask;
        }
    }
    public enum Mood { Other, Home, Follow, Stay, Dispatch, Sleep, Play }
    public static class PetRest
    {
        public static Mood Resolve(Mood state,bool sleeping,bool playing){
            if(state!=Mood.Home)return state;
            if(sleeping)return Mood.Sleep;
            return playing?Mood.Play:state;
        }
    }
    // 只对比同一帧的原生待领列表和实际背包。按物品及品质合并，保留玉环自己的贡献。
    public sealed class Receipt
    {
        public sealed class Entry {
            public int item,grade,total,yuhuan,listed,before,after;
        }
        public readonly List<Entry> rows=new List<Entry>();
        public readonly string world;
        readonly int frame,player;
        bool sealedList,closed;
        public Receipt(string key,int number,int owner){
            if(String.IsNullOrEmpty(key)||owner<=0)throw new ArgumentException();
            world=key;frame=number;player=owner;
        }
        public void Add(int item,int grade,int count,bool cat,bool listed){
            if(sealedList||item<=0||grade<0||grade>3||count<=0||cat&&listed)throw new InvalidOperationException();
            Entry row=null;
            for(int i=0;i<rows.Count;i++)if(rows[i].item==item&&rows[i].grade==grade){row=rows[i];break;}
            if(row==null){row=new Entry{item=item,grade=grade};rows.Add(row);}
            checked{
                if(listed)row.listed+=count;
                else {row.total+=count;if(cat)row.yuhuan+=count;}
            }
        }
        public bool Begin(Func<int,int,int> read){
            if(sealedList)throw new InvalidOperationException();
            sealedList=true;closed=true;
            bool own=false;
            foreach(var r in rows){
                if(r.total!=r.listed||r.total<=0)return false;
                if(r.yuhuan>0)own=true;
            }
            if(!own)return false;
            foreach(var r in rows){r.before=read(r.item,r.grade);if(r.before<0)return false;}
            closed=false;return true;
        }
        public bool End(string key,int number,int owner,bool empty,Func<int,int,int> read){
            if(!sealedList||closed)return false;
            closed=true;
            if(key!=world||frame!=number||owner!=player||!empty)return false;
            bool exact=true;
            foreach(var r in rows){r.after=read(r.item,r.grade);if((long)r.after-r.before!=r.total)exact=false;}
            return exact;
        }
    }
    // 只接受同一帧内由游戏派遣结算生成、随后发出结算事件的一批奖励。
    // 两次派遣未分开领取或夹有此前积存的同宠物奖励时，不能认作单次到账。
    public sealed class DispatchProof
    {
        readonly string world;
        readonly int owner;
        int frame=-1;
        bool rejected,finished;
        public readonly List<Receipt.Entry> items=new List<Receipt.Entry>();
        public DispatchProof(string key,int player){world=key;owner=player;}
        public void Append(int tick,int id,int grade,int count){
            if(finished||tick<0||(frame>=0&&frame!=tick)||id<=0||grade<0||grade>3||count<=0){rejected=true;return;}
            frame=tick;
            foreach(var entry in items){
                if(entry.item!=id||entry.grade!=grade)continue;
                if(count>int.MaxValue-entry.yuhuan){rejected=true;return;}
                entry.yuhuan+=count;return;
            }
            items.Add(new Receipt.Entry{item=id,grade=grade,yuhuan=count});
        }
        public bool Finish(int tick){
            if(finished||tick!=frame||items.Count==0)rejected=true;
            finished=true;return !rejected;
        }
        public bool Matches(string key,int player,Receipt receipt){
            if(rejected||!finished||key!=world||owner!=player||receipt.world!=world)return false;
            int count=0;
            foreach(var row in receipt.rows){
                if(row.yuhuan==0)continue;
                count++;
                bool found=false;
                foreach(var entry in items)if(row.item==entry.item&&row.grade==entry.grade&&row.yuhuan==entry.yuhuan){found=true;break;}
                if(!found)return false;
            }
            return count==items.Count;
        }
    }
    public sealed class PetVoice
    {
        private Mood last;
        private double next;
        private double nextGift;
        // 仅保留本次加载里最近一件收到的心爱礼物。状态变化由游戏决定。
        private int remembered;
        private double expires;
        private bool second;
        private static bool Valid(double t){return t>=0&&!Double.IsInfinity(t);}
        public void Reset(Mood initial,double now){
            last=initial;remembered=0;expires=0;second=false;
            if(!Valid(now))now=0;
            next=now+8;nextGift=now;
        }
        private string Recall(Mood state,Mood old,double now){
            if(remembered==0||now>=expires)return null;
            string line=null;
            if(state==Mood.Play&&remembered==CatPreferences.Knot)
                line="玉环  「绳结球滚到哪儿了？……就在我爪子底下。」";
            else if(state==Mood.Play&&remembered==CatPreferences.Feather)
                line="玉环  「别藏了，掸子尖尖露出来了。」";
            else if(state==Mood.Sleep&&remembered==CatPreferences.Stone)
                line="玉环  「这块小石头给我留着。枕在这边刚刚好。」";
            else if(state==Mood.Sleep&&remembered==CatPreferences.Meat)
                line="玉环  「肚子饱了，尾巴也该歇歇了。」";
            else if(state==Mood.Follow&&remembered==CatPreferences.Bug)
                line="玉环  「小声点，前面草丛里还有一只。」";
            else if(state==Mood.Follow&&remembered==CatPreferences.Meat&&old==Mood.Home)
                line="玉环  「你口袋里还有肉吧？我陪你走一段。」";
            if(line!=null)remembered=0;
            return line;
        }
        public string Gift(int npc,int item,bool accepted,double now)
        {
            if(!Valid(now)||!accepted||now<nextGift||!CatPreferences.IsLiked(npc,item))return null;
            second=remembered==item&&now<expires&&!second;
            remembered=item;expires=now+180;
            string line;
            switch(item){
                case CatPreferences.Meat:line="玉环  「腿肉留给我。刚才那一小口可不算一顿。」";break;
                case CatPreferences.Bug:line="玉环  「嘘。它往左拐了……逮到啦！」";break;
                case CatPreferences.Stone:line="玉环  「这块凉凉的，正好给下巴当枕头。」";break;
                case CatPreferences.Feather:line="玉环  「再晃一下。刚才没抓，是让着你。」";break;
                case CatPreferences.Knot:line="玉环  「把绳头递过来，我躺着也能玩。」";break;
                default:return null;
            }
            if(second){
                switch(item){
                    case CatPreferences.Meat:line="玉环  「这回换条腿……我是说，换条腿肉。」";break;
                    case CatPreferences.Bug:line="玉环  「又一只！这次只用左爪。」";break;
                    case CatPreferences.Stone:line="玉环  「两块。大的归我，小的也归我。」";break;
                    case CatPreferences.Feather:line="玉环  「我趴着，你来晃。这样谁都不用跑。」";break;
                    case CatPreferences.Knot:line="玉环  「给你一头。别松爪呀。」";break;
                }
            }
            nextGift=now+6;next=Math.Max(next,now+6);
            return line;
        }
        public string Change(Mood state,double now)
        {
            if(!Valid(now))return null;
            Mood old=last;last=state;
            if(old==state||now<next)return null;
            string line=Recall(state,old,now);
            if(line!=null){next=now+20;return line;}
            if(state==Mood.Follow)line="玉环  「我可没睡着。你刚拿起鞋，我就知道要出门啦。」";
            else if(state==Mood.Stay)line="玉环  「正好，这块地儿晒得到太阳。」";
            else if(state==Mood.Dispatch)line="玉环  「近路我都记得。回来有肉吃吧？」";
            else if(state==Mood.Sleep)line="玉环  「再睡一小会儿……吃饭记得叫我。」";
            else if(state==Mood.Play)line="玉环  「绳头藏哪儿了？我刚才都看见啦。」";
            else if(state==Mood.Home&&old==Mood.Sleep)line="玉环  「我就眯了下眼。现在几点啦？」";
            else if(state==Mood.Home&&old==Mood.Dispatch)line="玉环  「回来了。先挠下巴，再说别的。」";
            if(line!=null)next=now+20;
            return line;
        }
    }
    public sealed class IdentityRow
    {
        public string Type, Origin;
        public int Instance, Pet, Proto, Npc, Owner;
        public string Key { get { return Type+":"+Instance; } }
        public string Signature { get { return Key+":"+Pet+":"+Proto+":"+Npc+":"+Owner+":"+Origin; } }
    }
    public static class IdentityPolicy
    {
        private static Dictionary<string,IdentityRow> Index(IEnumerable<IdentityRow> rows)
        {
            if(rows==null) throw new InvalidOperationException("缺少宠物快照");
            var result=new Dictionary<string,IdentityRow>();
            foreach(var row in rows) {
                if(row==null || String.IsNullOrEmpty(row.Type) || String.IsNullOrEmpty(row.Origin) || result.ContainsKey(row.Key))
                    throw new InvalidOperationException("宠物身份为空或重复");
                result.Add(row.Key,row);
            }
            return result;
        }
        public static bool AlreadyPresent(IEnumerable<IdentityRow> rows, int npcId, int petId, int ownerId)
        {return ContainsCat(Index(rows).Values,npcId,petId,ownerId);}
        private static bool ContainsCat(IEnumerable<IdentityRow> rows, int npcId, int petId, int ownerId)
        {
            if(npcId<=0 || petId<=0 || ownerId<=0) throw new InvalidOperationException("候选身份或所有者非法");
            bool found=false;
            foreach(var row in rows) {
                if(row.Instance!=npcId && row.Proto!=npcId && row.Npc!=npcId && row.Pet!=petId) continue;
                if(found || row.Type!="Npc" || row.Origin!="Npc" || row.Instance!=npcId || row.Proto!=npcId ||
                    row.Npc!=npcId || row.Pet!=petId || row.Owner!=ownerId)
                    throw new InvalidOperationException("候选身份被占用或不一致");
                found=true;
            }
            return found;
        }
        public static void RequirePreserved(IEnumerable<IdentityRow> before, IEnumerable<IdentityRow> after, int npcId, int petId, int ownerId)
        { ValidateChange(before,after,npcId,petId,ownerId,true); }
        // 两次快照之间允许正常游戏新增其他宠物。单次玉环招募仍严格检查增量。
        public static void RequireForSave(IEnumerable<IdentityRow> before, IEnumerable<IdentityRow> after, int npcId, int petId, int ownerId)
        { ValidateChange(before,after,npcId,petId,ownerId,false); }
        private static void ValidateChange(IEnumerable<IdentityRow> before, IEnumerable<IdentityRow> after, int npcId, int petId, int ownerId,bool exact)
        {
            var original=Index(before); var current=Index(after);
            bool existed=ContainsCat(original.Values,npcId,petId,ownerId);
            if(!ContainsCat(current.Values,npcId,petId,ownerId) || (exact&&current.Count!=original.Count+(existed?0:1)))
                throw new InvalidOperationException("新增宠物数量不符合预期");
            foreach(var row in original.Values) {
                IdentityRow retained;
                if(!current.TryGetValue(row.Key,out retained) || retained.Signature!=row.Signature)
                    throw new InvalidOperationException("原宠物身份集合发生变化");
            }
        }
    }
    public sealed class RegistrationGate
    {
        private readonly string session;
        private readonly HashSet<string> consumed=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private bool npc,pet,social,origins,failed;
        public RegistrationGate(string session) { this.session=session; }
        public bool ConfigsReady { get { return npc && pet && social && !failed; } }
        public bool CanSave { get { return ConfigsReady && origins; } }
        public string World {get;private set;}
        public void BeginLoad() {origins=false;World=null;}
        public void Reset() { BeginLoad();npc=pet=social=failed=false; }
        public void NpcReady() { npc=true; }
        public void PetReady() { pet=true; }
        public void SocialReady() { social=true; }
        public void OriginsReady() { if(!ConfigsReady) {Fail();throw new InvalidOperationException("来源注册早于配置就绪");} World=Guid.NewGuid().ToString("N");origins=true; }
        public void Fail() { failed=true; }
        public bool Accept(string requestSession, string requestWorld, string requestId, string action)
        {
            Guid parsed;
            return CanSave && requestSession==session && requestWorld==World && action=="recruit" && Guid.TryParseExact(requestId,"N",out parsed) && parsed!=Guid.Empty && consumed.Add(parsed.ToString("N"));
        }
    }
    public sealed class SocialRelationRow
    {
        public int Id, Index;
        public int[] Relations, Masks;
    }
    public static class SocialRelationDraft
    {
        // 保留原行的稳定 idx；SortedList 的键顺序不是关系矩阵列索引。
        public static List<SocialRelationRow> AppendNeutral(IList<SocialRelationRow> rows,int newId,int npcCount)
        {
            if(rows==null || rows.Count==0 || newId<=0 || npcCount!=rows.Count+1)
                throw new InvalidOperationException("社交表与NPC配置数量不匹配");
            int count=rows.Count;
            var ids=new HashSet<int>();var indexes=new HashSet<int>();
            foreach(var row in rows) {
                if(row==null || row.Id<=0 || row.Id==newId || !ids.Add(row.Id) ||
                    row.Index<0 || row.Index>=count || !indexes.Add(row.Index) ||
                    row.Relations==null || row.Masks==null || row.Relations.Length!=count || row.Masks.Length!=count)
                    throw new InvalidOperationException("社交行冲突、索引或矩阵维度非法");
            }
            var result=new List<SocialRelationRow>();
            foreach(var row in rows) {
                var clone=new SocialRelationRow {Id=row.Id,Index=row.Index,Relations=new int[npcCount],Masks=new int[npcCount]};
                Array.Copy(row.Relations,clone.Relations,count);Array.Copy(row.Masks,clone.Masks,count);
                result.Add(clone);
            }
            result.Add(new SocialRelationRow {Id=newId,Index=count,Relations=new int[npcCount],Masks=new int[npcCount]});
            return result;
        }
    }
}
