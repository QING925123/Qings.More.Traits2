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
    }
}
