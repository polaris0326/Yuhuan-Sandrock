using System;

namespace SandrockCat.Identity
{
    public static class CatAttributes
    {
        // 原生幸运=-0.004*天赋之和；玉环高天赋不能反向降低幸运。
        public static float? PrepareLuck(int npc,int pet,int instance,int proto,float current)
        {
            if(npc!=980501&&pet!=980502&&instance!=980501&&proto!=980501)return null;
            if(npc!=980501||pet!=980502||instance!=980501||proto!=980501)throw new InvalidOperationException("玉环幸运身份冲突");
            if(float.IsNaN(current)||float.IsInfinity(current))throw new InvalidOperationException("玉环幸运不是有限值");
            return Math.Max(0f,current);
        }
        // 原生PetUtil按千分之一转为PlusRatio；只提高玉环实例的天赋下限，等级/成长/品质仍走原生。
        public static int[] Prepare(int npc,int pet,int instance,int proto,int[] current)
        {
            if(npc!=980501&&pet!=980502&&instance!=980501&&proto!=980501)return null;
            if(npc!=980501||pet!=980502||instance!=980501||proto!=980501)throw new InvalidOperationException("玉环属性身份冲突");
            if(current==null||current.Length!=5)throw new InvalidOperationException("玉环原生属性应为五项");
            int[] floor={500,500,500,50,100};
            for(int i=0;i<floor.Length;i++)floor[i]=Math.Max(floor[i],current[i]);
            return floor;
        }
    }
    public static class CatPreferences
    {
        public const int Meat=19300004, Bug=19600007, Stone=19100001, Feather=17100002, Knot=15300029;
        private static readonly int[] liked={Meat,Bug,Stone,Feather,Knot};
        public static int[] DisplayItems(int[] source,bool like)
        {
            var result=new System.Collections.Generic.List<int>();
            if(source!=null)foreach(int id in source)if(!IsLiked(980501,id)&&!result.Contains(id))result.Add(id);
            if(like)result.AddRange(liked);
            return result.ToArray();
        }
        // 本机1.4.2.1物品/中文表联合核验；腿肉用现有“肉”，绳子用可赠送玩具“绳结球”。
        public static bool IsLiked(int npcId,int itemId)
        {
            return npcId==980501&&Array.IndexOf(liked,itemId)>=0;
        }
        public static int[] CopyLikeTags(int npcId,int itemId,int[] nativeTags)
        {
            if(!IsLiked(npcId,itemId))return null;
            if(nativeTags==null||nativeTags.Length==0)throw new InvalidOperationException("玉环喜好物品标签缺失");
            return (int[])nativeTags.Clone();
        }
    }
    // 纯数据：不保存到原生存档，不改变身份；由插件启动时读取并冻结。
    public sealed class CatProfile
    {
        public const int NameTextId=1980501001, DescriptionTextId=1980501002;
        public readonly string Name, Description;
        public CatProfile(string name,string description)
        {
            Name=Validate(name,32,false);
            Description=Validate(description,300,true);
        }
        public static CatProfile Default() {return new CatProfile("玉环","玉环是一只四岁的布偶猫，很懒，却聪明又机灵。它喜欢生肉、腿肉和虫子，也喜欢石头、鸡毛掸子和绳子。");}
        private static string Validate(string value,int limit,bool multiline)
        {
            if(value==null)throw new InvalidOperationException("名字和介绍不能为空");
            value=value.Trim();
            if(value.Length==0)throw new InvalidOperationException("名字和介绍不能为空");
            int count=0;
            for(int i=0;i<value.Length;i++) {
                char c=value[i];
                if(c=='<'||c=='>'||c=='['||c==']'||(Char.IsControl(c)&&!(multiline&&c=='\n'))||Char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format)
                    throw new InvalidOperationException("文本含富文本、游戏替换标记或不可见控制字符");
                if(Char.IsSurrogate(c)) {
                    if(!Char.IsHighSurrogate(c)||i+1>=value.Length||!Char.IsLowSurrogate(value[i+1]))throw new InvalidOperationException("文本包含无效Unicode字符");
                    i++;
                }
                if(++count>limit)throw new InvalidOperationException("名字限32字、介绍限300字");
            }
            return value;
        }
        public bool TryResolve(int textId,out string value)
        {
            value=textId==NameTextId?Name:textId==DescriptionTextId?Description:null;
            return value!=null;
        }
    }
}
