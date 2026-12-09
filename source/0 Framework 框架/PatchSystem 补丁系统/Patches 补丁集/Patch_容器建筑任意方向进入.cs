using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using QING_Traits.PatchSystem;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 容器建筑自由进入 —— 判定辅助
    ///
    /// 【要解决的原始问题】
    /// 原版 JobDriver_EnterBuilding / JobDriver_CarryToBuilding 在"走到建筑"这一程
    /// 统一使用 PathEndMode.InteractionCell —— 也就是必须走到建筑的「操作点」（交互格）。
    /// 于是只要操作点那一侧被墙、门或物品挡住，或者单纯不想绕到正面，小人就进不去。
    ///
    /// 【解决思路】
    /// 只把这一程的终点模式从 InteractionCell 换成 PathEndMode.Touch（任意相邻格），
    /// 其余逻辑（失败条件、等待 60 Tick、交付）与原本逐行一致。
    ///
    /// 【为什么用 Prefix 短路替换，而不是 Transpiler】
    /// MakeNewToils() 是 iterator（yield 方法），真正的 IL 位于编译器生成的
    /// &lt;MakeNewToils&gt;d__x.MoveNext 里，且嵌套类名随编译结果变化。
    /// 直接对 MakeNewToils 打 Transpiler 一条指令都匹配不到，对嵌套 MoveNext 打则极其依赖编译器实现。
    /// 因此这里用 Prefix 返回 false + 提供替代 toil 序列：
    /// 只有当目标是 QING 容器建筑时才替换，其余建筑（原版休眠舱、基因提取仓等）原样走原版逻辑。
    /// </summary>
    internal static class Qing_ContainerEntryUtility
    {
        /// <summary>
        /// 该任务的 TargetIndex.A 是否指向 QING 的容器建筑。
        /// 使用基类泛型判定，未来新增任何 Building_ContainerBase&lt;Pawn&gt; 子类都会自动命中。
        /// </summary>
        internal static bool IsQingContainerJob(Job job)
        {
            // 防御性空值检查：任务理论上必然存在，但不冒 NullReferenceException 的险
            return job?.targetA.Thing is Building_ContainerBase<Pawn>;
        }
    }

    /// <summary>
    /// 补丁一：让"自己走进容器建筑"（JobDefOf.EnterBuilding）不再强制前往操作点。
    ///
    /// 替代序列与原版 JobDriver_EnterBuilding.MakeNewToils 完全一致，仅把
    /// GotoThing(TargetIndex.A, PathEndMode.InteractionCell) 换成 PathEndMode.Touch。
    /// </summary>
    [HarmonyPatch(typeof(JobDriver_EnterBuilding), "MakeNewToils")]
    [QingPatchOwner("Content")]
    internal static class Patch_JobDriver_EnterBuilding_FreeEntry
    {
        [HarmonyPrefix]
        public static bool Prefix(JobDriver_EnterBuilding __instance, ref IEnumerable<Toil> __result)
        {
            // 非 QING 容器目标 → 交还原版逻辑，绝不影响其他可进入建筑
            if (!Qing_ContainerEntryUtility.IsQingContainerJob(__instance.job)) return true;

            __result = MakeToils(__instance);
            return false;
        }

        /// <summary>
        /// 与原版逐行对应的替代 toil 序列（仅终点模式改为 Touch）
        /// </summary>
        private static IEnumerable<Toil> MakeToils(JobDriver_EnterBuilding driver)
        {
            Building_Enterable building = (Building_Enterable)driver.job.targetA.Thing;
            Pawn pawn = driver.pawn;

            // 与原版一致的失败条件
            driver.FailOnDespawnedOrNull(TargetIndex.A);
            driver.FailOn(() => !building.CanAcceptPawn(pawn));

            yield return Toils_General.Do(delegate
            {
                building.SelectedPawn = pawn;
            });

            // ★ 唯一改动：InteractionCell → Touch（走到任意相邻格即可）
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

            yield return Toils_General.WaitWith(TargetIndex.A, JobDriver_EnterBuilding.EnterDelay, useProgressBar: true);

            yield return Toils_General.Do(delegate
            {
                building.TryAcceptPawn(pawn);
            });
        }
    }

    /// <summary>
    /// 补丁二：让"搬运工把囚犯/倒地者搬进容器建筑"（JobDefOf.CarryToBuilding）
    /// 同样不再强制前往操作点。
    ///
    /// 替代序列与原版 JobDriver_CarryToBuilding.MakeNewToils 完全一致，
    /// 仅把"走到建筑"那一程的 InteractionCell 换成 Touch；
    /// "走到被搬运者身边"那一程保持原版的 PathEndMode.OnCell 不变。
    /// </summary>
    [HarmonyPatch(typeof(JobDriver_CarryToBuilding), "MakeNewToils")]
    [QingPatchOwner("Content")]
    internal static class Patch_JobDriver_CarryToBuilding_FreeEntry
    {
        [HarmonyPrefix]
        public static bool Prefix(JobDriver_CarryToBuilding __instance, ref IEnumerable<Toil> __result)
        {
            // 非 QING 容器目标 → 交还原版逻辑
            if (!Qing_ContainerEntryUtility.IsQingContainerJob(__instance.job)) return true;

            __result = MakeToils(__instance);
            return false;
        }

        /// <summary>
        /// 与原版逐行对应的替代 toil 序列（仅"到达建筑"一程改为 Touch）
        /// </summary>
        private static IEnumerable<Toil> MakeToils(JobDriver_CarryToBuilding driver)
        {
            Building_Enterable building = (Building_Enterable)driver.job.targetA.Thing;
            Pawn takee = (Pawn)driver.job.GetTarget(TargetIndex.B).Thing;

            // 与原版一致的失败条件
            driver.FailOnDestroyedOrNull(TargetIndex.B);
            driver.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            driver.FailOn(() => takee != null && !building.CanAcceptPawn(takee));

            yield return Toils_General.Do(delegate
            {
                building.SelectedPawn = takee;
            });

            // 走到被搬运者身边（保持原版行为）
            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.OnCell);

            // 抱起被搬运者
            yield return Toils_Haul.StartCarryThing(TargetIndex.B);

            // ★ 唯一改动：走到建筑时 InteractionCell → Touch（任意相邻格即可）
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

            yield return Toils_General.WaitWith(TargetIndex.A, 60, useProgressBar: true);

            yield return Toils_General.Do(delegate
            {
                building.TryAcceptPawn(takee);
            });
        }
    }
}
