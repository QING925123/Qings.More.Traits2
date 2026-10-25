using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace QING_Traits.TraitPool
{
    /// <summary>
    /// 成长时刻（儿童 7/10/13 岁与 18 岁生日）的特性过滤。
    /// </summary>
    /// <remarks>
    /// 为什么需要它：原版成长时刻走的是 PawnGenerator.GenerateTraitsFor，
    /// 候选权重直接取 TraitDef.degreeDatas[].commonality 的原版值，
    /// **完全不看本 Mod 设置里的刷新率**。所以「把刷新率调成 0」对成长列表毫无作用，
    /// 玩家只能看着「帝国通缉犯」「血腥宽恕」这类需要人生履历才成立的特性
    /// 出现在十岁小孩的三选一里，出戏感极强。
    ///
    /// 解法：给这类特性打上「阅历」标签（QING_TraitTag_Experience），
    /// 在成长时刻的候选生成之后把它们剔掉，并从剩余池里补足数量，
    /// 保证「三选一」还是三个选项，只是不再出戏。
    ///
    /// 全链路都是打标签驱动 —— 想调整只需要改标签的 traitDefNames，
    /// 不需要碰任何 C#；玩家也可以在设置里一键关掉这个过滤。
    /// </remarks>
    public static class GrowthMomentTraitFilter
    {
        /// <summary>「阅历」标签的 defName（对应 Qing_TraitTagDefs.xml 里的 QING_TraitTag_Experience）。</summary>
        public const string ExperienceTagDefName = "QING_TraitTag_Experience";

        /// <summary>补抽特性的最大轮数（防御性上限，防止池里几乎全是阅历标签时死循环）。</summary>
        private const int MaxRefillRounds = 20;

        /// <summary>每轮多抽几个的冗余量 —— 抽 3 个补 1 个，多抽 2 个能显著减少轮数。</summary>
        private const int RefillSafetyMargin = 2;

        /// <summary>
        /// 过滤总开关。默认开；玩家在「设置 → 其他」里可以关掉。
        /// </summary>
        public static bool Enabled => Qing_Mod.Settings?.ExcludeExperienceTraitsFromGrowth ?? true;

        /// <summary>
        /// 判断一个特性是否属于「阅历」标签（需要人生经历才成立、儿童不该拥有）。
        /// </summary>
        /// <remarks>
        /// 走 TraitPoolRegistry 的运行时索引，兼容三条打标通路：
        /// XML 里的 TraitPoolTagsExtension、QING_TraitTagDef.traitDefNames、玩家自定义标签。
        /// 索引未构建时会自动构建，所以这里不需要关心初始化时机。
        /// </remarks>
        public static bool IsExperienceTrait(TraitDef def)
        {
            if (def == null)
            {
                return false;
            }

            HashSet<string> tags = TraitPoolRegistry.GetTagsFor(def);
            return tags != null && tags.Count > 0 && tags.Contains(ExperienceTagDefName);
        }

        /// <summary>
        /// 过滤成长时刻信件的候选列表：剔除「阅历」特性，并把数量补回到原定值。
        /// </summary>
        /// <remarks>
        /// 必须在原版 TrySetChoices 跑完之后调用（Postfix），
        /// 因为候选列表是那一步才生成的。
        /// 即便剔除失败也不该让成长流程崩掉 —— 整个方法包在 try-catch 里，
        /// 最差结果是「过滤没生效」，而不是「儿童无法长大」。
        /// </remarks>
        public static void FilterChoices(ChoiceLetter_GrowthMoment letter)
        {
            if (!Enabled || letter == null || letter.pawn == null)
            {
                return;
            }

            try
            {
                List<Trait> choices = letter.traitChoices;
                if (choices == null || choices.Count == 0)
                {
                    // 原版在「已经选过了 / 小人已销毁」时会提前 return，此时 List 为空
                    return;
                }

                int removed = choices.RemoveAll(t => t != null && IsExperienceTrait(t.def));
                if (removed <= 0)
                {
                    return;
                }

                // traitChoiceCount 可能被原版临时减 1（noTraitOptionShown 分支），
                // 以它为准补足，才不会把界面搞成「三个候选但只有两个选项」
                int target = Math.Max(0, letter.traitChoiceCount);
                if (choices.Count < target)
                {
                    RefillTraits(letter.pawn, choices, target);
                }
            }
            catch (Exception e)
            {
                LogUtil.Warning($"[QING_Traits] 成长时刻特性过滤异常：{e.Message}\n{e.StackTrace}");
            }
        }

        /// <summary>
        /// 从原版特性池里补抽候选，跳过「阅历」标签与已存在的特性。
        /// </summary>
        /// <remarks>
        /// 补抽仍然调用原版 PawnGenerator.GenerateTraitsFor(..., growthMomentTrait: true)，
        /// 这样权重、冲突判定、年龄门槛等规则全部沿用原版，不重新发明一套。
        /// 多抽 RefillSafetyMargin 个是为了抵消「抽出来又全是阅历标签」的浪费，
        /// 同时用 MaxRefillRounds 兜底，绝不无限循环。
        /// </remarks>
        private static void RefillTraits(Pawn pawn, List<Trait> list, int target)
        {
            for (int round = 0; round < MaxRefillRounds && list.Count < target; round++)
            {
                int need = target - list.Count + RefillSafetyMargin;

                List<Trait> extra;
                try
                {
                    extra = PawnGenerator.GenerateTraitsFor(pawn, need, null, growthMomentTrait: true);
                }
                catch (Exception e)
                {
                    LogUtil.Warning($"[QING_Traits] 成长时刻补抽特性异常：{e.Message}");
                    return;
                }

                if (extra == null || extra.Count == 0)
                {
                    return;
                }

                bool added = false;
                for (int i = 0; i < extra.Count && list.Count < target; i++)
                {
                    Trait candidate = extra[i];
                    if (candidate?.def == null || IsExperienceTrait(candidate.def))
                    {
                        continue;
                    }

                    // 同一 TraitDef 不能在候选里出现两次（原版也是一 Def 一 Trait）
                    bool duplicated = false;
                    for (int j = 0; j < list.Count; j++)
                    {
                        if (list[j]?.def == candidate.def)
                        {
                            duplicated = true;
                            break;
                        }
                    }

                    if (duplicated)
                    {
                        continue;
                    }

                    list.Add(candidate);
                    added = true;
                }

                if (!added)
                {
                    // 这轮一个都没补上，说明池里可用的已经抽干净了，再抽也是白费
                    return;
                }
            }
        }
    }

    /// <summary>
    /// 成长时刻候选生成后的过滤钩子。
    /// </summary>
    /// <remarks>
    /// 目标方法 TrySetChoices 是 private —— Harmony 用字符串名匹配即可，不需要反身取 MethodInfo。
    /// 该方法当前未被本项目的任何补丁占用（已做占用体检），所以这里独立挂钩不会冲突。
    /// 注意不要把过滤逻辑挂到 PawnGenerator.GenerateTraitsFor 上：
    /// 那个方法还被 PatchManager_Trait 的特性数量重分配逻辑调用，
    /// 在那里过滤会把手动配置的特性数量一起打乱。
    /// </remarks>
    [HarmonyPatch(typeof(ChoiceLetter_GrowthMoment), "TrySetChoices")]
    [QING_Traits.PatchSystem.QingPatchOwner("Trait")]
    public static class Patch_GrowthMoment_TrySetChoices
    {
        [HarmonyPostfix]
        public static void Postfix(ChoiceLetter_GrowthMoment __instance)
        {
            GrowthMomentTraitFilter.FilterChoices(__instance);
        }
    }
}
