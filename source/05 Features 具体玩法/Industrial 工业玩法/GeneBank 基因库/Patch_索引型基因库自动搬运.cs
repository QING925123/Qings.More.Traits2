using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using QING_Traits.PatchSystem;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 索引型基因库「自动搬运入库」补丁
    ///
    /// ═══════ 为什么需要补丁 ═══════
    /// 原版 <see cref="WorkGiver_HaulToGeneBank.FindGeneBank"/> 给基因包挑选自动装载容器时，
    /// 用的是 <see cref="PathEndMode.InteractionCell"/>：要求容器的 InteractionCell 所在区域可达。
    /// 索引型基因库是 8×4 不可通行建筑，XML 中刻意没有写 hasInteractionCell（支持任意相邻方向搬运），
    /// 其 InteractionCell 由 ThingUtility.InteractionCellWhenAt 按固定环序现场推算：
    /// 先扫南侧（z 最小边）自西向东，再东侧、北侧、西侧，取第一个可站立且局部可达的相邻格。
    /// 该格与小人/基因包位于哪一侧无关；一旦它落在墙后或封闭死角，整座库对自动搬运就表现为「不可达」，
    /// 任务永远不会选中它（玩家手动在标签页指定 targetContainer 的分支不查可达性，所以手动能进）。
    ///
    /// ═══════ 解决方案 ═══════
    /// 对 FindGeneBank 做 Postfix：
    /// - 原版已找到目标（__result != null）→ 不介入；
    /// - 原版返回 null 时，用 <see cref="PathEndMode.Touch"/>（任意可达相邻格）再搜一次，
    ///   且只接受 <see cref="Comp_QING_IndexGeneBank"/>。
    /// 1.7 的 JobDriver_CarryGenepackToContainer 实际行走用 Goto(B, Touch) 与
    /// DepositHauledThingInContainer，不读取 targetC，因此库里只需负责「选得中」。
    /// </summary>
    [HarmonyPatch(typeof(WorkGiver_HaulToGeneBank), "FindGeneBank")]
    [QingPatchOwner("Content")]
    internal static class Patch_索引型基因库自动搬运
    {
        private static readonly ThingDef IndexGeneBankDef =
            DefDatabase<ThingDef>.GetNamedSilentFail("QING_IndexGeneBank");

        public static void Postfix(Pawn pawn, Thing genepackThing, ref Thing __result)
        {
            if (__result != null)
            {
                return; // 原版已找到目标：不介入
            }
            if (genepackThing is not Genepack genepack)
            {
                return;
            }
            if (!genepack.AutoLoad)
            {
                return;
            }
            if (genepack.targetContainer != null)
            {
                return; // 玩家手动指定的目标容器：交原版逻辑
            }

            Map map = genepack.Map;
            if (map == null || pawn == null || pawn.Map != map)
            {
                return;
            }
            // 地图上没有索引型基因库时直接退出，避免每次扫描多做一遍区域搜索
            if (IndexGeneBankDef == null || map.listerThings.ThingsOfDef(IndexGeneBankDef).Count == 0)
            {
                return;
            }

            __result = GenClosest.ClosestThingReachable(
                genepack.Position,
                map,
                ThingRequest.ForGroup(ThingRequestGroup.GenepackHolder),
                PathEndMode.Touch,
                TraverseParms.For(pawn),
                9999f,
                x =>
                {
                    if (x.IsForbidden(pawn) || !pawn.CanReserve(x))
                    {
                        return false;
                    }
                    Comp_QING_IndexGeneBank comp = x.TryGetComp<Comp_QING_IndexGeneBank>();
                    if (comp == null || comp.Full || !comp.autoLoad)
                    {
                        return false;
                    }
                    return genepack.targetContainer == null || genepack.targetContainer == comp.parent;
                });
        }
    }
}
