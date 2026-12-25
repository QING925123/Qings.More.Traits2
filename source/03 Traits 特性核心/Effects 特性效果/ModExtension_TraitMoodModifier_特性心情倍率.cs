using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 心情倍率模式
    /// </summary>
    public enum ThoughtMoodModifierMode
    {
        /// <summary>全局模式：该特性的倍率影响所有心情</summary>
        Global,
        /// <summary>单体模式：仅影响 XML 中配置的特定思绪</summary>
        PerThought
    }

    /// <summary>
    /// 单体心情配置条目
    /// </summary>
    public class MoodPerThoughtEntry
    {
        /// <summary>目标思绪定义</summary>
        public ThoughtDef thoughtDef;

        /// <summary>心情倍率</summary>
        public float multiplier = 1f;
    }

    /// <summary>
    /// 单体持续时间配置条目
    /// </summary>
    public class DurationPerThoughtEntry
    {
        /// <summary>目标思绪定义</summary>
        public ThoughtDef thoughtDef;

        /// <summary>持续时间倍率</summary>
        public float multiplier = 1f;
    }

    /// <summary>
    /// 心情统一修改 ModExtension
    /// 挂载在 TraitDef 的 modExtensions 上，支持心情倍率、持续时间倍率、思绪免疫
    ///
    /// 用法示例（全局模式 - 情绪化）：
    /// <TraitDef>
    ///   <defName>QING_QXH</defName>
    ///   <modExtensions>
    ///     <li Class="QING_Traits.ModExtension_TraitMoodModifier">
    ///       <mode>Global</mode>
    ///       <multiplier>2.0</multiplier>
    ///     </li>
    ///   </modExtensions>
    /// </TraitDef>
    ///
    /// 用法示例（单体模式 - 食肉者）：
    /// <TraitDef>
    ///   <defName>QING_SRZ</defName>
    ///   <modExtensions>
    ///     <li Class="QING_Traits.ModExtension_TraitMoodModifier">
    ///       <mode>PerThought</mode>
    ///       <perThoughtEntries>
    ///         <li>
    ///           <thoughtDef>AteMeat</thoughtDef>
    ///           <multiplier>3.0</multiplier>
    ///         </li>
    ///       </perThoughtEntries>
    ///     </li>
    ///   </modExtensions>
    /// </TraitDef>
    ///
    /// 用法示例（全局持续时间 - 刻骨铭心）：
    /// <TraitDef>
    ///   <defName>QING_KGMX</defName>
    ///   <modExtensions>
    ///     <li Class="QING_Traits.ModExtension_TraitMoodModifier">
    ///       <mode>Global</mode>
    ///       <durationMultiplier>2.0</durationMultiplier>
    ///     </li>
    ///   </modExtensions>
    /// </TraitDef>
    ///
    /// 用法示例（思绪免疫 - 铁石心肠）：
    /// <TraitDef>
    ///   <defName>QING_TSXX</defName>
    ///   <modExtensions>
    ///     <li Class="QING_Traits.ModExtension_TraitMoodModifier">
    ///       <immuneThoughts>
    ///         <li>KnowColonistDied</li>
    ///         <li>BondedAnimalDied</li>
    ///       </immuneThoughts>
    ///     </li>
    ///   </modExtensions>
    /// </TraitDef>
    /// </summary>
    public class ModExtension_TraitMoodModifier : DefModExtension
    {
        /// <summary>模式：Global（全部心情）/ PerThought（指定思绪）</summary>
        public ThoughtMoodModifierMode mode = ThoughtMoodModifierMode.Global;

        /// <summary>全局心情倍率（Global 模式下有效）</summary>
        public float multiplier = 1f;

        /// <summary>单体心情倍率配置列表（PerThought 模式下有效）</summary>
        public List<MoodPerThoughtEntry> perThoughtEntries;

        /// <summary>全局持续时间倍率（Global 模式下有效，仅对记忆类心情生效）
        /// 1.0 = 正常，2.0 = 持续时间翻倍，0.5 = 持续时间减半</summary>
        public float durationMultiplier = 1f;

        /// <summary>单体持续时间倍率配置列表（仅对记忆类心情生效）</summary>
        public List<DurationPerThoughtEntry> perThoughtDurationEntries;

        /// <summary>免疫的思绪定义列表（完全不获得这些思绪，仅对记忆类心情生效）</summary>
        public List<ThoughtDef> immuneThoughts;

        /// <summary>
        /// 检查是否免疫指定思绪
        /// </summary>
        /// <param name="thoughtDef">要检查的思绪定义</param>
        /// <returns>是否免疫</returns>
        public bool IsImmuneTo(ThoughtDef thoughtDef)
        {
            if (thoughtDef == null || immuneThoughts == null)
                return false;

            for (int i = 0; i < immuneThoughts.Count; i++)
            {
                if (immuneThoughts[i] == thoughtDef)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// 获取指定思绪的持续时间倍率
        /// 优先使用单体配置，否则使用全局配置
        /// </summary>
        /// <param name="thoughtDef">目标思绪定义</param>
        /// <returns>持续时间倍率</returns>
        public float GetDurationMultiplier(ThoughtDef thoughtDef)
        {
            if (thoughtDef != null && perThoughtDurationEntries != null)
            {
                for (int i = 0; i < perThoughtDurationEntries.Count; i++)
                {
                    if (perThoughtDurationEntries[i].thoughtDef == thoughtDef)
                    {
                        return perThoughtDurationEntries[i].multiplier;
                    }
                }
            }

            return durationMultiplier;
        }
    }
}
