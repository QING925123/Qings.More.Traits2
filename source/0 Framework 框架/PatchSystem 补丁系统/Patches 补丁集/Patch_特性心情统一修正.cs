using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.CacheSystem;
using QING_Traits.PatchSystem;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 特性心情统一修正补丁
    /// 替换 Patch_情绪化.cs、特性 刻骨铭心.cs（单特性硬编码），改为 ModExtension 驱动
    ///
    /// 支持的功能：
    ///   1. 心情倍率（全局/单体） - 通过 MoodOffset 事件处理
    ///   2. 持续时间倍率（全局/单体） - 通过 TryGainMemory 补丁处理
    ///   3. 思绪免疫 - 通过 TryGainMemory Prefix 处理
    ///
    /// 流程：
    ///   心情倍率：
    ///     Thought.MoodOffset 计算
    ///       → EventSystem.Thought_MoodOffset_Postfix
    ///         → Qing_EventSystem.OnMoodOffsetCalculated 事件
    ///           → OnMoodModifierCalculated 处理
    ///
    ///   持续时间 & 免疫：
    ///     MemoryThoughtHandler.TryGainMemory
    ///       → TryGainMemoryPrefix（免疫检查）
    ///       → TryGainMemoryPostfix（持续时间修改）
    ///
    /// 配置方式（XML）：
    ///   - 全局心情倍率：mode=Global, multiplier=2.0
    ///   - 单体心情倍率：mode=PerThought, perThoughtEntries
    ///   - 全局持续时间倍率：durationMultiplier=2.0
    ///   - 单体持续时间倍率：perThoughtDurationEntries
    ///   - 思绪免疫：immuneThoughts
    ///
    /// 优势：
    ///   - 新增特性无需写 C# 代码，改 XML 即可
    ///   - 多个特性的效果自动叠加
    /// </summary>
    [StaticConstructorOnStartup]
    public static class Patch_特性心情统一修正
    {
        static Patch_特性心情统一修正()
        {
            // 订阅心情计算事件（心情倍率）
            PatchSystem.Event.PatchManager_Event_事件管理.Qing_EventSystem.OnMoodOffsetCalculated += OnMoodModifierCalculated;
        }

        #region 特性心情扩展查找缓存

        /// <summary>
        /// TraitDef → ModExtension_TraitMoodModifier 查找表。
        ///
        /// 背景：原实现在每次 TryGainMemory（免疫 + 时长）以及每次思绪心情回调里，
        /// 都对角色全部特性逐个调用 traitDef.GetModExtension&lt;T&gt;()——该方法会线性扫描
        /// def.modExtensions；高频获得思绪时这是一笔重复开销。
        /// 特性列表与 ModExtension 在 Def 加载完成后即固定，因此在首次使用时建表，
        /// 之后每次只做一次字典查找。
        /// </summary>
        private static Dictionary<TraitDef, ModExtension_TraitMoodModifier> modifierCache;

        /// <summary>缓存是否已构建（避免对空表反复重建）</summary>
        private static bool modifierCacheBuilt;

        /// <summary>
        /// 确保特性心情扩展缓存已构建。
        /// 由 CacheRegistry（读档 / 新档）调用 Clear 后会重新惰性构建。
        /// </summary>
        private static Dictionary<TraitDef, ModExtension_TraitMoodModifier> GetModifierCache()
        {
            if (modifierCacheBuilt && modifierCache != null)
                return modifierCache;

            Dictionary<TraitDef, ModExtension_TraitMoodModifier> cache = new();
            List<TraitDef> allDefs = DefDatabase<TraitDef>.AllDefsListForReading;
            for (int i = 0; i < allDefs.Count; i++)
            {
                TraitDef traitDef = allDefs[i];
                if (traitDef == null)
                    continue;

                ModExtension_TraitMoodModifier modifier =
                    traitDef.GetModExtension<ModExtension_TraitMoodModifier>();
                if (modifier != null)
                    cache[traitDef] = modifier;
            }

            modifierCache = cache;
            modifierCacheBuilt = true;
            return cache;
        }

        /// <summary>
        /// 取指定特性的心情扩展（缓存查找，替代每次 GetModExtension 线性扫描）
        /// </summary>
        private static ModExtension_TraitMoodModifier GetMoodModifier(TraitDef traitDef)
        {
            if (traitDef == null)
                return null;

            Dictionary<TraitDef, ModExtension_TraitMoodModifier> cache = GetModifierCache();
            return cache.TryGetValue(traitDef, out ModExtension_TraitMoodModifier modifier)
                ? modifier
                : null;
        }

        /// <summary>
        /// 接入 CacheRegistry 的统一清理生命周期。
        /// 作用域 DefDerived：数据完全由 TraitDef 派生。
        /// </summary>
        private sealed class CacheManagerImpl : QingCacheManagerBase
        {
            public static CacheManagerImpl Instance { get; } = new CacheManagerImpl();

            public override string CacheName => "TraitMoodModifierCache";

            public override int ItemCount => modifierCache?.Count ?? 0;

            public override CacheScope Scope => CacheScope.DefDerived;

            public override int ClearPriority => 25;

            public override bool TracksStatistics => false;

            public override void Clear()
            {
                modifierCache = null;
                modifierCacheBuilt = false;
            }
        }

        #endregion

        /// <summary>
        /// 心情倍率计算回调
        /// 遍历 pawn 的所有特性，检查是否有 ModExtension_TraitMoodModifier
        /// </summary>
        private static float? OnMoodModifierCalculated(Pawn pawn, Thought thought, float moodOffset)
        {
            if (moodOffset == 0f)
                return null;

            if (pawn?.story?.traits?.allTraits == null)
                return null;

            float totalMultiplier = 1f;
            bool anyModifier = false;

            foreach (var trait in PatchSystem.Event.PatchManager_Event_事件管理.EventSystemPatches.GetMoodModifiers(pawn))
            {
                if (trait.Suppressed) continue;
                var traitDef = trait.def;
                if (traitDef == null)
                    continue;

                var modifier = GetMoodModifier(traitDef);
                if (modifier == null)
                    continue;

                anyModifier = true;

                switch (modifier.mode)
                {
                    case ThoughtMoodModifierMode.Global:
                        totalMultiplier *= modifier.multiplier;
                        break;

                    case ThoughtMoodModifierMode.PerThought:
                        if (modifier.perThoughtEntries != null && thought.def != null)
                        {
                            for (int j = 0; j < modifier.perThoughtEntries.Count; j++)
                            {
                                var entry = modifier.perThoughtEntries[j];
                                if (entry.thoughtDef == thought.def)
                                {
                                    totalMultiplier *= entry.multiplier;
                                    break;
                                }
                            }
                        }
                        break;
                }
            }

            return anyModifier ? moodOffset * totalMultiplier : null;
        }

        /// <summary>
        /// 补丁：MemoryThoughtHandler.TryGainMemory - 前缀（免疫检查）
        /// 如果 pawn 有任何特性免疫此思绪，则阻止获得该思绪
        /// </summary>
        [HarmonyPatch(typeof(MemoryThoughtHandler), "TryGainMemory",
        [
            typeof(Thought_Memory),
            typeof(Pawn)
        ])]
        [QingPatchOwner("Trait")]
        public static class MemoryThoughtHandler_TryGainMemory_ImmunityPatch
        {
            [HarmonyPrefix]
            public static bool Prefix(MemoryThoughtHandler __instance, Thought_Memory newThought)
            {
                // 防御性检查
                if (newThought == null || __instance?.pawn?.story?.traits?.allTraits == null)
                    return true;

                var thoughtDef = newThought.def;
                if (thoughtDef == null)
                    return true;

                var allTraits = __instance.pawn.story.traits.allTraits;
                for (int i = 0; i < allTraits.Count; i++)
                {
                    if (allTraits[i].Suppressed) continue;
                    var traitDef = allTraits[i].def;
                    if (traitDef == null)
                        continue;

                    var modifier = GetMoodModifier(traitDef);
                    if (modifier == null)
                        continue;

                    // 检查是否免疫此思绪
                    if (modifier.IsImmuneTo(thoughtDef))
                    {
                        return false; // 阻止获得
                    }
                }

                return true; // 正常获得
            }
        }

        /// <summary>
        /// 补丁：MemoryThoughtHandler.TryGainMemory - 后缀（持续时间修改）
        /// 如果 pawn 有任何带持续时间倍率的特性，修改心情持续时间
        /// </summary>
        [HarmonyPatch(typeof(MemoryThoughtHandler), "TryGainMemory",
        [
            typeof(Thought_Memory),
            typeof(Pawn)
        ])]
        [QingPatchOwner("Trait")]
        public static class MemoryThoughtHandler_TryGainMemory_DurationPatch
        {
            [HarmonyPostfix]
            public static void Postfix(MemoryThoughtHandler __instance, Thought_Memory newThought)
            {
                // 防御性检查
                if (newThought == null || __instance?.pawn?.story?.traits?.allTraits == null)
                    return;

                var thoughtDef = newThought.def;
                if (thoughtDef == null)
                    return;

                float totalDurationMultiplier = 1f;
                bool anyDurationModifier = false;

                var allTraits = __instance.pawn.story.traits.allTraits;
                for (int i = 0; i < allTraits.Count; i++)
                {
                    if (allTraits[i].Suppressed) continue;
                    var traitDef = allTraits[i].def;
                    if (traitDef == null)
                        continue;

                    var modifier = GetMoodModifier(traitDef);
                    if (modifier == null)
                        continue;

                    // 获取该思绪的持续时间倍率（优先单体配置，否则全局配置）
                    float durationMult = modifier.GetDurationMultiplier(thoughtDef);
                    if (durationMult != 1f)
                    {
                        anyDurationModifier = true;
                        totalDurationMultiplier *= durationMult;
                    }
                }

                if (anyDurationModifier && totalDurationMultiplier != 1f)
                {
                    // 覆盖持续时间
                    newThought.durationTicksOverride = (int)(thoughtDef.DurationTicks * totalDurationMultiplier);
                }

                // ══════════════════════════════════════════════════════════════════
                // 「记仇」：社交记忆的好感位移放大
                //
                // 为什么不另开一个 Postfix 类：
                //   同一个目标方法（MemoryThoughtHandler.TryGainMemory）上挂两个 Postfix
                //   功能上没问题，但会让「谁在改这条记忆」散落两处，违反项目补丁合并纪律。
                //   因此按主人拍板，统一收口在本方法末尾。
                //
                // 触发条件全部在 AmplifyOpinionOffset 内部判定：
                //   - 拥有「记仇」特性
                //   - 记忆是 Thought_MemorySocial（针对某个人）
                //   - opinionOffset 非 0
                // ══════════════════════════════════════════════════════════════════
                Patch_记仇_恩怨系统.AmplifyOpinionOffset(__instance.pawn, newThought);
            }
        }
    }
}
