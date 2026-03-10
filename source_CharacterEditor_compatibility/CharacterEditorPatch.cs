using System;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
// using CharacterEditor; // internal 类，通过反射访问
using QING_Traits;

namespace QING_Traits_CE
{
    /// <summary>
    /// Character Editor 兼容性补丁
    /// 确保通过 Character Editor 添加/移除特性时，所有相关的扩展系统都能正确处理
    /// 包括：技能绑定(TraitAbilityExtension)、健康状态绑定(TraitHediffExtension)
    /// </summary>
    [StaticConstructorOnStartup]
    public static class CharacterEditorPatch
    {
        /// <summary>
        /// 静态构造函数，在启动时应用 Harmony 补丁
        /// </summary>
        static CharacterEditorPatch()
        {
            var harmony = new Harmony("QING.Traits.CharacterEditorPatch");

            try
            {
                // 获取 CharacterEditor.TraitTool 类型
                Type traitToolType = AccessTools.TypeByName("CharacterEditor.TraitTool");
                if (traitToolType != null)
                {
                    // 1. 修补 AddTrait 方法（后置补丁）
                    var addTraitOriginal = AccessTools.Method(traitToolType, "AddTrait");
                    if (addTraitOriginal != null)
                    {
                        harmony.Patch(addTraitOriginal, postfix: new HarmonyMethod(typeof(CharacterEditorPatch), nameof(AddTrait_Postfix)));
                        Log.Message("[QING] Character Editor 'AddTrait' full compatibility patch applied.");
                    }

                    // 2. 修补 RemoveTrait 方法（前置补丁）
                    var removeTraitOriginal = AccessTools.Method(traitToolType, "RemoveTrait");
                    if (removeTraitOriginal != null)
                    {
                        harmony.Patch(removeTraitOriginal, prefix: new HarmonyMethod(typeof(CharacterEditorPatch), nameof(RemoveTrait_Prefix)));
                        Log.Message("[QING] Character Editor 'RemoveTrait' full compatibility patch applied.");
                    }
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING] Failed to patch Character Editor: {ex}");
            }
        }

        /// <summary>
        /// AddTrait 后置补丁
        /// 在 Character Editor 添加特性后执行，处理所有相关的绑定逻辑
        /// </summary>
        /// <param name="pawn">目标角色</param>
        /// <param name="traitDef">添加的特性定义</param>
        /// <param name="degreeData">特性等级数据</param>
        /// <param name="oldTraitToReplace">被替换的旧特性（如果有）</param>
        public static void AddTrait_Postfix(Pawn pawn, TraitDef traitDef, TraitDegreeData degreeData, Trait oldTraitToReplace)
        {
            if (pawn == null) return;

            // ========== 1. 处理替换与移除逻辑 ==========
            if (oldTraitToReplace != null)
            {
                // 1.1 技能解绑（TraitAbilityExtension）
                TraitAbilityUtility.OnTraitRemoved(pawn, oldTraitToReplace);

                // 1.2 健康状态解绑（TraitHediffExtension - 新框架）
                TraitHediffUtility.OnTraitRemoved(pawn, oldTraitToReplace);

                // 1.3 移除旧特性的强制热情
                RemoveForcedPassions(pawn, oldTraitToReplace);
            }

            // ========== 2. 处理添加逻辑 ==========
            if (pawn.story?.traits?.allTraits != null)
            {
                // 找到新添加的特性实例
                int targetDegree = degreeData?.degree ?? (traitDef?.degreeDatas?.FirstOrDefault()?.degree ?? 0);
                Trait newTrait = pawn.story.traits.allTraits.FirstOrDefault(t => t.def == traitDef && t.Degree == targetDegree);

                if (newTrait != null)
                {
                    // 2.1 技能绑定（TraitAbilityExtension）
                    TraitAbilityUtility.OnTraitAdded(pawn, newTrait);

                    // 2.2 健康状态绑定（TraitHediffExtension - 新框架）
                    TraitHediffUtility.OnTraitAdded(pawn, newTrait);

                    // 2.3 添加新特性的强制热情
                    AddForcedPassions(pawn, newTrait);

                    // 2.4 触发自定义消息（如果有配置）
                    Qing_MessagePatcher.OnTraitAdded(pawn, newTrait);
                }
            }
        }

        /// <summary>
        /// RemoveTrait 前置补丁
        /// 在 Character Editor 移除特性前执行，处理所有相关的解绑逻辑
        /// </summary>
        /// <param name="pawn">目标角色</param>
        /// <param name="t">要移除的特性</param>
        public static void RemoveTrait_Prefix(Pawn pawn, Trait t)
        {
            if (pawn != null && t != null)
            {
                // 1. 技能解绑（TraitAbilityExtension）
                TraitAbilityUtility.OnTraitRemoved(pawn, t);

                // 2. 健康状态解绑（TraitHediffExtension - 新框架）
                TraitHediffUtility.OnTraitRemoved(pawn, t);

                // 3. 移除特性的强制热情
                RemoveForcedPassions(pawn, t);
            }
        }

        #region 辅助方法

        /// <summary>
        /// 为角色添加特性的强制热情
        /// </summary>
        /// <param name="pawn">目标角色</param>
        /// <param name="trait">特性</param>
        private static void AddForcedPassions(Pawn pawn, Trait trait)
        {
            if (trait.def.forcedPassions == null || trait.def.forcedPassions.Count == 0)
                return;

            foreach (var skillDef in trait.def.forcedPassions)
            {
                if (pawn.skills != null)
                {
                    SkillRecord skill = pawn.skills.GetSkill(skillDef);
                    if (skill != null && skill.passion < Passion.Major)
                    {
                        // 只添加一层热情，而不是直接设置为Major
                        skill.passion++;
                    }
                }
            }
        }

        /// <summary>
        /// 从角色移除特性的强制热情
        /// </summary>
        /// <param name="pawn">目标角色</param>
        /// <param name="trait">特性</param>
        private static void RemoveForcedPassions(Pawn pawn, Trait trait)
        {
            if (trait.def.forcedPassions == null || trait.def.forcedPassions.Count == 0)
                return;

            foreach (var skillDef in trait.def.forcedPassions)
            {
                if (pawn.skills != null)
                {
                    SkillRecord skill = pawn.skills.GetSkill(skillDef);
                    if (skill != null && skill.passion > Passion.None)
                    {
                        skill.passion--;
                    }
                }
            }
        }

        #endregion
    }
}
