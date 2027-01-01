using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using Verse;
using Verse.Sound;
using RimWorld;

namespace QING_Traits
{
    /// <summary>
    /// 特性设置页面模块 - 数据结构和字段
    /// </summary>
    public partial class Qing_Mod
    {
        /// <summary>
        /// 特性行数据结构
        /// </summary>
        private struct TraitRowData
        {
            public RimWorld.TraitDef Def;
            public TraitDegreeData Data;
            /// <summary>预计算的 "{defName}_{degree}" 键，避免热路径反复插值</summary>
            public string Key;
            public string Label;
            public string OriginalLabel;
            public string PlainLabel;
            public string ModSource;
            public string Tooltip;
            public float OriginalCommonality;
        }

        /// <summary>
        /// 所有特性行数据
        /// </summary>
        private static List<TraitRowData> allRows;
        /// <summary>
        /// 特性来源列表
        /// </summary>
        private static List<string> modSources;
        /// <summary>
        /// 构建 allRows 缓存时对应的语言目录名。
        /// 切换语言时原版会重新加载 Def（特性标签被重新翻译），
        /// 但 allRows 是静态缓存不会自动刷新，需借此字段检测语言变化并触发重建。
        /// </summary>
        private static string allRowsLangFolder;
        private static bool allRowsHasGameContext;

        /// <summary>特性行排序脏标记（#22）：重建/切换模式/设置值变更时置 true</summary>
        private static bool rowsNeedSort = true;
        /// <summary>上次排序时记录的 Settings.DisplayRevision</summary>
        private static int lastSortRevision = -1;

        // 只缓存行号。颜色编辑会原地替换行结构体，重绘必须读取最新的 Label。
        private readonly record struct TraitFilterKey(
            List<TraitRowData> Rows, Qing_ModSettings Owner, int DisplayRevision, int PoolVersion,
            SortMode Sort, string Search, string Source, string Pool, bool Active, bool Disabled);

        private static TraitFilterKey lastFilter;
        private static readonly List<int> filteredRowIndices = [];
        private static int filteredGlobalActiveCount;
        private static bool filteredHasEnabled, filteredHasDisabled;
    }
}
