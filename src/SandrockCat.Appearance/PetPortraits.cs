using System;
using System.IO;
using System.Reflection;
using HarmonyLib;
using Pathea.PetNs;
using Pathea.InfoTip;
using Pathea.UISystemV2.UIControl;
using Pathea.ActorNs;
using Pathea.UISystemV2.UI;
using UnityEngine;
namespace SandrockCat.Appearance
{
    // 仅处理玉环的管理页、派遣选择窗和初识提示。使用原生Sprite重载取消旧异步请求，不修改全局图标路径或原宠物素材。
    internal static partial class PetPortraits
    {
        static Sprite head,body,sleep,play;
        static UnityEngine.UI.Image fitted;
        static bool previousAspect;
        static void RestoreInfo(){
            if(fitted)fitted.preserveAspect=previousAspect;
            fitted=null;
        }
        static readonly FieldInfo headField=AccessTools.Field(typeof(PetDiapatchElement),"headIcon");
        static Sprite Load(string id,int size=512)
        {
            using(var stream=typeof(PetPortraits).Assembly.GetManifestResourceStream(id))
            {
                if(stream==null||stream.Length>2097152)throw new InvalidDataException("玉环立绘缺失");
                byte[] bytes=new BinaryReader(stream).ReadBytes((int)stream.Length);
                var t=new Texture2D(2,2,TextureFormat.RGBA32,true,false);
                if(!ImageConversion.LoadImage(t,bytes,true)||t.width!=size||t.height!=size)
                {UnityEngine.Object.Destroy(t);throw new InvalidDataException("玉环立绘格式错误");}
                t.name=id;t.wrapMode=TextureWrapMode.Clamp;t.hideFlags=HideFlags.DontSave;
                var sprite=Sprite.Create(t,new Rect(0,0,size,size),new Vector2(.5f,.5f),100f*size/512,0,SpriteMeshType.FullRect);
                sprite.name=id;sprite.hideFlags=HideFlags.DontSave;return sprite;
            }
        }
        static void Hook(Harmony h,Type type,string name,string after,params Type[] args)
        {
            var target=AccessTools.DeclaredMethod(type,name,args);
            if(target==null)throw new MissingMethodException(type.Name,name);
            h.Patch(target,null,new HarmonyMethod(typeof(PetPortraits),after),null,null,null);
        }
        // 初识卡片和提示分两步创建。仅在同一 UI、同一 NPC 和同一回调中使用已加载的玉环头像。
        static KnowNpcControl meeting;
        [ThreadStatic] static string tipIcon;
        static readonly PropertyInfo context=AccessTools.Property(typeof(KnowNpcControl),"Context");
        static readonly PropertyInfo ui=AccessTools.Property(typeof(KnowNpcControl),"UIRef");
        static readonly PropertyInfo tipPath=AccessTools.Property(typeof(InfoTipCustomImage),"IconPath");
        static readonly PropertyInfo tipSprite=AccessTools.Property(typeof(InfoTipCustomImage),"IconSprite");
        static void Meeting(KnowNpcControl __instance){meeting=__instance;}
        static void BeginTip(KnowNpcUI __instance,string ___headIconPath,bool ___showTip,bool ___alreadyEndShow){
            tipIcon=null;
            var owner=meeting;meeting=null;
            if(!___showTip||___alreadyEndShow||owner==null||disabled||!head||String.IsNullOrEmpty(___headIconPath))return;
            try{
                if(!System.Object.ReferenceEquals(ui.GetValue(owner,null),__instance))return;
                var ctx=(KnowNpcUIContext)context.GetValue(owner,null);
                var actor=ctx.curDisplayActor;
                if(ctx.curDisplayKnowNpcId==980501&&actor!=null&&actor.InstanceId==980501&&
                   actor.IconPath==___headIconPath&&Plugin.OwnsPortrait(actor))tipIcon=___headIconPath;
            }catch(Exception e){Debug.LogWarning("YUH_TIP_CHECK "+e.Message);}
        }
        static void EndTip(){tipIcon=null;}
        static void SetTip(InfoTipCustomImage __instance,string __1){
            if(tipIcon==null||tipIcon!=__1||!head||disabled)return;
            tipIcon=null;
            try{
                tipSprite.SetValue(__instance,head,null);
                tipPath.SetValue(__instance,null,null);
                Debug.Log("YUH_TIP npc=980501 portrait=custom");
            }catch(Exception e){Debug.LogWarning("YUH_TIP_FALLBACK "+e.Message);}
        }
        static void HookMeeting(Harmony h){
            if(context==null||ui==null||tipPath==null||tipSprite==null||!tipPath.CanWrite||!tipSprite.CanWrite)
                throw new MissingMemberException("初识提示字段不匹配");
            var ctor=AccessTools.Constructor(typeof(InfoTipCustomImage),new[]{typeof(string),typeof(string),typeof(OffsetMode),typeof(TipCustomBg),typeof(string)});
            h.Patch(ctor,null,new HarmonyMethod(typeof(PetPortraits),"SetTip"),null,null,null);
            h.Patch(AccessTools.DeclaredMethod(typeof(KnowNpcUI),"EndShow"),new HarmonyMethod(typeof(PetPortraits),"BeginTip"),null,null,new HarmonyMethod(typeof(PetPortraits),"EndTip"),null);
            h.Patch(AccessTools.DeclaredMethod(typeof(KnowNpcControl),"ShowKnowNpc"),new HarmonyMethod(typeof(PetPortraits),"Meeting"),null,null,null,null);
        }
        internal static void Install()
        {
            if(headField==null||headField.FieldType!=typeof(UISpriteAsyncLoad))throw new MissingFieldException("headIcon");
            head=Load("Yuhuan.Head.png");body=Load("Yuhuan.Body.png");
            try{sleep=Load("Yuhuan.Sleep.png",256);play=Load("Yuhuan.Play.png",256);}
            catch(Exception e){BepInEx.Logging.Logger.CreateLogSource("Yuhuan.Portraits").LogWarning(e);}
            var h=new Harmony("local.sandrockcat.appearance.portraits");
            HookMeeting(h);
            Hook(h,typeof(PetDispatchUI),"SetDispatchUI","Dispatch",typeof(PetDispatchUIData),typeof(Action<int>));
            Hook(h,typeof(HomePetManagerPartUI),"InitPetElement","ListItem",typeof(int),typeof(PetUIData));
            Hook(h,typeof(PetManagerInfoPartUI),"FreshMainInfo","Info",typeof(PetUIData));
            foreach(string name in new[]{"FreshPageLevelUpInfo","FreshUILevelUpConfirm","FreshItemSelectInfo"})
                Hook(h,typeof(PetManagerLevelUpPartUI),name,name=="FreshItemSelectInfo"?"Food":"Growth",typeof(Actor),typeof(int),typeof(int));
        }
        static void ListItem(int __0,PetUIData __1,Transform ___petParent)
        {
            try{
            if(disabled||!head||!___petParent||!Match(__1))return;
            foreach(var item in ___petParent.GetComponentsInChildren<PetDiapatchElement>(true))
                if(item&&item.index==__0&&item.instanceId==980501)
                {
                    var icon=headField.GetValue(item) as UISpriteAsyncLoad;
                    var selected=head;
                    if(__1.state==PetState.Default){
                        if((__1.mask&PetBehaviorMask.Sleep)!=0)selected=sleep?sleep:head;
                        else if((__1.mask&PetBehaviorMask.Play)!=0&&play)selected=play;
                    }
                    if(icon)icon.SetSprite(selected);
                }
            }catch(Exception e){Disable(e);}
        }
        static void Disable(Exception e){disabled=true;BepInEx.Logging.Logger.CreateLogSource("Yuhuan.Portraits").LogWarning(e);}
        static bool disabled;
        internal static void Clear()
        {
            RestoreInfo();
            foreach(var item in new[]{head,body,sleep,play})if(item){UnityEngine.Object.Destroy(item.texture);UnityEngine.Object.Destroy(item);}
            head=body=sleep=play=null;meeting=null;tipIcon=null;
        }
    }
}

