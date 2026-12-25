using RimWorld;
using Verse;

namespace QING_Traits.TraitPool
{
    /// <summary>
    /// 角色适配闸门档位
    ///
    /// 池系统里最容易出事故的地方就是「这个特性能不能给这个角色」。
    /// 过去不同道具各写一套：突变剂只查「已有 + 冲突」，事件查 8 条，
    /// 结果同样是随机给特性，不同入口的严谨程度不一样。
    /// 现在统一成三档显式选择，调用方必须自己决定要多严。
    /// </summary>
    public enum TraitFitMode
    {
        /// <summary>
        /// 最宽松：只排除「已拥有同一特性」与「与现有特性冲突」。
        /// 适合玩家明确知情并主动使用的道具（突变剂这类）
        /// </summary>
        None = 0,

        /// <summary>
        /// 中档：额外排除 kindDef 禁用、工作类型/工作标签冲突、强制热情被禁用。
        /// 适合随机事件奖励
        /// </summary>
        Minimal = 1,

        /// <summary>
        /// 最严：再加上背景故事（童年/成年）禁用该特性。
        /// 相当于原版生成角色时的完整校验，推荐用于「新角色生成」类场景
        /// </summary>
        Full = 2,
    }

    /// <summary>
    /// 角色适配闸门 —— 判断某特性能否给某角色。
    ///
    /// 判定顺序与 Qing_EventTraitChoicesHelper.IsTraitAllowedForPawn 保持一致，
    /// 保证「池抽取」与「既有事件抽取」不会对同一个角色给出互相矛盾的答案。
    /// </summary>
    internal static class TraitPoolPawnFit
    {
        /// <summary>
        /// 判断特性能否给该角色。
        /// </summary>
        /// <param name="pawn">目标角色</param>
        /// <param name="def">特性定义</param>
        /// <param name="degree">要赋予的等级</param>
        /// <param name="mode">闸门档位</param>
        public static bool IsAllowed(Pawn pawn, TraitDef def, int degree, TraitFitMode mode)
        {
            if (pawn?.story?.traits == null || def == null)
            {
                return false;
            }

            TraitSet traits = pawn.story.traits;

            // ── 第一档：任何模式都要查的两条 ──

            // 1. 已拥有同一 Def（原版特性不分等级共享一个 Def，再给一次会叠出怪状态）
            if (traits.HasTrait(def))
            {
                return false;
            }

            // 2. 与现有特性冲突
            if (traits.allTraits != null)
            {
                for (int i = 0; i < traits.allTraits.Count; i++)
                {
                    Trait existing = traits.allTraits[i];
                    if (existing?.def == null)
                    {
                        continue;
                    }

                    if (existing.def == def || def.ConflictsWith(existing.def))
                    {
                        return false;
                    }
                }
            }

            if (mode == TraitFitMode.None)
            {
                return true;
            }

            // ── 第二档：职业与工作相关 ──

            PawnKindDef kind = pawn.kindDef;

            // 3. kindDef 显式禁用的特性
            if (kind?.disallowedTraits != null && kind.disallowedTraits.Contains(def))
            {
                return false;
            }

            // 4. 特性禁用的工作标签 与 kindDef 必需工作标签冲突
            WorkTags kindRequired = kind?.requiredWorkTags ?? WorkTags.None;
            if (kindRequired != WorkTags.None && (def.disabledWorkTags & kindRequired) != WorkTags.None)
            {
                return false;
            }

            // 5. 特性要求的工作类型被角色禁用
            if (def.requiredWorkTypes != null && def.requiredWorkTypes.Count > 0 &&
                pawn.OneOfWorkTypesIsDisabled(def.requiredWorkTypes))
            {
                return false;
            }

            // 6. 特性的必需工作标签被角色禁用
            if (def.requiredWorkTags != WorkTags.None && pawn.WorkTagIsDisabled(def.requiredWorkTags))
            {
                return false;
            }

            // 7. 强制热情对应的技能被禁用
            if (def.forcedPassions != null && pawn.workSettings != null && pawn.story != null)
            {
                WorkTags disabledTags = pawn.story.DisabledWorkTagsBackstoryAndTraits;
                System.Collections.Generic.List<WorkTypeDef> disabledTypes = pawn.GetDisabledWorkTypes(true);

                for (int i = 0; i < def.forcedPassions.Count; i++)
                {
                    SkillDef skill = def.forcedPassions[i];
                    if (skill != null && skill.IsDisabled(disabledTags, disabledTypes))
                    {
                        return false;
                    }
                }
            }

            if (mode == TraitFitMode.Minimal)
            {
                return true;
            }

            // ── 第三档：背景故事 ──
            // 原版语义：童年允许 或 成年允许 即允许；两者都明确禁用才排除
            bool childhoodAllows = pawn.story.Childhood == null ||
                                   !pawn.story.Childhood.DisallowsTrait(def, degree);
            bool adulthoodAllows = pawn.story.Adulthood != null &&
                                   !pawn.story.Adulthood.DisallowsTrait(def, degree);

            return childhoodAllows || adulthoodAllows;
        }

        /// <summary>
        /// 便捷重载：按 Trait 实例判定（从它的 Degree 取等级）。
        /// </summary>
        public static bool IsAllowed(Pawn pawn, Trait trait, TraitFitMode mode)
        {
            return trait?.def != null && IsAllowed(pawn, trait.def, trait.Degree, mode);
        }
    }
}
