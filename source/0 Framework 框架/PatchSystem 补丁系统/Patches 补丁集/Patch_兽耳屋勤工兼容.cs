using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 兽耳屋勤工（Hardworking KEMOMIMIHOUSE / moo.hardworking.kz）兼容补丁
    /// 修复其 JobGiver_HardworkingWork 绕过原版检查、反复生成无法执行的 DoBill 工作，
    /// 导致兽耳娘在同一 tick 内反复启动/失败工作（"started 10 jobs in one tick"）的红字死循环。
    /// </summary>
    [StaticConstructorOnStartup]
    public static class Patch_HardworkingKzCompatibility
    {
        /// <summary>
        /// 兽耳屋 Hardworking 模组的包 ID
        /// </summary>
        private const string HardworkingKzPackageId = "moo.hardworking.kz";

        /// <summary>
        /// 静态构造函数：检测兽耳屋 Hardworking 并注册兼容补丁
        /// 找不到目标类型时自动跳过，不影响其他功能
        /// </summary>
        static Patch_HardworkingKzCompatibility()
        {
            try
            {
                // 仅在兽耳屋 Hardworking 加载时生效
                if (!ModsConfig.IsActive(HardworkingKzPackageId))
                {
                    return;
                }

                // 反射定位其 JobGiver 类型与 TryGiveJob 方法
                Type jobGiverType = AccessTools.TypeByName("Kz.JobGiver_HardworkingWork");
                if (jobGiverType == null)
                {
                    LogUtil.Warning("[QING_Traits] 未找到 Kz.JobGiver_HardworkingWork，兽耳屋勤工兼容补丁跳过。");
                    return;
                }

                MethodInfo tryGiveJob = AccessTools.Method(jobGiverType, "TryGiveJob", new[] { typeof(Pawn) });
                if (tryGiveJob == null)
                {
                    LogUtil.Warning("[QING_Traits] 未找到 Kz.JobGiver_HardworkingWork.TryGiveJob，兽耳屋勤工兼容补丁跳过。");
                    return;
                }

                // 注册后置补丁，过滤无效的 DoBill 工作
                // 走总线申请分线通道：目标类型来自兽耳屋勤工模组，
                // 运行时才能确定其是否在场，属于外部 Mod 兼容场景。
                // 通道 ID 已由 "Q.M.Patch.HardworkingKzCompat" 对齐为
                // "QING_Traits.HardworkingKzCompat"，分线通道统一使用 QING_Traits.* 前缀
                //（Q.M.Patch.* 保留给主干本体）。
                var harmony = QING_Traits.PatchSystem.PatchRegistry.GetFallbackChannel(
                    "QING_Traits.HardworkingKzCompat",
                    QING_Traits.PatchSystem.PatchFallbackReason.ExternalModCompat,
                    "Patch_兽耳屋勤工兼容.cs",
                    HardworkingKzPackageId);
                harmony.Patch(tryGiveJob,
                    postfix: new HarmonyMethod(typeof(Patch_HardworkingKzCompatibility), nameof(TryGiveJob_Postfix)));

                LogUtil.Message("[QING_Traits] 已注册兽耳屋勤工兼容补丁（过滤无法执行的制作工作）");
            }
            catch (Exception ex)
            {
                // 注册失败不影响游戏运行
                LogUtil.Warning($"[QING_Traits] 兽耳屋勤工兼容补丁注册失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 后置补丁：校验兽耳屋 JobGiver 生成的 DoBill 工作是否真实可执行
        /// 与原版 WorkGiver_DoBill.JobOnThing 的关键检查保持一致：
        /// 1. 存在可执行的配方（AnyShouldDoNow）
        /// 2. 工作台可用（无需补充燃料、未着火）
        /// 3. 工作台当前未被其他小人占用（CanReserve）
        /// 4. 该配方当前可执行（ShouldDoNow，检查原料是否齐备等）
        /// 任一不满足则置 null，让小人改走标准 AI 逻辑，避免 job 反复启动失败造成红字死循环。
        /// </summary>
        /// <param name="pawn">正在寻找工作的兽耳娘</param>
        /// <param name="__result">兽耳屋 JobGiver 返回的工作（可被置为 null 以否决）</param>
        public static void TryGiveJob_Postfix(Pawn pawn, ref Job __result)
        {
            try
            {
                // 仅处理制作工作
                if (__result == null || pawn == null || __result.def != JobDefOf.DoBill)
                {
                    return;
                }

                // 必须有关联的配方单（bill）
                Bill bill = __result.bill;
                if (bill == null) { __result = null; return; }

                IBillGiver billGiver = bill.billStack?.billGiver;
                if (billGiver == null) { __result = null; return; }

                // 工作台对象（DoBill 的主目标）
                Thing bench = __result.GetTarget(TargetIndex.A).Thing;
                if (bench == null || !bench.Spawned) { __result = null; return; }

                // 与原版一致的有效性检查
                if (!billGiver.BillStack.AnyShouldDoNow ||          // 没有任何可执行的配方
                    !billGiver.UsableForBillsAfterFueling() ||       // 工作台不可用（例如需要燃料）
                    !pawn.CanReserve(bench, 1, -1, null, false) ||   // 工作台已被其他小人占用
                    bench.IsBurning() ||                             // 工作台着火
                    !bill.ShouldDoNow())                             // 该配方当前不可执行（原料不足等）
                {
                    // 否决该工作，让兽耳娘走标准 AI 逻辑
                    __result = null;
                }
            }
            catch
            {
                // 防御：补丁自身出错时不影响兽耳屋的原逻辑
            }
        }
    }
}
