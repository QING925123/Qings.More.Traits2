using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 特性兼容标签注入器
    /// 启动时记录每个 TraitDegreeData 的原始描述，再按设置开关把
    /// 「解锁于：&lt;DLC/Mod&gt;」标签统一追加到描述末尾（或剥离还原）。
    ///
    /// 设计要点：
    /// 1. 标签归属由 CompatTagExtension 声明，文案由语言 key 提供，颜色由扩展指定；
    /// 2. 直接改写 description 字段，因此所有显示路径（Tooltip、物品描述、词条手册等）表现一致；
    /// 3. 开关切换时即时重算，无需重启游戏。
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class TraitCompatTagInjector
    {
        /// <summary>
        /// 原始描述缓存（未追加标签），用于开关切换时还原与重新拼接
        /// </summary>
        private static readonly Dictionary<TraitDegreeData, string> originals = [];

        static TraitCompatTagInjector()
        {
            // DefDatabase 加载完成后记录原始描述并首次应用（此时 description 已注入翻译）
            LongEventHandler.ExecuteWhenFinished(() =>
            {
                CaptureOriginals();
                Apply(Qing_Mod.Settings?.ShowTraitCompatTags ?? true);
            });
        }

        /// <summary>
        /// 记录所有特性等级数据的原始描述（仅执行一次）
        /// </summary>
        private static void CaptureOriginals()
        {
            originals.Clear();
            foreach (TraitDef def in DefDatabase<TraitDef>.AllDefs)
            {
                if (def?.degreeDatas == null) continue;
                foreach (TraitDegreeData data in def.degreeDatas)
                {
                    if (data == null) continue;
                    originals[data] = data.description ?? string.Empty;
                }
            }
        }

        /// <summary>
        /// 按开关重建所有特性描述（可重复调用，即时生效）
        /// </summary>
        /// <param name="show">true 显示联动解锁标签；false 剥离标签还原原始描述</param>
        public static void Apply(bool show)
        {
            foreach (TraitDef def in DefDatabase<TraitDef>.AllDefs)
            {
                if (def?.degreeDatas == null) continue;

                // 该特性是否声明了兼容标签扩展
                CompatTagExtension ext = def.GetModExtension<CompatTagExtension>();
                bool valid = show && ext != null && !ext.tagGroup.NullOrEmpty();

                foreach (TraitDegreeData data in def.degreeDatas)
                {
                    if (data == null) continue;
                    if (!originals.TryGetValue(data, out string baseDesc)) continue;

                    // 追加标签时保持与手写格式一致：三个换行后接标签块
                    data.description = valid ? baseDesc + "\n\n\n" + BuildTag(ext) : baseDesc;
                }
            }
        }

        /// <summary>
        /// 组装单条标签文案：&lt;黄色「解锁于：」&gt;&lt;组名颜色 组名&gt;
        /// </summary>
        private static string BuildTag(CompatTagExtension ext)
        {
            string name = ("QING_CompatTag_" + ext.tagGroup).Translate();
            string hex = string.IsNullOrEmpty(ext.colorHex) ? "FFFFFF" : ext.colorHex;
            return $"<color=#FFFF00>{"QING_CompatTag_Prefix".Translate()}</color><color=#{hex}>{name} </color>";
        }
    }
}
