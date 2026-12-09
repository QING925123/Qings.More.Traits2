using HarmonyLib;
using RimWorld;
using System.Collections.Generic;
using System.Linq;
using Verse;
using QING_Traits.CacheSystem;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    /// <summary>
    /// 肉仆双生妊娠补丁 - 肉仆特性的小人每次分娩时额外生成一个胎儿
    /// 通过拦截PregnancyUtility.ApplyBirthOutcome方法，在分娩完成后触发第二次分娩
    /// </summary>
    [HarmonyPatch(typeof(PregnancyUtility), "ApplyBirthOutcome")]
    [QingPatchOwner("Trait")]
    internal static class Patch_肉仆双生妊娠
    {
        // 使用HashSet来跟踪正在处理的分娩者，避免递归和重复触发
        // 使用Pawn的ThingID作为唯一标识
        private static readonly HashSet<string> processingPawns = [];

        #region ICacheManager 桥接实现

        /// <summary>
        /// ICacheManager 接口实现的嵌套类
        /// 让分娩处理标记接入 CacheRegistry 的统一生命周期（读档 / 开新档时清空）
        ///
        /// 本集合的 Add / Remove 本身是配对的（finally 里移除），正常流程不会残留；
        /// 接入统一清理是为了防住「极端情况下进程被中断、或 Remove 未执行」的兜底，
        /// 并让所有静态状态在同一处被枚举与观测（设置面板可见）。
        /// </summary>
        private sealed class CacheManagerImpl : QingCacheManagerBase
        {
            /// <summary>
            /// ICacheManager 单例实例（必须在嵌套类自身，供 CacheRegistry 反射发现）
            /// </summary>
            public static CacheManagerImpl Instance { get; } = new CacheManagerImpl();

            public override string CacheName => "TwinsProcessingMark";

            public override int ItemCount => processingPawns.Count;

            /// <summary>
            /// 作用域：GameState —— 标记的是本存档内正在分娩的 Pawn
            /// </summary>
            public override CacheScope Scope => CacheScope.GameState;

            /// <summary>
            /// 清理优先级：140 —— 纯处理标记
            /// </summary>
            public override int ClearPriority => 140;

            /// <summary>
            /// 状态存储型缓存：重入保护记号集合（防止同一母体被重复处理），没有命中率概念
            /// </summary>
            public override bool TracksStatistics => false;

            public override void Clear()
            {
                ClearAll();
            }
        }

        #endregion

        /// <summary>
        /// 清空分娩处理标记
        ///
        /// 由 CacheRegistry 在读档 / 开新档时调用（GameState 作用域）。
        /// </summary>
        public static void ClearAll()
        {
            processingPawns.Clear();
        }

        /// <summary>
        /// 分娩后的处理 - 如果有肉仆特性，则生成额外胎儿
        /// </summary>
        /// <param name="outcome">分娩结果可能性</param>
        /// <param name="quality">分娩质量</param>
        /// <param name="ritual">仪式实例</param>
        /// <param name="genes">基因列表</param>
        /// <param name="geneticMother">基因母亲</param>
        /// <param name="birtherThing">分娩者（可能是代孕母亲）</param>
        /// <param name="father">父亲</param>
        /// <param name="doctor">医生</param>
        /// <param name="lordJobRitual">仪式任务</param>
        /// <param name="assignments">角色分配</param>
        [HarmonyPostfix]
        public static void Postfix(
            RitualOutcomePossibility outcome,
            float quality,
            Precept_Ritual ritual,
            List<GeneDef> genes,
            Pawn geneticMother,
            Thing birtherThing,
            Pawn father = null,
            Pawn doctor = null,
            LordJob_Ritual lordJobRitual = null,
            RitualRoleAssignments assignments = null)
        {
            // 检查分娩者是否有效
            if (birtherThing is not Pawn birther)
                return;

            // 检查是否有肉仆特性 - 使用安全查找方式（肉仆特性依赖Biotech DLC）
            if (birther?.story?.traits?.HasTrait(DefDatabase<TraitDef>.GetNamedSilentFail("QING_RP")) != true)
                return;

            // 获取分娩者的唯一标识
            string pawnId = birther.ThingID;

            // 检查是否已经在处理中（防止递归和重复触发）
            if (processingPawns.Contains(pawnId))
            {
                LogUtil.Message($"肉仆双生妊娠 - {birther.LabelShort} 已经在处理中，跳过");
                return;
            }

            try
            {
                // 标记为处理中
                processingPawns.Add(pawnId);

                LogUtil.Message($"肉仆双生妊娠触发 - {birther.LabelShort} 正在生下额外的胎儿");

                // 获取当前孩子数量，用于验证
                int childCountBefore = geneticMother.relations.Children.Count();

                // 直接执行第二次分娩（不使用延迟执行，避免时序问题）
                // 再次调用ApplyBirthOutcome生成第二个孩子
                //
                // 【注意：递归会让同方法上的其他 Postfix 再执行一遍】
                // 本方法所在的 ApplyBirthOutcome 还挂着两个 Postfix：
                //   · Qing_TraitInheritance_Patch（特性遗传）→ 第二胎同样会遗传，属预期行为
                //   · NodePatch_Birth（Birth 事件节点）→ 同一母体会被触发两次
                // 第二个依赖 Qing_EventTriggerCenter 的冷却检查（EventTriggerCenter_事件触发中心.cs）
                // 兜住第二次触发；若某事件节点的 cooldownTicks 配成 0 且无全局兜底，Birth 会双触发。
                // 因此这里刻意不做额外去重：去重会把「冷却机制」变成「静默丢弃」，反而更难排查。
                PregnancyUtility.ApplyBirthOutcome(
                    outcome,
                    quality,
                    ritual,
                    genes,
                    geneticMother,
                    birtherThing,
                    father,
                    doctor,
                    lordJobRitual,
                    assignments
                );

                // 验证第二个孩子是否成功生成
                int childCountAfter = geneticMother.relations.Children.Count();
                if (childCountAfter > childCountBefore)
                {
                    Pawn secondChild = geneticMother.relations.Children.LastOrDefault();
                    if (secondChild != null)
                    {
                        LogUtil.Message($"肉仆双生妊娠成功 - 第二个孩子 {secondChild.LabelShort} 出生，母亲 {geneticMother.LabelShort} 现在有 {childCountAfter} 个孩子");
                    }
                }
                else
                {
                    LogUtil.Warning($"肉仆双生妊娠 - 未能检测到第二个孩子出生");
                }
            }
            catch (System.Exception ex)
            {
                LogUtil.Error($"肉仆双生妊娠处理出错: {ex}");
            }
            finally
            {
                // 移除处理标记
                processingPawns.Remove(pawnId);
            }
        }
    }
}
