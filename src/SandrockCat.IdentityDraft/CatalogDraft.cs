using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace SandrockCat.IdentityDraft
{
    public static class CatalogDraft
    {
        public static T[] AppendTargetClones<T>(T[] rows,int templateId,int newId,int[] keys,
            Func<T,int> key,Func<T,int> min,Func<T,int> max,Action<T,int> setTarget,Predicate<Type> allowed) where T:class
        {
            if(rows==null||keys==null||key==null||min==null||max==null||setTarget==null||allowed==null)throw new ArgumentNullException();
            if(templateId<=0||newId<=0||templateId==newId||keys.Length==0)throw new ArgumentException("互动身份或动作键无效");
            var requested=new HashSet<int>(keys);if(requested.Count!=keys.Length)throw new ArgumentException("动作键重复");
            var templates=new Dictionary<int,T>();
            foreach(var row in rows){
                if(row==null)throw new InvalidOperationException("互动目录含空项");
                if(min(row)==newId||(min(row)>0&&min(row)<=newId&&newId<=max(row)))throw new InvalidOperationException("独立互动身份被占用");
                if(requested.Contains(key(row))&&min(row)==templateId&&max(row)==templateId){
                    if(templates.ContainsKey(key(row)))throw new InvalidOperationException("互动模板重复");templates.Add(key(row),row);
                }
            }
            if(templates.Count!=keys.Length)throw new InvalidOperationException("缺少已核实的精确互动模板");
            var result=new T[rows.Length+keys.Length];Array.Copy(rows,result,rows.Length);
            for(int i=0;i<keys.Length;i++){
                var copy=CloneData(templates[keys[i]],allowed);setTarget(copy,newId);
                if(min(copy)!=newId||max(copy)!=newId||key(copy)!=keys[i])throw new InvalidOperationException("独立互动范围写入错误");
                result[rows.Length+i]=copy;
            }
            return result;
        }
        public static T[] AppendExactRangeClone<T>(T[] rows,int templateId,int newId,
            Func<T,int> min,Func<T,int> max,Action<T,int> setTarget,Predicate<Type> allowed) where T:class
        {
            if(rows==null||min==null||max==null||setTarget==null||allowed==null)throw new ArgumentNullException("范围配置不能为空");
            foreach(var row in rows){
                if(row==null)throw new InvalidOperationException("范围配置含空项");
                if(min(row)==newId||(min(row)<=newId&&max(row)>=newId))throw new InvalidOperationException("独立身份被范围占用");
                if(min(row)==templateId&&max(row)!=templateId)throw new InvalidOperationException("模板必须是精确身份范围");
            }
            var result=AppendClone(rows,templateId,newId,min,setTarget,allowed);
            if(max(result[result.Length-1])!=newId)throw new InvalidOperationException("新配置范围未正确设置");
            return result;
        }
        public static T[] AppendClone<T>(T[] rows, int templateId, int newId,
            Func<T, int> getId, Action<T, int> setId, Predicate<Type> allowedType) where T : class
        {
            if (rows == null || getId == null || setId == null || allowedType == null)
                throw new ArgumentNullException("目录与访问器不能为空。");
            if (templateId <= 0 || newId <= 0) throw new ArgumentException("ID 必须为正数。");
            var ids = new HashSet<int>();
            T template = null;
            foreach (T row in rows)
            {
                if (row == null) throw new InvalidOperationException("目录含空项。");
                int id = getId(row);
                if (!ids.Add(id)) throw new InvalidOperationException("目录已有重复 ID。");
                if (id == newId) throw new InvalidOperationException("新 ID 已被占用，不能接管或重复注册。");
                if (id == templateId) template = row;
            }
            if (template == null) throw new InvalidOperationException("没有找到占位配置。");
            T created = CloneData(template, allowedType);
            setId(created, newId);
            if (getId(created) != newId) throw new InvalidOperationException("新配置 ID 未正确设置。");
            var result = new T[rows.Length + 1];
            Array.Copy(rows, result, rows.Length);
            result[rows.Length] = created;
            return result;
        }
        public static T CloneData<T>(T source, Predicate<Type> allowedType)
        {
            if (allowedType == null) throw new ArgumentNullException("allowedType");
            return (T)Copy(source, allowedType, new Dictionary<object, object>(ReferenceComparer.Instance), 0);
        }

        // 仅克隆明确审阅的数据类型；不执行属性、构造函数、序列化回调或游戏方法。
        private static readonly MethodInfo ShallowCopy = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);
        private static object Copy(object source, Predicate<Type> allowed, Dictionary<object, object> seen, int depth)
        {
            if (source == null) return null;
            Type type = source.GetType();
            if (type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal)) return source;
            object previous;
            if (seen.TryGetValue(source, out previous)) return previous;
            if (depth > 64) throw new InvalidOperationException("配置嵌套深度超过审阅范围。");
            var array = source as Array;
            if (array != null)
            {
                if (array.Rank != 1 || array.GetLowerBound(0) != 0) throw new InvalidOperationException("仅支持一维零基配置数组。");
                var copied = Array.CreateInstance(type.GetElementType(), array.Length);
                seen.Add(source, copied);
                for (int i = 0; i < array.Length; i++) copied.SetValue(Copy(array.GetValue(i), allowed, seen, depth + 1), i);
                return copied;
            }
            if (!allowed(type) || typeof(Delegate).IsAssignableFrom(type))
                throw new InvalidOperationException("拒绝未审阅的数据类型：" + type.FullName);
            object clone = ShallowCopy.Invoke(source, null);
            seen.Add(source, clone);
            for (Type current = type; current != null && current != typeof(object) && current != typeof(ValueType); current = current.BaseType)
            {
                if (!allowed(current)) throw new InvalidOperationException("拒绝未审阅的基类：" + current.FullName);
                foreach (FieldInfo field in current.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (field.IsInitOnly) throw new InvalidOperationException("不可变字段未经审阅：" + field.Name);
                    field.SetValue(clone, Copy(field.GetValue(source), allowed, seen, depth + 1));
                }
            }
            return clone;
        }

        private sealed class ReferenceComparer : IEqualityComparer<object>
        {
            internal static readonly ReferenceComparer Instance = new ReferenceComparer();
            public new bool Equals(object a, object b) { return Object.ReferenceEquals(a, b); }
            public int GetHashCode(object value) { return RuntimeHelpers.GetHashCode(value); }
        }
    }
}
