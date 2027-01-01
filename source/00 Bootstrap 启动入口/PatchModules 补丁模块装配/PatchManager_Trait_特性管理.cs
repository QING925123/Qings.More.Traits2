using HarmonyLib;
using QING_Traits.Utilities;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using Verse;
using QING_Traits.EventBus;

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
                prefix: new HarmonyMethod(typeof(TraitSet_GainTrait_Patch), nameof(TraitSet_GainTrait_Patch.Prefix)),
                postfix: new HarmonyMethod(typeof(TraitSet_GainTrait_Patch), nameof(TraitSet_GainTrait_Patch.GainTrait_Post))
            );

            // 注册特性移除补丁
            harmony.Patch(
                AccessTools.Method(typeof(TraitSet), nameof(TraitSet.RemoveTrait)),
                prefix: new HarmonyMethod(typeof(TraitSet_RemoveTrait_Patch), nameof(TraitSet_RemoveTrait_Patch.Prefix)),
                postfix: new HarmonyMethod(typeof(TraitSet_RemoveTrait_Patch), nameof(TraitSet_RemoveTrait_Patch.RemoveTrait_Post))
            );

            // 注册特性生成补丁
            harmony.Patch(
                AccessTools.Method(typeof(PawnGenerator), "GenerateTraits"),
                postfix: new HarmonyMethod(typeof(TraitSlotFixer), nameof(TraitSlotFixer.Postfix))
                {
                    // HAR 在后置补丁中添加种族强制项和额外特性。按其实际结果补差，未安装时无依赖。
                    after = ["rimworld.erdelf.alien_race.main"]
                }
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
        }

        public void Unpatch(Harmony harmony)
        {
            // 排序模块与本模块共用 Harmony ID，按方法卸载，避免把别的后置补丁一并删掉。
            var gain = AccessTools.Method(typeof(TraitSet), nameof(TraitSet.GainTrait));
            var remove = AccessTools.Method(typeof(TraitSet), nameof(TraitSet.RemoveTrait));
            harmony.Unpatch(gain, AccessTools.Method(typeof(TraitSet_GainTrait_Patch), nameof(TraitSet_GainTrait_Patch.Prefix)));
            harmony.Unpatch(gain, AccessTools.Method(typeof(TraitSet_GainTrait_Patch), nameof(TraitSet_GainTrait_Patch.GainTrait_Post)));
            harmony.Unpatch(remove, AccessTools.Method(typeof(TraitSet_RemoveTrait_Patch), nameof(TraitSet_RemoveTrait_Patch.Prefix)));
            harmony.Unpatch(remove, AccessTools.Method(typeof(TraitSet_RemoveTrait_Patch), nameof(TraitSet_RemoveTrait_Patch.RemoveTrait_Post)));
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
        }

        [HarmonyPatch(typeof(TraitSet), nameof(TraitSet.RecalculateSuppression))]
        [QingPatchOwner("Trait")]
        internal static class TraitSet_RecalculateSuppression_Patch
        {
            private static void Postfix(Pawn ___pawn) => RefreshSuppressedTraitEffects(___pawn);
        }

        [HarmonyPatch(typeof(Pawn_GeneTracker), "Notify_GenesChanged")]
        [QingPatchOwner("Trait")]
        internal static class GeneTracker_NotifyGenesChanged_Patch
        {
            private static void Postfix(Pawn ___pawn) => RefreshSuppressedTraitEffects(___pawn);
        }

        internal static void RefreshSuppressedTraitEffects(Pawn pawn)
        {
            if (Current.ProgramState != ProgramState.Playing || pawn?.story?.traits == null) return;

            Map map = pawn.Map;
            MapTraitCache.Invalidate(map);
            QING_TraitCache.InvalidateColonyCache();
            GlobalBondScanCache.Invalidate(map);
            global::QING_Traits.Patches.BodyPartHealthFactorCache.Invalidate(pawn);
            PatchSystem.Event.PatchManager_Event_事件管理.EventSystemPatches.InvalidateMoodTraits(pawn);
            ThoughtWorker_Reiatsu.Invalidate(map);
            GameComponent_QXFZManager.Instance?.Invalidate(map);
            GameComponent_HediffExtension.MarkAbilityDirty(pawn);
            SoulforgerUtility.Refresh(pawn);
        }

        #region 特性变更相关补丁

        // 同一 Def 可能有不同来源、等级或抑制状态。用引用核对变化，避免同数量替换和排序误判。
        private static bool ContainsInstance(List<global::RimWorld.Trait> traits, global::RimWorld.Trait candidate)
        {
            for (int i = 0; i < traits.Count; i++)
                if (ReferenceEquals(traits[i], candidate)) return true;
            return false;
        }

        private static void NotifyChange(Pawn pawn, global::RimWorld.Trait trait, bool added)
        {
            if (pawn == null || trait?.def == null) return;
            // 非游玩阶段仍需保持部位血量缓存与列表一致，但不派发玩法事件。
            if (global::QING_Traits.Patches.BodyPartHealthFactorCache.IsRelevantTrait(trait.def))
                global::QING_Traits.Patches.BodyPartHealthFactorCache.Invalidate(pawn);
            if (Current.ProgramState != ProgramState.Playing) return;
            if (added)
                Qing_EventManager.Instance?.TriggerEvent(new TraitAddedEvent(pawn, trait) { Generated = PawnGenerator.IsBeingGenerated(pawn) });
            else
                Qing_EventManager.Instance?.TriggerEvent(new TraitRemovedEvent(pawn, trait) { Generated = PawnGenerator.IsBeingGenerated(pawn) });
        }

        // 两对 Prefix/Postfix 各自同类声明。__state 属于本次调用，取消或跳过前置时默认空。
        public static class TraitSet_GainTrait_Patch
        {
            public static bool Prefix(global::RimWorld.Trait trait, bool suppressConflicts, Pawn ___pawn,
                List<global::RimWorld.Trait> ___allTraits, out global::RimWorld.Trait __state)
            {
                __state = null;
                if (trait?.def == CycleDefs.QING_CYJC && ___pawn?.health?.hediffSet?.HasHediff(CycleDefs.QING_WholePerson) == true)
                    return false;
                if (!TraitSet_GainTrait_Setting_Patch.Prefix(trait, suppressConflicts, ___pawn)) return false;
                if (trait != null && !ContainsInstance(___allTraits, trait)) __state = trait;
                return true;
            }

            public static void GainTrait_Post(Pawn ___pawn, List<global::RimWorld.Trait> ___allTraits, global::RimWorld.Trait __state)
            {
                if (__state != null && ContainsInstance(___allTraits, __state))
                    NotifyChange(___pawn, __state, true);
            }
        }

        public static class TraitSet_RemoveTrait_Patch
        {
            public static void Prefix(global::RimWorld.Trait trait, List<global::RimWorld.Trait> ___allTraits,
                out global::RimWorld.Trait __state)
            {
                __state = trait != null && ContainsInstance(___allTraits, trait) ? trait : null;
            }

            public static void RemoveTrait_Post(Pawn ___pawn, List<global::RimWorld.Trait> ___allTraits, global::RimWorld.Trait __state)
            {
                if (__state != null && !ContainsInstance(___allTraits, __state))
                    NotifyChange(___pawn, __state, false);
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
                    if (suppressConflicts || trait.ScenForced || trait.sourceGene != null) return true;
                    // 原版背景强制项不带 ScenForced，按定义和等级匹配，避免被刷新率为零拦截。
                    if (ForcedBy(___pawn.story?.Childhood, trait) || ForcedBy(___pawn.story?.Adulthood, trait))
                        return true;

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

            internal static bool ForcedBy(BackstoryDef story, global::RimWorld.Trait trait)
            {
                if (story?.forcedTraits == null) return false;
                foreach (var entry in story.forcedTraits)
                    if (entry.def == trait.def && entry.degree == trait.Degree) return true;
                return false;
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
                    var settings = Qing_Mod.Settings;
                    if (settings == null || pawn?.story?.traits == null || pawn.ageTracker == null) return;
                    if (Current.ProgramState != ProgramState.Playing && !request.AllowedDevelopmentalStages.Adult()) return;

                    // 生成请求限制的是年龄带来的额外特性数，不能直接拿来裁剪总槽位。
                    if (request.MinimumAgeTraits > 0 || request.MaximumAgeTraits >= 0 ||
                        request.ForcedTraits?.Any(t => t != null) == true ||
                        !IsNormalPawn(pawn)) return;

                    int age = pawn.ageTracker.AgeBiologicalYears;
                    if (ModDetectionUtility.IsBiotechActive && age < 13 &&
                        !(age < 1 ? settings.NoTraitsForBabies : settings.NoTraitsForChildren)) return;

                    AdjustSlots(pawn, request, settings.PickTraitCount(age, pawn));
                }
                catch (Exception ex)
                {
                    LogUtil.Error($"TraitSlotFixer (GenerateTraits) error (pawn generation will continue): {ex}");
                }
            }

            /// <summary>只调整差额。受保护特性占槽，即使目标更小也不删除。儿童同样走正式增减通知。</summary>
            internal static void AdjustSlots(Pawn pawn, PawnGenerationRequest request, int target)
            {
                var traits = pawn.story.traits;
                var all = traits.allTraits;
                if (all.Count == target) return;
                if (all.Count < target)
                {
                    FillSlots(pawn, request, target - all.Count);
                    return;
                }

                // 从快照中无放回抽取，其他补丁拒绝移除时继续尝试剩余候选。
                List<global::RimWorld.Trait> candidates = [];
                // 原版角色类型和 HAR 的种族强制项带 ScenForced，基因项带 sourceGene。
                // 原版背景强制项没有标志，和添加时共用定义及等级匹配，避免误删或整人豁免。
                foreach (var trait in all)
                    if (trait?.def != null && !trait.ScenForced && trait.sourceGene == null &&
                        !TraitSet_GainTrait_Setting_Patch.ForcedBy(pawn.story.Childhood, trait) &&
                        !TraitSet_GainTrait_Setting_Patch.ForcedBy(pawn.story.Adulthood, trait) &&
                        !SexualityTraitDefNames.Contains(trait.def.defName))
                        candidates.Add(trait);

                bool removed = false;
                while (all.Count > target && candidates.Count > 0)
                {
                    int last = candidates.Count - 1;
                    int index = MPSafeRandom.RangeInclusive(0, last, pawn, "TraitSlotRemove", last);
                    var candidate = candidates[index];
                    candidates[index] = candidates[last];
                    candidates.RemoveAt(last);
                    if (!ContainsInstance(all, candidate)) continue;
                    traits.RemoveTrait(candidate);
                    if (!ContainsInstance(all, candidate)) removed = true;
                }
                if (removed) CleanupOrphanedHediffsAndAbilities(pawn);
            }

            // 原版单槽空返回前最多已尝试 500 次。给稀有候选一次额外机会，重复或被否决则单独限次。
            internal static void FillSlots(Pawn pawn, PawnGenerationRequest request, int remaining)
            {
                const int maxEmpty = 2;
                const int maxStalled = 8;
                int attempts = 0, empty = 0, stalled = 0;
                int requested = remaining;
                var traits = pawn.story.traits;
                int target = traits.allTraits.Count + remaining;
                while (remaining > 0 && traits.allTraits.Count < target && empty < maxEmpty && stalled < maxStalled)
                {
                    attempts++;
                    stalled++;
                    var generated = PawnGenerator.GenerateTraitsFor(pawn, 1, request, true);
                    if (generated == null || generated.Count == 0)
                    {
                        empty++;
                        continue;
                    }

                    empty = 0;
                    var candidate = generated[0];
                    if (candidate?.def == null || TraitAvailability.IsInternal(candidate.def)) continue;
                    bool duplicate = false;
                    foreach (var existing in traits.allTraits)
                    {
                        if (existing?.def != candidate.def || existing.Degree != candidate.Degree) continue;
                        duplicate = true;
                        break;
                    }
                    if (duplicate) continue;

                    traits.GainTrait(candidate, false);
                    // 原版无成功返回值。其他模组可拒绝添加，只有实际加入的实例才消耗槽位。
                    if (!ContainsInstance(traits.allTraits, candidate)) continue;
                    remaining--;
                    empty = stalled = 0;
                }

                if (remaining > 0 && Qing_Mod.Settings?.ShowDebugLog == true)
                    LogUtil.Message($"[TraitSlotFixer] {pawn.thingIDNumber} 补槽提前结束，调用 {attempts} 次，成功 {requested - remaining}/{requested}。");
            }

            /// <summary>按原版智能分类接纳人形种族，保留特殊角色与已有大量特性的生成结果。</summary>
            private static bool IsNormalPawn(Pawn pawn)
            {
                if (pawn.RaceProps?.Humanlike != true || pawn.story.traits.allTraits.Count > 4)
                    return false;

                // 检查是否为特殊PawnKind（如黑龙公主、特殊NPC等）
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

                // 检查Backstory是否为特殊背景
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

                // 18 岁生日这条路径（Pawn_AgeTracker.BirthdayBiological）也会随机滚出特性，
                // 和成长时刻三选一是同一类问题：「阅历」类特性不该凭空长在刚成年的小人身上。
                // 先收集、循环结束后统一移除 —— 正序 for 里直接 RemoveAt 会跳过元素。
                List<global::RimWorld.Trait> toRemove = null;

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

                    // 只处理本次新增的内部项与被过滤的阅历项，旧档已有特性不受影响。
                    // 循环后统一移除，避免给待删特性补发技能加成。
                    if (QING_Traits.TraitPool.GrowthMomentTraitFilter.ShouldExclude(trait.def))
                    {
                        (toRemove ??= []).Add(trait);
                        continue;
                    }

                    // 本次新增的特性：原版漏掉了加成，这里补齐
                    ApplySkillGains(___pawn, trait);
                    ApplyForcedPassions(___pawn, trait);
                }

                if (toRemove != null)
                {
                    for (int i = 0; i < toRemove.Count; i++)
                    {
                        global::RimWorld.Trait trait = toRemove[i];
                        if (trait == null)
                        {
                            continue;
                        }

                        // 1.7 的 RemoveTrait 多了 unsuppressConflicts 参数；
                        // 传 false = 只摘掉这个特性，不把当年被它压制的冲突特性放回来
                        ___pawn.story.traits.RemoveTrait(trait, false);
                    }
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
    }
}
