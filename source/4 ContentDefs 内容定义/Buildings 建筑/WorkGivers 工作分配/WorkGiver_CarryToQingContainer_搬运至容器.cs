using RimWorld;
using Verse;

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
