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
    /// 只处理单个目标，范围遍历由游戏引擎根据Ability_EffectRadius自动完成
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

            // 只处理单个植物目标（与冶龍的ACP_MaturePlant一致）
            if (target.Thing is Plant plant && plant.Growth < 1f)
            {
                ApplyGrowthToPlant(plant);

                // 刷新地图渲染
                Map map = plant.Map;
                if (map != null)
                {
                    map.mapDrawer.SectionAt(target.Cell).RegenerateAllLayers();
                }

                // 显示单条消息（引擎会对每个植物调用一次，所以这里只显示简单提示）
                if (Props.showMessages)
                {
                    string growthPercent = (Props.growthAmount * 100).ToString("F0");
                    Messages.Message(
                        "QING_PlantMature_SingleMessage".Translate(plant.LabelShort, growthPercent),
                        new LookTargets(target.Cell, map),
                        MessageTypeDefOf.PositiveEvent
                    );
                }
            }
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
