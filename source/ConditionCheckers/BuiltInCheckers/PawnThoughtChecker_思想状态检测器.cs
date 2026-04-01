using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn思想状态检测器
    /// 检测Pawn是否拥有指定的Thought
    /// </summary>
    public class PawnThoughtChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 目标Thought定义
        /// </summary>
        public ThoughtDef TargetThoughtDef { get; set; }

        /// <summary>
        /// 是否检测不存在（即检测Pawn没有该Thought）
        /// </summary>
        public bool CheckNotExists { get; set; } = false;

        /// <summary>
        /// 要求的最小情绪偏移值
        /// </summary>
        public float MinMoodOffset { get; set; } = float.MinValue;

        /// <summary>
        /// 要求的最大情绪偏移值
        /// </summary>
        public float MaxMoodOffset { get; set; } = float.MaxValue;

        /// <summary>
        /// 思想缓存
        /// </summary>
        private readonly List<Thought> thoughtsCache = new List<Thought>();

        public override string CheckerId => "PawnThought_" + (TargetThoughtDef?.defName ?? "Unknown");

        public override string Label => $"思想检测: {TargetThoughtDef?.label ?? "未知"}";

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (TargetThoughtDef == null || context.Pawn?.needs?.mood?.thoughts == null)
                return false;

            thoughtsCache.Clear();
            context.Pawn.needs.mood.thoughts.GetAllMoodThoughts(thoughtsCache);

            Thought targetThought = thoughtsCache.Find(t => t.def == TargetThoughtDef);

            if (CheckNotExists)
            {
                // 检测不存在
                return targetThought == null;
            }

            if (targetThought == null)
                return false;

            // 检查情绪偏移值
            float moodOffset = targetThought.MoodOffset();

            if (moodOffset < MinMoodOffset || moodOffset > MaxMoodOffset)
                return false;

            context.ResultDetail = $"Thought: {TargetThoughtDef.label}, 情绪偏移: {moodOffset:F0}";
            return true;
        }
    }
}
