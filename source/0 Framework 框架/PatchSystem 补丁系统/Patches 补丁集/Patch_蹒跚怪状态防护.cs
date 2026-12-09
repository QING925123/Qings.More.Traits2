using HarmonyLib;
using RimWorld;
using Verse;

namespace QING_Traits.PatchSystem
{
    /// <summary>
    /// 蹒跚怪状态防护补丁（原版 1.7 防御缺位的兜底）
    ///
    /// ── 原版缺陷链（1.7.9782 反编译实证）────────────────────────────────
    /// 1. Verse.Pawn.Kill 在收尾阶段调用 PawnComponentsUtility.RemoveComponentsOnKilled(pawn)，
    ///    其中会把 pawn.mindState 直接置 null。
    /// 2. MapPawns.DeRegisterPawn 不清 shamblersSpawned 列表，
    ///    清它的唯一入口是 Hediff_Shambler.PreRemoved → DeregisterShambler；
    ///    而 Hediff_Shambler 死亡时只是加一条 ShamblerCorpse，并不会移除自身。
    /// 3. 结果：死掉的蹒跚怪仍挂在 mapPawns.SpawnedShamblers 里，
    ///    身上带着 Hediff_Shambler，但 mindState 已经是 null。
    /// 4. MutantUtility.ActivateNearbyShamblers 遍历该列表时只判「同阵营 + 10 格内」，
    ///    既不判 Dead 也不判 mindState，直接调 Notify_DelayedAlert。
    /// 5. Hediff_Shambler.Notify_DelayedAlert 里读 pawn.mindState.enemyTarget → 空引用异常。
    /// 6. 异常被 Pawn_HealthTracker.HealthTickInterval 捕获，原版随即输出
    ///    "Removing hediff..." 把这只【还活着】的蹒跚怪身上的 Shambler 状态强行移除。
    ///    → 玩家看到的现象：【全身-蹒跚怪】凭空消失。
    ///
    /// ── 本补丁做什么 ────────────────────────────────────────────────────
    /// 只做「止血」：在 Notify_DelayedAlert 执行前检查调用目标是否仍具备完整状态，
    /// 不完整就安静跳过。正常活着的蹒跚怪走的是同一条路径，行为完全不受影响，
    /// 所以不会改变原版 AI 表现。
    ///
    /// 「治本」的那一半（把死蹒跚怪从 SpawnedShamblers 摘掉）放在
    /// PatchManager_Kill_击杀管理.Pawn_Kill_Patch.Kill_Post 里，
    /// 按补丁管理规则与已有的 Pawn.Kill 后置补丁合并，不另开新补丁。
    ///
    /// ── DLC 条件化 ─────────────────────────────────────────────────────
    /// 蹒跚怪属于异象（Anomaly），未启用时 Prepare() 返回 false，
    /// Harmony 会整类跳过，不会尝试解析目标方法。
    /// </summary>
    [HarmonyPatch(typeof(Hediff_Shambler), nameof(Hediff_Shambler.Notify_DelayedAlert))]
    [QingPatchOwner("Content")]
    internal static class Patch_Hediff_Shambler_Notify_DelayedAlert
    {
        /// <summary>
        /// DLC 条件化：异象未启用时不打这个补丁
        /// </summary>
        public static bool Prepare()
        {
            return ModsConfig.AnomalyActive;
        }

        /// <summary>
        /// 前置补丁：调用目标状态不完整时跳过原版逻辑
        /// 返回 false 表示拦截，不再执行原方法
        /// </summary>
        /// <param name="__instance">正在回调的蹒跚怪状态实例</param>
        public static bool Prefix(Hediff_Shambler __instance)
        {
            Pawn pawn = __instance?.pawn;

            // 载体不存在 / 已死亡 / 思维组件已被 Kill 清空 / 突变体追踪器已丢失
            // 以上任一成立，原版方法必然空引用，直接拦下
            if (pawn == null || pawn.Dead || pawn.mindState == null || pawn.mutant == null)
            {
                return false;
            }

            return true;
        }
    }
}
