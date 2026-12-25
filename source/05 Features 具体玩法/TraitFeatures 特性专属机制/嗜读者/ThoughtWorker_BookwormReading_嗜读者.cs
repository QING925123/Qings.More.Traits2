using System;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 心情Worker：检测嗜读者特性的人是否正在阅读
    /// </summary>
    public class ThoughtWorker_BookwormReading : ThoughtWorker
    {
        /// <summary>
        /// 检查当前状态，判断是否应该触发心情
        /// </summary>
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (p == null || p.CurJob == null)
            {
                return ThoughtState.Inactive;
            }

            JobDef jobDef = p.CurJob.def;

            if (jobDef != null && jobDef.joyKind != null && jobDef.joyKind == JoyKindDefOf.Reading)
            {
                return ThoughtState.ActiveAtStage(0);
            }

            return ThoughtState.Inactive;
        }
    }
}
