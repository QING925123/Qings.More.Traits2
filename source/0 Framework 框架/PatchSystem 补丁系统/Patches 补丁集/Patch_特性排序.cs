using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEngine;
using Verse;
using QING_Traits.CacheSystem;
using QING_Traits.TraitRaritySystem;

namespace QING_Traits
{
    /// <summary>
    /// 特性排序补丁
    /// 在角色界面添加特性排序功能，按稀有度等级排序
    /// 排序顺序：UR > SSR > SR > R > N > B > 未设置
    /// 稀有度读取逻辑与统计按钮保持一致
    /// </summary>
    internal static class TraitSortingPatch
    {
        // 缓存设置状态，避免每帧读取
        private static bool cachedShowButton = false;
        private static int lastSettingsTick = 0;

        // 稳定排序分组缓冲（每帧重复使用，避免 GC 分配）
        // 分组顺序与原版 TraitsSorted 的排序键保持一致：普通 → 被抑制 → 基因来源
        private static readonly List<Trait> bucketNormal = [];
        private static readonly List<Trait> bucketSuppressed = [];
        private static readonly List<Trait> bucketGene = [];

        #region ICacheManager 桥接实现

        /// <summary>
        /// ICacheManager 接口实现的嵌套类
        /// 让排序按钮的设置缓存接入 CacheRegistry 的统一生命周期
        ///
        /// 为什么必须清：lastSettingsTick 保存的是上一个存档的 TicksGame。
        /// 读入一个 tick 更小的存档后，`TicksGame - lastSettingsTick > 60` 会长期为假，
        /// 于是 cachedShowButton 一直停留在旧值 —— 表现为「改了设置但按钮一直不出现/不消失」。
        /// </summary>
        private sealed class CacheManagerImpl : QingCacheManagerBase
        {
            /// <summary>
            /// ICacheManager 单例实例（必须在嵌套类自身，供 CacheRegistry 反射发现）
            /// </summary>
            public static CacheManagerImpl Instance { get; } = new CacheManagerImpl();

            public override string CacheName => "TraitSortSettingsCache";

            public override int ItemCount => cachedShowButton ? 1 : 0;

            /// <summary>
            /// 作用域：Settings —— 缓存的是模组设置项「显示排序按钮」
            /// </summary>
            public override CacheScope Scope => CacheScope.Settings;

            /// <summary>
            /// 清理优先级：150 —— 设置类缓存，排在 ModDetectionUtility(200) 之前
            /// </summary>
            public override int ClearPriority => 150;

            public override void Clear()
            {
                ClearAll();
            }
        }

        #endregion

        /// <summary>
        /// 复位设置缓存
        ///
        /// 由 CacheRegistry 在读档 / 新档 / 改模组设置时调用。
        /// lastSettingsTick 故意设为负数：这样下一帧绘制时 `TicksGame - lastSettingsTick > 60`
        /// 立刻成立，缓存会马上用当前设置重新填充（若设为 0，新档 tick 从 0 开始时会继续阻塞）。
        /// </summary>
        public static void ClearAll()
        {
            cachedShowButton = false;
            lastSettingsTick = -1000;
            ClearSortCaches();
        }

        /// <summary>
        /// 清理 TraitsSorted 结果缓存与稀有度权重缓存
        /// （颜色/自定义稀有度/语言变更，以及读档换档时由下方调用链触发）
        /// </summary>
        public static void ClearSortCaches()
        {
            sortedResultCache = new ConditionalWeakTable<TraitSet, SortCache>();
            rarityWeightCache.Clear();
        }

        /// <summary>TraitsSorted 排序结果缓存：命中条件 = 模式相同且 allTraits 逐项一致（引用+等级+抑制）</summary>
        private sealed class SortCache
        {
            public TraitSortMode mode;
            public Trait[] source;
            public int[] degrees;
            public bool[] suppressed;
            public Trait[] output;
        }

        private static ConditionalWeakTable<TraitSet, SortCache> sortedResultCache = new();

        /// <summary>TraitDef → (degree → 排序权重)；随 ClearSortCaches 失效</summary>
        private static readonly Dictionary<TraitDef, Dictionary<int, int>> rarityWeightCache = [];

        private static int GetCachedRaritySortWeight(TraitDef traitDef, int degree)
        {
            if (traitDef == null) return -1;
            if (!rarityWeightCache.TryGetValue(traitDef, out Dictionary<int, int> byDegree))
            {
                byDegree = [];
                rarityWeightCache[traitDef] = byDegree;
            }
            if (!byDegree.TryGetValue(degree, out int weight))
            {
                weight = GetRaritySortWeight(GetRarityForSorting(traitDef, degree));
                byDegree[degree] = weight;
            }
            return weight;
        }

        private static bool SnapshotMatches(SortCache cache, List<Trait> all)
        {
            Trait[] src = cache.source;
            int[] deg = cache.degrees;
            bool[] sup = cache.suppressed;
            if (src.Length != all.Count) return false;
            for (int i = 0; i < src.Length; i++)
            {
                Trait t = all[i];
                if (!ReferenceEquals(src[i], t)) return false;
                if (t != null && (deg[i] != t.Degree || sup[i] != t.Suppressed)) return false;
            }
            return true;
        }

        private static void CaptureSnapshot(SortCache cache, List<Trait> all)
        {
            int n = all.Count;
            Trait[] src = new Trait[n];
            int[] deg = new int[n];
            bool[] sup = new bool[n];
            for (int i = 0; i < n; i++)
            {
                Trait t = all[i];
                src[i] = t;
                if (t != null)
                {
                    deg[i] = t.Degree;
                    sup[i] = t.Suppressed;
                }
            }
            cache.source = src;
            cache.degrees = deg;
            cache.suppressed = sup;
        }

        /// <summary>
        /// 初始化补丁
        /// </summary>
        public static void Initialize(Harmony harmony)
        {
            try
            {
                Type characterCardUtilityType = AccessTools.TypeByName("CharacterCardUtility");
                if (characterCardUtilityType == null)
                {
                    LogUtil.Warning("找不到 CharacterCardUtility 类型，跳过特性排序按钮补丁");
                }
                else
                {
                    MethodInfo targetMethod = AccessTools.Method(characterCardUtilityType, "DrawCharacterCard");

                    if (targetMethod != null)
                    {
                        var postfix = typeof(TraitSortingPatch).GetMethod("Postfix", BindingFlags.Static | BindingFlags.Public);
                        harmony.Patch(targetMethod, postfix: new HarmonyMethod(postfix));
                    }
                    else
                    {
                        LogUtil.Warning("找不到 CharacterCardUtility.DrawCharacterCard 方法，特性排序按钮已禁用");
                    }
                }

                // ===== 稳定排序补丁 =====
                // 原版 TraitSet.TraitsSorted 使用 List<T>.Sort（introsort，不稳定排序），
                // 且排序键只有“是否基因来源/是否被抑制”两个布尔值，绝大多数特性的键值完全相同。
                // 当特性数量 <16 时 introsort 退化为插入排序（表现为稳定）；≥16 时进入快排分区，
                // 相同键元素的相对顺序被打乱 —— 这正是“超过16个特性就顺序错乱”的根本原因。
                // 这里为 getter 追加 Postfix，按 allTraits 的原始顺序稳定重建，使排序按钮真正生效。
                MethodInfo traitsSortedGetter = AccessTools.PropertyGetter(typeof(TraitSet), "TraitsSorted");
                if (traitsSortedGetter != null)
                {
                    var stablePostfix = typeof(TraitSortingPatch).GetMethod("TraitsSortedPostfix", BindingFlags.Static | BindingFlags.Public);
                    harmony.Patch(traitsSortedGetter, postfix: new HarmonyMethod(stablePostfix));
                }
                else
                {
                    LogUtil.Warning("找不到 TraitSet.TraitsSorted 属性，特性稳定排序已禁用");
                }

                // ===== 新特性物理补入 =====
                // 给 TraitSet.GainTrait 追加 Postfix：自动排序模式下角色获得新特性后，
                // 立即把 allTraits 物理重排，使新特性落到正确位置（显示与物理保持一致）。
                MethodInfo gainTraitMethod = AccessTools.Method(typeof(TraitSet), "GainTrait");
                if (gainTraitMethod != null)
                {
                    var gainPostfix = typeof(TraitSortingPatch).GetMethod("GainTraitPostfix", BindingFlags.Static | BindingFlags.Public);
                    harmony.Patch(gainTraitMethod, postfix: new HarmonyMethod(gainPostfix));
                }
                else
                {
                    LogUtil.Warning("找不到 TraitSet.GainTrait 方法，新特性物理排序已禁用");
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"初始化特性排序补丁时出错: {ex}");
            }
        }

        /// <summary>
        /// 后缀补丁：修正原版 TraitsSorted 的顺序，并让显示顺序与 allTraits 物理顺序一致
        ///
        /// 原版特性数 ≥16 时 List.Sort（不稳定）会打乱同键元素 —— 这正是“超过16个特性就乱序”的根因。
        /// 本补丁按排序模式分两种策略：
        ///   1. 稀有度模式（由高到低 / 由低到高）：以 allTraits 顺序为基础（排除被抑制的基因特性），
        ///      用与 PhysicalSortAllTraits 完全相同的排序键稳定排序 → 显示顺序 == 物理顺序；
        ///   2. 不排序 / 手动排序：按“普通 → 被抑制 → 基因来源”稳定重建，仅修复原版乱序，不干预玩家顺序。
        /// 注意：__result 就是原版的私有临时列表 tmpTraits，只能就地修改内容，不能替换引用。
        /// </summary>
        public static void TraitsSortedPostfix(TraitSet __instance, ref List<Trait> __result)
        {
            try
            {
                if (__instance?.allTraits == null || __result == null || __result.Count <= 1)
                {
                    return;
                }

                List<Trait> all = __instance.allTraits;
                TraitSortMode mode = Qing_Mod.Settings?.traitSortMode ?? TraitSortMode.None;

                // 优化：角色卡每帧读 TraitsSorted —— 命中缓存时只做 O(n) 快照比对 + 列表拷贝，
                // 免去每帧重排/重查稀有度。快照逐项校验（引用+等级+抑制），因此失去同步的风险极低；
                // 模式/颜色/自定义稀有度/读档切换还会显式 ClearSortCaches。
                if (sortedResultCache.TryGetValue(__instance, out SortCache cache)
                    && cache.mode == mode
                    && SnapshotMatches(cache, all))
                {
                    __result.Clear();
                    __result.AddRange(cache.output);
                    return;
                }

                List<Trait> newOutput = new List<Trait>(all.Count);

                // ===== 自动排序模式：显示顺序 = 按 allTraits 稳定排序 =====
                if (mode == TraitSortMode.RarityHighToLow || mode == TraitSortMode.RarityLowToHigh)
                {
                    // 以 allTraits 的真实顺序为基准（排除被抑制的基因特性，与原版显示规则一致）。
                    BuildRaritySorted(all, newOutput, mode, filterSuppressedGene: true);
                }
                else
                {
                    // ===== 不排序 / 手动排序：稳定分组重建，修复原版 ≥16 的乱序 =====
                    bucketNormal.Clear();
                    bucketSuppressed.Clear();
                    bucketGene.Clear();

                    for (int i = 0; i < all.Count; i++)
                    {
                        Trait trait = all[i];
                        if (trait == null) continue;

                        bool fromGene = trait.sourceGene != null;

                        // 与原版一致：基因来源且被抑制的特性不参与显示
                        if (fromGene && trait.Suppressed) continue;

                        if (fromGene) bucketGene.Add(trait);
                        else if (trait.Suppressed) bucketSuppressed.Add(trait);
                        else bucketNormal.Add(trait);
                    }

                    // 就地重建（各分组内保持 allTraits 的原始相对顺序）
                    newOutput.AddRange(bucketNormal);
                    newOutput.AddRange(bucketSuppressed);
                    newOutput.AddRange(bucketGene);
                }

                // 写入缓存（保存输出，避免复用 __result 的引用）
                SortCache fresh = new SortCache
                {
                    mode = mode,
                    output = newOutput.ToArray()
                };
                CaptureSnapshot(fresh, all);
                sortedResultCache.Remove(__instance);
                sortedResultCache.Add(__instance, fresh);

                __result.Clear();
                __result.AddRange(fresh.output);
            }
            catch (Exception ex)
            {
                // 排序仅为显示顺序优化，任何异常都不应影响原版绘制
                LogUtil.Error($"特性排序失败: {ex}");
            }
        }

        /// <summary>
        /// 按当前排序模式对某个角色的 allTraits 做物理重排（破坏性，随存档保存）
        /// 仅“等级由高到低 / 由低到高”生效；“不排序 / 手动排序”直接返回，保留玩家/游戏的原始顺序。
        /// 排序键与 TraitsSortedPostfix 完全一致，保证物理顺序与显示顺序同步。
        /// </summary>
        public static void PhysicalSortAllTraits(Pawn pawn)
        {
            try
            {
                List<Trait> all = pawn?.story?.traits?.allTraits;
                if (all == null || all.Count <= 1) return;

                TraitSortMode mode = Qing_Mod.Settings?.traitSortMode ?? TraitSortMode.None;
                if (mode != TraitSortMode.RarityHighToLow && mode != TraitSortMode.RarityLowToHigh) return;

                // 就地重排：先把每个元素的排序键算好放进静态缓冲，排完再回填原列表，
                // 与显示端共用同一套比较逻辑，保证物理顺序 == 显示顺序。
                BuildRaritySorted(all, all, mode, filterSuppressedGene: false);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"物理排序 allTraits 失败: {ex}");
            }
        }

        /// <summary>
        /// 判断 allTraits 是否已符合当前自动排序模式的物理顺序（零分配，仅逐对比较）。
        /// 排序键与 PhysicalSortAllTraits / TraitsSortedPostfix 完全一致：(稀有度排序权重, Degree)。
        /// </summary>
        private static bool IsPhysicallySorted(List<Trait> all, TraitSortMode mode)
        {
            if (all == null || all.Count <= 1) return true;

            bool highToLow = mode == TraitSortMode.RarityHighToLow;

            // 单次遍历：把上一项的权重/等级带到下一轮，避免每个元素被查两次稀有度
            int prevWeight = 0;
            int prevDegree = 0;
            bool hasPrev = false;

            for (int i = 0; i < all.Count; i++)
            {
                Trait cur = all[i];
                if (cur == null) continue;

                int weightCur = GetCachedRaritySortWeight(cur.def, cur.Degree);
                if (hasPrev)
                {
                    int cmp = prevWeight != weightCur
                        ? prevWeight.CompareTo(weightCur)
                        : prevDegree.CompareTo(cur.Degree);

                    // 由高到低：前一项的键必须 >= 后一项；由低到高：必须 <= 后一项。
                    // 一旦出现逆序，说明 allTraits 尚未按目标顺序物理排列。
                    if (highToLow ? cmp < 0 : cmp > 0)
                    {
                        return false;
                    }
                }

                prevWeight = weightCur;
                prevDegree = cur.Degree;
                hasPrev = true;
            }

            return true;
        }

        /// <summary>排序条目：预存键值，避免比较器反复查字典（struct，不产生堆分配）</summary>
        private struct SortEntry
        {
            public Trait trait;
            public int weight;
            public int degree;
            public int order;
        }

        // 排序用静态缓冲（复用，避免每次排序分配）
        private static readonly List<SortEntry> sortEntries = [];

        private static readonly Comparison<SortEntry> HighToLowComparison = CompareHighToLow;
        private static readonly Comparison<SortEntry> LowToHighComparison = CompareLowToHigh;

        private static int CompareHighToLow(SortEntry a, SortEntry b)
        {
            if (a.weight != b.weight) return b.weight.CompareTo(a.weight);
            if (a.degree != b.degree) return b.degree.CompareTo(a.degree);
            // 原始序号兜底：保证同键元素保持 allTraits 中的相对顺序（等价于 OrderBy 的稳定排序）
            return a.order.CompareTo(b.order);
        }

        private static int CompareLowToHigh(SortEntry a, SortEntry b)
        {
            if (a.weight != b.weight) return a.weight.CompareTo(b.weight);
            if (a.degree != b.degree) return a.degree.CompareTo(b.degree);
            return a.order.CompareTo(b.order);
        }

        /// <summary>
        /// 按稀有度排序并写入 output（稳定：同键按 source 中的原始相对顺序）。
        /// 不动 source 与 output 的引用关系，source 与 output 可以是同一个 List。
        /// </summary>
        private static void BuildRaritySorted(List<Trait> source, List<Trait> output, TraitSortMode mode, bool filterSuppressedGene)
        {
            if (source == null || output == null) return;

            sortEntries.Clear();
            int order = 0;
            for (int i = 0; i < source.Count; i++)
            {
                Trait trait = source[i];
                if (trait == null) continue;
                if (filterSuppressedGene && trait.sourceGene != null && trait.Suppressed) continue;

                sortEntries.Add(new SortEntry
                {
                    trait = trait,
                    weight = GetCachedRaritySortWeight(trait.def, trait.Degree),
                    degree = trait.Degree,
                    order = order++
                });
            }

            sortEntries.Sort(mode == TraitSortMode.RarityHighToLow ? HighToLowComparison : LowToHighComparison);

            // 条目里已经持有 Trait 引用，此时清空原列表是安全的
            output.Clear();
            for (int i = 0; i < sortEntries.Count; i++)
            {
                output.Add(sortEntries[i].trait);
            }

            // 释放缓冲里的引用，避免无谓地延长 Trait 生命周期
            sortEntries.Clear();
        }

        /// <summary>
        /// 物理顺序自愈：仅在稀有度排序模式下，若 allTraits 与目标顺序不符则重排一次。
        /// “不排序 / 手动排序”直接跳过，保留玩家/游戏的原始顺序，不干预手动排序结果。
        /// </summary>
        private static void EnsurePhysicalOrder(Pawn pawn)
        {
            try
            {
                TraitSortMode mode = Qing_Mod.Settings?.traitSortMode ?? TraitSortMode.None;
                if (mode != TraitSortMode.RarityHighToLow && mode != TraitSortMode.RarityLowToHigh) return;

                List<Trait> all = pawn?.story?.traits?.allTraits;
                if (all == null || all.Count <= 1) return;

                if (!IsPhysicallySorted(all, mode))
                {
                    PhysicalSortAllTraits(pawn);
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"物理顺序自愈失败: {ex}");
            }
        }

        /// <summary>
        /// 遍历所有地图/远行队/运输舱中的存活角色，逐个执行物理重排
        /// 仅在切换排序模式时调用（一次性开销）
        /// </summary>
        private static void SortAllPawnsPhysically()
        {
            try
            {
                List<Pawn> pawns = PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive;
                if (pawns == null) return;

                for (int i = 0; i < pawns.Count; i++)
                {
                    PhysicalSortAllTraits(pawns[i]);
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"全角色物理排序失败: {ex}");
            }
        }

        // TraitSet.pawn 是 protected 字段，通过反射读取（只在获得特性时触发，开销可忽略）
        private static readonly FieldInfo traitSetPawnField = AccessTools.Field(typeof(TraitSet), "pawn");

        /// <summary>
        /// 后缀补丁：角色获得新特性后，自动排序模式下立即物理重排 allTraits，
        /// 使新特性自动落到正确位置（显示与物理保持一致）。
        /// </summary>
        public static void GainTraitPostfix(TraitSet __instance)
        {
            try
            {
                Pawn owner = traitSetPawnField?.GetValue(__instance) as Pawn;
                PhysicalSortAllTraits(owner);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"新特性物理排序失败: {ex}");
            }
        }

        /// <summary>
        /// 后缀补丁：在角色卡片绘制后绘制排序按钮
        /// 优化：缓存设置状态，减少每帧读取
        /// </summary>
        public static void Postfix(Rect rect, Pawn pawn)
        {
            // ===== 物理顺序自愈 =====
            // 稀有度排序模式下，保证 allTraits 的物理顺序与显示顺序一致。
            // 为什么放在这里：角色卡绘制是「显示」的必经之路（特性列表与排序按钮都依赖它）；
            // 而 TraitSet.GainTrait 后缀补丁只能覆盖“走 GainTrait”的路径，
            // 角色编辑器等第三方直接改写 allTraits 的路径不会触发它 —— 这正是“显示正确但物理没变”的根因。
            // 该方法自带“已同序则跳过”判断，正常情况下只是一次 O(n) 扫描，无额外 GC。
            EnsurePhysicalOrder(pawn);

            // 每60tick（约1秒）更新一次设置缓存
            if (Find.TickManager.TicksGame - lastSettingsTick > 60)
            {
                // 缓存判定为过期 → 重新读设置，记为未命中
                CacheManagerImpl.Instance.RecordMiss();
                cachedShowButton = Qing_Mod.Settings.showTraitSortButton;
                lastSettingsTick = Find.TickManager.TicksGame;
            }
            else
            {
                // 仍在使用 60 tick 内的缓存值，记为命中
                CacheManagerImpl.Instance.RecordHit();
            }

            if (!cachedShowButton) return;

            if (pawn?.story?.traits?.allTraits == null || pawn.story.traits.allTraits.Count == 0) return;

            DrawSortButton(rect, pawn);
        }

        /// <summary>
        /// 绘制排序设置按钮（多功能按钮）
        /// 点击后弹出选项框，选择排序规则；按钮本身不再直接执行排序
        /// </summary>
        private static void DrawSortButton(Rect cardRect, Pawn pawn)
        {
            // 按钮宽度与高度（宽度按中英文标签取较宽者留足余量）
            float buttonWidth = 104f;
            float buttonHeight = 22f;

            // 贴角色卡窗口右下角放置。
            // 原版 ITab_Pawn_Character.FillTab 以 new Rect(17f, 17f, PawnCardSize.x, PawnCardSize.y) 绘制卡片，
            // 且窗口尺寸 = PawnCardSize + 内边距 × 2，因此卡片四周存在等宽内边距。
            // 用 cardRect.x（即卡片左内边距）反推该边距，让按钮越过卡片边缘、直接贴住窗口右下角；
            // 若其它调用方传入 x=0 的矩形，则退化为贴着卡片右下角，同样不会越界。
            // 注：竖屏/窄窗下仍受窗口尺寸约束，锚定边缘后能自动适配角色卡高度变化（任务/头衔文本会加高卡片）。
            float padding = Mathf.Max(0f, cardRect.x);
            float buttonX = cardRect.xMax + padding - buttonWidth - 3f;
            float buttonY = cardRect.yMax + padding - buttonHeight - 3f;

            Rect buttonRect = new(buttonX, buttonY, buttonWidth, buttonHeight);

            Widgets.DrawHighlightIfMouseover(buttonRect);

            string buttonText = "QING_TraitSortButton".Translate();

            // 显式指定文字居中：原版 Widgets.ButtonText 在 drawBackground=true 时内部已强制
            // MiddleCenter，这里再包一层 Text.Anchor 并传入 overrideTextAnchor 兜底，
            // 避免被上层遗留的 Text.Anchor 影响，确保按钮文字水平/垂直都居中。
            TextAnchor prevAnchor = Text.Anchor;
            Text.Anchor = TextAnchor.MiddleCenter;
            bool clicked = Widgets.ButtonText(buttonRect, buttonText, overrideTextAnchor: TextAnchor.MiddleCenter);
            Text.Anchor = prevAnchor;

            if (clicked)
            {
                OpenSortModeMenu(pawn);
            }

            if (Mouse.IsOver(buttonRect))
            {
                // tooltip 仅保留功能性说明，并附带当前生效的排序模式
                string currentLabel = GetSortModeLabel(Qing_Mod.Settings?.traitSortMode ?? TraitSortMode.None);
                string tooltipText = "QING_TraitSortButton_Tooltip".Translate()
                    + "\n\n" + "QING_TraitSort_Current".Translate(currentLabel);
                TooltipHandler.TipRegion(buttonRect, tooltipText);
            }
        }

        /// <summary>
        /// 弹出排序模式选项框（不排序 / 手动排序 / 等级由高到低 / 等级由低到高）
        /// 选定后立即写入全局设置并持久化，并按模式执行物理重排。
        /// </summary>
        private static void OpenSortModeMenu(Pawn pawn)
        {
            TraitSortMode current = Qing_Mod.Settings?.traitSortMode ?? TraitSortMode.None;

            List<FloatMenuOption> options =
            [
                BuildSortModeOption(TraitSortMode.None, current, pawn),
                BuildSortModeOption(TraitSortMode.Manual, current, pawn),
                BuildSortModeOption(TraitSortMode.RarityHighToLow, current, pawn),
                BuildSortModeOption(TraitSortMode.RarityLowToHigh, current, pawn)
            ];

            // 说明：手动排序已并入上面的 TraitSortMode.Manual 选项，
            // 选中后即打开该角色的手动排序窗口，因此不再额外追加“调整特性顺序…”入口。
            Find.WindowStack.Add(new FloatMenu(options));
        }

        /// <summary>
        /// 构建单个排序模式选项，当前模式前加勾选标记
        /// </summary>
        private static FloatMenuOption BuildSortModeOption(TraitSortMode mode, TraitSortMode current, Pawn pawn)
        {
            string label = GetSortModeLabel(mode);
            if (mode == current)
            {
                label = "✓ " + label;
            }

            return new FloatMenuOption(label, () => SetSortMode(mode, pawn));
        }

        /// <summary>
        /// 应用并持久化排序模式，随后按模式执行相应的物理操作：
        ///   1. 自动排序模式 → 立即把所有角色的 allTraits 物理重排（使物理与显示同步）；
        ///   2. 手动排序模式 → 直接打开该角色的拖拽排序窗口。
        /// </summary>
        private static void SetSortMode(TraitSortMode mode, Pawn pawn)
        {
            if (Qing_Mod.Settings == null) return;

            if (Qing_Mod.Settings.traitSortMode != mode)
            {
                Qing_Mod.Settings.traitSortMode = mode;

                // 持久化到 mod 设置文件（与设置界面关闭时的保存行为保持一致）
                LoadedModManager.GetMod<Qing_Mod>()?.WriteSettings();
            }

            if (mode == TraitSortMode.RarityHighToLow || mode == TraitSortMode.RarityLowToHigh)
            {
                SortAllPawnsPhysically();
            }
            else if (mode == TraitSortMode.Manual && pawn != null)
            {
                Find.WindowStack.Add(new Window_TraitManualSort(pawn));
            }
        }

        /// <summary>
        /// 获取排序模式的本地化显示名
        /// </summary>
        private static string GetSortModeLabel(TraitSortMode mode)
        {
            return mode switch
            {
                TraitSortMode.Manual => "QING_TraitSort_Manual".Translate(),
                TraitSortMode.RarityHighToLow => "QING_TraitSort_HighToLow".Translate(),
                TraitSortMode.RarityLowToHigh => "QING_TraitSort_LowToHigh".Translate(),
                _ => "QING_TraitSort_None".Translate()
            };
        }

        /// <summary>
        /// 获取特性的稀有度（与统计按钮逻辑一致）
        /// 优先检查用户自定义稀有度，如果没有则获取原始稀有度
        /// 供手动排序窗口显示稀有度标签复用
        /// </summary>
        public static RarityType GetRarityForSorting(TraitDef traitDef, int degree)
        {
            if (traitDef == null) return RarityType.Unset;

            // 快路径：没有任何自定义稀有度时不必拼接 "defName_degree" 字符串
            Qing_ModSettings settings = Qing_Mod.Settings;
            if (settings?.CustomTraitRarities != null && settings.CustomTraitRarities.Count > 0)
            {
                // 构建特性键，格式：TraitDefName_degree
                string key = string.Concat(traitDef.defName, "_", degree.ToString());

                // 优先级1：检查用户自定义稀有度（与统计按钮逻辑一致）
                if (settings.CustomTraitRarities.TryGetValue(key, out RarityType customRarity))
                {
                    return customRarity;
                }
            }

            // 优先级2：获取原始稀有度（来自XML定义或列表定义）
            return TraitColorLoader.GetOriginalRarityType(traitDef, degree);
        }

        /// <summary>
        /// 获取稀有度的排序权重
        /// UR=6, SSR=5, SR=4, R=3, N=2, B=1, Unset=-1（排在最后）
        /// </summary>
        private static int GetRaritySortWeight(RarityType rarity)
        {
            return rarity switch
            {
                RarityType.UR => 6,
                RarityType.SSR => 5,
                RarityType.SR => 4,
                RarityType.R => 3,
                RarityType.N => 2,
                RarityType.B => 1,
                RarityType.Unset => -1,
                _ => -1
            };
        }
    }
}
