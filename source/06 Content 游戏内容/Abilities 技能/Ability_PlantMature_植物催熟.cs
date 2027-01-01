using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 植物催熟能力组件属性基类
    /// 支持配置生长比例等参数
    /// 注意：范围由Ability_EffectRadius控制，本组件只处理单个目标
    /// </summary>
    public class CompProperties_AbilityPlantMature : CompProperties_AbilityEffect
    {
        /// <summary>
        /// 生长增加量（绝对值，0-1，1表示直接成熟到100%）
        /// 例如：0.5表示绝对值+50%成熟度
        /// </summary>
        public float growthAmount = 1f;

        /// <summary>
        /// 是否显示效果消息
        /// </summary>
        public bool showMessages = true;

        public CompProperties_AbilityPlantMature()
        {
            compClass = typeof(CompAbilityEffect_PlantMature);
        }
    }

    /// <summary>
    /// 植物催熟能力效果组件
    /// 普通催熟逐株执行，朽壤催生在整次施法结束时统一处理目标和费用。
    /// </summary>
    public class CompAbilityEffect_PlantMature : CompAbilityEffect
    {
        private new CompProperties_AbilityPlantMature Props => (CompProperties_AbilityPlantMature)props;

        /// <summary>
        /// 处理单个目标的催熟效果
        /// 游戏引擎会自动对Ability_EffectRadius范围内的每个植物调用此方法
        /// </summary>
        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);

            if (parent.def.defName != "QING_Ability_DecayingBirthe")
                TryGrow(target);
        }

        public override void PostApplied(List<LocalTargetInfo> targets, Map map)
        {
            base.PostApplied(targets, map);
            if (parent.def.defName != "QING_Ability_DecayingBirthe")
                return;

            // 原版在逐目标 Apply 后只传一次完整列表。局部计数避免跨施法残留。
            var cost = parent.CompOfType<CompAbilityEffect_ResourceCost>();
            if (cost == null || !cost.TryPrepare(out var costs))
            {
                parent.ResetCooldown();
                return;
            }

            bool grew = false;
            foreach (var target in targets)
            {
                if (target.Thing is Plant { Spawned: true } plant && plant.Map == map)
                    grew |= TryGrow(target);
            }
            if (grew)
                cost.ChargeOnce(costs);
        }

        private bool TryGrow(LocalTargetInfo target)
        {
            if (target.Thing is Plant plant && plant.Growth < 1f)
            {
                float before = plant.Growth;
                ApplyGrowthToPlant(plant);
                if (plant.Growth <= before)
                    return false;

                // 刷新地图渲染
                Map map = plant.Map;
                if (map != null)
                {
                    map.mapDrawer.SectionAt(target.Cell).RegenerateAllLayers();
                }

                // 每株实际生长的植物只提示一次。
                if (Props.showMessages)
                {
                    string growthPercent = (Props.growthAmount * 100).ToString("F0");
                    Messages.Message(
                        "QING_PlantMature_SingleMessage".Translate(plant.LabelShort, growthPercent),
                        new LookTargets(target.Cell, map),
                        MessageTypeDefOf.PositiveEvent
                    );
                }
                return true;
            }
            return false;
        }

        /// <summary>
        /// 对单个植物应用生长效果
        /// growthAmount=1表示绝对值+100%成熟度（瞬间成熟），growthAmount=0.5表示绝对值+50%
        /// 最终结果不超过100%
        /// </summary>
        private void ApplyGrowthToPlant(Plant plant)
        {
            if (plant == null || plant.def?.plant == null)
            {
                return;
            }

            // 绝对值加法：在当前成熟度基础上直接增加
            float newGrowth = plant.Growth + Props.growthAmount;

            // 确保不超过完全成熟
            if (newGrowth > 1f)
            {
                newGrowth = 1f;
            }

            // 计算对应的年龄增加（growDays转换为tick，1天=60000tick）
            float growthDelta = newGrowth - plant.Growth;
            int ageToAdd = (int)(growthDelta * plant.def.plant.growDays * 60000f);
            plant.Age += ageToAdd;
            plant.Growth = newGrowth;
        }

        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            if (!base.Valid(target, throwMessages))
            {
                return false;
            }

            // 检查目标是否是未成熟的植物
            if (target.Thing is Plant plant && plant.Growth < 1f)
            {
                return true;
            }

            if (throwMessages)
            {
                Messages.Message("QING_PlantMature_NoPlants".Translate(), MessageTypeDefOf.RejectInput);
            }

            return false;
        }
    }
}
