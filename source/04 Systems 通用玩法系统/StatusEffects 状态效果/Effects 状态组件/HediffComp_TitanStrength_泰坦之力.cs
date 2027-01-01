using RimWorld;
using Verse;

namespace QING_Traits
{
    // 主要组件类
    public class HediffComp_TitanStrength : HediffComp
    {
        internal const float KilogramsPerLevel = 30f;
        /// <summary>读取已生效阶段，避免在攻击与面板查询中反复计算负重。</summary>
        internal static float PenetrationBonus(Pawn pawn)
        {
            var effect = pawn?.health?.hediffSet?.GetFirstHediffOfDef(QING_TraitsDefOf.QING_TitanStrength);
            if (effect == null || pawn.story?.traits?.HasTrait(QING_TraitsDefOf.QING_HFRY) != true ||
                TraitSilence.Suppresses(effect)) return 0f;

            var offsets = (effect.TryGetComp<HediffComp_TitanStrength>()?.props
                as HediffCompProperties_TitanStrength)?.armorPenetrationOffsets;
            int index = effect.CurStageIndex;
            return offsets != null && (uint)index < (uint)offsets.Count ? offsets[index] : 0f;
        }

        // 翻译键常量
        private const string TranslationKey_Description = "QING_TitanStrength_Description";

        // 缓存当前等级和负重
        private int cachedLevel = 1;
        private float cachedMassCarried = 0f;

        // 初始化时设置正确的严重度
        public override void CompPostMake()
        {
            base.CompPostMake();
            UpdateSeverityBasedOnCarryWeight();
        }

        // 获取负重等级 (1-4级)
        private int GetCarryWeightLevel()
        {
            Pawn pawn = parent.pawn;
            if (pawn == null || pawn.inventory == null)
                return 1;

            // 获取当前负重（单位：公斤）
            float massCarried = MassUtility.GearAndInventoryMass(pawn);
            cachedMassCarried = massCarried;

            // 计算等级：每30kg提升一级，最低1级，最高4级
            if (massCarried < 1 * KilogramsPerLevel)
                return 1; // 等级1：负重<30kg
            else if (massCarried < 2 * KilogramsPerLevel)
                return 2; // 等级2：30kg≤负重<60kg
            else if (massCarried < 3 * KilogramsPerLevel)
                return 3; // 等级3：60kg≤负重<90kg
            else
                return 4; // 等级4：负重≥90kg
        }

        // 根据负重更新严重度
        private void UpdateSeverityBasedOnCarryWeight()
        {
            int currentLevel = GetCarryWeightLevel();

            // 将等级映射到严重度
            // 注意：我们需要确保每个等级都有一个非零的严重度，以便阶段能被正确激活
            float targetSeverity = currentLevel switch
            {
                1 => 0.01f,  // 等级1：使用一个很小的正数，大于0但小于0.25
                2 => 0.26f,  // 等级2：大于0.25但小于0.50
                3 => 0.51f,  // 等级3：大于0.50但小于0.75
                4 => 0.76f,  // 等级4：大于0.75但小于1.0
                _ => 0.01f
            };

            // 更新缓存
            cachedLevel = currentLevel;

            // 如果严重度不同，则更新
            if (System.Math.Abs(parent.Severity - targetSeverity) > 0.001f)
            {
                parent.Severity = targetSeverity;
            }
        }

        // 重写描述生成，显示当前状态
        public override string CompTipStringExtra
        {
            get
            {
                // 更新一次负重等级
                UpdateSeverityBasedOnCarryWeight();

                // 使用翻译键生成描述
                return TranslationKey_Description.Translate(cachedMassCarried.ToString("F1"), cachedLevel);
            }
        }

        // 每Tick更新一次
        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);

            // 使用 IsHashIntervalTick 替代 TicksGame % 60，获得天然错峰
            if (!Pawn.IsHashIntervalTick(60))
                return;

            UpdateSeverityBasedOnCarryWeight();
        }

        // 当pawn被生成时也更新
        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);
            UpdateSeverityBasedOnCarryWeight();
        }
    }
}