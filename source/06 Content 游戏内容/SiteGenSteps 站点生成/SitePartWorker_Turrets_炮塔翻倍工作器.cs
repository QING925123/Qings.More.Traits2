using RimWorld;
using RimWorld.Planet;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 任务炮塔部件的工作器（分数驱动版）
    ///
    /// 旧版是「原版数量 × 2 再 clamp(4, 18)」，在子分数 405 点以上就常年顶格 18 座，
    /// 分数再涨也不再变化 —— 分数驱动形同虚设。
    /// 现在改为完全由子分数经 QING_SiteBudgetUtility.TurretCountFrom 换算，
    /// 一条连续曲线吃满 2~18 的区间，档位/份额一变，炮塔数量立刻跟着变。
    /// </summary>
    public class QING_SitePartWorker_Turrets : SitePartWorker_Turrets
    {
        public override SitePartParams GenerateDefaultParams(float myThreatPoints, PlanetTile tile, Faction faction)
        {
            SitePartParams parms = base.GenerateDefaultParams(myThreatPoints, tile, faction);
            parms.turretsCount = QING_SiteBudgetUtility.TurretCountFrom(myThreatPoints);
            return parms;
        }
    }
}
