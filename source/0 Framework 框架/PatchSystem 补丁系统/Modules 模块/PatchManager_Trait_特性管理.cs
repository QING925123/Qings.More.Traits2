using HarmonyLib;
using QING_Traits.Utilities;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using Verse;
using QING_Traits.PatchSystem.EventSystem;

// 注意：使用 global::RimWorld.Trait 来避免与命名空间 QING_Traits.PatchSystem.Trait 冲突
namespace QING_Traits.PatchSystem.Trait
{
    /// <summary>
    /// 特性管理模块 - 统一处理所有与特性相关的补丁
    /// 包括：特性添加/移除、特性槽位修复、特性颜色、特性生成等
    /// </summary>
    public class PatchManager_Trait_特性管理 : IPatchModule
    {
        public string ModuleName => "Trait";

    /// <summary>
    /// 模块描述：返回类型名作为英文标识（原中文描述属于死数据，已清理）
    /// </summary>
    public string ModuleDescription => GetType().Name;

        public void Patch(Harmony harmony)
        {
            // 注册特性添加补丁（事件触发）
            harmony.Patch(
                AccessTools.Method(typeof(TraitSet), nameof(TraitSet.GainTrait)),
                prefix: new HarmonyMethod(typeof(TraitSet_GainTrait_Setting_Patch), nameof(TraitSet_GainTrait_Setting_Patch.Prefix)),
                postfix: new HarmonyMethod(typeof(TraitSet_GainTrait_Patch), nameof(TraitSet_GainTrait_Patch.GainTrait_Post))
            );

            // 注册特性移除补丁
            harmony.Patch(
                AccessTools.Method(typeof(TraitSet), nameof(TraitSet.RemoveTrait)),
                postfix: new HarmonyMethod(typeof(TraitSet_RemoveTrait_Patch), nameof(TraitSet_RemoveTrait_Patch.RemoveTrait_Post))
            );

            // 注册特性生成补丁
            harmony.Patch(
                AccessTools.Method(typeof(PawnGenerator), "GenerateTraits"),
                postfix: new HarmonyMethod(typeof(TraitSlotFixer), nameof(TraitSlotFixer.Postfix))
            );

            // 注册成长时刻特性加成补正补丁
            // 修复原版：成长时刻（生日）授予特性时不应用 skillGains / forcedPassions
            // 详见 GrowthMomentTraitBonusPatch 内注释
            harmony.Patch(
                AccessTools.Method(typeof(Pawn_AgeTracker), "BirthdayBiological", [typeof(int)]),
                prefix: new HarmonyMethod(typeof(GrowthMomentTraitBonusPatch), nameof(GrowthMomentTraitBonusPatch.BirthdayBiological_Prefix)),
                postfix: new HarmonyMethod(typeof(GrowthMomentTraitBonusPatch), nameof(GrowthMomentTraitBonusPatch.BirthdayBiological_Postfix))
            );
            harmony.Patch(
                AccessTools.Method(typeof(ChoiceLetter_GrowthMoment), nameof(ChoiceLetter_GrowthMoment.MakeChoices)),
                postfix: new HarmonyMethod(typeof(GrowthMomentTraitBonusPatch), nameof(GrowthMomentTraitBonusPatch.MakeChoices_Postfix))
            );

            // 特性UI显示补丁已移至UI模块管理
            // harmony.Patch(
            //     AccessTools.Method(typeof(global::RimWorld.Trait), "TipString"),
            //     postfix: new HarmonyMethod(typeof(Trait_TipString_Patch), nameof(Trait_TipString_Patch.Postfix))
            // );
        }

        public void Unpatch(Harmony harmony)
        {
            harmony.Unpatch(
                AccessTools.Method(typeof(TraitSet), nameof(TraitSet.GainTrait)),
                HarmonyPatchType.Prefix,
                harmony.Id
            );
            harmony.Unpatch(
                AccessTools.Method(typeof(TraitSet), nameof(TraitSet.GainTrait)),
                HarmonyPatchType.Postfix,
                harmony.Id
            );
            harmony.Unpatch(
                AccessTools.Method(typeof(TraitSet), nameof(TraitSet.RemoveTrait)),
                HarmonyPatchType.Postfix,
                harmony.Id
            );
            harmony.Unpatch(
                AccessTools.Method(typeof(PawnGenerator), "GenerateTraits"),
                HarmonyPatchType.Postfix,
                harmony.Id
            );
            // 移除成长时刻特性加成补正补丁
            harmony.Unpatch(
                AccessTools.Method(typeof(Pawn_AgeTracker), "BirthdayBiological", [typeof(int)]),
                HarmonyPatchType.Prefix,
                harmony.Id
            );
            harmony.Unpatch(
                AccessTools.Method(typeof(Pawn_AgeTracker), "BirthdayBiological", [typeof(int)]),
                HarmonyPatchType.Postfix,
                harmony.Id
            );
            harmony.Unpatch(
                AccessTools.Method(typeof(ChoiceLetter_GrowthMoment), nameof(ChoiceLetter_GrowthMoment.MakeChoices)),
                HarmonyPatchType.Postfix,
                harmony.Id
            );
            // 特性UI显示补丁已移至UI模块管理
            // harmony.Unpatch(
            //     AccessTools.Method(typeof(global::RimWorld.Trait), "TipString"),
            //     HarmonyPatchType.Postfix,
            //     harmony.Id
            // );
        }

        #region 特性变更相关补丁

        /// <summary>
        /// 补丁：拦截特性的获得（包括开局生成、角色编辑器添加等）
        /// </summary>
        public static class TraitSet_GainTrait_Patch
        {
            /// <summary>
            /// 后置补丁：当特性成功添加后立即触发事件
            /// </summary>
            public static void GainTrait_Post(global::RimWorld.Trait trait, Pawn ___pawn, List<global::RimWorld.Trait> ___allTraits)
            {
                _ = ___allTraits;
                if (___pawn == null) return;

                if (Current.ProgramState != ProgramState.Playing) return;

                Qing_EventManager.Instance?.TriggerEvent(new TraitAddedEvent(___pawn, trait));
            }
        }

        /// <summary>
        /// 补丁：拦截特性的移除
        /// </summary>
        public static class TraitSet_RemoveTrait_Patch
        {
            /// <summary>
            /// 后置补丁：当特性移除后，触发事件
            /// </summary>
            public static void RemoveTrait_Post(global::RimWorld.Trait trait, Pawn ___pawn)
            {
                if (___pawn == null) return;

                if (Current.ProgramState != ProgramState.Playing) return;

                Qing_EventManager.Instance?.TriggerEvent(new TraitRemovedEvent(___pawn, trait));
            }
        }

        #endregion

        #region 模组设置补丁

        /// <summary>
        /// 补丁：特性添加拦截（根据模组设置）
        /// </summary>
        public static class TraitSet_GainTrait_Setting_Patch
        {
            public static bool Prefix(global::RimWorld.Trait trait, bool suppressConflicts, Pawn ___pawn)
            {
                // 仅在 Pawn 生成过程中拦截
                if (PawnGenerator.IsBeingGenerated(___pawn))
                {
                    // 基因赋予通常 suppressConflicts 为 true，直接放行
                    // 其他强制添加方式也会设置 suppressConflicts 为 true
                    if (suppressConflicts) return true;

                    if (Qing_Mod.Settings != null)
                    {
                        TraitDegreeData data = trait.def.DataAtDegree(trait.Degree);

                        // 关键修复：检查特性的原始 commonality
                        // 如果原始值就是 0，说明该特性本来就是设计为强制添加的（如黑龙公主的特性）
                        // 这类特性不应该被拦截，因为它们通过 forcedTraitsChance 等机制强制添加
                        if (Qing_ModSettings.originalCommonalities.TryGetValue(data, out float originalVal))
                        {
                            if (originalVal <= 0f)
                            {
                                // 原始概率为 0，说明是强制添加特性，放行
                                return true;
                            }
                        }

                        // 获取当前设置的绝对值
                        float currentVal = Qing_Mod.Settings.GetCommonality(trait.def, data);

                        // 如果用户将几率设为 0 (禁用)，则拦截
                        if (currentVal <= 0f)
                        {
                            return false; // 拦截添加
                        }
                    }
                }
                return true; // 继续执行原方法
            }
        }

        #endregion

        #region 特性槽位修复补丁

        /// <summary>
        /// 补丁：特性槽位修复与增强
        /// 整合了年龄分段管理和概率系统
        /// </summary>
        public static class TraitSlotFixer
        {
            public static void Postfix(Pawn pawn, PawnGenerationRequest request)
            {
                try
                {
                // ========== 关键安全检查区域 ==========
                // 1. 增强的空检查：确保所有必要组件都已初始化
                if (pawn == null || pawn.story == null || pawn.story.traits == null) return;
                
                // 检查ageTracker是否存在（某些特殊Pawn可能没有）
                if (pawn.ageTracker == null) return;
                
                // 2. 状态检查：只在游戏运行状态或允许成人发育阶段处理
                if (Current.ProgramState != ProgramState.Playing && !request.AllowedDevelopmentalStages.Adult())
                {
                    return;
                }
                
                // 3. 关键修复：跳过任何有强制特性的Pawn（黑龙公主、Alien Races、VTE等特殊角色）
                if (HasForcedTraits(pawn))
                {
                    return;
                }
                
                // 4. 检查是否为普通Pawn
                if (!IsNormalPawn(pawn))
                {
                    return;
                }
                // ========== 安全检查结束 ==========

                // 获取Pawn的生物年龄（年）
                int age = pawn.ageTracker.AgeBiologicalYears;
                bool biotechActive = ModDetectionUtility.IsBiotechActive;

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
                            pawn.story.traits.allTraits.Clear();
                            // 开启时不清空后return，而是fall through到下面的通用重生成逻辑
                            // 按 BabyTraitsMin/BabyTraitsMax 范围生成指定数量特性
                        }
                        else
                        {
                            // 关闭时不干预，保留原版行为
                            return;
                        }
                    }

                    // 儿童处理
                    else if (isChild)
                    {
                        if (Qing_Mod.Settings.NoTraitsForChildren)
                        {
                            pawn.story.traits.allTraits.Clear();
                            // 开启时不清空后return，而是fall through到下面的通用重生成逻辑
                            // 按 ChildrenTraitsMin/ChildrenTraitsMax 范围重新生成特性
                        }
                        else
                        {
                            // 关闭时不干预，保留原版行为
                            return;
                        }
                    }
                }

                // 分类特性：特殊特性（保留）和普通特性（可调整）
                List<global::RimWorld.Trait> specialTraits = [];
                List<global::RimWorld.Trait> regularTraits = [];

                foreach (global::RimWorld.Trait trait in pawn.story.traits.allTraits)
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
                        if (pawn.story.Childhood != null && pawn.story.Childhood.forcedTraits != null)
                        {
                            foreach (BackstoryTrait backstoryTrait in pawn.story.Childhood.forcedTraits)
                            {
                                if (backstoryTrait.def == trait.def && (backstoryTrait.degree == 0 || backstoryTrait.degree == trait.Degree))
                                {
                                    isSpecial = true;
                                    break;
                                }
                            }
                        }

                        // 检查成年背景
                        if (!isSpecial && pawn.story.Adulthood != null && pawn.story.Adulthood.forcedTraits != null)
                        {
                            foreach (BackstoryTrait backstoryTrait in pawn.story.Adulthood.forcedTraits)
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
                // 关键修复：使用 RemoveTrait 而非直接 allTraits.Remove
                // 直接 Remove 不会回退 forcedPassions（热情）和 skillGains（技能等级）
                // 导致旧特性的技能加成残留，新特性叠加后出现"热情和技能等级不生效"的bug
                foreach (global::RimWorld.Trait trait in regularTraits)
                {
                    pawn.story.traits.RemoveTrait(trait);
                }

                // 计算目标特性数量（联机兼容：把 pawn 传进去作为确定性随机种子）
                int targetTraits = Qing_Mod.Settings.PickTraitCount(age, pawn);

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
                            // 关键修复：使用 RemoveTrait 而非直接 allTraits.Remove
                            // 确保 forcedPassions 和 skillGains 正确回退
                            pawn.story.traits.RemoveTrait(trait);
                            specialTraits.RemoveAt(i);
                            toRemove--;
                        }
                    }
                }

                // 计算需要生成的普通特性数量
                int neededTraits = targetTraits - specialTraits.Count;

                // 关键修复：在添加新特性之前，先清理可能被挤掉的特性对应的 hediff 和技能
                CleanupOrphanedHediffsAndAbilities(pawn);

                // 安全生成新特性（最多尝试500次，防止无限循环）
                if (neededTraits > 0)
                {
                    int attempts = 0;
                    while (neededTraits > 0 && attempts < 500)
                    {
                        List<global::RimWorld.Trait> newTraits = PawnGenerator.GenerateTraitsFor(pawn, 1, request, true);
                        
                        // 修复：添加空检查
                        if (newTraits == null || newTraits.Count == 0)
                        {
                            attempts++;
                            continue;
                        }
                        
                        global::RimWorld.Trait newTrait = newTraits[0];

                        // 检查是否已存在该特性
                        bool exists = false;
                        foreach (global::RimWorld.Trait existingTrait in pawn.story.traits.allTraits)
                        {
                            if (existingTrait.def == newTrait.def && existingTrait.Degree == newTrait.Degree)
                            {
                                exists = true;
                                break;
                            }
                        }

                        if (!exists)
                        {
                            pawn.story.traits.GainTrait(newTrait, false);
                            neededTraits--;
                        }
                        attempts++;
                    }
                }
                }
                catch (Exception ex)
                {
                    // 关键修复：捕获所有异常，防止 TraitSlotFixer 导致 pawn 生成失败
                    // 异常不能传播出去，否则会导致派系领袖无法生成、快速开始失败等问题
                    LogUtil.Error($"[QING_Traits] TraitSlotFixer (GenerateTraits) error (pawn generation will continue): {ex.Message}\n{ex.StackTrace}");
                }
            }

            /// <summary>
            /// 检查Pawn是否有强制特性（原版或其他mod添加的）
            /// </summary>
            private static bool HasForcedTraits(Pawn pawn)
            {
                if (pawn == null || pawn.story == null) return false;
                
                // 检查1：PawnKindDef是否有强制特性（原版机制）
                if (pawn.kindDef?.forcedTraits != null && pawn.kindDef.forcedTraits.Count > 0)
                {
                    return true;
                }
                
                // 检查2：BackstoryDef是否有强制特性（原版机制）
                var childhoodBackstory = pawn.story.Childhood;
                if (childhoodBackstory != null && childhoodBackstory.forcedTraits != null && childhoodBackstory.forcedTraits.Count > 0)
                {
                    return true;
                }
                
                var adulthoodBackstory = pawn.story.Adulthood;
                if (adulthoodBackstory != null && adulthoodBackstory.forcedTraits != null && adulthoodBackstory.forcedTraits.Count > 0)
                {
                    return true;
                }
                
                // 检查3：XenotypeDef是否有强制特性（Biotech原版机制）
                if (ModDetectionUtility.IsBiotechActive && pawn.genes != null)
                {
                    foreach (var gene in pawn.genes.GenesListForReading)
                    {
                        if (gene.Active && gene.def?.forcedTraits != null && gene.def.forcedTraits.Count > 0)
                        {
                            return true;
                        }
                    }
                }
                
                return false;
            }

            /// <summary>
            /// 检查是否为普通Pawn
            /// 只处理通过标准方式生成的Pawn，任何特殊情况都跳过
            /// </summary>
            private static bool IsNormalPawn(Pawn pawn)
            {
                if (pawn == null || pawn.story == null)
                {
                    return false;
                }

                // 检查1：如果特性数量已经很多（>4），可能是特殊角色，跳过
                // 放宽到4，因为原版最多可以有3个特性，加上mod可能多一个
                if (pawn.story.traits.allTraits.Count > 4)
                {
                    return false;
                }

                // 检查2：检查是否为特殊种族（非人类）
                if (pawn.def.defName != "Human")
                {
                    return false;
                }

                // 检查3：检查是否为特殊PawnKind（如黑龙公主、特殊NPC等）
                // 通过检查PawnKindDef的defName是否包含特殊标识
                if (pawn.kindDef != null)
                {
                    string kindName = pawn.kindDef.defName;
                    if (kindName.Contains("LBD_") ||      // 黑龙公主
                        kindName.Contains("Miraboreasu") ||
                        kindName.Contains("Special") ||
                        kindName.Contains("Unique") ||
                        kindName.Contains("Quest") ||
                        kindName.Contains("Boss"))
                    {
                        return false;
                    }
                }

                // 检查4：检查Backstory是否为特殊背景
                var childhoodBackstory = pawn.story.Childhood;
                if (childhoodBackstory != null)
                {
                    string childhoodName = childhoodBackstory.defName;
                    if (childhoodName.Contains("LBD_") ||
                        childhoodName.Contains("Miraboreasu"))
                    {
                        return false;
                    }
                }

                var adulthoodBackstory = pawn.story.Adulthood;
                if (adulthoodBackstory != null)
                {
                    string adulthoodName = adulthoodBackstory.defName;
                    if (adulthoodName.Contains("LBD_") ||
                        adulthoodName.Contains("Miraboreasu"))
                    {
                        return false;
                    }
                }

                // 通过所有检查，确认为普通Pawn
                return true;
            }

            /// <summary>
            /// 清理孤儿 hediff 和技能：没有对应特性但由本mod添加的 hediff 和技能
            /// </summary>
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

        #endregion

        #region 成长时刻特性加成补正补丁

        /// <summary>
        /// 补丁：修复原版"成长时刻（生日）授予特性时不应用技能等级/强制热情"的问题。
        ///
        /// 【原版行为（源码依据）】
        /// 1. Pawn_AgeTracker.BirthdayBiological（Verse/Pawn_AgeTracker.cs:585）
        ///    对非玩家派系 / 无需通知的 Pawn（世界 Pawn 池中的封存 Pawn 经 Pawn.TickMothballed
        ///    → Pawn_AgeTracker.AgeTickMothballed 老化后会走到这里）走静默分支：
        ///        pawn.story.traits.GainTrait(trait);
        ///    既不调用 TraitUtility.ApplySkillGainFromTrait（技能等级），
        ///    也不应用 TraitDef.forcedPassions（强制热情）。
        ///    这些世界 Pawn 之后被 RedressPawn 复用为袭击者/访客/商队时，
        ///    就表现为"特性在、加成无"，且全程无异常、无红字。
        /// 2. ChoiceLetter_GrowthMoment.MakeChoices（RimWorld/ChoiceLetter_GrowthMoment.cs:136）
        ///    玩家派系分支调用了 ApplySkillGainFromTrait，但同样不应用 forcedPassions。
        ///
        /// 【本补丁策略】
        /// - BirthdayBiological：前置记录特性快照，后置 diff 出本次新增的特性，补齐技能等级 + 强制热情。
        ///   （玩家派系分支在 BirthdayBiological 阶段不会真正加特性，故此 Postfix 天然 no-op，不会重复叠加。）
        /// - MakeChoices：只补强制热情；技能等级原版已加，重复调用会叠加，故不补。
        /// </summary>
        public static class GrowthMomentTraitBonusPatch
        {
            /// <summary>
            /// 前置补丁：记录生日流程开始前的特性集合快照，通过 __state 传给后置补丁
            /// </summary>
            public static void BirthdayBiological_Prefix(Pawn ___pawn, out List<global::RimWorld.Trait> __state)
            {
                __state = null;

                // 防御性空检查：非人形 Pawn 可能没有 skills 组件
                if (___pawn?.story?.traits == null || ___pawn.skills == null)
                {
                    return;
                }

                // 拷贝一份当前特性列表作为对比基准
                __state = [.. ___pawn.story.traits.allTraits];
            }

            /// <summary>
            /// 后置补丁：diff 出本次生日新增的特性，补齐技能等级与强制热情
            /// </summary>
            public static void BirthdayBiological_Postfix(Pawn ___pawn, List<global::RimWorld.Trait> __state)
            {
                if (__state == null || ___pawn?.story?.traits == null || ___pawn.skills == null)
                {
                    return;
                }

                List<global::RimWorld.Trait> allTraits = ___pawn.story.traits.allTraits;
                for (int i = 0; i < allTraits.Count; i++)
                {
                    global::RimWorld.Trait trait = allTraits[i];
                    if (trait == null)
                    {
                        continue;
                    }

                    // 判断是否是本次生日流程新增的特性（引用比对即可，TraitSet 不会替换已有实例）
                    bool existedBefore = false;
                    for (int j = 0; j < __state.Count; j++)
                    {
                        if (ReferenceEquals(__state[j], trait))
                        {
                            existedBefore = true;
                            break;
                        }
                    }

                    if (existedBefore)
                    {
                        continue;
                    }

                    // 本次新增的特性：原版漏掉了加成，这里补齐
                    ApplySkillGains(___pawn, trait);
                    ApplyForcedPassions(___pawn, trait);
                }
            }

            /// <summary>
            /// 后置补丁：玩家派系在成长时刻选择的特性，补齐原版遗漏的强制热情
            /// （技能等级由原版 MakeChoices 内的 ApplySkillGainFromTrait 处理，此处不可重复应用）
            /// </summary>
            public static void MakeChoices_Postfix(Pawn ___pawn, global::RimWorld.Trait trait)
            {
                if (___pawn?.story?.traits == null || ___pawn.skills == null)
                {
                    return;
                }

                // 玩家可能选择"不选特性"（NoTrait），此时不做任何处理
                if (trait == null || trait == ChoiceLetter_GrowthMoment.NoTrait)
                {
                    return;
                }

                // 二次确认特性确实已存在于 Pawn 身上
                if (!___pawn.story.traits.HasTrait(trait.def))
                {
                    return;
                }

                ApplyForcedPassions(___pawn, trait);
            }

            /// <summary>
            /// 补齐技能等级：直接复用原版工具方法
            /// （其内部已处理 trait.Suppressed 与 skill.PermanentlyDisabled，行为与原版生成期一致）
            /// </summary>
            private static void ApplySkillGains(Pawn pawn, global::RimWorld.Trait trait)
            {
                TraitUtility.ApplySkillGainFromTrait(pawn, trait);
            }

            /// <summary>
            /// 补齐强制热情：复刻 PawnGenerator.GenerateSkills 中 forcedPassions 的强制逻辑
            /// —— 至少赋予 Minor 热情，已是更高热情不降级；TotallyDisabled 的技能跳过（与原版一致）
            /// </summary>
            private static void ApplyForcedPassions(Pawn pawn, global::RimWorld.Trait trait)
            {
                if (trait.def == null || trait.def.forcedPassions.NullOrEmpty())
                {
                    return;
                }

                List<SkillRecord> skills = pawn.skills.skills;
                for (int i = 0; i < skills.Count; i++)
                {
                    SkillRecord record = skills[i];
                    if (record == null || record.TotallyDisabled)
                    {
                        continue;
                    }

                    // TraitDef.RequiresPassion 内部即 forcedPassions.Contains(skill)，与原版调用一致
                    if (!trait.def.RequiresPassion(record.def))
                    {
                        continue;
                    }

                    // 只在无热情时提升为 Minor，避免覆盖已有的 Minor/Major
                    if (record.passion == Passion.None)
                    {
                        record.passion = Passion.Minor;
                    }
                }
            }
        }

        #endregion

        #region UI显示补丁

        /// <summary>
        /// 补丁：特性UI显示增强
        /// 为特性的鼠标悬停信息添加附加的热情、被禁用的技能和免疫的健康状态
        /// </summary>
        public static class Trait_TipString_Patch
        {
            /// <summary>
            /// 特性提示字符串的后置补丁
            /// </summary>
            public static void Postfix(global::RimWorld.Trait __instance, ref string __result)
            {
                if (__instance == null)
                    return;

                TraitDef traitDef = __instance.def;
                if (traitDef == null)
                    return;

                // 检查设置是否启用显示
                if (Qing_Mod.Settings == null)
                    return;

                // 防止重复添加：检查结果中是否已经包含我们的翻译键
                if (__result.Contains("QING_Trait_"))
                    return;

                StringBuilder sb = new();
                sb.Append(__result);

                bool addedAnyContent = false;

                // 添加附加的热情信息
                if (Qing_Mod.Settings.ShowForcedPassions && !traitDef.forcedPassions.NullOrEmpty())
                {
                    sb.AppendLine();
                    sb.AppendLine();
                    sb.AppendLine("QING_Trait_ForcedPassions".Translate().AsTipTitle());

                    foreach (SkillDef skillDef in traitDef.forcedPassions)
                    {
                        if (skillDef != null)
                        {
                            sb.AppendLine(" - " + skillDef.LabelCap);
                        }
                    }
                    addedAnyContent = true;
                }

                // 添加被禁用的技能信息
                if (Qing_Mod.Settings.ShowDisabledWorkTags && traitDef.disabledWorkTags != WorkTags.None)
                {
                    if (addedAnyContent)
                    {
                        sb.AppendLine();
                    }
                    else
                    {
                        sb.AppendLine();
                        sb.AppendLine();
                    }
                    sb.AppendLine("QING_Trait_DisabledWorkTags".Translate().AsTipTitle());

                    // 遍历所有可能的WorkTags值
                    foreach (WorkTags workTag in Enum.GetValues(typeof(WorkTags)))
                    {
                        if (workTag != WorkTags.None && traitDef.disabledWorkTags.HasFlag(workTag))
                        {
                            // 使用WorkTags的翻译键获取中文名称
                            string workTagLabel = ("WorkTag_" + workTag).Translate();
                            sb.AppendLine(" - " + workTagLabel);
                        }
                    }
                    addedAnyContent = true;
                }

                // 添加免疫健康状态信息
                if (Qing_Mod.Settings.ShowImmuneHediffs)
                {
                    var immunityExtension = traitDef.GetModExtension<TraitHediffImmunityExtension>();
                    if (immunityExtension != null && immunityExtension.immuneHediffs != null && immunityExtension.immuneHediffs.Count > 0)
                    {
                        if (addedAnyContent)
                        {
                            sb.AppendLine();
                        }
                        else
                        {
                            sb.AppendLine();
                            sb.AppendLine();
                        }
                        sb.AppendLine("QING_Trait_ImmuneHediffs".Translate().AsTipTitle());

                        // 收集所有有效的健康状态标签
                        List<string> hediffLabels = [];
                        foreach (HediffDef hediffDef in immunityExtension.immuneHediffs)
                        {
                            if (hediffDef != null)
                            {
                                hediffLabels.Add(hediffDef.LabelCap);
                            }
                        }

                        // 用顿号连接并单行显示，前面加上" - "
                        if (hediffLabels.Count > 0)
                        {
                            sb.AppendLine(" - " + string.Join("、", hediffLabels));
                        }
                    }
                }

                // 添加互斥特性信息
                if (Qing_Mod.Settings.ShowConflictingTraits && traitDef.conflictingTraits != null && traitDef.conflictingTraits.Count > 0)
                {
                    if (addedAnyContent)
                    {
                        sb.AppendLine();
                    }
                    else
                    {
                        sb.AppendLine();
                        sb.AppendLine();
                    }
                    sb.AppendLine("QING_Trait_ConflictingTraits".Translate().AsTipTitle());

                    // 收集所有有效的互斥特性标签
                    List<string> conflictingLabels = [];
                    foreach (TraitDef conflictingDef in traitDef.conflictingTraits)
                    {
                        if (conflictingDef != null)
                        {
                            // 尝试获取第一个degree的标签
                            if (conflictingDef.degreeDatas != null && conflictingDef.degreeDatas.Count > 0)
                            {
                                string label = conflictingDef.degreeDatas[0].LabelCap;
                                if (!string.IsNullOrEmpty(label))
                                {
                                    conflictingLabels.Add(label);
                                    continue;
                                }
                            }

                            // 如果degree标签为空，使用特性定义的标签
                            string traitLabel = conflictingDef.LabelCap;

                            // 如果特性标签也为空，使用defName
                            if (string.IsNullOrEmpty(traitLabel))
                            {
                                traitLabel = conflictingDef.defName;
                            }

                            if (!string.IsNullOrEmpty(traitLabel))
                            {
                                conflictingLabels.Add(traitLabel);
                            }
                        }
                    }

                    // 用顿号连接并单行显示，前面加上" - "
                    if (conflictingLabels.Count > 0)
                    {
                        sb.AppendLine(" - " + string.Join("、", conflictingLabels));
                    }
                }

                __result = sb.ToString();
            }
        }

        #endregion
    }
}