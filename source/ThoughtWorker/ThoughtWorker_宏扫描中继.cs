using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 宏扫描中继心情Worker
    /// 当科技QING_TraitTech_T2_1完成且地图上存在特性宏扫描站时，所有殖民者心情+5
    /// 科技完成是单向开关，使用静态缓存避免重复查询DefDatabase
    /// </summary>
    public class ThoughtWorker_MacroScannerResonance : ThoughtWorker
    {
        /// <summary> 科技完成状态缓存：null=未检查，true=已完成，false=未完成 </summary>
        private static bool? _researchCompleted;

        /// <summary>
        /// 检查当前状态，判断是否应该触发心情加成
        /// </summary>
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (p == null || p.Map == null)
            {
                return ThoughtState.Inactive;
            }

            if (!IsResearchCompleted())
            {
                return ThoughtState.Inactive;
            }

            ThingDef scannerDef = ThingDef.Named("QING_TraitMacroScanner");
            if (scannerDef == null)
            {
                return ThoughtState.Inactive;
            }

            if (p.Map.listerThings.ThingsOfDef(scannerDef).Count == 0)
            {
                return ThoughtState.Inactive;
            }

            return ThoughtState.ActiveAtStage(0);
        }

        /// <summary>
        /// 检查科技是否完成（带缓存）
        /// 科技完成是单向的，一旦为true则永久缓存
        /// </summary>
        private static bool IsResearchCompleted()
        {
            if (_researchCompleted == true) return true;

            ResearchProjectDef research = DefDatabase<ResearchProjectDef>.GetNamedSilentFail("QING_TraitTech_T2_1");
            if (research != null && research.IsFinished)
            {
                _researchCompleted = true;
                return true;
            }

            return false;
        }
    }
}
