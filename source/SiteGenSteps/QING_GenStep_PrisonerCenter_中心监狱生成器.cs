using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 中心监狱生成器
    /// 继承原版 GenStep_PrisonerWillingToJoin：
    /// - 优先在地图中心附近生成关押点，让哨所/炮塔围绕核心展开
    /// - 若中心区域地形不允许，则回退到地图任意合法位置，确保囚犯必定生成
    /// </summary>
    public class QING_GenStep_PrisonerCenter : GenStep_PrisonerWillingToJoin
    {
        public override void Generate(Map map, GenStepParams parms)
        {
            // 优先：在地图中心附近寻找关押点
            if (!RCellFinder.TryFindRandomCellNearTheCenterOfTheMapWith(c => CanScatterAt(c, map), map, out IntVec3 loc))
            {
                // 回退：任意合法位置，保证囚犯必定生成（避免"无囚犯"任务）
                if (!CellFinderLoose.TryFindRandomNotEdgeCellWith(5, c => CanScatterAt(c, map), map, out loc))
                {
                    LogUtil.Warning("[QING特性任务] 无法找到监狱生成点，本任务将缺少可解救囚犯。");
                    return;
                }
                LogUtil.Message("[QING特性任务] 中心区域无法生成监狱，已回退到边缘区域。");
            }
            ScatterAt(loc, map, parms);
        }
    }
}
