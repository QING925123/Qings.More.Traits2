using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits.TraitPool
{
    /// <summary>
    /// 特性池工具集 —— 给 UI 与外部模块用的只读小帮手。
    ///
    /// 这里只做「取出来、排版好」的活，任何带副作用的抽取逻辑都在 TraitPoolQuery。
    /// </summary>
    internal static class TraitPoolUtility
    {
        /// <summary>标签行前缀的翻译键。中英文本见 Languages 下的 Keyed 文件。</summary>
        public const string TagLineKey = "QING_TraitPool_TagLine";

        /// <summary>
        /// 每个特性的标签行文本缓存。
        ///
        /// 【为什么缓存】GetTagLine 会被「特性悬浮提示」与「突变剂物品说明」反复调用，
        /// 而原实现每次都完整跑一遍 GetTagLabels（遍历归属标签 + 排序 + 逐条 LabelCap）
        /// 再 string.Join 拼一遍。tooltip 显示期间每帧至少一次，叠加多行时更明显。
        ///
        /// 【失效条件】① 索引版本号变化（标签增删改名改色）；② 语言切换（label 被重新翻译）。
        /// </summary>
        private static readonly Dictionary<TraitDef, string> tagLineCache = [];

        private static int tagLineCacheVersion = -1;

        private static string tagLineCacheLangFolder;

        /// <summary>标签池 key 拼接</summary>
        public static string MakeTagPoolKey(string tagDefName)
        {
            return tagDefName.NullOrEmpty() ? "" : TraitPoolRegistry.TagPoolPrefix + tagDefName;
        }

        /// <summary>判断某个 key 是不是虚拟标签池</summary>
        public static bool IsTagPool(string poolKey)
        {
            return !poolKey.NullOrEmpty() &&
                   poolKey.StartsWith(TraitPoolRegistry.TagPoolPrefix, StringComparison.Ordinal);
        }

        /// <summary>取标签的显示名（已本地化）。标签 Def 缺失时回退到 defName。</summary>
        public static string GetTagLabel(string tagDefName)
        {
            QING_TraitTagDef tag = TraitPoolRegistry.GetTagDef(tagDefName);
            if (tag == null)
            {
                return tagDefName ?? "";
            }

            string label = tag.LabelCap;
            return label.NullOrEmpty() ? tag.defName : label;
        }

        /// <summary>取标签的显示颜色。标签 Def 缺失时回退白色。</summary>
        public static Color GetTagColor(string tagDefName)
        {
            QING_TraitTagDef tag = TraitPoolRegistry.GetTagDef(tagDefName);
            return tag?.GetColor() ?? Color.white;
        }

        /// <summary>
        /// 取某特性归属的全部标签显示名，按 displayPriority 升序。
        /// UI 展示「这个特性属于哪些池」时直接用它。
        /// </summary>
        public static List<string> GetTagLabels(TraitDef def)
        {
            IReadOnlySet<string> tags = TraitPoolRegistry.GetTagsFor(def);
            if (tags == null || tags.Count == 0)
            {
                return [];
            }

            List<QING_TraitTagDef> ordered = [];
            foreach (string tagDefName in tags)
            {
                QING_TraitTagDef tag = TraitPoolRegistry.GetTagDef(tagDefName);
                if (tag != null)
                {
                    ordered.Add(tag);
                }
            }

            ordered.Sort((a, b) =>
            {
                int pa = a?.displayPriority ?? 999;
                int pb = b?.displayPriority ?? 999;
                if (pa != pb)
                {
                    return pa.CompareTo(pb);
                }

                return string.CompareOrdinal(a?.defName, b?.defName);
            });

            List<string> result = new List<string>(ordered.Count);
            for (int i = 0; i < ordered.Count; i++)
            {
                string label = ordered[i].LabelCap;
                result.Add(label.NullOrEmpty() ? ordered[i].defName : label);
            }

            // 有标签但全都查不到 Def（打错字）时，至少把原始名露出来，方便排查
            if (result.Count == 0)
            {
                foreach (string tagDefName in tags)
                {
                    result.Add(tagDefName);
                }

                result.Sort(StringComparer.Ordinal);
            }

            return result;
        }

        /// <summary>
        /// 一行式标签描述，形如「特性池：人格、战斗」。
        /// 没有标签时返回空串（调用方自己决定不画）。
        /// </summary>
        public static string GetTagLine(TraitDef def)
        {
            if (def == null)
            {
                return "";
            }

            EnsureTagLineCacheValid();

            if (tagLineCache.TryGetValue(def, out string cached))
            {
                return cached;
            }

            string line = BuildTagLine(def);
            tagLineCache[def] = line;
            return line;
        }

        /// <summary>
        /// 校验标签行缓存是否还新鲜。
        /// 索引换代（标签被增删改名改色）或语言切换都会让同一特性的标签行文本改变。
        /// </summary>
        private static void EnsureTagLineCacheValid()
        {
            int version = TraitPoolRegistry.IndexVersion;
            string langFolder = LanguageDatabase.activeLanguage?.folderName;
            if (version == tagLineCacheVersion
                && string.Equals(langFolder, tagLineCacheLangFolder, StringComparison.Ordinal))
            {
                return;
            }

            tagLineCache.Clear();
            tagLineCacheVersion = version;
            tagLineCacheLangFolder = langFolder;
        }

        /// <summary>真正拼装标签行的那一段，同一个特性只在缓存未命中时执行一次。</summary>
        private static string BuildTagLine(TraitDef def)
        {
            List<string> labels = GetTagLabels(def);
            if (labels.Count == 0)
            {
                return "";
            }

            return TagLineKey.Translate(string.Join("QING_Settings_ListSeparator".Translate().ToString(), labels));
        }

        /// <summary>
        /// 池是否在设置里被启用。缺省视为启用。
        /// 注意：这个开关只影响「抽取」，不影响「展示」——
        /// 关掉的池在设置界面里依然能看到内容，否则玩家没法判断自己关掉的是什么。
        /// </summary>
        public static bool IsPoolEnabled(string poolKey)
        {
            if (poolKey.NullOrEmpty())
            {
                return false;
            }

            Qing_ModSettings settings = Qing_Mod.Settings;
            if (settings?.TraitPoolStates == null)
            {
                return true;
            }

            return !settings.TraitPoolStates.TryGetValue(poolKey, out bool enabled) || enabled;
        }

        /// <summary>
        /// 设置池的启用状态。Settings 未初始化时静默忽略（早期加载阶段的调用安全）。
        /// </summary>
        public static void SetPoolEnabled(string poolKey, bool enabled)
        {
            if (poolKey.NullOrEmpty())
            {
                return;
            }

            Qing_ModSettings settings = Qing_Mod.Settings;
            if (settings?.TraitPoolStates == null)
            {
                return;
            }

            settings.TraitPoolStates[poolKey] = enabled;
        }

        /// <summary>
        /// 取某个池包含的全部 TraitDef（按等级展开会重复，这里去重）。
        /// 用于「这个池里到底有哪些特性」的统计展示。
        /// </summary>
        public static List<TraitDef> GetTraitDefs(string poolKey)
        {
            IReadOnlyList<TraitPoolEntry> entries = TraitPoolRegistry.GetEntries(poolKey);
            List<TraitDef> result = new List<TraitDef>(entries.Count);
            HashSet<TraitDef> seen = [];

            for (int i = 0; i < entries.Count; i++)
            {
                TraitDef def = entries[i].def;
                if (def == null || !seen.Add(def))
                {
                    continue;
                }

                result.Add(def);
            }

            return result;
        }

        /// <summary>
        /// 取某个池的显示名。标签池自动拼成「标签：人格」形式，真实池读 Def 的 label。
        /// </summary>
        public static string GetPoolLabel(string poolKey)
        {
            if (IsTagPool(poolKey))
            {
                // 走带缓存的解析，避免每次绘制都 Substring 一次
                string tagName = TraitPoolRegistry.GetTagNameFromPoolKey(poolKey);
                return "QING_TraitPool_TagPoolLabel".Translate(GetTagLabel(tagName));
            }

            QING_PoolDef pool = TraitPoolRegistry.GetPoolDef(poolKey);
            if (pool == null)
            {
                return poolKey ?? "";
            }

            string label = pool.LabelCap;
            return label.NullOrEmpty() ? pool.defName : label;
        }
    }
}
