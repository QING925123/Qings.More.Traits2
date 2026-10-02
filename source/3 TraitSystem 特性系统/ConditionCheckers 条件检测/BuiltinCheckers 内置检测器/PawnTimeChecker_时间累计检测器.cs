using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn时间累计检测器
    /// 检测Pawn在某状态下的累计时间（如关押时长、疾病时长等）
    /// </summary>
    public class PawnTimeChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 时间阈值（ticks）
        /// </summary>
        public int TimeThreshold { get; set; } = 60000;

        /// <summary>
        /// 检测模式
        /// </summary>
        public TimeCheckMode CheckMode { get; set; } = TimeCheckMode.AsPrisoner;

        /// <summary>
        /// 是否检测超过阈值
        /// </summary>
        public bool CheckExceedsThreshold { get; set; } = true;

        public override string CheckerId => "PawnTime_" + CheckMode.ToString();

        public override string Label => $"时间检测: {CheckMode}";

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn == null)
                return false;

            int timeInState = GetTimeInState(context.Pawn);

            if (CheckExceedsThreshold)
            {
                if (timeInState >= TimeThreshold)
                {
                    context.ResultDetail = $"{CheckMode}: {timeInState} ticks >= {TimeThreshold} ticks";
                    return true;
                }
            }
            else
            {
                if (timeInState < TimeThreshold)
                {
                    context.ResultDetail = $"{CheckMode}: {timeInState} ticks < {TimeThreshold} ticks";
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 获取Pawn在某状态下的累计时间
        /// </summary>
        private int GetTimeInState(Pawn pawn)
        {
            return CheckMode switch
            {
                TimeCheckMode.AsPrisoner => (int)pawn.records.GetValue(RimWorld.RecordDefOf.TimeAsPrisoner),
                TimeCheckMode.AsColonist => (int)pawn.records.GetValue(RimWorld.RecordDefOf.TimeAsColonistOrColonyAnimal),
                TimeCheckMode.AsPrisonerOfColony => GetTimeAsPrisonerOfColony(pawn),
                _ => 0
            };
        }

        /// <summary>
        /// 获取作为殖民地囚犯的时间
        /// </summary>
        private int GetTimeAsPrisonerOfColony(Pawn pawn)
        {
            // 使用记录系统获取时间
            return (int)pawn.records.GetValue(RimWorld.RecordDefOf.TimeAsPrisoner);
        }
    }

    /// <summary>
    /// 时间检测模式
    /// </summary>
    public enum TimeCheckMode
    {
        /// <summary>
        /// 作为囚犯的时间
        /// </summary>
        AsPrisoner,

        /// <summary>
        /// 作为殖民者的时间
        /// </summary>
        AsColonist,

        /// <summary>
        /// 作为殖民地囚犯的时间
        /// </summary>
        AsPrisonerOfColony
    }
}
