using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    /// <summary>
    /// 粗手粗脚特性补丁 - 修理失败返还材料
    ///
    /// 设计意图：
    /// - 修理失败时返还「整栋建筑建造材料」的 70%
    /// - 同一栋建筑在同一轮损坏中只结算一次，防止反复修理失败无限刷材料
    /// - 建筑被真正修好后清除记录，下一次损坏可以重新结算一次
    ///
    /// 原版事实（1.6）：
    /// - JobDriver_FixBrokenDownBuilding 的 initAction 会销毁 job.targetB（1 个零部件），然后掷骰决定成败
    /// - WorkGiver_FixBrokenDownBuilding 里写死 job.count = 1，所以一次修理只消耗 1 个零部件
    /// - 失败时建筑仍然是损坏状态，工作分配器会立刻再派同一份活，因此必须限制返还次数
    /// </summary>
    [HarmonyPatch]
    [QingPatchOwner("Trait")]
    internal static class 粗手粗脚效果补丁
    {
        // 翻译键
        private static readonly string RepairFailReturnMaterialKey = "QING.CSCJ.RepairFailReturnMaterial";

        /// <summary>
        /// 返还比例：整栋建筑建造材料的 70%
        /// </summary>
        private const float RefundRatio = 0.7f;

        /// <summary>
        /// 目标方法：JobDriver_FixBrokenDownBuilding 中 initAction 对应的编译器生成方法
        /// 说明：MakeNewToils 是迭代器，其内部 initAction 这个 lambda 捕获了 this，
        ///       会被 Roslyn 编译成类型上的实例方法，命名形如 &lt;MakeNewToils&gt;b__8_1，
        ///       因此这里用名字匹配 + Last() 取到的就是 initAction 本身。
        /// </summary>
        [HarmonyTargetMethod]
        public static MethodBase TargetMethod()
        {
            return (from x in typeof(JobDriver_FixBrokenDownBuilding).GetMethods(AccessTools.all)
                    where x.Name.Contains("<MakeNewToils>")
                    select x).Last();
        }

        /// <summary>
        /// 前置补丁：接管修理的成败判定与材料返还
        /// 仅当小人拥有「粗手粗脚」特性时才接管，其余情况一律交还原版处理
        /// </summary>
        public static bool Prefix(JobDriver_FixBrokenDownBuilding __instance)
        {
            // 标记是否已经接管原版 initAction：
            // 接管后若发生异常，不能再交还原版，否则原版的销毁逻辑会被重复执行
            bool tookOver = false;

            try
            {
                Pawn pawn = __instance.pawn;
                if (pawn == null || pawn.story?.traits == null)
                    return true;

                // 检查是否拥有粗手粗脚特性
                bool hasCSCJ = pawn.story.traits.HasTrait(QING_TraitsDefOf.QING_CSCJ);
                if (!hasCSCJ)
                    return true;

                if (__instance.job == null)
                    return true;

                // 添加空值检查：确保 building 和其 Map 都不为 null，避免后续操作引发空引用异常
                if (__instance.job.targetA.Thing is not Building building || building.Map == null)
                    return true;

                // 本次修理实际要消耗的零部件（原版 initAction 会销毁它）
                Thing components = __instance.job.targetB.Thing;
                if (components == null)
                    return true;

                // 获取修理成功率
                float successChance = pawn.GetStatValue(StatDefOf.FixBrokenDownBuildingSuccessChance, true, -1);

                // 使用联机兼容的确定性随机数，确保联机同步
                // 注意：这里只掷一次骰，成败判定完全由此决定，避免原版二次掷骰导致实际失败率高于面板数值
                bool failed = MPSafeRandom.Value(pawn, "CSCJ_FixFail") > successChance;

                // ── 以下完全接管原版 initAction ──
                tookOver = true;

                // 复刻原版行为：无论成败，本次消耗的零部件照旧销毁
                components.Destroy();

                if (!failed)
                {
                    // 修理成功：走原版成功逻辑，并清除该建筑的返还记录
                    building.GetComp<CompBreakdownable>()?.Notify_Repaired();
                    GameComponent_CSCJRefundTracker.ClearRefunded(building);
                    return false;
                }

                // 修理失败：复刻原版的失败文本提示
                MoteMaker.ThrowText(
                    (pawn.DrawPos + building.DrawPos) / 2f,
                    building.Map,
                    "TextMote_FixBrokenDownBuildingFail".Translate(),
                    3.65f
                );

                // 同一栋建筑在同一轮损坏中只结算一次，防止反复修理失败无限刷材料
                if (!GameComponent_CSCJRefundTracker.TryMarkRefunded(building))
                    return false;

                // 尝试获取材料清单
                List<Thing> materialsToReturn = [];

                // 从 CostList 获取建筑的材料成本
                if (building.def?.costList != null)
                {
                    foreach (ThingDefCountClass cost in building.def.costList)
                    {
                        if (cost?.thingDef == null)
                            continue;

                        // 向下取整：不足 1 个的零头不返还
                        int returnCount = (int)(cost.count * RefundRatio);
                        if (returnCount < 1)
                            continue;

                        Thing thing = ThingMaker.MakeThing(cost.thingDef);
                        if (thing == null)
                            continue;

                        thing.stackCount = returnCount;
                        materialsToReturn.Add(thing);
                    }
                }

                if (materialsToReturn.Count == 0)
                    return false;

                // 生成返还的材料
                foreach (Thing material in materialsToReturn)
                {
                    GenSpawn.Spawn(material, pawn.Position, building.Map);
                }

                // 显示返还消息
                int totalMaterials = materialsToReturn.Sum(m => m.stackCount);
                string message = RepairFailReturnMaterialKey.Translate(pawn.LabelShortCap, totalMaterials);
                Messages.Message(message, new LookTargets(pawn), MessageTypeDefOf.NeutralEvent);

                // 返回false，阻止原始修理方法执行
                return false;
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[青的更多特性] 粗手粗脚特性补丁出错: {ex}");

                // 尚未接管时交还原版；已接管时保持接管，避免原版销毁逻辑被重复执行
                return !tookOver;
            }
        }
    }

    /// <summary>
    /// 建筑被修好时清除返还记录
    ///
    /// 为什么需要单独挂钩子：
    /// 修理作业可能由「没有该特性」的小人完成（此时上面的 Prefix 直接交还原版，不会清除记录），
    /// 若不在这里清除，这栋建筑修好后再损坏就永远无法返还了。
    /// </summary>
    [HarmonyPatch(typeof(CompBreakdownable), nameof(CompBreakdownable.Notify_Repaired))]
    [QingPatchOwner("Trait")]
    internal static class 粗手粗脚返还记录清除补丁
    {
        /// <summary>
        /// 后置补丁：建筑修复完成 → 清除该建筑的返还记录
        /// </summary>
        [HarmonyPostfix]
        public static void Postfix(CompBreakdownable __instance)
        {
            GameComponent_CSCJRefundTracker.ClearRefunded(__instance?.parent);
        }
    }
}
