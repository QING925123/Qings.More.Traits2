using RimWorld;
using Verse;
using Verse.AI;

namespace QING_Traits
{
    /// <summary>
    /// 生体类容器建筑"搬运 Pawn 入仓"工作分配器基类
    ///
    /// 设计目标（对齐原版基因提取仓 Building_GeneExtractor 的交互体验）：
    /// 1. 让殖民者可以把"无法自行走入"的 Pawn（囚犯 / 倒地者 / 无法移动者）搬运进容器建筑
    /// 2. 直接继承原版 WorkGiver_CarryToBuilding，完全复用其判定与任务构建逻辑：
    ///    - HasJobOnThing：要求建筑已指定 SelectedPawn，且该 Pawn 处于"需要被搬运"的状态
    ///    - JobOnThing：构建原版 JobDefOf.CarryToBuilding 任务
    /// 3. 复用原版 JobDriver_CarryToBuilding，因此**无需新增 JobDef / JobDriver**，
    ///    搬运流程（前往→抱起→走到交互格→等待60Tick→交付）完全由原版驱动
    ///
    /// 触发条件（由原版逻辑保证）：
    /// - 玩家通过建筑的"选择置入"Gizmo 指定了目标 Pawn
    /// - 该 Pawn 是本殖民地囚犯 / 倒地 / 无法移动 / 被禁用了搬运工作类型
    /// - 建筑本身没有 Destroyed / Deconstruct 标记
    ///
    /// 工作类型为 Hauling（搬运），与原版基因提取仓一致，玩家可通过工作优先级控制
    /// </summary>
    public abstract class WorkGiver_CarryToQingContainer : WorkGiver_CarryToBuilding
    {
        /// <summary>
        /// 允许从任意方向接近容器建筑。
        ///
        /// 原版 WorkGiver_CarryToBuilding 固定使用 PathEndMode.InteractionCell，
        /// 会要求搬运工必须能到达建筑的操作点；这里改为 Touch（任意相邻格即可），
        /// 与 JobDriver_CarryToBuilding 的自由进入补丁保持一致。
        /// </summary>
        public override PathEndMode PathEndMode => PathEndMode.Touch;

        /// <summary>
        /// 重写可达性判定：逻辑与原版 WorkGiver_CarryToBuilding.HasJobOnThing 完全一致，
        /// 仅把"检查能否到达操作点"改为"检查能否到达任意相邻格"（PathEndMode.Touch）。
        /// </summary>
        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            // 与原版的唯一差异：InteractionCell → Touch
            if (!pawn.CanReserveAndReach(t, PathEndMode.Touch, Danger.Deadly, 1, -1, null, forced))
            {
                return false;
            }
            if (pawn.Map.designationManager.DesignationOn(t, DesignationDefOf.Deconstruct) != null)
            {
                return false;
            }
            if (t is not Building_Enterable { SelectedPawn: var selectedPawn } building_Enterable)
            {
                return false;
            }
            if (selectedPawn == null || selectedPawn.Map != pawn.Map || !building_Enterable.CanAcceptPawn(selectedPawn))
            {
                return false;
            }
            if (selectedPawn.IsPrisonerOfColony || selectedPawn.Downed || !selectedPawn.health.capacities.CapableOf(PawnCapacityDefOf.Moving) || (def.workType != null && selectedPawn.WorkTypeIsDisabled(def.workType)))
            {
                return pawn.CanReserveAndReach(selectedPawn, PathEndMode.OnCell, Danger.Deadly, 1, -1, null, forced);
            }
            return false;
        }
    }

    /// <summary> 生体发电机 - 搬运已选中的殖民者 / 囚犯 / 奴隶入仓 </summary>
    public class WorkGiver_CarryToBioGenerator : WorkGiver_CarryToQingContainer
    {
        /// <summary> 只扫描生体发电机这一种建筑 </summary>
        public override ThingRequest PotentialWorkThingRequest =>
            ThingRequest.ForDef(ThingDef.Named("QING_BioGenerator"));
    }

    /// <summary> 基础生体电池 - 搬运已选中的殖民者 / 囚犯 / 奴隶入仓 </summary>
    public class WorkGiver_CarryToBioBattery : WorkGiver_CarryToQingContainer
    {
        /// <summary> 只扫描基础生体电池这一种建筑 </summary>
        public override ThingRequest PotentialWorkThingRequest =>
            ThingRequest.ForDef(ThingDef.Named("QING_BasicBioBattery"));
    }
}
