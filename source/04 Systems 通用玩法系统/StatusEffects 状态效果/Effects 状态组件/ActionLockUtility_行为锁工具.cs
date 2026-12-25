using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace QING_Traits
{
    // ====================================================================
    //  行为锁工具类
    //  用途：统一判定"角色正在做某事 → 玩家不能对其下某指令"。
    //        目前实现：进食期间禁止征召（配置来源：ModExtension_QING_ActionLock）。
    //  调用方：Patch_行为锁_征召.cs
    //  说明：判定顺序为"特性 → 配置条目 → 行为"，把最便宜的检查放在最前面，
    //        绝大多数角色会在特性检查阶段被排除，避免每帧产生额外开销。
    // ====================================================================

    /// <summary>
    /// 行为锁判定与文案工具。
    /// </summary>
    internal static class ActionLockUtility
    {
        /// <summary>默认的"进食期间无法征召"提示文案 key</summary>
        public const string 默认进食禁征召Key = "QING_ActionLock_EatingDraftDisabled";

        /// <summary>
        /// 吃尸体类工作（Odyssey 的食人拼盘）的 defName。
        /// 用字符串比较而不是引用 JobDefOf / 类型，避免在未安装对应 DLC 时出现依赖问题。
        /// </summary>
        private const string 食人拼盘工作DefName = "EatAtCannibalPlatter";

        /// <summary>
        /// 主入口：判断该角色当前是否"因进食而被禁止征召"。
        /// 命中时通过 out 参数返回配置条目与来源特性，供调用方生成提示文案。
        /// </summary>
        /// <param name="pawn">待检查的角色</param>
        /// <param name="entry">命中的行为锁配置；未命中为 null</param>
        /// <param name="sourceTrait">提供该行为锁的特性定义；未命中为 null</param>
        /// <returns>应当禁止征召时返回 true</returns>
        public static bool TryGetDraftBlockWhileEating(Pawn pawn, out QingActionLockEntry entry, out TraitDef sourceTrait)
        {
            entry = null;
            sourceTrait = null;

            // === 第 0 层防御：派系限定 ===
            // 本机制只对玩家自己的角色生效；敌人 / 中立 / 访客 / 野生动物一律放行，
            // 避免 AI 决策受到影响而出现卡死或行为异常。
            if (pawn == null || pawn.Faction != Faction.OfPlayer)
            {
                return false;
            }

            // === 第 1 层：特性检查（拿到行为锁扩展） ===
            ModExtension_QING_ActionLock extension = FindActionLockExtension(pawn, out sourceTrait);
            if (extension == null)
            {
                return false;
            }

            // === 第 2 层：配置条目匹配（该特性是否锁了"进食 → 征召"） ===
            if (!extension.TryGetEntry(QingActionLockTarget.Eating, QingActionLockType.DraftBlock, out entry) || entry == null)
            {
                return false;
            }

            // === 第 3 层：行为检查（是否正在进食，按条目设置决定严格程度） ===
            if (!IsEating(pawn, entry.foodOnly))
            {
                entry = null;
                return false;
            }

            return true;
        }

        /// <summary>
        /// 判断角色当前是否处于"进食行为"中。
        /// 只要当前工作是进食工作（JobDriver_Ingest / 食人拼盘等实现 IEatingDriver），
        /// 从取餐到吃完的整段过程都算，符合"吃饭这个行为和吃饭中"都要拦的需求。
        /// </summary>
        /// <param name="pawn">待检查的角色</param>
        /// <param name="foodOnly">true = 只认正经吃饭（排除嗑药 / 吃尸体 / 输血包等）</param>
        public static bool IsEating(Pawn pawn, bool foodOnly)
        {
            if (pawn == null)
            {
                return false;
            }

            Pawn_JobTracker jobTracker = pawn.jobs;
            if (jobTracker == null || jobTracker.curDriver == null)
            {
                return false;
            }

            // 用原版接口识别进食工作：JobDriver_Ingest 与 JobDriver_EatAtCannibalPlatter 都实现了它，
            // 以后新增的进食类工作也会自动被覆盖，不必逐个枚举工作类型。
            if (!(jobTracker.curDriver is IEatingDriver))
            {
                return false;
            }

            // 严格模式之外（foodOnly == false）不做任何过滤，只要有进食工作就算
            if (!foodOnly)
            {
                return true;
            }

            Job currentJob = jobTracker.curJob;
            if (currentJob == null || currentJob.def == null)
            {
                return false;
            }

            // —— 例外 1：吃尸体（Odyssey 食人拼盘）不算正经吃饭 ——
            if (currentJob.def.defName == 食人拼盘工作DefName)
            {
                return false;
            }

            // 进食工作的目标 A 就是食物来源（原版 JobDriver_Ingest.IngestibleSource）
            Thing foodSource = currentJob.GetTarget(TargetIndex.A).Thing;
            if (foodSource == null)
            {
                return false;
            }

            // —— 例外 2：直接吃尸体 ——
            if (foodSource is Corpse)
            {
                return false;
            }

            // —— 例外 3：营养膏机属于正经吃饭，直接放行 ——
            if (foodSource is Building_NutrientPasteDispenser)
            {
                return true;
            }

            if (foodSource.def == null)
            {
                return false;
            }

            // —— 例外 4：没有营养的摄取物（输血包、部分 mod 物品）不算吃饭 ——
            if (!foodSource.def.IsNutritionGivingIngestible)
            {
                return false;
            }

            // —— 例外 5：药物（成瘾品 / 娱乐性药物）不算吃饭 ——
            if (foodSource.def.IsDrug)
            {
                return false;
            }

            return true;
        }

        /// <summary>
        /// 生成"因进食而无法征召"的提示文案。
        /// 文案 key 可由 ModExtension 的 messageKey 覆盖，默认使用
        /// QING_ActionLock_EatingDraftDisabled。
        /// </summary>
        public static string BuildDraftBlockedReason(Pawn pawn, QingActionLockEntry entry)
        {
            string key = (entry != null && !entry.messageKey.NullOrEmpty())
                ? entry.messageKey
                : 默认进食禁征召Key;

            string pawnLabel = (pawn != null && !pawn.LabelShort.NullOrEmpty())
                ? pawn.LabelShort
                : "???";

            // 文案形如 "{0} 正在进食，无法被征召。"
            return key.Translate(pawnLabel);
        }

        /// <summary>
        /// 在角色的所有特性里寻找第一个带行为锁扩展的特性。
        /// </summary>
        /// <param name="pawn">待检查的角色</param>
        /// <param name="sourceTrait">命中的特性定义；未命中为 null</param>
        private static ModExtension_QING_ActionLock FindActionLockExtension(Pawn pawn, out TraitDef sourceTrait)
        {
            sourceTrait = null;

            TraitSet traitSet = pawn.story?.traits;
            List<Trait> allTraits = traitSet?.allTraits;
            if (allTraits == null)
            {
                return null; // 没有特性系统（例如机械体 / 动物）直接放行
            }

            for (int i = 0; i < allTraits.Count; i++)
            {
                Trait trait = allTraits[i];
                if (trait == null || trait.Suppressed || trait.def == null)
                {
                    continue; // 空特性跳过
                }

                ModExtension_QING_ActionLock extension =
                    trait.def.GetModExtension<ModExtension_QING_ActionLock>();

                if (extension != null)
                {
                    sourceTrait = trait.def;
                    return extension;
                }
            }

            return null;
        }
    }
}
