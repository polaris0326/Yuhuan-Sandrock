using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using Newtonsoft.Json;
using Pathea.ActorNs;
using Pathea.ArchiveNs;
using Pathea.DesignerConfig;
using Pathea.NpcNs;
using Pathea.PetNs;
using Pathea.InteractionNs;
using Pathea.UISystemV2.UI;
using Pathea.SocialNs;
using SandrockCat.IdentityDraft;

namespace SandrockCat.Identity
{
    // 实验接入层：仅隔离测试世界使用，无正式存档安装支持。
    [BepInPlugin(Id,"Sandrock Cat Independent Identity","0.5.9")]
    [BepInDependency("local.sandrockcat.sandbox","0.4.4")]
    [BepInDependency("local.sandrockcat.probe","0.3.4")]
    public sealed class Plugin : BaseUnityPlugin
    {
        private const string Id="local.sandrockcat.identity";
        private const string ExpectedHash="GAME_HASH";
        private static readonly string Root=SandrockCat.Runtime.RuntimeLayout.Saves;
        private static readonly string Control=SandrockCat.Runtime.RuntimeLayout.Control;
        private static readonly string CommandPath=Path.Combine(Control,"identity-command.json");
        private const int TemplateNpc=8052, TemplatePet=3, NewNpc=980501, NewPet=980502;
        private static readonly string Session=Guid.NewGuid().ToString("N");
        private static readonly RegistrationGate Gate=new RegistrationGate(Session);
        private static ManualLogSource log;
        private static string evidence;
        private static bool failed, expectedCat;
        private static int sequence;
        private static int processId;
        private static string processStartedUtc;
        private static DateTime nextPoll;
        private static NpcProtoData ownedNpc;
        // 帧循环只读当前引用。重载切换时不缓存上一个世界的对象。
        public static object ActivePrototype { get {return failed ? null : ownedNpc;} }
        public static bool IdentityFailed { get {return failed;} }
        private static PetConfig ownedPet;
        private static PetAsset ownedAsset;
        private static List<IdentityRow> baseline;
        private static CatProfile profile;

        private void Awake()
        {
            log=Logger;
            string enable=Path.Combine(Control,"identity.enabled");
            if(!File.Exists(enable) || File.ReadAllText(enable).Trim()!="SandrockCat identity experimental v1") {
                log.LogInfo("IDENTITY_DISABLED: 未启用实验身份模块"); return;
            }
            var harmony=new Harmony(Id);
            try {
                RequireIsolation();
                using(var sha=SHA256.Create()) using(var file=File.OpenRead(typeof(PetMgr).Assembly.Location))
                    if(BitConverter.ToString(sha.ComputeHash(file)).Replace("-","")!=ExpectedHash) throw new InvalidOperationException("游戏版本不匹配");
                evidence=Path.Combine(Path.GetDirectoryName(Info.Location),"evidence","identity-"+Session);
                Directory.CreateDirectory(evidence);
                using(var process=System.Diagnostics.Process.GetCurrentProcess()) {processId=process.Id;processStartedUtc=process.StartTime.ToUniversalTime().ToString("o");}
                // 在任何配置写入之前装好保存拒绝与反序列化前置检查。
                Patch(harmony,typeof(ArchiveMgr),"Save","BeforeSave",null);
                Patch(harmony,typeof(PetMgr),"Deserialize","BeforeDeserialize",null);
                var petConstructor=AccessTools.Constructor(typeof(PetNpc),new[]{typeof(PetNpcData),typeof(IPetMgr)});
                if(petConstructor==null)throw new MissingMethodException("PetNpc constructor");
                harmony.Patch(petConstructor,new HarmonyMethod(typeof(Plugin),"BeforePetConstruct"),null,null,null,null);
                Patch(harmony,typeof(PetNpc),"CanBuffBase","BeforeCanBuffBase",null);
                // 配置文件错误也必须保留拒绝读写门槛，防止旧测试档的新ID被静默丢弃。
                profile=ReadProfile();
                Patch(harmony,typeof(Pathea.TextMgr),"Get","ResolveCatText",null);
                Patch(harmony,typeof(Pathea.TextMgr),"Load",null,"TextLoaded");
                Patch(harmony,typeof(NpcMgr),"OnLoad",null,"NpcLoaded");
                Patch(harmony,typeof(PetMgr),"OnLoad",null,"PetLoaded");
                Patch(harmony,typeof(Pathea.InteractiveNs.InteractiveMgr),"OnLoad",null,"InteractionLoaded");
                Patch(harmony,typeof(Pathea.SendGiftNs.SendGiftModule),"OnLoad",null,"GiftLoaded");
                Patch(harmony,typeof(Pathea.SendGiftNs.SendGiftUtils),"GetGiftGainInfo","BeforeGiftGain",null);
                try{Patch(harmony,typeof(Pathea.SendGiftNs.SendGiftModule),"OnSendEnd",null,"AfterGift");}
                catch(Exception ex){log.LogWarning("玉环赠礼短句未启用: "+ex.Message);}
                Patch(harmony,typeof(Pathea.SendGiftNs.SendGiftModule),"GetNpcPreferenceProto",null,"AfterPreferenceProto");
                Patch(harmony,typeof(SocialDataBase),"LoadRelationData",null,"SocialRelationsLoaded");
                Patch(harmony,typeof(SocialModule),"OnInit","BeforeSocialInit",null);
                Patch(harmony,typeof(PetMgr),"OnReady","BeforeReady","AfterReady");
                Patch(harmony,typeof(PetMgr),"Update",null,"PollCommand");
                try{
                    Patch(harmony,typeof(HomePetManagerPartUI),"Focus",null,"AfterPetFocus");
                    Patch(harmony,typeof(PetMgr),"OnInteract","BeforePetInteract",null);
                    Patch(harmony,typeof(NpcInteractionManager),"GenChoices",null,"AfterChoices");
                }catch(Exception ex){log.LogWarning("玉环喂养入口未启用: "+ex.Message);}
                try{
                    if(File.Exists(Path.Combine(Control,"rewards-check.enabled"))){
                        Patch(harmony,typeof(PetMgr),"ClearItems",null,"AfterClear");
                        Patch(harmony,typeof(PetMgr),"FetchItems",null,"AfterFetch");
                        Patch(harmony,typeof(PetMgr),"Pathea.PetNs.IPetMgr.AddItem",null,"AfterDispatchItem");
                        Patch(harmony,typeof(PetMgr),"Pathea.PetNs.IPetMgr.InvokeDispatchReward",null,"AfterDispatch");
                        Record("rewards-observer-ready",new {npc=NewNpc});
                    }
                }catch(Exception ex){log.LogWarning("派遣收据诊断未启用: "+ex.Message);}
                try{
                    if(File.Exists(Path.Combine(Control,"gameplay-check.enabled"))){
                        Patch(harmony,typeof(Pathea.UISystemV2.UIControl.PetManagerLevelUpPartControl),
                            "ConfirmLevelUp","BeforeMeal","AfterMeal");
                        gameplayCheck=true;
                        Record("gameplay-observer-ready",new {npc=NewNpc,damageModel="hp-delta-v1"});
                    }
                }catch(Exception ex){log.LogWarning("附加玩法诊断未启用 "+ex.Message);}
                Record("identity-loaded",new {npcId=NewNpc,petId=NewPet,templateNpc=TemplateNpc,templatePet=TemplatePet});
                Record("profile-loaded",new {name=profile.Name,description=profile.Description,nameTextId=CatProfile.NameTextId,descriptionTextId=CatProfile.DescriptionTextId});
            } catch(Exception ex) { Fault(ex); }
            // 不随 BepInEx 组件销毁撤销静态挂钩；失败后保存门槛保持关闭。
        }
        private static void Patch(Harmony harmony,Type type,string name,string prefix,string postfix)
        {
            var target=AccessTools.DeclaredMethod(type,name);
            if(target==null) throw new MissingMethodException(type.FullName,name);
            harmony.Patch(target,prefix==null?null:new HarmonyMethod(typeof(Plugin),prefix),
                postfix==null?null:new HarmonyMethod(typeof(Plugin),postfix),null,null,null);
        }
        private static void RequireIsolation()
        {
            if(!Sandbox.Plugin.IsActiveFor(Root)) throw new InvalidOperationException("隔离拦截未完整就绪");
        }
        private static void Run(Action action)
        {
            if(failed) return;
            try {RequireIsolation();action();} catch(Exception ex) {Fault(ex);}
        }
        private static void Fault(Exception ex)
        {
            failed=true;Gate.Fail();DetachSample();
            if(log!=null) log.LogError("IDENTITY_BLOCKED "+ex);
            try {if(evidence!=null) Record("identity-failed",new {error=ex.ToString()});} catch { }
        }
        private static FieldInfo Field(Type type,string name) {var field=AccessTools.Field(type,name);if(field==null)throw new MissingFieldException(type.FullName,name);return field;}
        private sealed class ProfileFile {public int schema {get;set;} public string name {get;set;} public string description {get;set;}}
        private static CatProfile ReadProfile()
        {
            string path=Path.Combine(Control,"cat-profile.json");
            if(!File.Exists(path))return CatProfile.Default();
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new InvalidOperationException("猫资料文件不能是重解析点");
            using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)) {
                if(stream.Length>8192)throw new InvalidOperationException("猫资料文件超过8KB");
                using(var reader=new StreamReader(stream,new System.Text.UTF8Encoding(false,true),true)) {
                    var data=JsonConvert.DeserializeObject<ProfileFile>(reader.ReadToEnd(),new JsonSerializerSettings {MissingMemberHandling=MissingMemberHandling.Error,MaxDepth=4});
                    if(data==null||data.schema!=1)throw new InvalidOperationException("猫资料schema必须为1");
                    return new CatProfile(data.name,data.description);
                }
            }
        }
        private static void CheckTextSlots()
        {
            var dictionary=(System.Collections.IDictionary)Field(typeof(Pathea.TextMgr),"textDic").GetValue(Pathea.TextMgr.Instance);
            if(dictionary==null)throw new InvalidOperationException("原生文本表尚未加载，不能验证独立文本ID");
            if(dictionary.Contains(CatProfile.NameTextId)||dictionary.Contains(CatProfile.DescriptionTextId))
                throw new InvalidOperationException("独立文本ID与现有文本冲突");
        }
        private static void TextLoaded() {Run(CheckTextSlots);}
        private static bool ResolveCatText(int __0,ref string __result)
        {
            string value;
            if(failed||ownedNpc==null||profile==null||!profile.TryResolve(__0,out value))return true;
            try{CheckTextSlots();__result=value;return false;}catch(Exception ex){Fault(ex);return true;}
        }
        private static T[] CopyRows<T>(ConfigReader<T> reader) where T : class
        {
            if(reader==null) throw new InvalidOperationException("缺少原生配置读取器");
            var result=new T[reader.Count];for(int i=0;i<result.Length;i++)result[i]=reader[i];return result;
        }
        private static bool Allowed(Type type)
        {
            return type==typeof(NpcProtoData)||type==typeof(PetConfig)||type==typeof(PetOriginConfigNpc)||
                type==typeof(PetOrginConfig)||type==typeof(SocialLevelDes)||type==typeof(Pathea.GameDateTime)||
                type==typeof(UnityEngine.Vector2)||type==typeof(UnityEngine.Vector3);
        }
        private static void NpcLoaded(NpcMgr __instance)
        {
            Run(delegate {
                CheckTextSlots();
                var field=Field(typeof(NpcMgr),"npcProtos");
                var old=(ConfigReaderId<NpcProtoData>)field.GetValue(__instance);
                var rows=CopyRows(old);
                foreach(var row in rows) if(row.id==NewNpc) {
                    if(!Object.ReferenceEquals(row,ownedNpc)) throw new InvalidOperationException("NPC候选ID冲突");
                    Gate.NpcReady();return;
                }
                var prepared=CatalogDraft.AppendClone(rows,TemplateNpc,NewNpc,n=>n.id,(n,id)=>n.id=id,Allowed);
                ownedNpc=prepared[prepared.Length-1];
                ownedNpc.nameID=CatProfile.NameTextId;
                ownedNpc.backgrounds=new[]{new SocialLevelDes {socialLevel=SocialLevel.None,transId=CatProfile.DescriptionTextId}};
                var reader=new ConfigReaderId<NpcProtoData>(prepared);
                field.SetValue(__instance,reader);
                Gate.NpcReady();Record("npc-config-registered",new {id=NewNpc,count=prepared.Length,actorTemplate=ownedNpc.templetID});
            });
        }
        private static bool AllowedGift(Type type)
        {
            return type==typeof(Pathea.SendGiftNs.SendGiftData)||type==typeof(Pathea.SendGiftNs.GiftDialog)||
                type==typeof(Pathea.SendGiftNs.GiftTagDialog)||type==typeof(Pathea.SendGiftNs.SimpleGiftDialog)||
                type==typeof(Pathea.SendGiftNs.GiftFavorValue)||type==typeof(Pathea.SendGiftNs.GiftFavorValueSpecial);
        }
        private static void GiftLoaded()
        {
            Run(delegate {
                var field=Field(typeof(Pathea.SendGiftNs.SendGiftData),"refData");
                var rows=CopyRows((ConfigReaderId<Pathea.SendGiftNs.SendGiftData>)field.GetValue(null));
                var next=CatalogDraft.AppendExactRangeClone(rows,TemplateNpc,NewNpc,r=>r.id,r=>r.idMax,
                    (r,id)=>{r.id=id;r.idMax=id;},AllowedGift);
                field.SetValue(null,new ConfigReaderId<Pathea.SendGiftNs.SendGiftData>(next));
                Record("gift-config-registered",new {npcId=NewNpc,templateNpc=TemplateNpc,originalCount=rows.Length,count=next.Length});
            });
        }
        // 只在原生赠礼结束后观察结果，不在预览或好感计算阶段播放，也不改原生结果。
        private static void AfterGift(Pathea.SendGiftNs.SendGiftResult __0,Npc ___curNpc,
            Pathea.ItemContainers.ReadOnlyItemInstance ___curItem)
        {
            try{
                if(failed||!Gate.CanSave||!expectedCat||observed==null||ownedNpc==null||
                   ___curNpc==null||___curNpc.id!=NewNpc||!Object.ReferenceEquals(___curNpc.protoData,ownedNpc)||
                   ___curItem==null||__0==null||observed.npcId!=NewNpc||observed.petId!=NewPet||
                   Player.Self==null||Player.Self.actor==null||observed.ownerId!=Player.Self.actor.InstanceId)return;
                bool accepted=__0.resultType==Pathea.SendGiftNs.GiftResultType.Like||
                              __0.resultType==Pathea.SendGiftNs.GiftResultType.Excellent;
                if(!accepted||!CatPreferences.IsLiked(NewNpc,___curItem.PrototypeId))return;
                RequireIsolation();
                var line=voice.Gift(NewNpc,___curItem.PrototypeId,accepted,UnityEngine.Time.unscaledTime);
                if(line!=null)Sandbox.Plugin.ShowPetHint(line,6);
            }catch(Exception ex){log.LogWarning("跳过本次赠礼短句: "+ex.Message);}
        }
        private static void BeforeGiftGain(Npc __0,ref Pathea.SendGiftNs.SendGiftData __1,int __2)
        {
            if(__0==null||!CatPreferences.IsLiked(__0.id,__2))return;
            try {
                RequireIsolation();
                if(failed||!Object.ReferenceEquals(__0.protoData,ownedNpc)||__1==null||__1.id!=NewNpc||__1.idMax!=NewNpc)
                    throw new InvalidOperationException("玉环喜好调用身份不一致");
                var item=Pathea.SendGiftNs.GiftItemData.Get(__2);
                if(item==null||item.IsSpecial)throw new InvalidOperationException("喜好物品配置缺失或变为特殊礼物");
                var tags=CatPreferences.CopyLikeTags(__0.id,__2,item.tagA);
                var copy=CatalogDraft.CloneData(__1,AllowedGift);
                copy.TagIdExcellent=new int[0];copy.TagIdLike=tags;
                copy.TagIdDislike=new int[0];copy.TagIdHate=new int[0];copy.TagIdRefuse=new int[0];
                __1=copy; // 只替换这次调用的参数；原配置、物品标签、扣物品和每日次数逻辑保持原生。
                Record("preference-applied",new {npcId=NewNpc,itemId=__2,preference="Like",scope="call-local-config"});
            } catch(Exception ex){Fault(ex);throw;}
        }
        private static void InteractionLoaded(Pathea.InteractiveNs.InteractiveMgr __instance)
        {
            Run(delegate {
                var field=Field(typeof(Pathea.InteractiveNs.InteractiveMgr),"targetConfigs");
                var rows=CopyRows((ConfigReader<Pathea.InteractiveNs.InteractiveTargetConfig>)field.GetValue(__instance));
                var next=CatalogDraft.AppendTargetClones(rows,TemplateNpc,NewNpc,new[]{302,303},r=>r.key,r=>r.targetId,r=>r.targetIdMax,
                    (r,id)=>{r.targetId=id;r.targetIdMax=id;},t=>t==typeof(Pathea.InteractiveNs.InteractiveTargetConfig));
                // 本机两个模板的可变对话数组均为空；未来版本新增对象会由克隆白名单拒绝。
                if(next[rows.Length].animName!="FondleMacchiato"||next[rows.Length+1].animName!="EmbraceMacchiato")throw new InvalidOperationException("互动模板动作与核实版本不符");
                field.SetValue(__instance,new ConfigReader<Pathea.InteractiveNs.InteractiveTargetConfig>(next));
                Record("interaction-config-registered",new{npcId=NewNpc,keys=new[]{302,303},originalCount=rows.Length,count=next.Length});
            });
        }
        private static void PetLoaded(PetMgr __instance)
        {
            Run(delegate {
                var field=Field(typeof(PetMgr),"configs");
                var old=(ConfigReader<PetConfig>)field.GetValue(__instance);
                var rows=CopyRows(old);
                foreach(var row in rows) if(row.id==NewPet) {
                    if(!Object.ReferenceEquals(row,ownedPet)) throw new InvalidOperationException("宠物候选ID冲突");
                    Gate.PetReady();return;
                }
                var prepared=CatalogDraft.AppendClone(rows,TemplatePet,NewPet,p=>p.id,(p,id)=>p.id=id,Allowed);
                var protoField=Field(typeof(PetMgr),"protos");
                var protos=(List<PetProto>)protoField.GetValue(__instance);
                var protoConfig=Field(typeof(PetProto),"cfg");
                foreach(var proto in protos) if(((PetConfig)protoConfig.GetValue(proto)).id==NewPet)throw new InvalidOperationException("原型缓存ID冲突");
                ownedPet=prepared[prepared.Length-1];
                var newProtos=new List<PetProto>(protos);newProtos.Add(new PetProto(ownedPet));
                var reader=new ConfigReader<PetConfig>(prepared);
                field.SetValue(__instance,reader);
                try{protoField.SetValue(__instance,newProtos);}catch{field.SetValue(__instance,old);throw;}
                Gate.PetReady();Record("pet-config-registered",new {id=NewPet,count=prepared.Length,prototypes=newProtos.Count});
            });
        }
        private static void BeforeDeserialize()
        {
            Gate.BeginLoad();feedShortcut.Reset();DetachSample();
            pendingReceipt=null;
            Sandbox.Plugin.SetWorldNotice(false);key.Cancel();observed=null;Sandbox.Plugin.ShowPetHint(null,0);
            baseline=null;expectedCat=false;
            RequireIsolation();
            if(failed || !Gate.ConfigsReady)throw new InvalidOperationException("独立猫配置未就绪，拒绝反序列化而不丢弃新ID");
        }
        // S Social 的同接口后置补丁会清空原型；本实例合并必须在普通优先级补丁后执行。
        [HarmonyPriority(Priority.Last)]
        private static void AfterPreferenceProto(int __0,ref Pathea.SendGiftNs.NpcPreferenceProto __result)
        {
            if(__0!=NewNpc)return;
            try {
                RequireIsolation();
                if(failed||ownedNpc==null)throw new InvalidOperationException("玉环喜好显示未就绪");
                var old=__result;
                var known=old==null?Pathea.SendGiftNs.SendGiftModule.Self.GetNpcPreference(NewNpc):null;
                var copy=new Pathea.SendGiftNs.NpcPreferenceProto();copy.id=NewNpc;copy.idMax=NewNpc;
                copy.excellentItemIds=new List<int>(CatPreferences.DisplayItems(old!=null?old.excellentItemIds.ToArray():known!=null?known.excellentItemIds.ToArray():null,false));
                copy.likeItemIds=new List<int>(CatPreferences.DisplayItems(old!=null?old.likeItemIds.ToArray():known!=null?known.likeItemIds.ToArray():null,true));
                copy.dislikeItemIds=new List<int>(CatPreferences.DisplayItems(old!=null?old.dislikeItemIds.ToArray():known!=null?known.dislikeItemIds.ToArray():null,false));
                copy.hateItemIds=new List<int>(CatPreferences.DisplayItems(old!=null?old.hateItemIds.ToArray():known!=null?known.hateItemIds.ToArray():null,false));
                copy.itemIds.AddRange(copy.excellentItemIds);copy.itemIds.AddRange(copy.likeItemIds);copy.itemIds.AddRange(copy.dislikeItemIds);copy.itemIds.AddRange(copy.hateItemIds);
                __result=copy;
                Record("preference-display",new {npcId=NewNpc,like=copy.likeItemIds.ToArray()});
            }catch(Exception ex){Fault(ex);throw;}
        }
        private static void BeforeCanBuffBase(PetNpc __instance)
        {
            if(__instance!=null)PreparePetLuck(__instance.data);
        }
        private static void PreparePetLuck(PetNpcData n)
        {
            if(n==null)return;
            try {
                var value=CatAttributes.PrepareLuck(n.npcId,n.petId,n.instId,n.protoId,n.lucky);
                if(!value.HasValue)return;
                RequireIsolation();
                if(failed||ownedNpc==null)throw new InvalidOperationException("玉环幸运注册未就绪");
                Record("luck-prepared",new {npcId=n.npcId,prior=n.lucky,next=value.Value});
                n.lucky=value.Value;
            }catch(Exception ex){Fault(ex);throw;}
        }
        private static void BeforePetConstruct(PetNpcData __0)
        {
            if(__0==null)return;
            try {
                var values=CatAttributes.Prepare(__0.npcId,__0.petId,__0.instId,__0.protoId,__0.attrs);
                if(values==null)return;
                RequireIsolation();
                if(failed||!Gate.ConfigsReady||ownedNpc==null)throw new InvalidOperationException("玉环属性注册未就绪");
                var npc=NpcMgr.Self.GetNpc(NewNpc);
                if(npc==null||!Object.ReferenceEquals(npc.protoData,ownedNpc))throw new InvalidOperationException("玉环属性原型不匹配");
                Record("attributes-prepared",new {npcId=NewNpc,prior=__0.attrs,next=values,level=__0.level,quality=__0.quality.ToString(),actorBefore=ReadActorAttributes(npc)});
                __0.attrs=values;
                PreparePetLuck(__0);
            }catch(Exception ex){Fault(ex);throw;}
        }
        private static float[] ReadActorAttributes(Npc npc)
        {
            if(npc==null||npc.actor==null)throw new InvalidOperationException("属性检查缺少角色");
            var result=new float[6];int[] types={0,5,6,7,8,9};
            for(int i=0;i<types.Length;i++)result[i]=npc.actor.GetAttr((ActorAttrType)types[i]);
            return result;
        }
        private static void SocialRelationsLoaded()
        {
            Run(delegate {
                var field=Field(typeof(SocialDataBase),"s_NpcRelations");
                var original=(SortedList<int,RelationNpcData>)field.GetValue(null);
                if(original==null)throw new InvalidOperationException("社交关系表尚未加载");
                var rows=new List<SocialRelationRow>();
                foreach(var pair in original) {
                    var row=pair.Value;
                    if(pair.Key!=row.npcId)throw new InvalidOperationException("社交表键与NPC身份不一致");
                    rows.Add(new SocialRelationRow {Id=row.npcId,Index=row.idx,Relations=row.relations,Masks=row.relationMasks});
                }
                var prepared=SocialRelationDraft.AppendNeutral(rows,NewNpc,NpcMgr.Self.NpcCount);
                var replacement=new SortedList<int,RelationNpcData>();
                foreach(var row in prepared) replacement.Add(row.Id,new RelationNpcData {
                    npcId=row.Id,idx=row.Index,relations=row.Relations,relationMasks=row.Masks});
                field.SetValue(null,replacement);
                Gate.SocialReady();
                Record("social-relations-registered",new {npcId=NewNpc,index=rows.Count,originalCount=rows.Count,count=prepared.Count,newRelations="neutral",originalIndexesPreserved=true});
            });
        }
        private static void BeforeSocialInit(SocialModule __instance)
        {
            RequireIsolation();
            int count=NpcMgr.Self.NpcCount;
            var matrix=(Array)Field(typeof(SocialModule),"mNpcRelations").GetValue(__instance);
            var maps=(Array)Field(typeof(SocialModule),"mNpcRelationMaps").GetValue(__instance);
            if(failed || !Gate.ConfigsReady || SocialDataBase.GetNpcRelationIdx(NewNpc)<0 ||
                matrix==null || maps==null || matrix.Length!=checked(count*count) || maps.Length!=count)
                throw new InvalidOperationException("独立猫社交索引或原生矩阵未就绪，拒绝初始化");
        }
        private static void BeforeReady(PetMgr __instance)
        {
            Run(delegate {
                if(!Gate.ConfigsReady)throw new InvalidOperationException("宠物来源早于配置就绪");
                var npc=NpcMgr.Self.GetNpc(NewNpc);
                if(npc==null || npc.actor==null)throw new InvalidOperationException("独立NPC/Actor尚未创建");
                if(!Object.ReferenceEquals(npc.protoData,ownedNpc))throw new InvalidOperationException("NPC实例不是本模块配置创建的实例");
                int matches=0;
                foreach(var candidate in (List<Npc>)Field(typeof(NpcMgr),"npcs").GetValue(NpcMgr.Self))if(candidate.id==NewNpc)matches++;
                if(matches!=1)throw new InvalidOperationException("NPC实例身份重复");
                var field=Field(typeof(PetMgr),"asset");
                var asset=(PetAsset)field.GetValue(__instance);
                if(asset==null || asset.npcs==null)throw new InvalidOperationException("宠物来源资源未就绪");
                if(Object.ReferenceEquals(asset,ownedAsset))return;
                foreach(var origin in asset.npcs) if(origin.npcId==NewNpc || origin.petId==NewPet)throw new InvalidOperationException("来源候选ID冲突");
                var origins=CatalogDraft.AppendClone(asset.npcs,TemplateNpc,NewNpc,o=>o.npcId,(o,id)=>{o.npcId=id;o.petId=NewPet;},Allowed);
                var created=origins[origins.Length-1];
                // 技术占位猫仅放宽自身招募好感区间，不修改原猫、任务或全局招募条件。
                created.levelMin=SocialLevel.None;created.levelMax=SocialLevel.PetLoyal;
                var clone=UnityEngine.Object.Instantiate(asset);clone.npcs=origins;
                field.SetValue(__instance,clone);ownedAsset=clone;
                Record("origin-registered",new {npcId=NewNpc,petId=NewPet,count=origins.Length});
            });
        }
        private static void AfterReady(PetMgr __instance)
        {
            Run(delegate {
                Gate.OriginsReady();
                int owner=Player.Self.actor.InstanceId;
                var rows=Snapshot(__instance);
                bool existing=IdentityPolicy.AlreadyPresent(rows,NewNpc,NewPet,owner);
                expectedCat=existing;
                baseline=rows;
                key.Cancel();Track(__instance,owner);Sandbox.Plugin.SetWorldNotice(true);
                Sandbox.Plugin.ShowPetHint(existing?"玉环已加入这个独立档。按 F8 打开宠物管理。":"想让玉环加入这个独立档？按 F8 查看领养提示。",8);
                Record("identity-world-ready",new {world=Gate.World,ownerId=owner,alreadyPresent=existing,pets=rows});
                __instance.ForeachData(delegate(PetData data){var n=data as PetNpcData;if(n!=null)Record("native-attributes-ready",new {npcId=n.npcId,attrs=data.attrs,level=data.level,quality=data.quality.ToString(),actor=ReadActorAttributes(NpcMgr.Self.GetNpc(n.npcId))});});
                string check=Path.Combine(Control,"preferences-check.enabled");
                if(existing&&File.Exists(check)&&File.ReadAllText(check).Trim()=="SandrockCat preferences read-only v1") {
                    var original=Pathea.SendGiftNs.SendGiftData.Get(TemplateNpc);
                    var own=Pathea.SendGiftNs.SendGiftData.Get(NewNpc);
                    string before=JsonConvert.SerializeObject(new[]{original,own});
                    foreach(int item in new[]{19300004,19600007,19100001,17100002,15300029}) {
                        var targetResult=Pathea.SendGiftNs.SendGiftUtils.GetSendGiftStandardResult(NewNpc,item);
                        var originalResult=Pathea.SendGiftNs.SendGiftUtils.GetSendGiftStandardResult(TemplateNpc,item);
                        Record("preference-native-result",new {npcId=NewNpc,itemId=item,targetResult,originalNpc=TemplateNpc,originalResult});
                    }
                    if(before!=JsonConvert.SerializeObject(new[]{original,own}))throw new InvalidOperationException("喜好检查改变原配置");
                    Record("preference-config-preserved",new {nativeAndOwnedConfigUnchanged=true,inventoryMutated=false});
                }
            });
        }
        private static bool BeforeSave(ref bool __result)
        {
            try {
                RequireIsolation();
                CheckTextSlots();
                if(!failed && Gate.CanSave) {
                    var current=Snapshot(PetMgr.Self);
                    int owner=Player.Self.actor.InstanceId;
                    if(expectedCat||IdentityPolicy.AlreadyPresent(current,NewNpc,NewPet,owner)){
                        IdentityPolicy.RequireForSave(baseline,current,NewNpc,NewPet,owner);
                        expectedCat=true;baseline=current;
                    }
                    return true;
                }
            } catch(Exception ex){Fault(ex);}
            __result=false;return false;
        }
        private static List<IdentityRow> Snapshot(PetMgr mgr)
        {
            var rows=new List<IdentityRow>();
            mgr.ForeachData(delegate(PetData data){var npc=data as PetNpcData;rows.Add(new IdentityRow {
                Type=data.PetType.ToString(),Origin=data.origin.ToString(),Instance=data.instId,Pet=data.petId,
                Proto=data.protoId,Npc=npc==null?0:npc.npcId,Owner=data.ownerId});});return rows;
        }
        private sealed class Command {public string session {get;set;} public string world {get;set;} public string requestId {get;set;} public string action {get;set;}}
        private static readonly PetKey key=new PetKey();
        private static readonly PetVoice voice=new PetVoice();
        private static PetNpcData observed;
        private static int observedOwner;
        private static Receipt pendingReceipt;
        private static DispatchProof dispatch;
        private static string dispatchKey;
        private static void AfterDispatchItem(PetOriginType __0,int __1,UnityEngine.Vector3Int __2){
            if(__0!=PetOriginType.Npc||__1!=NewNpc)return;
            try{
                if(!OwnPet())return;
                if(dispatch==null)dispatch=new DispatchProof(Gate.World,observedOwner);
                dispatch.Append(UnityEngine.Time.frameCount,__2.x,__2.y,__2.z);
            }catch(Exception ex){dispatch=null;dispatchKey=null;log.LogWarning("派遣明细未识别: "+ex.Message);}
        }
        private static void AfterDispatch(int __0){
            if(__0!=NewNpc)return;
            dispatchKey=null;
            try{
                if(!OwnPet()||dispatch==null||!dispatch.Finish(UnityEngine.Time.frameCount))return;
                RequireIsolation();
                var key=Guid.NewGuid().ToString("N");
                Record("pet-dispatch-reward",new {world=Gate.World,owner=observedOwner,npc=NewNpc,batch=key,items=dispatch.items});
                dispatchKey=key;
            }catch(Exception ex){log.LogWarning("派遣结算未确认: "+ex.Message);}
        }
        private static int CountItem(int id,int grade){
            return Player.Self.bag.GetItemCount(id,(Pathea.ItemNs.GradeType)grade);
        }
        // 只供本版隔离性能采样使用。未就绪、跨档、未跟随一律拒绝。
        public static string ComparisonWorld(bool present){
            if(failed||!Gate.CanSave||expectedCat!=present||observedOwner<=0||
               Player.Self==null||Player.Self.actor==null||Player.Self.actor.InstanceId!=observedOwner)return null;
            if(present?(!OwnPet()||observed.state!=PetState.Follow):observed!=null)return null;
            return Gate.World;
        }
        private static bool OwnPet(){
            return !failed&&Gate.CanSave&&expectedCat&&observed!=null&&observed.npcId==NewNpc&&
                observed.petId==NewPet&&observed.instId==NewNpc&&observed.protoId==NewNpc&&observed.ownerId==observedOwner&&
                Player.Self!=null&&Player.Self.actor!=null&&Player.Self.actor.InstanceId==observedOwner;
        }
        private static void AfterFetch(bool __result,List<UnityEngine.Vector3Int> __0,List<PetItem> ___items){
            pendingReceipt=null;
            try{
                if(!__result||__0==null||___items==null||!OwnPet())return;
                RequireIsolation();
                var batch=new Receipt(Gate.World,UnityEngine.Time.frameCount,observedOwner);
                foreach(var source in ___items){
                    bool own=source.type==PetOriginType.Npc&&source.protoId==NewNpc;
                    foreach(var v in source.items)batch.Add(v.x,v.y,v.z,own,false);
                }
                foreach(var v in __0)batch.Add(v.x,v.y,v.z,false,true);
                if(batch.Begin(CountItem))pendingReceipt=batch;
            }catch(Exception ex){log.LogWarning("忽略无法归属的领取记录: "+ex.Message);}
        }
        private static void AfterClear(List<PetItem> ___items){
            var batch=pendingReceipt;pendingReceipt=null;
            var proof=dispatch;var key=dispatchKey;dispatch=null;dispatchKey=null;
            if(batch==null)return;
            try{
                if(!OwnPet())return;
                RequireIsolation();
                bool exact=batch.End(Gate.World,UnityEngine.Time.frameCount,observedOwner,
                    ___items!=null&&___items.Count==0,CountItem);
                bool singleDispatch=exact&&key!=null&&proof!=null&&proof.Matches(Gate.World,observedOwner,batch);
                Record("pet-pickup",new {world=Gate.World,owner=observedOwner,npc=NewNpc,exact,singleDispatch,batch=singleDispatch?key:null,rows=batch.rows});
            }catch(Exception ex){log.LogWarning("领取记录不完整: "+ex.Message);}
        }
        private static Mood ReadMood(PetMgr manager)
        {
            switch(observed.state){
                case PetState.Follow:return Mood.Follow;
                case PetState.Dispatch:return Mood.Dispatch;
                case PetState.Stay:return Mood.Stay;
                case PetState.Default:return PetRest.Resolve(Mood.Home,
                    manager.HasMask(PetType.Npc,NewNpc,PetBehaviorMask.Sleep),
                    manager.HasMask(PetType.Npc,NewNpc,PetBehaviorMask.Play));
                default:return Mood.Other;
            }
        }
        private static void Track(PetMgr manager,int owner)
        {
            ClearVisit();DetachSample();observed=null;observedOwner=owner;pendingReceipt=null;
            dispatch=null;dispatchKey=null;
            if(!expectedCat)return;
            manager.ForeachData(delegate(PetData data){
                var n=data as PetNpcData;
                if(n!=null&&n.npcId==NewNpc&&n.petId==NewPet&&n.ownerId==owner)observed=n;
            });
            if(observed!=null){
                try{voice.Reset(ReadMood(manager),UnityEngine.Time.unscaledTime);}
                catch(Exception ex){voice.Reset(Mood.Other,UnityEngine.Time.unscaledTime);log.LogWarning("状态提示初始化跳过: "+ex.Message);}
            }
        }
        private static void Observe(PetMgr manager)
        {
            if(observed==null||observed.ownerId!=observedOwner||observed.npcId!=NewNpc||observed.petId!=NewPet)return;
            var mood=ReadMood(manager);
            if(gameplayCheck){
                try{SampleGameplay(mood);}
                catch(Exception ex){gameplayCheck=false;DetachSample();log.LogWarning("附加玩法诊断已关闭 "+ex.Message);}
            }
            var line=voice.Change(mood,UnityEngine.Time.unscaledTime);
            if(line!=null&&UnityEngine.Application.isFocused)Sandbox.Plugin.ShowPetHint(line,5);
        }
        private static Command OnPetKey(PetMgr manager)
        {
            try {
                RequireIsolation();
                if(Player.Self==null||Player.Self.actor==null||ownedNpc==null){key.Cancel();return null;}
                int owner=Player.Self.actor.InstanceId;
                var rows=Snapshot(manager);
                bool present=IdentityPolicy.AlreadyPresent(rows,NewNpc,NewPet,owner);
                if(expectedCat&&!present){key.Cancel();return null;}
                switch(key.Press(Gate.World,owner,UnityEngine.Time.unscaledTime,present)){
                    case PetKeyAction.Manage:OpenYuhuanManagement(manager);break;
                    case PetKeyAction.Ask:
                        Sandbox.Plugin.ShowPetHint("领养四岁的布偶猫玉环？6 秒内再按一次 F8 确认，等待即可取消。",6);break;
                    case PetKeyAction.Confirm:
                        return new Command {session=Session,world=Gate.World,requestId=Guid.NewGuid().ToString("N"),action="recruit"};
                }
            }catch(Exception ex){key.Cancel();log.LogWarning("未处理玉环快捷键: "+ex.Message);}
            return null;
        }
        private static Command ReadRequest()
        {
            var file=new FileInfo(CommandPath);
            if(file.Length>4096 || (file.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidOperationException("命令文件不安全");
            return JsonConvert.DeserializeObject<Command>(File.ReadAllText(CommandPath));
        }
        private static void PollCommand(PetMgr __instance)
        {
            if(failed||!Gate.CanSave)return;
            Command hot=null;
            bool pressed=UnityEngine.Input.GetKeyDown(UnityEngine.KeyCode.F8);
            if(pressed||key.Armed){
                if(!UnityEngine.Application.isFocused||UnityEngine.Time.timeScale<=0||key.Expired(UnityEngine.Time.unscaledTime)){
                    if(key.Armed)Sandbox.Plugin.ShowPetHint(null,0);
                    key.Cancel();
                }
                if(pressed&&UnityEngine.Application.isFocused&&UnityEngine.Time.timeScale>0)hot=OnPetKey(__instance);
            }
            if(hot==null){
                var now=DateTime.UtcNow;
                if(now<nextPoll)return;
                nextPoll=now.AddSeconds(1);
                try{Observe(__instance);}catch(Exception ex){observed=null;log.LogWarning("已停用本次状态提示: "+ex.Message);}
                if(!File.Exists(CommandPath))return;
            }
            try {
                var cmd=hot??ReadRequest();
                if(cmd==null || !Gate.Accept(cmd.session,cmd.world,cmd.requestId,cmd.action))return;
                RequireIsolation();
                key.Cancel();
                var before=Snapshot(__instance);int owner=Player.Self.actor.InstanceId;
                if(IdentityPolicy.AlreadyPresent(before,NewNpc,NewPet,owner)) {
                    IdentityPolicy.RequireForSave(baseline,before,NewNpc,NewPet,owner);
                    baseline=before;expectedCat=true;
                    Record("recruit-already-present",new {requestId=cmd.requestId,pets=before});return;
                }
                if(expectedCat)throw new InvalidOperationException("已登记玉环丢失，拒绝重新生成");
                if(!__instance.CanRecruit(PetOriginType.Npc,NewNpc)){
                    Sandbox.Plugin.ShowPetHint("当前还不能领养玉环，请先检查宠物名额和领养条件。",6);
                    Record("recruit-unavailable",new {requestId=cmd.requestId});return;
                }
                var pet=__instance.StartRecruit(PetOriginType.Npc,NewNpc,owner,null,null);
                if(pet==null)throw new InvalidOperationException("原生招募没有返回宠物");
                var after=Snapshot(__instance);
                IdentityPolicy.RequirePreserved(before,after,NewNpc,NewPet,owner);
                IdentityPolicy.RequireForSave(baseline,after,NewNpc,NewPet,owner);
                expectedCat=true;baseline=after;
                Track(__instance,owner);
                Sandbox.Plugin.ShowPetHint("玉环  「饭碗放哪儿？我只问一次就记得。」  按 F8 打开宠物管理。",8);
                Record("recruit-completed",new {requestId=cmd.requestId,pets=after});
            }catch(Exception ex){Fault(ex);}
        }
        private static bool gameplayCheck;
        private static Actor sampledActor;
        private static GameplaySample sample;
        private static Mood? lastMood;
        private static int reportedHits,observerEpoch;
        private static string lastUnit,lastBed;
        private static int bedRevision;
        private static void DetachSample(){
            var old=sampledActor;sampledActor=null;sample=null;lastMood=null;reportedHits=0;
            lastUnit=lastBed=null;bedRevision=0;
            if(old!=null)try{old.EventDamagedTarget-=OnHit;}catch(Exception ex){log.LogWarning("取消玩法诊断失败 "+ex.Message);}
        }
        private static void OnHit(Pathea.SkillNs.SR.DamageResult[] hits){
            // 战斗事件仅累积计数，不在命中循环写文件或遍历其他角色。
            if(sample==null||hits==null)return;
            foreach(var h in hits)if(h!=null)sample.Hit(h.casterId,h.damage,h.isReflectDamage,h.damageToDeath);
        }
        private static void SampleGameplay(Mood mood){
            if(!OwnMenu(null)){DetachSample();return;}
            var actor=NpcMgr.Self.GetNpc(NewNpc).actor;
            if(!Object.ReferenceEquals(actor,sampledActor)){
                DetachSample();sampledActor=actor;sample=new GameplaySample();observerEpoch++;
                actor.EventDamagedTarget+=OnHit;
            }
            bool moved=bedRevision==0||lastUnit!=observed.homeUnit||lastBed!=observed.homeBed;
            if(moved){
                lastUnit=observed.homeUnit;lastBed=observed.homeBed;bedRevision++;
            }
            if(mood!=lastMood||reportedHits!=sample.hits||moved){
                lastMood=mood;reportedHits=sample.hits;
                Record("pet-activity",new {world=Gate.World,owner=observedOwner,npc=NewNpc,
                    epoch=observerEpoch,bedRevision,mood=mood.ToString(),hasHome=!String.IsNullOrEmpty(observed.homeUnit),
                    hasBed=!String.IsNullOrEmpty(observed.homeBed),sample.hits,sample.damage,sample.kills});
            }
        }
        private sealed class Meal{
            internal string world,visit;internal int id,count,before,level,exp;
        }
        private static void BeforeMeal(Pathea.UISystemV2.UIControl.PetManagerLevelUpPartControl __instance,Actor ___curPetActor,List<PetLevelItem> ___selectedLevelUpItems,out Meal __state){
            __state=null;
            try{
                if(!gameplayCheck||___curPetActor==null||!OwnMenu(___curPetActor)||
                   ___selectedLevelUpItems==null||___selectedLevelUpItems.Count!=1)return;
                var food=___selectedLevelUpItems[0];
                if(food.count<=0||food.itemId<=0||food.expValue<=0)return;
                __state=new Meal{world=Gate.World,visit=ConsumeVisit(__instance),id=food.itemId,count=food.count,
                    before=Pathea.PlayerStorageObjectMgr.Instance.GetItemCount(food.itemId),
                    level=observed.level,exp=___curPetActor.GetCurExp()};
            }catch(Exception ex){log.LogWarning("喂养前信息缺失 "+ex.Message);}
        }
        private static void AfterMeal(Actor ___curPetActor,Meal __state){
            try{
                var m=__state;
                if(m==null||m.world!=Gate.World||___curPetActor==null||!OwnMenu(___curPetActor))return;
                int after=Pathea.PlayerStorageObjectMgr.Instance.GetItemCount(m.id);
                int newExp=___curPetActor.GetCurExp(),newLevel=observed.level;
                Record("pet-meal",new {m.world,m.visit,owner=observedOwner,npc=NewNpc,m.id,m.count,m.before,after,m.level,newLevel,m.exp,newExp,
                    exact=GameplaySample.Ate(m.before,after,m.count,m.level,newLevel,m.exp,newExp)});
            }catch(Exception ex){log.LogWarning("喂养后信息缺失 "+ex.Message);}
        }
        // 页签来源只用于隔离测试证据。实际喂食和经验计算完全由原生界面处理。
        private static PetManagerLevelUpPartUI feedPage;
        private static string feedVisit;
        private static void ClearVisit(){feedPage=null;feedVisit=null;}
        private static void NotePage(HomePetManagerPartUI ui){
            if(!gameplayCheck)return;
            var member=typeof(HomePetManagerPartUI).GetField("curUI",BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public);
            var page=member==null?null:member.GetValue(ui) as PetManagerLevelUpPartUI;
            if(!page||!page.gameObject.activeInHierarchy)return;
            string visit=Guid.NewGuid().ToString("N");
            Record("pet-meal-page",new {world=Gate.World,owner=observedOwner,npc=NewNpc,pet=NewPet,visit});
            feedVisit=visit;feedPage=page;
        }
        private static string ConsumeVisit(object control){
            var page=feedPage;var visit=feedVisit;ClearVisit();
            if(!page||!page.gameObject.activeInHierarchy)return null;
            var getter=typeof(PetManagerLevelUpPartUI).BaseType.GetProperty("Control",BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public);
            return getter!=null&&Object.ReferenceEquals(getter.GetValue(page,null),control)?visit:null;
        }
        static readonly FeedShortcut feedShortcut=new FeedShortcut();
        private static bool OwnMenu(Actor actor){
            if(!OwnPet()||ownedNpc==null||!Sandbox.Plugin.IsActiveFor(Root))return false;
            var npc=NpcMgr.Self.GetNpc(NewNpc);
            return npc!=null&&npc.actor!=null&&Object.ReferenceEquals(npc.protoData,ownedNpc)&&
                (actor==null||Object.ReferenceEquals(actor,npc.actor));
        }
        [HarmonyPriority(Priority.Last)]
        private static void AfterChoices(int __0,ref List<InteractionChoice> __1,ref List<string> __2){
            feedShortcut.Reset();
            if(__0!=NewNpc||__1==null||__2==null)return;
            try{
                bool own=OwnMenu(null);
                log.LogInfo("YUH_CHOICES owner="+own+" choices="+__1.Count+" titles="+__2.Count);
                if(!own||__1.Count!=__2.Count)return;
                int look=-1,feed=-1;
                for(int i=0;i<__1.Count;i++){
                    var item=__1[i];
                    if(item==null)return;
                    if(item.type!=ChoiceType.Pet_Look&&item.type!=ChoiceType.Pet_Feed)continue;
                    if(!item.canClick||item.relatedId!=NewNpc)return;
                    if(item.type==ChoiceType.Pet_Look){if(look!=-1)return;look=i;}
                    else {if(feed!=-1)return;feed=i;}
                }
                if(look<0)return;
                if(feed<0){
                    bool direct=feedShortcut.Manager(Gate.World,NewNpc,look,__1[look].transId,__2);
                    log.LogInfo("YUH_MENU manager="+direct+" id="+__1[look].transId+" label="+__2[look]);
                    return;
                }
                bool labeled=feedShortcut.Label(Gate.World,NewNpc,look,feed,__2);
                log.LogInfo("YUH_MENU look="+__1[look].transId+" feed="+__1[feed].transId+" labeled="+labeled);
            }catch(Exception ex){feedShortcut.Reset();log.LogWarning("保留原生互动菜单 "+ex.Message);}
        }
        private static void BeforePetInteract(Actor __0,ref ChoiceType __1){
            try{
                if(__0==null||__1!=(feedShortcut.Direct?ChoiceType.Pet_Look:ChoiceType.Pet_Feed)||__0.InstanceId!=NewNpc||!OwnMenu(__0)){
                    feedShortcut.Reset();return;
                }
                // 仅改变 PetMgr 收到的本次参数，沿用管理页原有的返回回调。
                if(feedShortcut.Select(Gate.World,__0.InstanceId,true,UnityEngine.Time.unscaledTime))
                    __1=ChoiceType.Pet_Look;
            }catch(Exception ex){feedShortcut.Reset();log.LogWarning("保留原生互动操作 "+ex.Message);}
        }
        private static void AfterPetFocus(HomePetManagerPartUI __instance,int __0,
            UnityEngine.GameObject[] ___menuPrefab,Pathea.UISystemV2.Grid.GridElement[] ___pageBtns){
            ClearVisit();
            if(!feedShortcut.Requested)return;
            try{
                var data=__instance.PetUIData;
                if(data==null||!OwnMenu(null)){feedShortcut.Reset();return;}
                if(!feedShortcut.Consume(Gate.World,__0,data.instId,data.petId,UnityEngine.Time.unscaledTime))return;
                const int index=FeedShortcut.MealPage;
                if(___pageBtns==null||___menuPrefab==null)return;
                var button=___pageBtns.Length>index?___pageBtns[index]:null;
                var prefab=___menuPrefab.Length>index?___menuPrefab[index]:null;
                if(!FeedShortcut.CanOpen(___pageBtns.Length,___menuPrefab.Length,
                    button!=null&&button.gameObject.activeSelf,
                    prefab!=null&&prefab.GetComponentInChildren<PetManagerLevelUpPartUI>(true)!=null)){
                    log.LogInfo("YUH_FEED_PAGE skipped inactive or unknown page");return;
                }
                __instance.SetToPage(index);
                NotePage(__instance);
                log.LogInfo("YUH_FEED_PAGE requested npc=980501 pet=980502");
            }catch(Exception ex){feedShortcut.Reset();log.LogWarning("保留原生管理页 "+ex.Message);}
        }
        private static void OpenYuhuanManagement(PetMgr manager)
        {
            try {
                RequireIsolation();
                if(Player.Self==null||Player.Self.actor==null)return;
                var npc=NpcMgr.Self.GetNpc(NewNpc);
                if(npc==null||npc.actor==null||!Object.ReferenceEquals(npc.protoData,ownedNpc))return;
                var before=Snapshot(manager);int owner=Player.Self.actor.InstanceId;
                if(!IdentityPolicy.AlreadyPresent(before,NewNpc,NewPet,owner))return;
                Record("management-open-request",new {npcId=NewNpc,ownerId=owner,pets=before});
                manager.ShowPetManageUI(NewNpc,null);
                try{IdentityPolicy.RequirePreserved(before,Snapshot(manager),NewNpc,NewPet,owner);}
                catch(Exception changed){Fault(changed);throw;}
                Record("management-open-returned",new {npcId=NewNpc,identityPreserved=true});
            } catch(Exception ex) {
                // 打开页面失败不改身份/配置、不请求保存，也不让可选入口永久禁用存档。
                Record("management-open-failed",new {error=ex.ToString()});log.LogWarning("玉环管理页未打开: "+ex.Message);
            }
        }
        private static void Record(string phase,object data)
        {
            var record=new {schema=1,kind="identity-runtime",session=Session,processId=processId,processStartedUtc=processStartedUtc,utc=DateTime.UtcNow.ToString("o"),phase=phase,data=data};
            int index=System.Threading.Interlocked.Increment(ref sequence);
            File.WriteAllText(Path.Combine(evidence,index.ToString("D4")+"-"+phase+".json"),JsonConvert.SerializeObject(record,Formatting.Indented));
        }
    }
}
