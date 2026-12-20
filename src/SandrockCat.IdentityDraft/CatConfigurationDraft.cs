using System;
using Pathea;
using Pathea.NpcNs;
using Pathea.PetNs;
using UnityEngine;

namespace SandrockCat.IdentityDraft
{
    // 仅生成候选数据，不是 BepInEx 插件；不注册实体、不改游戏模块、不触发存读档。
    public sealed class CatConfigurationDraft
    {
        public readonly PetConfig[] PetConfigs;
        public readonly NpcProtoData[] NpcConfigs;
        public readonly PetOriginConfigNpc[] Origins;

        private CatConfigurationDraft(PetConfig[] pets, NpcProtoData[] npcs, PetOriginConfigNpc[] origins)
        {
            PetConfigs = pets; NpcConfigs = npcs; Origins = origins;
        }

        public static CatConfigurationDraft Build(PetConfig[] pets, NpcProtoData[] npcs,
            PetOriginConfigNpc[] origins, int templateNpcId, int newNpcId, int newPetId)
        {
            if (pets == null || npcs == null || origins == null) throw new ArgumentNullException("配置目录不能为空。");
            // 本草稿只研究已核实的原生猫和固定 NPC 路径。范围检查并不证明新 ID 全局可用。
            if (templateNpcId != 8050 && templateNpcId != 8052) throw new ArgumentException("占位模板不是已审阅的原生猫。");
            if (newNpcId <= 5000) throw new ArgumentException("固定 NPC 草稿不得占用随机 NPC 范围。");
            PetOriginConfigNpc template = null;
            foreach (var origin in origins)
            {
                if (origin == null) throw new InvalidOperationException("来源目录含空项。");
                if (origin.petId == newPetId) throw new InvalidOperationException("新 petId 已在来源目录使用。");
                if (origin.npcId == templateNpcId)
                {
                    if (template != null) throw new InvalidOperationException("占位来源重复。");
                    template = origin;
                }
            }
            if (template == null) throw new InvalidOperationException("没有找到原生猫来源。");
            var newPets = CatalogDraft.AppendClone(pets, template.petId, newPetId, p => p.id, (p, id) => p.id = id, AllowedType);
            var newNpcs = CatalogDraft.AppendClone(npcs, templateNpcId, newNpcId, n => n.id, (n, id) => n.id = id, AllowedType);
            var newOrigins = CatalogDraft.AppendClone(origins, templateNpcId, newNpcId, o => o.npcId,
                (o, id) => { o.npcId = id; o.petId = newPetId; }, AllowedType);
            return new CatConfigurationDraft(newPets, newNpcs, newOrigins);
        }

        private static bool AllowedType(Type type)
        {
            return type == typeof(PetConfig) || type == typeof(NpcProtoData) ||
                type == typeof(PetOriginConfigNpc) || type == typeof(PetOrginConfig) ||
                type == typeof(SocialLevelDes) || type == typeof(GameDateTime) ||
                type == typeof(Vector2) || type == typeof(Vector3);
        }
    }
}
