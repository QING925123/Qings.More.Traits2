using HarmonyLib;
using RimWorld;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 特性遗传系统 - Harmony补丁
    /// 拦截新生儿出生事件，根据设置从父母处遗传特性
    /// </summary>
    [HarmonyPatch(typeof(PregnancyUtility), "ApplyBirthOutcome")]
    public static class Qing_TraitInheritance_Patch
    {
        /// <summary>
        /// 出生结果处理后的Postfix补丁
        /// </summary>
        private static void Postfix(Thing __result, RitualOutcomePossibility outcome, float quality, Precept_Ritual ritual,
            List<GeneDef> genes, Pawn geneticMother, Thing birtherThing, Pawn father = null,
            Pawn doctor = null, LordJob_Ritual lordJobRitual = null, RitualRoleAssignments assignments = null,
            bool preventLetter = false)
        {
            // 检查特性遗传功能是否开启
            if (!Qing_Mod.Settings.TraitInheritanceEnabled)
                return;

            // 确保结果是有效的Pawn
            if (__result is not Pawn baby)
                return;

            // 检查是否有至少一方父母信息
            if (geneticMother == null && father == null)
                return;

            // 获取设置
            int inheritanceCount = Qing_Mod.Settings.TraitInheritanceCount;
            bool fromMother = Qing_Mod.Settings.TraitInheritanceFromMother;
            bool fromFather = Qing_Mod.Settings.TraitInheritanceFromFather;
            bool sharedAlways = Qing_Mod.Settings.TraitInheritanceSharedAlways;

            // 如果父母都未启用，直接返回
            if (!fromMother && !fromFather)
                return;

            // 收集可遗传的特性
            List<Trait> traitsToInherit = [];
            List<Trait> sharedTraits = []; // 父母共有的特性
            List<Trait> nonSharedTraits = []; // 非共有特性（候选池）

            // 获取父母特性列表（安全处理null）
            List<Trait> motherTraits = (fromMother && geneticMother != null)
                ? [.. geneticMother.story.traits.allTraits]
                : [];

            List<Trait> fatherTraits = (fromFather && father != null)
                ? [.. father.story.traits.allTraits]
                : [];

            // 识别共有特性（双方都有）和非共有特性
            if (geneticMother != null && father != null && fromMother && fromFather)
            {
                // 收集共有特性
                foreach (Trait motherTrait in motherTraits)
                {
                    Trait fatherTrait = fatherTraits.FirstOrDefault(t => t.def == motherTrait.def);
                    if (fatherTrait != null)
                    {
                        // 父母共有特性 - 随机选择一方的等级
                        sharedTraits.Add(Rand.Value < 0.5f ? motherTrait : fatherTrait);
                    }
                    else
                    {
                        // 母亲独有特性
                        if (!nonSharedTraits.Any(t => t.def == motherTrait.def))
                        {
                            nonSharedTraits.Add(motherTrait);
                        }
                    }
                }

                // 收集父亲独有特性
                foreach (Trait fatherTrait in fatherTraits)
                {
                    if (!motherTraits.Any(t => t.def == fatherTrait.def) && !nonSharedTraits.Any(t => t.def == fatherTrait.def))
                    {
                        nonSharedTraits.Add(fatherTrait);
                    }
                }
            }
            else if (fromMother && geneticMother != null)
            {
                // 只有母亲，所有特性都是非共有
                nonSharedTraits.AddRange(motherTraits);
            }
            else if (fromFather && father != null)
            {
                // 只有父亲，所有特性都是非共有
                nonSharedTraits.AddRange(fatherTraits);
            }

            // 处理共有特性
            if (sharedAlways && sharedTraits.Count > 0)
            {
                foreach (Trait sharedTrait in sharedTraits)
                {
                    if (!baby.story.traits.HasTrait(sharedTrait.def))
                    {
                        traitsToInherit.Add(sharedTrait);
                    }
                }
            }

            // 处理非共有特性：从候选池中选择inheritanceCount个
            if (nonSharedTraits.Count > 0 && inheritanceCount > 0)
            {
                // 随机打乱候选池
                List<Trait> shuffled = [.. nonSharedTraits.InRandomOrder()];
                int selectedCount = 0;

                // 选择不超过inheritanceCount个特性
                foreach (Trait trait in shuffled)
                {
                    if (selectedCount >= inheritanceCount)
                        break;

                    if (!baby.story.traits.HasTrait(trait.def))
                    {
                        traitsToInherit.Add(trait);
                        selectedCount++;
                    }
                }
            }

            // 应用所有遗传特性
            ApplyTraitsToBaby(baby, traitsToInherit);
        }

        /// <summary>
        /// 将特性应用到婴儿身上
        /// </summary>
        private static void ApplyTraitsToBaby(Pawn baby, List<Trait> traits)
        {
            if (traits == null || traits.Count == 0)
                return;

            foreach (Trait trait in traits)
            {
                try
                {
                    // 检查婴儿是否已有此特性
                    if (!baby.story.traits.HasTrait(trait.def))
                    {
                        // 添加特性
                        baby.story.traits.GainTrait(trait);

                        // 输出调试日志
                        if (Qing_Mod.Settings.ShowDebugLog)
                        {
                            Log.Message($"[QING_Traits] 特性遗传: {baby.Name} 遗传了特性 {trait.Label}");
                        }
                    }
                }
                catch (System.Exception ex)
                {
                    Log.Warning($"[QING_Traits] 特性遗传失败: {trait.def.defName} - {ex.Message}");
                }
            }
        }
    }
}
