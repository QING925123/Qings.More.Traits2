using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 宏扫描中继心情Worker
    /// 当科技QING_TraitTech_T2_1完成且地图上存在特性宏扫描站时，所有殖民者心情+5
    /// 只缓存科技 Def 引用，不缓存「已完成」结果——完成状态属于当前存档
    /// </summary>
    public class ThoughtWorker_MacroScannerResonance : ThoughtWorker
    {
        /// <summary> 科技的 ResearchProjectDef 引用缓存（只做一次字符串查找） </summary>
        private static ResearchProjectDef _researchDef;

        /// <summary>
        /// 是否已成功解析到科技 Def。
        /// 只有解析到非 null 才置 true：Defs 尚未加载完时把 null 当作「已解析」，
        /// 会让科技永远判定为不存在、心情加成永久失效。
        /// </summary>
        private static bool _researchDefResolved;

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
        /// 检查科技是否完成。
        ///
        /// 为什么不能像旧实现那样把 true 永久缓存：
        /// 1.7 的 ResearchProjectDef.IsFinished 是
        ///   ProgressReal &gt;= Cost，ProgressReal =&gt; Find.ResearchManager.GetProgress(this)，
        /// 读的是「当前存档」的研究进度，不是进程级常量。
        /// 一旦缓存成 true，载入另一个尚未完成该科技的存档后，心情加成与电耗减半仍会生效。
        /// 这里只缓存 Def 引用（省掉字符串查找），完成状态每次实时读。
        /// </summary>
        private static bool IsResearchCompleted()
        {
            if (!_researchDefResolved)
            {
                _researchDef = DefDatabase<ResearchProjectDef>.GetNamedSilentFail("QING_TraitTech_T2_1");
                _researchDefResolved = _researchDef != null;
            }

            if (_researchDef == null)
            {
                return false;
            }

            return _researchDef.IsFinished;
        }
    }
}
