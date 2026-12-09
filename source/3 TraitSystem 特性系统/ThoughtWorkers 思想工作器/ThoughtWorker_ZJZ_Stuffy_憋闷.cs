using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 心情 Worker：宅居者的「憋闷」阶段
    ///
    /// 触发条件：
    ///   QING_Hediff_WarmthHome 的当前 stage ≥ 2
    ///   （第 2 阶段由 HediffComp_HabitAccrual 累计"连续待在室内 10 小时"后写入）
    ///
    /// 之所以单独写一个 Worker 而不是塞进 Hediff 的 statFactors：
    ///   HediffStage 没有心情字段，心情必须走 ThoughtDef；
    ///   而 ThoughtDef 只能通过 workerClass 动态判断"此刻该不该生效"。
    ///   这是"习惯阶段 → 心情"的最小胶水层，后续其它习惯阶段可直接复用这个写法。
    /// </summary>
    public class ThoughtWorker_ZJZ_Stuffy : ThoughtWorker
    {
        private const string HediffDefName = "QING_Hediff_WarmthHome";
        private const int StuffyStageIndex = 2;

        private static HediffDef cachedDef;
        private static bool triedResolve;

        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (p?.health?.hediffSet == null) return ThoughtState.Inactive;

            if (!triedResolve)
            {
                triedResolve = true;
                cachedDef = DefDatabase<HediffDef>.GetNamedSilentFail(HediffDefName);
                if (cachedDef == null)
                {
                    LogUtil.Warning($"[QING ThoughtZJZ] 未找到 HediffDef: {HediffDefName}");
                }
            }

            if (cachedDef == null) return ThoughtState.Inactive;

            Hediff hediff = p.health.hediffSet.GetFirstHediffOfDef(cachedDef);
            if (hediff != null && hediff.CurStageIndex >= StuffyStageIndex)
            {
                return ThoughtState.ActiveAtStage(0);
            }

            return ThoughtState.Inactive;
        }
    }
}
