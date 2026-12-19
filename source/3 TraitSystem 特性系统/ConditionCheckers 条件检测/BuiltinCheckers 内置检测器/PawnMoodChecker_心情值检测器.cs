using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn心情值检测器
    /// 检测Pawn的心情值是否在指定范围内
    /// 对应 HediffApplicationConfig.minMood、maxMood 条件
    /// </summary>
    public class PawnMoodChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 最小心情值（0-100范围）
        /// 心情值必须大于等于此值才通过检测
        /// 默认-1表示不限制下限
        /// </summary>
        private float minMood = -1f;
        private float maxMood = 101f;
        private string cachedMoodKey;

        public float MinMood
        {
            get => minMood;
            set
            {
                if (minMood == value) return;
                minMood = value;
                cachedMoodKey = null;
            }
        }

        /// <summary>
        /// 最大心情值（0-100范围）
        /// 心情值必须小于等于此值才通过检测
        /// 默认101表示不限制上限
        /// </summary>
        public float MaxMood
        {
            get => maxMood;
            set
            {
                if (maxMood == value) return;
                maxMood = value;
                cachedMoodKey = null;
            }
        }

        public override string CheckerId => "PawnMood";

        /// <summary>
        /// 重写缓存键：将心情值范围参数拼接到缓存键中
        /// 修复（v3.1）：原缓存仅用 "PawnMood" 作为key，导致同一Pawn在同一Tick内
        /// 被不同心情范围配置（如 minMood=0 和 minMood=90）检查时结果错误复用。
        /// 现在每个不同的心情范围配置都有独立的缓存命名空间。
        /// </summary>
        public override string GetCacheKey() =>
            cachedMoodKey ??= $"PawnMood_{minMood:F1}_{maxMood:F1}";

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        /// <summary>
        /// 禁用冷却机制：心情变化需要实时响应，桥接方法已有60/180tick间隔控制
        /// </summary>
        public override int CooldownTicks => 0;

        public override bool OnlyHumanlike => true;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn?.needs?.mood == null)
                return false;

            float moodLevel = context.Pawn.needs.mood.CurLevelPercentage * 100f;

            if (moodLevel < MinMood)
            {
                return false;
            }

            if (moodLevel > MaxMood)
            {
                return false;
            }

            return true;
        }
    }
}
