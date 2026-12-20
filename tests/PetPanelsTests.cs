// 编译真实界面后置方法，用最小替身检查字段归属、对象复用、异步头像取消与技能文案。
using System;
using System.Reflection;
using Pathea.ActorNs;
using Pathea.UISystemV2.UIControl;
using Pathea.PetNs;
using UnityEngine;
namespace UnityEngine {
    class Object { public static implicit operator bool(Object x){return x!=null;} }
    class Transform:Object{
        internal PetSkillInfoElement[] rows;
        public T[] GetComponentsInChildren<T>(bool all){if(!all)throw new Exception();return rows as T[];}
    }
    class Sprite:Object{}
}
namespace Pathea.ActorNs {class Actor{public int InstanceId;}}
namespace Pathea.PetNs {
    enum PetType{Npc,Other}
    class PetSkillInfoElement:UnityEngine.Object{
        private TMPro.TMP_Text skillDescription=new TMPro.TMP_Text();
        public string Value{get{return skillDescription.text;}set{skillDescription.text=value;}}
    }
}
namespace Pathea.UISystemV2.UI { }
namespace Pathea.UISystemV2.UIControl {
    struct PetDispatchUIData{public int petId;public PetType type;}
    class PetUIData{public int instId,petId;public PetType type;}
}
namespace TMPro{class TMP_Text:UnityEngine.Object {public string text;}}
namespace HarmonyLib {
    static class AccessTools {public static FieldInfo Field(Type t,string name){return t.GetField(name,BindingFlags.Instance|BindingFlags.NonPublic);}}
}
namespace BepInEx.Logging{
    class Logger{public static Logger CreateLogSource(string n){return new Logger();}public void LogWarning(Exception e){throw e;}}
}
class Image:UnityEngine.Object{public bool preserveAspect;}
class UISpriteAsyncLoad:UnityEngine.Object{
    public Image img=new Image();
    public Sprite value;
    public bool pending;
    public void SetSprite(Sprite s){value=s;pending=false;}
}
namespace SandrockCat.Appearance{
    static class Plugin{
        internal static bool active=true;
        internal static Actor cat=new Actor{InstanceId=980501};
        public static bool OwnsPortrait(Actor a){return active&&(a==null||a==cat);}
    }
    static partial class PetPortraits{
        static bool disabled=false,previousAspect;
        static Image fitted;
        static Sprite head=new Sprite(),body=new Sprite();
        static void RestoreInfo(){if(fitted)fitted.preserveAspect=previousAspect;fitted=null;}
        static void Disable(Exception e){throw e;}
        static int count;
        static void Check(bool ok){if(!ok)throw new Exception("界面断言失败 "+count);count++;}
        public static void Main(){
            var icon=new UISpriteAsyncLoad();
            var other=new Sprite();
            foreach(bool valid in new[]{true,false})
            foreach(var type in new[]{PetType.Npc,PetType.Other})
            foreach(int id in new[]{980501,980502,8051,0}){
                Plugin.active=valid;icon.value=other;icon.pending=true;
                Dispatch(new PetDispatchUIData{petId=id,type=type},icon);
                bool match=valid&&type==PetType.Npc&&id==980501;
                Check(icon.value==(match?head:other)&&icon.pending!=match);
            }
            Plugin.active=true;
            var label=new PetSkillInfoElement();
            var blank=new PetSkillInfoElement();
            var row=new Transform{rows=new[]{label,null,blank}};
            var data=new PetUIData{type=PetType.Npc,instId=980501,petId=980502};
            const string original="<color=#aaa>玛奇朵</color>冲锋，伤害 30%";
            const string expected="<color=#aaa>玉环</color>冲锋，伤害 30%";
            label.Value=original;Info(data,icon,row);
            Check(icon.img.preserveAspect&&label.Value==expected&&icon.value==body);
            label.Value=original;icon.value=other;data.petId=1;Info(data,icon,row);
            Check(!icon.img.preserveAspect&&label.Value==original&&icon.value==other);
            foreach(Action<Actor,UISpriteAsyncLoad,Transform> panel in new Action<Actor,UISpriteAsyncLoad,Transform>[]{Growth,Food}){
                foreach(var actor in new[]{Plugin.cat,new Actor{InstanceId=980501},new Actor{InstanceId=8051},null}){
                    icon.value=other;label.Value=original;
                    panel(actor,icon,row);panel(actor,icon,row);
                    Check(label.Value==(actor==Plugin.cat?expected:original)&&blank.Value==null);
                    Check(icon.value==(actor==Plugin.cat?body:other));
                }
                label.Value="瑪奇朵 Macchiato";panel(Plugin.cat,null,row);
                Check(label.Value=="玉環 Yuhuan");
                label.Value="命中后冷却 20 秒";panel(Plugin.cat,icon,row);
                Check(label.Value=="命中后冷却 20 秒");
                Plugin.active=false;label.Value=original;panel(Plugin.cat,icon,row);
                Check(label.Value==original);Plugin.active=true;
            }
            Console.WriteLine("PASS: {0} 项派遣头像、原宠物保护和技能文案模拟",count);
        }
    }
}
