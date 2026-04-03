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
    }
}
