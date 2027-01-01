using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    using QING_Traits.TraitRaritySystem;

    /// <summary>刷新来源、筛选结果和稀有度显示。</summary>
    public partial class Window_GlossaryBook
    {
        // ==================== 浏览器辅助（与之前完全一致） ====================

        private void RefreshBrowserModSources()
        {
            var sources = new HashSet<string>();
            foreach (var def in DefDatabase<TraitDef>.AllDefsListForReading)
            {
                if (TraitAvailability.IsInternal(def)) continue;
                string name = def.modContentPack?.Name ?? "Unknown";
                if (name != "Unknown") sources.Add(name);
            }
            browserModSources = [.. sources.OrderBy(s => s)];
        }

        private void RefreshBrowserFilter()
        {
            browserFilteredEntries.Clear();
            browserScroll = default;

            // 搜索词小写化提到循环外，避免每个特性等级都 ToLower 一次
            bool hasSearch = !string.IsNullOrEmpty(browserSearchText);
            string searchLower = hasSearch ? browserSearchText.ToLower() : null;

            foreach (var def in DefDatabase<TraitDef>.AllDefsListForReading)
            {
                if (TraitAvailability.IsInternal(def)) continue;
                if (tagFilter != null && !TraitPool.TraitPoolRegistry.GetTagsFor(def).Contains(tagFilter)) continue;
                string modName = def.modContentPack?.Name ?? "Unknown";
                foreach (var degreeData in def.degreeDatas)
                {
                    var rarity = TraitColorLoader.GetTraitRarityType(def, degreeData.degree);
                    if (browserRarityFilter >= 0)
                    {
                        if (rarity != FilterIndexToRarity(browserRarityFilter)) continue;
                    }
                    else if (browserRarityFilter == -2)
                    {
                        if (rarity != RarityType.Unset) continue;
                    }

                    if (browserModFilter != "All" && modName != browserModFilter)
                        continue;

                    string displayName = degreeData.LabelCap.ToString().StripTags();

                    if (hasSearch)
                    {
                        if (!displayName.ToLower().Contains(searchLower) &&
                            (degreeData.description == null || !degreeData.description.ToLower().Contains(searchLower)) &&
                            !TraitMechanismExtension.SearchText(def, degreeData).ToLower().Contains(searchLower))
                            continue;
                    }

                    TraitDef capturedDef = def;
                    TraitDegreeData capturedDegree = degreeData;
                    string capturedModName = modName;
                    browserFilteredEntries.Add(new TraitBrowserEntry
                    {
                        def = def,
                        degreeData = degreeData,
                        rarity = rarity,
                        modName = modName,
                        displayName = displayName,
                        tooltip = () => GetTraitFullTooltip(capturedDef, capturedDegree, capturedModName),
                        tooltipId = Gen.HashCombineInt(def.shortHash, degreeData.degree)
                    });
                }
            }

            browserFilteredEntries.Sort((a, b) =>
            {
                if (byName)
                {
                    int byLabel = string.Compare(a.displayName, b.displayName, StringComparison.CurrentCultureIgnoreCase);
                    if (byLabel != 0) return byLabel;
                }
                int ra = GetRaritySortOrder(a.rarity), rb = GetRaritySortOrder(b.rarity);
                if (ra != rb) return ra.CompareTo(rb);
                int cmp = string.Compare(a.def.defName, b.def.defName, StringComparison.Ordinal);
                return cmp != 0 ? cmp : a.degreeData.degree.CompareTo(b.degreeData.degree);
            });

            browserNeedsRefresh = false;
        }

        private static RarityType FilterIndexToRarity(int filterIndex) => filterIndex switch
        {
            0 => RarityType.B,
            1 => RarityType.N,
            2 => RarityType.R,
            3 => RarityType.SR,
            4 => RarityType.SSR,
            5 => RarityType.UR,
            _ => RarityType.Unset
        };

        private static int GetRaritySortOrder(RarityType rarity)
        {
            // 浏览器按零基序号排序，未定档保留原来的末位权重。
            int rank = RarityOrder.Rank(rarity);
            return rank == 0 ? 9 : rank - 1;
        }

        private (string tag, Color color) GetRarityInfo(RarityType rarity)
        {
            EnsureLocalizationCache();
            if (rarityInfoCache.TryGetValue(rarity, out (string tag, Color color) cached))
                return cached;

            if (rarity == RarityType.Unset)
            {
                (string, Color) unset = ("[?]", Color.gray);
                rarityInfoCache[rarity] = unset;
                return unset;
            }

            var def = TraitRarityDefCache.GetRarityDef(rarity);
            if (def != null)
            {
                string label = def.label.Length > 6 ? def.label.Substring(0, 6) : def.label;
                (string, Color) found = ($"[{label}]", def.GetColor());
                rarityInfoCache[rarity] = found;
                return found;
            }

            // 找不到稀有度 Def（初始化早期 / 数据异常）：返回兜底值但不缓存，
            // 避免把错误兜底文本永久锁进缓存
            return rarity switch
            {
                RarityType.B => ("[B]", new Color(0.54f, 0.54f, 0.54f)),
                RarityType.N => ("[N]", Color.white),
                RarityType.R => ("[R]", new Color(0.12f, 0.56f, 1f)),
                RarityType.SR => ("[SR]", new Color(0.61f, 0.19f, 1f)),
                RarityType.SSR => ("[SSR]", new Color(1f, 0.65f, 0f)),
                RarityType.UR => ("[UR]", new Color(1f, 0.19f, 0.19f)),
                _ => ("[?]", Color.gray)
            };
        }
    }
}
