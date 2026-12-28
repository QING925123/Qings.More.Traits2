using System.Collections.Generic;
using System.Linq;
using RimWorld;
using QING_Traits.TraitPool;
using Verse;

namespace QING_Traits.EventSystem
{
    /// <summary>
    /// 事件特性候选生成器（Qing_EventTraitChoicesHelper）
    ///
    /// 【职责】
    /// 为"特性三选一"事件弹窗抽取候选特性列表。
    /// 抽取规则（遵循策划确认的语义）：
    ///   1. 候选范围：全游戏特性（TraitDef 全部，含原版 + QING 特性）
    ///      （可通过 onlyQINGTraits=true 限定 QING_ 前缀）
    ///   2. 过滤条件：commonality 权重 &gt; 0（即该特性处于启用状态）、
    ///      完整合法性校验（IsTraitAllowedForPawn，参考 VSIE TraitIsAllowed）：
    ///      目标未拥有、与现有特性不冲突、kindDef 禁用、工作标签/工作类型冲突、
    ///      强制热情被禁用、背景故事禁用
    ///   3. 抽取方式：按 commonality 权重随机抽取（高级特性权重低，天然"依据几率出现"），
    ///      不重复抽取，直到数量满足或候选耗尽
    /// </summary>
    internal static class Qing_EventTraitChoicesHelper
    {
        internal static string SlotKey(QING_EventDef def, int index) => def.defName + "/" + index;

        // 保留空位。标签被删除时恢复该位的动态默认值，关闭的标签不参与定向抽取。
        internal static string[] ResolveSlots(QING_EventDef def, string context)
        {
            string[] slots = new string[def.traitChoicesCount];
            bool specific = !context.NullOrEmpty() && def.choiceTagRules.Any(r => r?.context == context);
            int index = 0;
            foreach (var rule in def.choiceTagRules)
            {
                if (rule == null || (specific ? rule.context != context : !rule.context.NullOrEmpty())) continue;
                for (int i = 0; i < rule.count && index < slots.Length; i++)
                    slots[index++] = rule.tag;
            }
            var overrides = Qing_Mod.Settings?.EventTagSlots;
            for (int i = 0; i < slots.Length; i++)
            {
                if (overrides != null && overrides.TryGetValue(SlotKey(def, i), out string tag)
                    && !tag.NullOrEmpty() && TraitPoolRegistry.GetTagDef(tag) != null)
                    slots[i] = tag;
            }
            return slots;
        }

        internal static List<Trait> DrawTagged(Pawn pawn, QING_EventDef def, string context)
        {
            if (def.traitChoicesCount <= 0) return [];
            string[] slots = ResolveSlots(def, context);
            Trait[] picks = new Trait[slots.Length];
            HashSet<TraitDef> used = [];
            HashSet<string> tags = [];
            string seed = "EventTraitChoice_" + def.defName + "_";
            // 每次只取一项，排除已选 Def 的全部 degree。沿用来源池、角色适配和玩家权重。
            bool Take(int index, string phase, System.Predicate<TraitPoolEntry> matches)
            {
                var drawn = TraitPoolQuery.DrawTraits(pawn, def.choiceTraitPoolKey, 1, def.choiceFitMode,
                    seed + phase + index, extraFilter: e => !used.Contains(e.def) && matches(e));
                if (drawn.Count == 0) return false;
                used.Add(drawn[0].def);
                picks[index] = drawn[0];
                return true;
            }

            for (int i = 0; i < slots.Length; i++)
            {
                string tag = slots[i];
                if (tag.NullOrEmpty() || !TraitPoolUtility.IsPoolEnabled(TraitPoolUtility.MakeTagPoolKey(tag))) continue;
                tags.Add(tag);
                Take(i, "slot", e => TraitPoolRegistry.GetTagsFor(e.def).Contains(tag));
            }
            // 补回原空位，避免前一位空缺导致后续指定标签错位。
            bool hasTagged = tags.Count > 0;
            for (int i = 0; i < picks.Length; i++)
            {
                if (picks[i] != null) continue;
                if (hasTagged)
                {
                    hasTagged = Take(i, "union", e => TraitPoolRegistry.GetTagsFor(e.def).Overlaps(tags));
                    if (hasTagged) continue;
                }
                if (!Take(i, "base", _ => true)) break;
            }
            return [.. picks.Where(t => t != null)];
        }

        /// <summary>
        /// 生成候选特性列表
        /// </summary>
        /// <param name="pawn">目标小人（候选过滤基准）</param>
        /// <param name="count">期望候选数量</param>
        /// <param name="onlyQINGTraits">true=只抽 QING_ 前缀特性；false=全游戏特性</param>
        /// <param name="traitPool">可选特性白名单；null/空 = 不限制</param>
        /// <returns>候选特性列表（可能少于 count，极端情况为空）</returns>
        public static List<Trait> GenerateCandidates(Pawn pawn, int count, bool onlyQINGTraits, List<TraitDef> traitPool = null)
        {
            if (pawn?.story?.traits == null || count <= 0) return [];

            bool usePool = traitPool != null && traitPool.Count > 0;

            // ---- 1. 收集所有合法候选（全特性 × 全部 degree） ----
            var pool = new List<Trait>();
            foreach (var traitDef in DefDatabase<TraitDef>.AllDefsListForReading)
            {
                // 候选范围过滤：白名单优先，其次 QING 前缀
                if (usePool)
                {
                    if (!traitPool.Contains(traitDef)) continue;
                }
                else if (onlyQINGTraits && !traitDef.defName.StartsWith("QING_"))
                {
                    continue;
                }

                // 遍历该特性的所有 degree，逐 degree 做完整合法性校验
                foreach (var degreeData in traitDef.degreeDatas)
                {
                    if (GetCommonality(traitDef, degreeData) <= 0f) continue;
                    if (!IsTraitAllowedForPawn(pawn, traitDef, degreeData.degree)) continue;
                    pool.Add(new Trait(traitDef, degreeData.degree));
                }
            }

            if (pool.Count == 0) return [];

            // ---- 2. 按 commonality 权重不重复抽取 count 个 ----
            var result = new List<Trait>();
            int toTake = count < pool.Count ? count : pool.Count;
            for (int i = 0; i < toTake; i++)
            {
                // 确定性权重随机（联机同步），同一 pawn 同一 tick 下上下文不同保证结果不同
                var chosen = MPSafeRandom.SelectFromListByWeight(
                    pool, t => GetWeight(t), pawn, "EventTraitChoice_" + i);
                if (chosen == null) break;
                pool.Remove(chosen);
                result.Add(chosen);
            }

            return result;
        }

        /// <summary>
        /// 从特性池生成候选（推荐入口）。
        /// </summary>
        /// <remarks>
        /// 与旧 GenerateCandidates 的区别只说一件事：筛选主体从「这里的硬编码」搬到了池定义里。
        /// 池负责 Def 级筛选（前缀 / 标签 / 稀有度 / commonality / 黑白名单，可在 XML 里组合），
        /// 这里只负责把它和「具体小人能不能拿」这两层拼起来：
        /// <paramref name="fitMode"/> 控制 Pawn 级闸门的严格程度，
        /// TraitFitMode.Full 与旧的 IsTraitAllowedForPawn 八条校验等价。
        /// 抽取权重仍是玩家设置里的刷新率（commonality），与旧路径同源。
        /// </remarks>
        /// <param name="pawn">目标小人（候选适配基准）</param>
        /// <param name="count">期望候选数量</param>
        /// <param name="poolKey">特性池 key；留空或池不存在时返回空列表</param>
        /// <param name="fitMode">Pawn 适配闸门档位</param>
        /// <returns>候选特性列表（可能少于 count，极端情况为空）</returns>
        public static List<Trait> GenerateCandidatesFromPool(
            Pawn pawn, int count, string poolKey, TraitPool.TraitFitMode fitMode)
        {
            if (pawn?.story?.traits == null || count <= 0 || poolKey.NullOrEmpty())
            {
                return [];
            }

            return TraitPool.TraitPoolQuery.DrawTraits(pawn, poolKey, count, fitMode, "EventTraitChoice");
        }

        /// <summary>
        /// 完整特性合法性校验（参考 VSIE 的 TraitIsAllowed）
        ///
        /// 检查项：
        ///   1. 目标未拥有该特性
        ///   2. kindDef 未禁用该特性（如袭击者不能有某些特性）
        ///   3. 该特性禁用的工作标签不包含 kindDef 必需工作标签
        ///   4. 与目标现有特性不冲突
        ///   5. 特性要求的工作类型未被目标禁用
        ///   6. 特性的必需工作标签未被目标禁用
        ///   7. 特性的强制热情技能未被目标禁用
        ///   8. 背景故事（童年/成年）未禁用该特性的该 degree
        /// </summary>
        /// <param name="pawn">目标小人</param>
        /// <param name="traitDef">候选特性 Def</param>
        /// <param name="degree">候选特性的 degree</param>
        /// <returns>是否允许该特性给到该小人</returns>
        public static bool IsTraitAllowedForPawn(Pawn pawn, TraitDef traitDef, int degree)
        {
            if (pawn?.story?.traits == null || traitDef == null) return false;

            // 1. 已有该特性（同 Def 任意 degree 都算已拥有）
            if (pawn.story.traits.HasTrait(traitDef)) return false;

            // 2. kindDef 禁用的特性
            if (pawn.kindDef != null && pawn.kindDef.disallowedTraits != null &&
                pawn.kindDef.disallowedTraits.Contains(traitDef)) return false;

            // 3. 特性禁用工作标签 与 kindDef 必需工作标签冲突
            if (pawn.kindDef != null && pawn.kindDef.requiredWorkTags != WorkTags.None &&
                (traitDef.disabledWorkTags & pawn.kindDef.requiredWorkTags) != WorkTags.None) return false;

            // 4. 与现有特性冲突
            foreach (var existing in pawn.story.traits.allTraits)
            {
                if (existing.def != null && traitDef.ConflictsWith(existing.def)) return false;
            }

            // 5. 特性要求的工作类型被禁用
            if (traitDef.requiredWorkTypes != null && pawn.OneOfWorkTypesIsDisabled(traitDef.requiredWorkTypes)) return false;

            // 6. 特性的必需工作标签被禁用
            if (pawn.WorkTagIsDisabled(traitDef.requiredWorkTags)) return false;

            // 7. 强制热情技能被禁用
            if (traitDef.forcedPassions != null && pawn.workSettings != null)
            {
                foreach (var passion in traitDef.forcedPassions)
                {
                    if (passion.IsDisabled(pawn.story.DisabledWorkTagsBackstoryAndTraits, pawn.GetDisabledWorkTypes(true)))
                    {
                        return false;
                    }
                }
            }

            // 8. 背景故事禁用（VSIE 逻辑：童年允许 或 成年允许 即允许）
            bool childhoodAllows = pawn.story.Childhood == null || !pawn.story.Childhood.DisallowsTrait(traitDef, degree);
            bool adulthoodAllows = pawn.story.Adulthood != null && !pawn.story.Adulthood.DisallowsTrait(traitDef, degree);
            if (!childhoodAllows && !adulthoodAllows) return false;

            return true;
        }

        /// <summary>
        /// 获取特性 degree 的 commonality 权重（优先读玩家设置，fallback 原版值）
        /// </summary>
        private static float GetWeight(Trait trait)
        {
            if (trait?.def == null) return 0f;
            var degreeData = trait.def.degreeDatas.FirstOrDefault(d => d.degree == trait.Degree);
            if (degreeData == null) return 0f;
            return GetCommonality(trait.def, degreeData);
        }

        /// <summary>
        /// 从设置系统读取 commonality（统一入口，含 fallback）
        /// </summary>
        private static float GetCommonality(TraitDef def, TraitDegreeData degreeData)
        {
            return Qing_Mod.Settings.GetCommonality(def, degreeData);
        }
    }
}
