using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace QING_Traits.PatchSystem.TraitSlot;

/// <summary>
/// 特性槽位管理模块 - 处理与特性槽位相关的补丁
/// </summary>
public class PatchManager_TraitSlot_特性槽位管理 : IPatchModule
{
    /// <summary>
    /// 模块名称
    /// </summary>
    public string ModuleName => "TraitSlot";
    
    /// <summary>
    /// 模块描述
    /// </summary>
    public string ModuleDescription => "处理与特性槽位相关的补丁，包括特性生成控制和槽位修复";

    /// <summary>
    /// 应用补丁
    /// </summary>
    /// <param name="harmony">Harmony实例</param>
    public void Patch(Harmony harmony)
    {
        // 注册特性槽位修复补丁
        RegisterTraitSlotFixerPatch(harmony);
    }

    /// <summary>
        /// 注册特性槽位修复补丁
        /// </summary>
        /// <param name="harmony">Harmony实例</param>
        private void RegisterTraitSlotFixerPatch(Harmony harmony)
        {
            // 注册特性槽位修复与增强补丁
            // 明确指定参数类型，避免模糊匹配
            harmony.Patch(
                AccessTools.Method(typeof(PawnGenerator), nameof(PawnGenerator.GeneratePawn), [typeof(PawnGenerationRequest)]),
                postfix: new HarmonyMethod(typeof(TraitSlotFixer), nameof(TraitSlotFixer.Postfix))
            );
        }

    /// <summary>
    /// 补丁：特性槽位修复与增强
    /// 整合了年龄分段管理和概率系统
    /// </summary>
    public static class TraitSlotFixer
    {
        /// <summary>
        /// 后置补丁：在特性生成完成后处理槽位修复
        /// </summary>
        /// <param name="__result">生成的角色</param>
        /// <param name="request">生成请求</param>
        [HarmonyPostfix]
        public static void Postfix(Pawn __result, PawnGenerationRequest request)
        {
            try
            {
                // 增强的空检查：确保所有必要组件都已初始化
                if (__result == null || __result.story == null || __result.story.traits == null)
                {
                    return;
                }
                
                // 检查ageTracker是否存在（某些特殊Pawn可能没有）
                if (__result.ageTracker == null)
                {
                    return;
                }

                // 状态检查：只在游戏运行状态或允许成人发育阶段处理
                if (Current.ProgramState != ProgramState.Playing && !request.AllowedDevelopmentalStages.Adult())
                {
                    return;
                }

                // 关键修复：只处理普通Pawn，任何特殊情况都跳过
                // 避免影响其他mod的特殊特性添加方式（如黑龙公主、Alien Races、VTE等）
                if (!IsNormalPawn(__result))
                {
                    return;
                }

                // 获取Pawn的生物年龄（年）
                int age = __result.ageTracker.AgeBiologicalYears;
                bool biotechActive = ModsConfig.BiotechActive;
            
            // 年龄分段处理
            // 核心设计原则：
            //   特性槽位设置(min/max) → 仅影响成人，不影响儿童
            //   年龄分段设置(NoTraits开关) → 影响儿童/婴儿
            //   开关关闭时 → 完全不干预，保留原版生成的特性
            //   开关开启时  → 清空原版特性，按MinMax重生成
            bool isBaby = age < 1;
            bool isChild = age >= 1 && age < 13;
            
            if (biotechActive)
            {
                // 婴儿处理
                if (isBaby)
                {
                    if (Qing_Mod.Settings.NoTraitsForBabies)
                    {
                        __result.story.traits.allTraits.Clear();
                        // 开启时不清空后return，而是fall through到下面的通用重生成逻辑
                        // 按 BabyTraitsMin/BabyTraitsMax 范围生成指定数量特性
                    }
                    else
                    {
                        return;
                    }
                }

                // 儿童处理
                else if (isChild)
                {
                    if (Qing_Mod.Settings.NoTraitsForChildren)
                    {
                        __result.story.traits.allTraits.Clear();
                        // 开启时不清空后return，而是fall through到下面的通用重生成逻辑
                        // 按 ChildrenTraitsMin/ChildrenTraitsMax 范围重新生成特性
                    }
                    else
                    {
                        return;
                    }
                }
            }

            // 分类特性：特殊特性（保留）和普通特性（可调整）
            List<global::RimWorld.Trait> specialTraits = [];
            List<global::RimWorld.Trait> regularTraits = [];
            
            foreach (global::RimWorld.Trait trait in __result.story.traits.allTraits)
            {
                bool isSpecial = false;
                
                // 1. 基因来源特性
                if (trait.sourceGene != null)
                {
                    isSpecial = true;
                }
                
                // 2. 性取向特性
                if (!isSpecial && trait.def != null && SexualityTraitDefNames.Contains(trait.def.defName))
                {
                    isSpecial = true;
                }
                
                // 3. 背景强制特性
                if (!isSpecial)
                {
                    // 检查童年背景
                    if (__result.story.Childhood != null && __result.story.Childhood.forcedTraits != null)
                    {
                        foreach (BackstoryTrait backstoryTrait in __result.story.Childhood.forcedTraits)
                        {
                            if (backstoryTrait.def == trait.def && (backstoryTrait.degree == 0 || backstoryTrait.degree == trait.Degree))
                            {
                                isSpecial = true;
                                break;
                            }
                        }
                    }
                    
                    // 检查成年背景
                    if (!isSpecial && __result.story.Adulthood != null && __result.story.Adulthood.forcedTraits != null)
                    {
                        foreach (BackstoryTrait backstoryTrait in __result.story.Adulthood.forcedTraits)
                        {
                            if (backstoryTrait.def == trait.def && (backstoryTrait.degree == 0 || backstoryTrait.degree == trait.Degree))
                            {
                                isSpecial = true;
                                break;
                            }
                        }
                    }
                }
                
                // 分类存储
                if (isSpecial)
                {
                    specialTraits.Add(trait);
                }
                else
                {
                    regularTraits.Add(trait);
                }
            }
            
            // 移除所有普通特性，稍后重新生成
            foreach (global::RimWorld.Trait trait in regularTraits)
            {
                __result.story.traits.allTraits.Remove(trait);
            }
            
            // 计算目标特性数量
            int targetTraits = Qing_Mod.Settings.PickTraitCount(age);
            
            // 调整特殊特性数量（如果超过目标）
            int specialCount = specialTraits.Count;
            if (specialCount > targetTraits)
            {
                // 只移除非基因来源的特殊特性
                int toRemove = specialCount - targetTraits;
                for (int i = specialTraits.Count - 1; i >= 0 && toRemove > 0; i--)
                {
                    global::RimWorld.Trait trait = specialTraits[i];
                    if (trait.sourceGene == null)
                    {
                        __result.story.traits.allTraits.Remove(trait);
                        specialTraits.RemoveAt(i);
                        toRemove--;
                    }
                }
            }
            
            // 计算需要生成的普通特性数量
            int neededTraits = targetTraits - specialTraits.Count;
            
            // 关键修复：在添加新特性之前，先清理可能被挤掉的特性对应的 hediff 和技能
            CleanupOrphanedHediffsAndAbilities(__result);
            
            // 安全生成新特性（最多尝试500次，防止无限循环）
            if (neededTraits > 0)
            {
                int attempts = 0;
                while (neededTraits > 0 && attempts < 500)
                {
                    List<global::RimWorld.Trait> newTraits = PawnGenerator.GenerateTraitsFor(__result, 1, request, true);
                    if (newTraits != null && newTraits.Count > 0)
                    {
                        global::RimWorld.Trait newTrait = newTraits[0];
                        
                        // 检查是否已存在该特性
                        bool exists = false;
                        foreach (global::RimWorld.Trait existingTrait in __result.story.traits.allTraits)
                        {
                            if (existingTrait.def == newTrait.def && existingTrait.Degree == newTrait.Degree)
                            {
                                exists = true;
                                break;
                            }
                        }
                        
                        if (!exists)
                        {
                            __result.story.traits.GainTrait(newTrait, false);
                            neededTraits--;
                        }
                    }
                    attempts++;
                }
            }
            }
            catch (Exception ex)
            {
                // 关键修复：捕获所有异常，防止 TraitSlotFixer 导致 pawn 生成失败
                // 这是最重要的修复！异常不能传播出去，否则会导致：
                // 1. 派系领袖无法生成 → 袭击无法刷出或立刻离开
                // 2. 快速开始时角色生成失败
                // 3. 与VTE等mod冲突时崩溃
                Log.Error($"[QING_Traits] TraitSlotFixer error (pawn generation will continue): {ex.Message}\n{ex.StackTrace}");
            }
        }

        /// <summary>
        /// 检查是否为普通Pawn
        /// 只处理通过标准方式生成的Pawn，任何特殊情况都跳过
        /// </summary>
        /// <param name="pawn">要检查的角色</param>
        /// <returns>是否为普通Pawn</returns>
        private static bool IsNormalPawn(Pawn pawn)
        {
            if (pawn == null || pawn.story == null)
            {
                return false;
            }

            // 检查1：PawnKindDef是否有强制特性（原版机制）
            if (pawn.kindDef?.forcedTraits != null && pawn.kindDef.forcedTraits.Count > 0)
            {
                return false;
            }

            // 检查2：BackstoryDef是否有强制特性（原版机制）
            var childhoodBackstory = pawn.story.Childhood;
            if (childhoodBackstory != null && childhoodBackstory.forcedTraits != null && childhoodBackstory.forcedTraits.Count > 0)
            {
                return false;
            }

            var adulthoodBackstory = pawn.story.Adulthood;
            if (adulthoodBackstory != null && adulthoodBackstory.forcedTraits != null && adulthoodBackstory.forcedTraits.Count > 0)
            {
                return false;
            }

            // 检查3：XenotypeDef是否有强制特性（Biotech原版机制）
            if (ModsConfig.BiotechActive && pawn.genes != null)
            {
                foreach (var gene in pawn.genes.GenesListForReading)
                {
                    if (gene.Active && gene.def?.forcedTraits != null && gene.def.forcedTraits.Count > 0)
                    {
                        return false;
                    }
                }
            }

            // 检查4：如果特性数量已经很多（>3），可能是特殊角色，跳过
            if (pawn.story.traits.allTraits.Count > 3)
            {
                return false;
            }

            // 检查5：检查是否为特殊种族（非人类）
            if (pawn.def.defName != "Human")
            {
                return false;
            }

            // 检查6：检查是否为特殊PawnKind（如黑龙公主、特殊NPC等）
            // 通过检查PawnKindDef的defName是否包含特殊标识
            if (pawn.kindDef.defName.Contains("LBD_") || // 黑龙公主
                pawn.kindDef.defName.Contains("Miraboreasu") ||
                pawn.kindDef.defName.Contains("Special") ||
                pawn.kindDef.defName.Contains("Unique"))
            {
                return false;
            }

            // 检查7：检查Backstory是否为特殊背景
            if (childhoodBackstory != null && 
                (childhoodBackstory.defName.Contains("LBD_") || 
                 childhoodBackstory.defName.Contains("Miraboreasu")))
            {
                return false;
            }

            if (adulthoodBackstory != null && 
                (adulthoodBackstory.defName.Contains("LBD_") || 
                 adulthoodBackstory.defName.Contains("Miraboreasu")))
            {
                return false;
            }

            // 通过所有检查，确认为普通Pawn
            return true;
        }

        /// <summary>
        /// 清理孤儿 hediff 和技能：没有对应特性但由本mod添加的 hediff 和技能
        /// </summary>
        /// <param name="pawn">要清理的角色</param>
        private static void CleanupOrphanedHediffsAndAbilities(Pawn pawn)
        {
            if (pawn?.health?.hediffSet == null || pawn.story?.traits == null) return;

            // 清理孤儿 hediff
            CleanupOrphanedHediffs(pawn);

            // 清理孤儿技能
            CleanupOrphanedAbilities(pawn);
        }

        /// <summary>
        /// 清理孤儿 hediff
        /// </summary>
        /// <param name="pawn">要清理的角色</param>
        /// <param name="currentTraitDefs">当前特性定义集合</param>
        private static void CleanupOrphanedHediffs(Pawn pawn)
        {
            // 收集所有需要移除的 hediff
            var hediffsToRemove = new List<Hediff>();

            foreach (var hediff in pawn.health.hediffSet.hediffs)
            {
                // 检查是否是本mod添加的 hediff
                var sourceComp = hediff.TryGetComp<HediffComp_TraitSource>();
                if (sourceComp != null && sourceComp.sourcePawn != null && sourceComp.sourcePawn == pawn)
                {
                    // 检查这个 hediff 是否还有对应的特性
                    bool hasCorrespondingTrait = false;
                    
                    // 遍历当前所有特性，检查是否有特性会添加这个 hediff
                    // 新框架：检查是否有对应的特性扩展配置
                    foreach (var trait in pawn.story.traits.allTraits)
                    {
                        var hediffExtension = trait.def.GetModExtension<TraitHediffExtension>();
                        if (hediffExtension?.hediffApplications != null)
                        {
                            foreach (var app in hediffExtension.hediffApplications)
                            {
                                if (app.hediffDef == hediff.def)
                                {
                                    hasCorrespondingTrait = true;
                                    break;
                                }
                            }
                        }
                        if (hasCorrespondingTrait) break;
                    }

                    // 如果没有对应的特性，标记为需要移除
                    if (!hasCorrespondingTrait)
                    {
                        hediffsToRemove.Add(hediff);
                    }
                }
            }

            // 移除所有孤儿 hediff
            foreach (var hediff in hediffsToRemove)
            {
                pawn.health.RemoveHediff(hediff);
            }

            // 记录清理日志
            if (hediffsToRemove.Count > 0 && Qing_Mod.Settings.ShowDebugLog)
            {
                LogUtil.Message($"[特性槽位修复] 清理了 {pawn.LabelShort} 的 {hediffsToRemove.Count} 个孤儿 hediff");
            }
        }

        /// <summary>
        /// 清理孤儿技能
        /// </summary>
        /// <param name="pawn">要清理的角色</param>
        /// <param name="currentTraitDefs">当前特性定义集合</param>
        private static void CleanupOrphanedAbilities(Pawn pawn)
        {
            // 调用公共的清理方法，确保逻辑一致性
            TraitAbilityUtility.CleanupOrphanedAbilities(pawn);
        }
        
        // 性取向特性定义名称集合
        private static readonly HashSet<string> SexualityTraitDefNames =
        [
            "Gay",
            "Bisexual",
            "Asexual",
            "Straight",
            "HeteroAce",
            "HomoAce",
            "BiAce",
            "Faithful",
            "Philanderer"
        ];
    }

    public void Unpatch(Harmony harmony)
    {
        // 移除特性槽位修复补丁
        // 明确指定参数类型，避免模糊匹配
        harmony.Unpatch(
            AccessTools.Method(typeof(PawnGenerator), nameof(PawnGenerator.GeneratePawn), [typeof(PawnGenerationRequest)]),
            HarmonyPatchType.Postfix,
            harmony.Id
        );
    }
}