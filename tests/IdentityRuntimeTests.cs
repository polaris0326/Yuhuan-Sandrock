using System;
using SandrockCat.Identity;
class IdentityRuntimeTests
{
    static int passed,failed;
    static IdentityRow Cat(int npc=980501,int pet=980502,int owner=8000) {return new IdentityRow {Type="Npc",Origin="Npc",Instance=npc,Pet=pet,Proto=npc,Npc=npc,Owner=owner};}
    static bool Has(params IdentityRow[] rows) {return IdentityPolicy.AlreadyPresent(rows,980501,980502,8000);}
    static void Check(bool value) {if(!value) throw new Exception("行为断言失败");}
    static void Reject(Action body) {try{body();}catch(InvalidOperationException){return;}throw new Exception("应拒绝的状态被放行");}
    static void Case(string name,Action body){try{body();passed++;Console.WriteLine("PASS "+name);}catch(Exception e){failed++;Console.WriteLine("FAIL "+name+": "+e.Message);}}
    static SocialRelationRow[] Relations() {return new[]{new SocialRelationRow {Id=20,Index=0,Relations=new[]{1,2},Masks=new[]{4,8}},new SocialRelationRow {Id=10,Index=1,Relations=new[]{3,5},Masks=new[]{16,32}}};}
    static void MainBody() {
        Case("喂食要求库存与成长同时变化",()=>{
            Check(GameplaySample.Ate(4,2,2,1,2,90,10));
            Check(GameplaySample.Ate(4,2,2,1,1,10,20));
            Check(!GameplaySample.Ate(4,3,2,1,2,90,10));
            Check(!GameplaySample.Ate(4,2,2,1,1,10,10));
            Check(!GameplaySample.Ate(1,-1,2,1,2,10,20));
            Check(!GameplaySample.Ate(1,1,0,1,2,10,20));
        });
        Case("战斗统计排除原宠物、反伤、零伤及非有限数值",()=>{
            var sample=new GameplaySample();
            sample.Hit(8052,-10,false,true);sample.Hit(980501,-10,true,true);
            sample.Hit(980501,10,false,true);
            sample.Hit(980501,float.NegativeInfinity,false,true);
            sample.Hit(980501,0,false,true);sample.Hit(980501,float.NaN,false,true);
            sample.Hit(980501,float.PositiveInfinity,false,true);
            Check(sample.hits==0&&sample.damage==0&&sample.kills==0);
            sample.Hit(980501,-5.5f,false,false);sample.Hit(980501,-3,false,true);
            Check(sample.hits==2&&sample.damage==8.5&&sample.kills==1);
        });
        Case("喂养页必须存在、可见且绑定到成长界面",()=>{
            Check(FeedShortcut.MealPage==1&&FeedShortcut.CanOpen(2,2,true,true));
            Check(!FeedShortcut.CanOpen(1,2,true,true)&&!FeedShortcut.CanOpen(2,1,true,true));
            Check(!FeedShortcut.CanOpen(3,3,false,true)&&!FeedShortcut.CanOpen(3,3,true,false));
        });
        Case("单一查看入口仅允许已匹配的中文玉环菜单",()=>{
            var gate=new FeedShortcut();
            var single=new System.Collections.Generic.List<string>{"礼物","查看","离开"};
            Check(!gate.Manager("w",8052,1,1104,single)&&!gate.Direct&&single[1]=="查看");
            Check(!gate.Manager("w",980501,1,9999,single)&&!gate.Direct);
            Check(!gate.Manager("w",980501,3,1104,single)&&!gate.Direct);
            Check(gate.Manager("w",980501,1,1104,single)&&gate.Direct&&String.Join("/",single)=="礼物/喂养与管理/离开");
            Check(!gate.Select("x",980501,true,3)&&!gate.Direct&&!gate.Requested);
            Check(gate.Manager("w",980501,1,1104,single)&&gate.Select("w",980501,true,4)&&!gate.Direct);
            Check(gate.Consume("w",980501,980501,980502,5)&&!gate.Requested);
            single[1]="View";
            Check(!gate.Manager("w",980501,1,1104,single)&&!gate.Direct);
        });
        Case("只区分玉环重名的管理与喂养按钮",()=>{
            var gate=new FeedShortcut();
            var titles=new System.Collections.Generic.List<string>{"礼物","观察","观察"};
            Check(!gate.Label("w",8052,1,2,titles)&&titles[1]==titles[2]);
            Check(!gate.Label("w",980501,1,1,titles)&&!gate.Label("w",980501,-1,2,titles));
            Check(!gate.Label("w",980501,0,2,titles)&&!gate.Label(null,980501,1,2,titles));
            Check(gate.Label("w",980501,1,2,titles)&&String.Join("/",titles)=="礼物/管理/喂养");
            Check(gate.Select("w",980501,true,1)&&gate.Requested);
            Check(gate.Consume("w",980501,980501,980502,2)&&!gate.Requested);
            Check(!gate.Consume("w",980501,980501,980502,2));
        });
        Case("喂养入口拒绝跨档、过期、焦点回落及其他宠物",()=>{
            var gate=new FeedShortcut();
            Action menuReady=()=>Check(gate.Label("w",980501,0,1,new System.Collections.Generic.List<string>{"观察","喂养"}));
            Action send=()=>{menuReady();Check(gate.Select("w",980501,true,1));};
            menuReady();Check(!gate.Select("other",980501,true,2));
            menuReady();Check(!gate.Select("w",8052,true,2));
            menuReady();Check(!gate.Select("w",980501,false,2));
            send();Check(!gate.Consume("w",980501,980501,980502,6));
            send();Check(!gate.Consume("other",980501,980501,980502,2));
            send();Check(!gate.Consume("w",980501,8052,980502,2));
            send();Check(!gate.Consume("w",980501,980501,3,2));
            send();Check(!gate.Consume("w",8052,980501,980502,2));
            send();gate.Reset();Check(!gate.Requested);
        });
        Case("休息和玩耍只细分居家状态",()=>{
            Check(PetRest.Resolve(Mood.Home,true,true)==Mood.Sleep&&PetRest.Resolve(Mood.Home,false,true)==Mood.Play);
            Check(PetRest.Resolve(Mood.Home,false,false)==Mood.Home);
            foreach(var state in new[]{Mood.Stay,Mood.Dispatch,Mood.Follow,Mood.Other})Check(PetRest.Resolve(state,true,true)==state);
        });
        Case("睡眠提示不重复且冷却时不补播",()=>{
            var v=new PetVoice();v.Reset(Mood.Home,0);
            Check(v.Change(Mood.Sleep,9)!=null&&v.Change(Mood.Sleep,10)==null&&v.Change(Mood.Home,11)==null);
            Check(v.Change(Mood.Home,31)==null&&v.Change(Mood.Play,32)!=null);
        });
        Func<Receipt> prepare=()=>{
            var r=new Receipt("w",7,9);
            r.Add(23,1,2,true,false);r.Add(23,1,1,true,false);r.Add(23,1,5,false,false);
            r.Add(23,2,1,false,false);r.Add(23,1,8,false,true);r.Add(23,2,1,false,true);
            Check(r.Begin((item,grade)=>grade*10));return r;
        };
        Case("一次派遣分多行掉落与多宠合并领取一致",()=>{
            var d=new DispatchProof("w",9);d.Append(2,23,1,1);d.Append(2,23,1,2);
            Check(!d.Matches("w",9,prepare())&&d.Finish(2)&&d.Matches("w",9,prepare()));
            Check(!d.Matches("w",8,prepare())&&!d.Matches("other",9,prepare()));
            Check(!d.Finish(2)&&!d.Matches("w",9,prepare()));
        });
        Case("旧积存、缺项、错品质与多批混合拒认单次",()=>{
            foreach(int amount in new[]{1,4}){
                var d=new DispatchProof("w",9);d.Append(2,23,1,amount);Check(d.Finish(2)&&!d.Matches("w",9,prepare()));
            }
            var e=new DispatchProof("w",9);e.Append(2,23,2,3);Check(e.Finish(2)&&!e.Matches("w",9,prepare()));
            var f=new DispatchProof("w",9);f.Append(2,23,1,3);f.Append(2,24,1,1);Check(f.Finish(2)&&!f.Matches("w",9,prepare()));
            var h=new DispatchProof("w",9);h.Append(2,23,1,3);Check(h.Finish(2));h.Append(3,23,1,1);Check(!h.Matches("w",9,prepare()));
        });
        Case("错帧、等级越界与溢出拒认",()=>{
            var d=new DispatchProof("w",9);d.Append(2,23,1,3);Check(!d.Finish(3));
            var e=new DispatchProof("w",9);e.Append(2,23,1,1);e.Append(3,23,1,2);Check(!e.Finish(3));
            var f=new DispatchProof("w",9);f.Append(2,23,4,3);Check(!f.Finish(2));
            var g=new DispatchProof("w",9);g.Append(2,23,1,int.MaxValue);g.Append(2,23,1,1);Check(!g.Finish(2));
        });
        Case("混合多宠与品质分别核对且不可重放",()=>{
            var r=prepare();Check(r.rows.Count==2&&r.rows[0].yuhuan==3&&r.rows[1].yuhuan==0);
            Check(r.End("w",7,9,true,(i,g)=>g==1?18:21));Check(!r.End("w",7,9,true,(i,g)=>g==1?18:21));
            Reject(()=>r.Add(1,1,1,true,false));Reject(()=>r.Begin((i,g)=>0));
        });
        Case("跨档、跨帧、跨角色和未清空拒认",()=>{
            Func<int,int,int> read=(i,g)=>g==1?18:21;
            Check(!prepare().End("other",7,9,true,read)&&!prepare().End("w",8,9,true,read));
            Check(!prepare().End("w",7,8,true,read)&&!prepare().End("w",7,9,false,read));
        });
        Case("部分到账、多领、品质错配均拒认",()=>{
            foreach(int value in new[]{10,17,19})Check(!prepare().End("w",7,9,true,(i,g)=>g==1?value:21));
            Check(!prepare().End("w",7,9,true,(i,g)=>g==1?19:20));
        });
        Case("无玉环贡献或列表不符拒认",()=>{
            foreach(bool cat in new[]{false,true}){
                var r=new Receipt("w",7,9);r.Add(12,1,1,cat,false);r.Add(12,1,cat?2:1,false,true);
                Check(!r.Begin((i,g)=>0)&&!r.End("w",7,9,true,(i,g)=>1));
            }
        });
        Case("无主人和非法明细拒认",()=>{
            try{new Receipt("w",7,0);Check(false);}catch(ArgumentException){}
            var r=new Receipt("w",7,9);Reject(()=>r.Add(1,-1,1,true,false));Reject(()=>r.Add(0,1,1,true,false));
            Reject(()=>r.Add(1,1,0,true,false));Reject(()=>r.Add(1,1,1,true,true));
        });
        Case("五个礼物各有独立回应",()=>{var voice=new PetVoice();var seen=new System.Collections.Generic.HashSet<string>();double now=0;foreach(int id in new[]{19300004,19600007,19100001,17100002,15300029}){var line=voice.Gift(980501,id,true,now+=8);Check(!String.IsNullOrEmpty(line)&&seen.Add(line));}});
        Case("不响应其他猫和无关道具",()=>{var v=new PetVoice();Check(v.Gift(8052,19300004,true,1)==null&&v.Gift(980501,1,true,2)==null);});
        Case("赠礼被拒不反应也不占用冷却",()=>{var v=new PetVoice();Check(v.Gift(980501,19100001,false,9)==null&&v.Gift(980501,19100001,true,9)!=null);});
        Case("赠礼短句避免重复和被覆盖",()=>{var v=new PetVoice();Check(v.Gift(980501,17100002,true,1)!=null&&v.Gift(980501,17100002,true,2)==null&&v.Change(Mood.Follow,3)==null);});
        Case("新读档不继承赠礼冷却",()=>{var v=new PetVoice();v.Gift(980501,17100002,true,10);v.Reset(Mood.Home,11);Check(v.Gift(980501,17100002,true,12)!=null);});
        Case("高天赋不倒扣玉环幸运",()=>Check(CatAttributes.PrepareLuck(980501,980502,980501,980501,-6.6f)==0f));
        Case("玉环正幸运保留且不叠加",()=>{var x=CatAttributes.PrepareLuck(980501,980502,980501,980501,0.5f);Check(x==0.5f&&CatAttributes.PrepareLuck(980501,980502,980501,980501,x.Value)==x);});
        Case("原宠物幸运计算完全旁路",()=>Check(CatAttributes.PrepareLuck(8051,1,8051,8051,-0.3f)==null));
        Case("幸运身份冲突拒绝",()=>Reject(()=>CatAttributes.PrepareLuck(8052,980502,8052,8052,0)));
        Case("幸运非有限值拒绝",()=>{foreach(float x in new[]{float.NaN,float.PositiveInfinity,float.NegativeInfinity})Reject(()=>CatAttributes.PrepareLuck(980501,980502,980501,980501,x));});
        Case("喜好显示移动分类且不改原数组",()=>{var original=new[]{19300004,42,42};var v=CatPreferences.DisplayItems(original,false);Check(v.Length==1&&v[0]==42&&original.Length==3);});
        Case("喜好显示去重并保留其他物品",()=>{var v=CatPreferences.DisplayItems(new[]{42,19100001,42},true);Check(v.Length==6&&v[0]==42);});
        Case("空喜好显示仍包含五项",()=>Check(CatPreferences.DisplayItems(null,true).Length==5&&CatPreferences.DisplayItems(null,false).Length==0));
        Case("玉环独立高属性下限",()=>{var v=CatAttributes.Prepare(980501,980502,980501,980501,new[]{-10,0,50,0,0});Check(v[0]==500&&v[1]==500&&v[2]==500&&v[3]==50&&v[4]==100);});
        Case("属性不改输入且不重复叠加",()=>{var original=new[]{0,0,0,0,0};var v=CatAttributes.Prepare(980501,980502,980501,980501,original);var twice=CatAttributes.Prepare(980501,980502,980501,980501,v);Check(original[0]==0);for(int i=0;i<5;i++)Check(v[i]==twice[i]);});
        Case("不降低已有更高属性",()=>{var v=CatAttributes.Prepare(980501,980502,980501,980501,new[]{700,800,900,100,200});Check(v[0]==700&&v[4]==200);});
        Case("原有宠物完全旁路",()=>Check(CatAttributes.Prepare(8051,1,8051,8051,null)==null));
        Case("部分身份冲突拒绝修改",()=>{Reject(()=>CatAttributes.Prepare(980501,3,980501,980501,new int[5]));Reject(()=>CatAttributes.Prepare(8052,980502,8052,8052,new int[5]));});
        Case("属性数组长度异常拒绝",()=>{Reject(()=>CatAttributes.Prepare(980501,980502,980501,980501,null));Reject(()=>CatAttributes.Prepare(980501,980502,980501,980501,new int[4]));});
        Case("玉环五项已核实喜好",()=>{foreach(int item in new[]{19300004,19600007,19100001,17100002,15300029})Check(CatPreferences.IsLiked(980501,item));});
        Case("原猫和尼莫不继承玉环喜好",()=>{Check(!CatPreferences.IsLiked(8052,19100001));Check(!CatPreferences.IsLiked(8051,19300004));});
        Case("未知物品和任务绳子不冒充喜好",()=>{Check(!CatPreferences.IsLiked(980501,12702002));Check(!CatPreferences.IsLiked(980501,1));});
        Case("喜好标签独立复制",()=>{var original=new[]{307,362};var tags=CatPreferences.CopyLikeTags(980501,19100001,original);tags[0]=999;Check(original[0]==307&&tags[1]==362);});
        Case("目标喜好缺少本机标签时拒绝",()=>{Reject(()=>CatPreferences.CopyLikeTags(980501,19100001,null));Reject(()=>CatPreferences.CopyLikeTags(980501,19100001,new int[0]));});
        Case("非目标无需标签并保持原流程",()=>Check(CatPreferences.CopyLikeTags(8052,19100001,null)==null));
        Case("缺省资料使用玉环真实名称",()=>Check(CatProfile.Default().Name=="玉环"&&CatProfile.Default().Description.Contains("四岁")));
        Case("五种礼物连续反应与冷却",()=>{
            foreach(var id in CatPreferences.DisplayItems(null,true)){
                var v=new PetVoice();v.Reset(Mood.Home,0);
                var a=v.Gift(980501,id,true,10);
                Check(a!=null&&v.Gift(980501,id,true,15)==null);
                var b=v.Gift(980501,id,true,16);
                Check(b!=null&&a!=b&&v.Gift(980501,id,true,22)==a);
            }
        });
        Case("记住玩具只回应一次",()=>{
            var v=new PetVoice();v.Reset(Mood.Home,0);
            v.Gift(980501,CatPreferences.Knot,true,10);
            Check(v.Change(Mood.Play,17).Contains("绳结球"));
            v.Change(Mood.Home,38);Check(!v.Change(Mood.Play,60).Contains("绳结球"));
        });
        Case("已拒绝及其他宠物不覆盖记忆",()=>{
            var v=new PetVoice();v.Reset(Mood.Home,0);v.Gift(980501,CatPreferences.Stone,true,10);
            v.Gift(8051,CatPreferences.Meat,true,20);v.Gift(980501,CatPreferences.Meat,false,29);
            Check(v.Change(Mood.Sleep,39).Contains("石头"));
        });
        Case("记忆过期及跨档清空",()=>{
            var v=new PetVoice();v.Reset(Mood.Home,0);v.Gift(980501,CatPreferences.Meat,true,10);
            Check(!v.Change(Mood.Sleep,190).Contains("饱了"));
            v.Gift(980501,CatPreferences.Feather,true,211);v.Reset(Mood.Home,212);
            Check(!v.Change(Mood.Play,222).Contains("掸子"));
        });
        Case("无效时间不污染状态",()=>{
            var v=new PetVoice();v.Reset(Mood.Home,0);
            Check(v.Change(Mood.Play,Double.NaN)==null&&v.Gift(980501,CatPreferences.Meat,true,Double.PositiveInfinity)==null);
            Check(v.Change(Mood.Play,10)!=null);
        });
        Case("离开不同场景按最近礼物回应",()=>{
            var v=new PetVoice();v.Reset(Mood.Home,0);
            v.Gift(980501,CatPreferences.Meat,true,10);v.Gift(980501,CatPreferences.Bug,true,18);
            Check(v.Change(Mood.Follow,25).Contains("草丛"));
            v.Change(Mood.Home,47);v.Gift(980501,CatPreferences.Feather,true,55);
            Check(v.Change(Mood.Play,66).Contains("掸子"));
        });
        Case("独立文本不覆盖其他文本ID",()=>{string value;var p=new CatProfile("花花","介绍");Check(p.TryResolve(CatProfile.NameTextId,out value)&&value=="花花");Check(p.TryResolve(CatProfile.DescriptionTextId,out value)&&value=="介绍");Check(!p.TryResolve(8052,out value)&&value==null);});
        Case("空名字拒绝",()=>Reject(()=>new CatProfile("  ","介绍")));
        Case("空介绍拒绝",()=>Reject(()=>new CatProfile("猫",null)));
        Case("名字超长拒绝",()=>Reject(()=>new CatProfile(new string('猫',33),"介绍")));
        Case("介绍超长拒绝",()=>Reject(()=>new CatProfile("猫",new string('猫',301))));
        Case("32个补充平面字符按字符计数",()=>{var name=String.Concat(System.Linq.Enumerable.Repeat("\U0001F431",32));Check(new CatProfile(name,"介绍").Name==name);});
        Case("非法代理项拒绝",()=>Reject(()=>new CatProfile("猫\ud800","介绍")));
        Case("游戏过滤器标记拒绝",()=>Reject(()=>new CatProfile("猫","[player]")));
        Case("富文本标签拒绝",()=>Reject(()=>new CatProfile("<b>猫</b>","介绍")));
        Case("双向控制字符拒绝",()=>Reject(()=>new CatProfile("猫\u202e名字","介绍")));
        Case("名字换行拒绝且介绍换行保留",()=>{Reject(()=>new CatProfile("猫\n名","介绍"));Check(new CatProfile(" 猫 ","一\n二").Description=="一\n二");});
        Case("未占用候选身份允许首次招募",()=>Check(!Has(Cat(8052,3))));
        Case("原生恢复的同一只猫不得再次生成",()=>Check(Has(Cat(8052,3),Cat())));
        Case("候选身份重复拒绝",()=>Reject(()=>Has(Cat(),Cat())));
        Case("相同ID其他所有者拒绝",()=>Reject(()=>Has(Cat(980501,980502,8001))));
        Case("仅petId被其他实体占用也拒绝",()=>Reject(()=>Has(Cat(8050,980502))));
        Case("仅NPC字段冲突拒绝",()=>{var row=Cat(8050,6);row.Npc=980501;Reject(()=>Has(row));});
        Case("原宠物基线已有重复拒绝",()=>Reject(()=>Has(Cat(8052,3),Cat(8052,3))));
        Case("新增猫且原宠物完整通过",()=>IdentityPolicy.RequirePreserved(new[]{Cat(8052,3)},new[]{Cat(8052,3),Cat()},980501,980502,8000));
        Case("原猫丢失拒绝保存",()=>Reject(()=>IdentityPolicy.RequirePreserved(new[]{Cat(8052,3)},new[]{Cat()},980501,980502,8000)));
        Case("原猫身份改变拒绝保存",()=>Reject(()=>IdentityPolicy.RequirePreserved(new[]{Cat(8052,3)},new[]{Cat(8052,6),Cat()},980501,980502,8000)));
        Case("首次领养需要两次独立按键",()=>{var k=new PetKey();Check(k.Press("a",8000,1,false)==PetKeyAction.Ask&&k.Press("a",8000,1.1,false)==PetKeyAction.Ignore&&k.Press("a",8000,2,false)==PetKeyAction.Confirm&&!k.Armed);});
        Case("六秒超时重新提示",()=>{var k=new PetKey();k.Press("a",8000,1,false);Check(k.Expired(7)&&k.Press("a",8000,7,false)==PetKeyAction.Ask);});
        Case("切档不继承确认",()=>{var k=new PetKey();k.Press("a",8000,1,false);Check(k.Press("b",8000,2,false)==PetKeyAction.Ask);});
        Case("切换主人不继承确认",()=>{var k=new PetKey();k.Press("a",8000,1,false);Check(k.Press("a",8001,2,false)==PetKeyAction.Ask);});
        Case("取消后再次提示",()=>{var k=new PetKey();k.Press("a",8000,1,false);k.Cancel();Check(k.Press("a",8000,2,false)==PetKeyAction.Ask);});
        Case("已有宠物只管理",()=>{var k=new PetKey();k.Press("a",8000,1,false);Check(k.Press("a",8000,2,true)==PetKeyAction.Manage&&!k.Armed);});
        Case("无效世界不触发",()=>{var k=new PetKey();Check(k.Press(null,8000,1,false)==PetKeyAction.Ignore&&k.Press("a",0,2,false)==PetKeyAction.Ignore);});
        Case("读档及重复状态无反应",()=>{var v=new PetVoice();v.Reset(Mood.Home,1);Check(v.Change(Mood.Follow,3)==null&&v.Change(Mood.Follow,30)==null);});
        Case("随行与停留反应节流",()=>{var v=new PetVoice();v.Reset(Mood.Home,1);Check(v.Change(Mood.Follow,10)!=null&&v.Change(Mood.Stay,12)==null&&v.Change(Mood.Home,30)==null&&v.Change(Mood.Stay,31)!=null);});
        Case("派遣出发与返回",()=>{var v=new PetVoice();v.Reset(Mood.Home,0);Check(v.Change(Mood.Dispatch,9)!=null&&v.Change(Mood.Home,30)!=null);});
        Case("额外生成其他宠物拒绝",()=>Reject(()=>IdentityPolicy.RequirePreserved(new[]{Cat(8052,3)},new[]{Cat(8052,3),Cat(),Cat(8050,6)},980501,980502,8000)));
        Case("读档后正常领养另一只宠物仍能保存",()=>IdentityPolicy.RequireForSave(new[]{Cat(8052,3),Cat()},new[]{Cat(8052,3),Cat(),Cat(8050,6)},980501,980502,8000));
        Case("玉环招募前其他宠物可正常加入",()=>IdentityPolicy.RequireForSave(new[]{Cat(8052,3)},new[]{Cat(8052,3),Cat(8050,6),Cat()},980501,980502,8000));
        Case("新宠不能掩盖原宠丢失",()=>Reject(()=>IdentityPolicy.RequireForSave(new[]{Cat(8052,3),Cat()},new[]{Cat(),Cat(8050,6)},980501,980502,8000)));
        Case("兼容新增仍拒绝玉环重复",()=>Reject(()=>IdentityPolicy.RequireForSave(new[]{Cat()},new[]{Cat(),Cat(),Cat(8050,6)},980501,980502,8000)));
        Case("兼容新增仍拒绝玉环消失",()=>Reject(()=>IdentityPolicy.RequireForSave(new[]{Cat()},new[]{Cat(8050,6)},980501,980502,8000)));
        Case("跨档旧请求失效且新请求只执行一次",()=>{
            var g=new RegistrationGate("a");g.NpcReady();g.PetReady();g.SocialReady();g.OriginsReady();
            string old=g.World,id=Guid.NewGuid().ToString("N");
            g.BeginLoad();Check(!g.CanSave&&!g.Accept("a",old,id,"recruit"));
            g.OriginsReady();Check(g.CanSave&&old!=g.World&&!g.Accept("a",old,id,"recruit"));
            Check(!g.Accept("a",null,id,"recruit")&&!g.Accept("a",g.World,Guid.Empty.ToString("N"),"recruit"));
            Check(g.Accept("a",g.World,id,"recruit")&&!g.Accept("a",g.World,id,"recruit"));
        });
        Case("注册未完整禁止保存",()=>{var g=new RegistrationGate("a");g.NpcReady();Check(!g.ConfigsReady&&!g.CanSave);g.PetReady();Check(!g.ConfigsReady&&!g.CanSave);g.SocialReady();Check(g.ConfigsReady&&!g.CanSave);g.OriginsReady();Check(g.CanSave);});
        Case("先来源后配置属于时序错误",()=>Reject(()=>new RegistrationGate("a").OriginsReady()));
        Case("失败后禁止保存直到新世界重置",()=>{var g=new RegistrationGate("a");g.NpcReady();g.PetReady();g.SocialReady();g.OriginsReady();g.Fail();g.NpcReady();Check(!g.CanSave&&!g.ConfigsReady);g.Reset();g.NpcReady();g.PetReady();g.SocialReady();g.OriginsReady();Check(g.CanSave);});
        Case("命令只接受当前会话且只执行一次",()=>{var g=new RegistrationGate("a");g.NpcReady();g.PetReady();g.SocialReady();g.OriginsReady();var id=Guid.NewGuid().ToString("N");Check(!g.Accept("old",g.World,id,"recruit"));Check(g.Accept("a",g.World,id,"recruit"));Check(!g.Accept("a",g.World,id,"recruit"));g.Reset();g.NpcReady();g.PetReady();g.SocialReady();g.OriginsReady();Check(!g.Accept("a",g.World,id,"recruit"));});
        Case("未知命令和非法请求拒绝",()=>{var g=new RegistrationGate("a");g.NpcReady();g.PetReady();g.SocialReady();g.OriginsReady();Check(!g.Accept("a",g.World,"x","recruit"));Check(!g.Accept("a",g.World,Guid.NewGuid().ToString("N"),"save"));});
        Case("社交扩展保留全部旧关系值",()=>{var rows=Relations();var next=SocialRelationDraft.AppendNeutral(rows,980501,3);for(int i=0;i<2;i++)for(int j=0;j<2;j++)Check(next[i].Relations[j]==rows[i].Relations[j]&&next[i].Masks[j]==rows[i].Masks[j]);});
        Case("社交新行新列均为中性",()=>{var next=SocialRelationDraft.AppendNeutral(Relations(),980501,3);Check(next[2].Index==2&&next[2].Id==980501);for(int i=0;i<3;i++)Check(next[2].Relations[i]==0&&next[i].Relations[2]==0&&next[2].Masks[i]==0&&next[i].Masks[2]==0);});
        Case("社交扩展不共享或改写原数组",()=>{var rows=Relations();var next=SocialRelationDraft.AppendNeutral(rows,980501,3);next[0].Relations[0]=99;next[1].Masks[0]=99;Check(rows[0].Relations[0]==1&&rows[1].Masks[0]==16&&rows[0].Relations.Length==2);});
        Case("社交索引不按NPC键重新排序",()=>{var next=SocialRelationDraft.AppendNeutral(Relations(),5,3);Check(next[0].Id==20&&next[0].Index==0&&next[1].Id==10&&next[1].Index==1&&next[2].Id==5&&next[2].Index==2);});
        Case("社交重复候选ID拒绝",()=>Reject(()=>SocialRelationDraft.AppendNeutral(Relations(),20,3)));
        Case("社交重复原ID拒绝",()=>{var rows=Relations();rows[1].Id=20;Reject(()=>SocialRelationDraft.AppendNeutral(rows,980501,3));});
        Case("社交重复索引拒绝",()=>{var rows=Relations();rows[1].Index=0;Reject(()=>SocialRelationDraft.AppendNeutral(rows,980501,3));});
        Case("社交负索引重现本次缺陷并拒绝",()=>{var rows=Relations();rows[1].Index=-1;Reject(()=>SocialRelationDraft.AppendNeutral(rows,980501,3));});
        Case("社交越界索引拒绝",()=>{var rows=Relations();rows[1].Index=2;Reject(()=>SocialRelationDraft.AppendNeutral(rows,980501,3));});
        Case("社交矩阵短行拒绝",()=>{var rows=Relations();rows[1].Relations=new int[1];Reject(()=>SocialRelationDraft.AppendNeutral(rows,980501,3));});
        Case("社交空掩码拒绝",()=>{var rows=Relations();rows[1].Masks=null;Reject(()=>SocialRelationDraft.AppendNeutral(rows,980501,3));});
        Case("社交NPC数量不匹配拒绝",()=>Reject(()=>SocialRelationDraft.AppendNeutral(Relations(),980501,4)));
    }
    static int Main(){MainBody();Console.WriteLine("RESULT tests="+(passed+failed)+" failures="+failed);return failed==0?0:1;}
}
