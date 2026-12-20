using System;
using System.Reflection;
using HarmonyLib;
using Pathea.PetNs;
using Pathea.UISystemV2.UIControl;
using Pathea.ActorNs;
using Pathea.UISystemV2.UI;
using UnityEngine;

namespace SandrockCat.Appearance
{
    internal static partial class PetPortraits
    {
        static readonly FieldInfo description=AccessTools.Field(typeof(PetSkillInfoElement),"skillDescription");
        // 当前游戏 TrySetDispatchState 将 Pet.instId 写入 petId。这个字段不同于管理页的配置编号。
        static void Dispatch(PetDispatchUIData __0,UISpriteAsyncLoad ___windowTaskHeadIcon)
        {
            try{
                if(!disabled&&head&&___windowTaskHeadIcon&&__0.type==PetType.Npc&&__0.petId==980501&&Plugin.OwnsPortrait(null))
                    ___windowTaskHeadIcon.SetSprite(head);
            }catch(Exception e){BepInEx.Logging.Logger.CreateLogSource("Yuhuan.Portraits").LogWarning(e);}
        }
        static bool Match(PetUIData data)
        {return data!=null&&data.instId==980501&&data.petId==980502&&data.type==PetType.Npc&&Plugin.OwnsPortrait(null);}
        static void Info(PetUIData __0,UISpriteAsyncLoad ___petIcon,Transform ___skillPar)
        {
            try{
                RestoreInfo();
                if(disabled||!body||!___petIcon||!Match(__0))return;
                ___petIcon.SetSprite(body);
                var graphic=___petIcon.img;
                if(graphic){
                    previousAspect=graphic.preserveAspect;
                    fitted=graphic;
                    graphic.preserveAspect=true;
                }
                SkillText(___skillPar);
            }catch(Exception e){Disable(e);}
        }
        // 只在当前宠物重建技能行之后处理描述。保留原生技能、数值、解锁条件和其他宠物的文本。
        static void SkillText(Transform parent)
        {
            if(!parent||description==null)return;
            foreach(var element in parent.GetComponentsInChildren<PetSkillInfoElement>(true)){
                if(!element)continue;
                var row=description.GetValue(element) as TMPro.TMP_Text;
                if(!row||String.IsNullOrEmpty(row.text))continue;
                var value=row.text;
                var fixedText=value.Replace("玛奇朵","玉环").Replace("瑪奇朵","玉環").Replace("Macchiato","Yuhuan");
                if(fixedText!=value)row.text=fixedText;
            }
        }
        static void LevelPanel(Actor actor,UISpriteAsyncLoad icon,Transform skills)
        {
            try{
                if(disabled||actor==null||actor.InstanceId!=980501||!Plugin.OwnsPortrait(actor))return;
                if(body&&icon)icon.SetSprite(body);
                SkillText(skills);
            }catch(Exception e){Disable(e);}
        }
        static void Growth(Actor __0,UISpriteAsyncLoad ___petIcon,Transform ___skillPar)
        {LevelPanel(__0,___petIcon,___skillPar);}
        static void Food(Actor __0,UISpriteAsyncLoad ___itemSelectPetIcon,Transform ___itemSelectSkillPar)
        {LevelPanel(__0,___itemSelectPetIcon,___itemSelectSkillPar);}
    }
}
