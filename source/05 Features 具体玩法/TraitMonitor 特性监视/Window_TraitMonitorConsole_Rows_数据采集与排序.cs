using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{

    /// <summary>收集角色并构建、筛选和排序监视行。</summary>
    public partial class Window_TraitMonitorConsole
    {
        #region 数据采集与筛选

        /// <summary>把数据标脏：下一帧强制重扫并重建行</summary>
        private void MarkDataDirty()
        {
            dataDirty = true;
        }

        /// <summary>
        /// 重扫当前地图 → 分类 → 筛选 → 排序 → 生成行数据。
        /// 只在「间隔到期 / 数据标脏」时调用，不再是每帧动作。
        /// </summary>
        private void RefreshData(Map map)
        {
            dataDirty = false;
            lastRefreshRealTime = Time.realtimeSinceStartup;

            ScanPawns(map);
            BuildRows();
        }

        /// <summary>重扫当前地图，按分类填充三个标签页的角色缓存</summary>
        private void ScanPawns(Map map)
        {
            for (int i = 0; i < cachedPawns.Length; i++)
            {
                cachedPawns[i].Clear();
            }

            // AllPawnsSpawned 返回 IReadOnlyList<Pawn>，此处只读遍历，无需转 List
            IReadOnlyList<Pawn> all = map.mapPawns.AllPawnsSpawned;
            if (all == null)
            {
                return;
            }

            for (int i = 0; i < all.Count; i++)
            {
                Pawn p = all[i];

                // 过滤：空引用 / 已死亡 / 已销毁 / 未生成 / 非类人
                if (p == null || p.Destroyed || p.Dead || !p.Spawned)
                {
                    continue;
                }

                if (!p.RaceProps.Humanlike)
                {
                    continue;
                }

                cachedPawns[Classify(p)].Add(p);
            }
        }

        /// <summary>
        /// 对当前标签页应用筛选与排序，生成行数据。
        /// 稀有度在筛选阶段就算好并缓存进行数据，排序只做数组比较，不在比较器里反复遍历特性。
        /// </summary>
        private void BuildRows()
        {
            cachedRows.Clear();
            rowsVersion++;

            List<Pawn> source = cachedPawns[currentTab];
            GameComponent_PawnMark markManager = GameComponent_PawnMark.Get();

            bool hasSearch = !string.IsNullOrEmpty(searchText);
            bool rarityFilterActive = rarityFilter != RarityFilterAll;

            for (int i = 0; i < source.Count; i++)
            {
                Pawn pawn = source[i];

                // 缓存可能已失效（角色在两次扫描之间被销毁）
                if (pawn == null || pawn.Destroyed || pawn.Dead || !pawn.Spawned)
                {
                    continue;
                }

                // 仅标记筛选
                if (onlyMarked && (markManager == null || !markManager.IsMarked(pawn)))
                {
                    continue;
                }

                // 稀有度筛选：命中「任一特性的稀有度」（未设置 / 某个等级各自成一类）
                TraitRaritySystem.RarityType highest = HighestRarityOf(pawn);
                if (rarityFilterActive && !MatchesRarityFilter(pawn))
                {
                    continue;
                }

                // 关键字筛选：命中姓名或任一特性名
                if (hasSearch && !MatchesSearch(pawn))
                {
                    continue;
                }

                cachedRows.Add(new PawnRow
                {
                    pawn = pawn,
                    rarity = highest,
                    heightDirty = true
                });
            }

            SortRows();

            // 行集合已重建：宽度相关的高度缓存全部作废
            measureWidth = float.NaN;
        }

        /// <summary>
        /// 排序规则：
        /// 1. 已标记的永远排在前面（标记即「重点关注」，浮到顶部才符合直觉）；
        /// 2. 组内按选定方式排序 —— 姓名（序数忽略大小写）或最高稀有度（高→低）。
        ///
        /// 实现注意：稀有度权重与行对象先配成对再排序。
        /// 不能用「在比较器里 IndexOf 回查索引」的写法——重复元素会让 IndexOf 返回首个匹配位置，
        /// 权重与行就此错位；配成对后每个权重都钉死在它自己的行上，天然免疫重复。
        /// </summary>
        private void SortRows()
        {
            int count = cachedRows.Count;
            if (count <= 1)
            {
                return;
            }

            GameComponent_PawnMark markManager = GameComponent_PawnMark.Get();

            List<SortPair> pairs = new(count);
            for (int i = 0; i < count; i++)
            {
                PawnRow row = cachedRows[i];
                pairs.Add(new SortPair(
                    row,
                    TraitRaritySystem.RarityOrder.Rank(row.rarity),
                    markManager != null && markManager.IsMarked(row.pawn)));
            }

            bool byRarity = sortMode == SortMode.Rarity;

            pairs.Sort((a, b) =>
            {
                // 已标记优先
                if (a.marked != b.marked)
                {
                    return a.marked ? -1 : 1;
                }

                // 组内按稀有度（仅稀有度模式）
                if (byRarity && a.rarityOrder != b.rarityOrder)
                {
                    return b.rarityOrder.CompareTo(a.rarityOrder);
                }

                // 最后一律按姓名序数比较，保证排序结果完全确定
                return string.Compare(a.row.pawn.LabelShortCap, b.row.pawn.LabelShortCap, StringComparison.OrdinalIgnoreCase);
            });

            cachedRows.Clear();
            for (int i = 0; i < pairs.Count; i++)
            {
                cachedRows.Add(pairs[i].row);
            }
        }

        /// <summary>排序配对：行对象 + 预计算的权重标记，避免比较器内回查索引</summary>
        private readonly struct SortPair(PawnRow row, int rarityOrder, bool marked)
        {
            /// <summary>行对象</summary>
            public readonly PawnRow row = row;

            /// <summary>稀有度权重（越大越稀有）</summary>
            public readonly int rarityOrder = rarityOrder;

            /// <summary>是否已标记</summary>
            public readonly bool marked = marked;
        }

        /// <summary>
        /// 角色分类：
        /// 0 = 殖民者（自由殖民者 / 囚犯 / 奴隶，按需求囚犯归入殖民者页）
        /// 1 = 敌人（与玩家敌对）
        /// 2 = 访客（其余类人：中立、盟友、访客等）
        /// </summary>
        private static int Classify(Pawn p)
        {
            if (p.IsFreeColonist || p.IsPrisonerOfColony || p.IsSlaveOfColony)
            {
                return 0;
            }

            if (p.HostileTo(Faction.OfPlayer))
            {
                return 1;
            }

            return 2;
        }

        /// <summary>
        /// 稀有度筛选匹配：遍历该角色的全部特性，任一特性的稀有度命中所选等级即算命中。
        /// 「未设置」单独归一类：只有「所有特性都没配稀有度」的角色才会出现在未设置页签下。
        /// </summary>
        private bool MatchesRarityFilter(Pawn pawn)
        {
            List<Trait> traits = pawn.story?.traits?.allTraits;
            if (traits == null || traits.Count == 0)
            {
                // 无特性角色只在「未设置」视角下有意义
                return rarityFilter == RarityFilterUnset;
            }

            bool anyConfigured = false;

            for (int i = 0; i < traits.Count; i++)
            {
                Trait trait = traits[i];
                if (trait?.def == null)
                {
                    continue;
                }

                TraitRaritySystem.RarityType rarity =
                    TraitRaritySystem.TraitColorLoader.GetTraitRarityType(trait.def, trait.Degree);

                if (rarity == TraitRaritySystem.RarityType.Unset)
                {
                    continue;
                }

                anyConfigured = true;

                if ((int)rarity == rarityFilter)
                {
                    return true;
                }
            }

            // 未选到任何已配置稀有度的特性时，看是否命中「未设置」筛选
            return rarityFilter == RarityFilterUnset && !anyConfigured;
        }

        /// <summary>
        /// 关键字匹配：姓名或任一特性的标签（含大小写不敏感）。
        /// 使用 OrdinalIgnoreCase 而不是 ToLower 比较，避免每次比较都分配新字符串。
        /// </summary>
        private bool MatchesSearch(Pawn pawn)
        {
            if (pawn.LabelShortCap != null
                && pawn.LabelShortCap.IndexOf(searchText, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            List<Trait> traits = pawn.story?.traits?.allTraits;
            if (traits == null)
            {
                return false;
            }

            for (int i = 0; i < traits.Count; i++)
            {
                string label = traits[i]?.LabelCap;
                if (label != null && label.IndexOf(searchText, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>取角色所有特性中的最高稀有度；全部未设置时返回 Unset</summary>
        private static TraitRaritySystem.RarityType HighestRarityOf(Pawn pawn)
        {
            List<Trait> traits = pawn.story?.traits?.allTraits;
            if (traits == null || traits.Count == 0)
            {
                return TraitRaritySystem.RarityType.Unset;
            }

            int best = 0;
            var highest = TraitRaritySystem.RarityType.Unset;
            for (int i = 0; i < traits.Count; i++)
            {
                Trait trait = traits[i];
                if (trait?.def == null)
                {
                    continue;
                }

                var rarity = TraitRaritySystem.TraitColorLoader.GetTraitRarityType(trait.def, trait.Degree);
                int order = TraitRaritySystem.RarityOrder.Rank(rarity);
                if (order > best)
                {
                    best = order;
                    highest = rarity;
                }
            }

            return highest;
        }

        #endregion
    }
}
