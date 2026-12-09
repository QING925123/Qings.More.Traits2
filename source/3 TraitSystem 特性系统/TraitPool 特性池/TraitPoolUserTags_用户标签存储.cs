using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace QING_Traits.TraitPool
{
    /// <summary>
    /// 一个「玩家自定义标签」的存档数据。
    /// </summary>
    /// <remarks>
    /// 【为什么不是 Def】
    /// 运行期无法往 DefDatabase 里塞新的 Def，所以自定义标签只能存成普通对象。
    /// 但池系统需要它长得像 QING_TraitTagDef —— 于是 TraitPoolRegistry.ApplyUserTags()
    /// 会在建索引时把每个 UserTraitTag 包装成一个「内存里的 QING_TraitTagDef 实例」塞进 tagDefs 字典，
    /// 使自定义标签与内置标签在池 key、颜色、排序、筛选上完全同构，抽取端零改动。
    ///
    /// 【key 的生成规则】
    /// 固定为 QING_UserTag_1 / _2 / _3 —— 与槽位绑定而不是与名字绑定。
    /// 这样玩家改名不动 key，已打好的标签归属不会丢；
    /// 删除后同一槽位再次新建也复用同一个 key，逻辑最简单。
    /// </remarks>
    public class UserTraitTag : IExposable
    {
        /// <summary>稳定标识，形如 QING_UserTag_1。改名字时不变。</summary>
        public string key;

        /// <summary>玩家可见的名字。</summary>
        public string label;

        /// <summary>标签颜色（十六进制，不带 #）。</summary>
        public string colorHex = TraitPoolUserTags.DefaultColorHex;

        /// <summary>
        /// 存档。三个字段都是值类型数据，直接 Scribe_Values 即可。
        /// </summary>
        public void ExposeData()
        {
            Scribe_Values.Look(ref key, "key");
            Scribe_Values.Look(ref label, "label");
            Scribe_Values.Look(ref colorHex, "colorHex", TraitPoolUserTags.DefaultColorHex);

            // 读档时字段缺失的兜底：key 必须存在，否则这个标签无法被引用
            if (key.NullOrEmpty())
            {
                key = null;
            }

            if (colorHex.NullOrEmpty())
            {
                colorHex = TraitPoolUserTags.DefaultColorHex;
            }
        }
    }

    /// <summary>
    /// 一条「特性 → 标签」的玩家手动归属。
    /// </summary>
    /// <remarks>
    /// 与 XML 里 QING_TraitTagDef.traitDefNames 的预置归属叠加生效（HashSet 天然去重）。
    /// 用 List 包一层而不是直接存 Dictionary&lt;string, List&lt;string&gt;&gt;，
    /// 是因为 Scribe_Collections 对「值本身又是集合」的字典支持不好，深序列化容易踩坑。
    /// </remarks>
    public class TraitTagAssignment : IExposable
    {
        /// <summary>特性的 defName。</summary>
        public string traitDefName;

        /// <summary>
        /// 玩家是否对这个特性做过显式编辑。
        /// </summary>
        /// <remarks>
        /// 一旦为 true，这个特性的标签集合就完全以玩家的记录为准，
        /// XML 预置归属与 DefModExtension 归属都不再叠加进来。
        /// 这是「内置标签也能取消」的实现基础：没有这个开关，
        /// 玩家点掉内置标签后，下一次 BuildIndex 又会从 XML 把它加回来。
        /// </remarks>
        public bool overrideXml;

        /// <summary>玩家给这个特性打上的标签 key 列表。</summary>
        public List<string> tagKeys = [];

        public void ExposeData()
        {
            Scribe_Values.Look(ref traitDefName, "traitDefName");
            Scribe_Collections.Look(ref tagKeys, "tagKeys", LookMode.Value);
            Scribe_Values.Look(ref overrideXml, "overrideXml", false);

            tagKeys ??= [];
        }
    }

    /// <summary>
    /// 自定义标签的增删改查与色板。
    /// </summary>
    /// <remarks>
    /// 这里只操作存档数据，不碰 TraitPoolRegistry 的索引。
    /// 任何写操作之后调用方都必须调 TraitPoolRegistry.InvalidateCache()，
    /// 让下一次查询重建索引（把新的标签灌进 tagsByTrait）。统一在下面的方法里做完。
    /// </remarks>
    internal static class TraitPoolUserTags
    {
        /// <summary>自定义标签的数量上限。</summary>
        public const int MaxCustomTags = 3;

        /// <summary>新建标签时的默认颜色（中性灰）。</summary>
        public const string DefaultColorHex = "9A9A9A";

        /// <summary>自定义标签的 key 前缀。完整 key 形如 QING_UserTag_1。</summary>
        public const string KeyPrefix = "QING_UserTag_";

        /// <summary>
        /// 可选色板。10 个颜色都经过挑选：在深色设置界面上对比度足够，且彼此区分明显。
        /// 玩家新建/改色时从这个列表里点选，不开放任意取色（避免出现看不清的深色）。
        /// </summary>
        public static readonly string[] PaletteHex =
        [
            "FF6B9D", // 粉
            "E04B4B", // 红
            "E0A93B", // 橙
            "4BA3E0", // 蓝
            "9C6BE0", // 紫
            "4BBE6B", // 绿
            "3BC9C0", // 青
            "C0C0C0", // 灰
            "8B6B4B", // 棕
            "F5E663", // 黄
        ];

        // ═══════════════════════════════════════════════════════════════
        //  读取
        // ═══════════════════════════════════════════════════════════════

        /// <summary>当前已有的自定义标签列表。Settings 未就绪时返回空列表，绝不返回 null。</summary>
        public static List<UserTraitTag> GetCustomTags()
        {
            return Qing_Mod.Settings?.CustomTraitTags ?? [];
        }

        /// <summary>取某个自定义标签的存档对象；找不到返回 null。</summary>
        public static UserTraitTag GetCustomTag(string key)
        {
            if (key.NullOrEmpty())
            {
                return null;
            }

            List<UserTraitTag> tags = GetCustomTags();
            for (int i = 0; i < tags.Count; i++)
            {
                if (tags[i] != null && tags[i].key == key)
                {
                    return tags[i];
                }
            }

            return null;
        }

        /// <summary>自定义标签是否已达上限。</summary>
        public static bool IsFull()
        {
            return GetCustomTags().Count >= MaxCustomTags;
        }

        /// <summary>找一个尚未占用的槽位 key；已满返回 null。</summary>
        public static string FindFreeKey()
        {
            HashSet<string> used = [];
            List<UserTraitTag> tags = GetCustomTags();
            for (int i = 0; i < tags.Count; i++)
            {
                if (tags[i]?.key != null)
                {
                    used.Add(tags[i].key);
                }
            }

            for (int slot = 1; slot <= MaxCustomTags; slot++)
            {
                string candidate = KeyPrefix + slot;
                if (!used.Contains(candidate))
                {
                    return candidate;
                }
            }

            return null;
        }

        // ═══════════════════════════════════════════════════════════════
        //  写入
        // ═══════════════════════════════════════════════════════════════

        /// <summary>
        /// 新建一个自定义标签。已满时返回 null 并保持原状。
        /// </summary>
        /// <param name="label">玩家输入的名字；为空时用「自定义标签 N」兜底。</param>
        /// <param name="colorHex">颜色；为空时用默认灰。</param>
        public static UserTraitTag CreateTag(string label, string colorHex)
        {
            if (Qing_Mod.Settings == null || IsFull())
            {
                return null;
            }

            string key = FindFreeKey();
            if (key.NullOrEmpty())
            {
                return null;
            }

            UserTraitTag tag = new()
            {
                key = key,
                label = label.NullOrEmpty() ? key : label.Trim(),
                colorHex = colorHex.NullOrEmpty() ? DefaultColorHex : colorHex,
            };

            Qing_Mod.Settings.CustomTraitTags ??= [];
            Qing_Mod.Settings.CustomTraitTags.Add(tag);

            TraitPoolRegistry.InvalidateCache();
            return tag;
        }

        /// <summary>改名。名字为空时保留原名。</summary>
        public static void RenameTag(string key, string newLabel)
        {
            UserTraitTag tag = GetCustomTag(key);
            if (tag == null || newLabel.NullOrEmpty())
            {
                return;
            }

            tag.label = newLabel.Trim();
            TraitPoolRegistry.InvalidateCache();
        }

        /// <summary>改颜色。</summary>
        public static void SetTagColor(string key, string colorHex)
        {
            UserTraitTag tag = GetCustomTag(key);
            if (tag == null || colorHex.NullOrEmpty())
            {
                return;
            }

            tag.colorHex = colorHex;
            TraitPoolRegistry.InvalidateCache();
        }

        /// <summary>
        /// 删除一个自定义标签，并把它从所有特性的归属里摘掉。
        /// </summary>
        /// <remarks>
        /// 不做确认弹窗 —— 确认由调用方（标签管理页）负责，
        /// 这一层只管数据一致性：删标签必须同时清理 TraitTagAssignments，
        /// 否则会留下指向不存在标签的悬空引用（表现为标签池查询到不存在的 tag key）。
        /// </remarks>
        public static void DeleteTag(string key)
        {
            if (Qing_Mod.Settings == null || key.NullOrEmpty())
            {
                return;
            }

            List<UserTraitTag> tags = GetCustomTags();
            for (int i = tags.Count - 1; i >= 0; i--)
            {
                if (tags[i]?.key == key)
                {
                    tags.RemoveAt(i);
                }
            }

            // 清理所有特性上对这个标签的引用
            List<TraitTagAssignment> assignments = Qing_Mod.Settings.TraitTagAssignments;
            if (assignments != null)
            {
                for (int i = assignments.Count - 1; i >= 0; i--)
                {
                    TraitTagAssignment assignment = assignments[i];
                    if (assignment?.tagKeys == null)
                    {
                        continue;
                    }

                    assignment.tagKeys.RemoveAll(k => k == key);

                    // 归属清空后整条记录删掉，避免存档里越积越多空壳
                    if (assignment.tagKeys.Count == 0)
                    {
                        assignments.RemoveAt(i);
                    }
                }
            }

            TraitPoolRegistry.InvalidateCache();
        }

        // ═══════════════════════════════════════════════════════════════
        //  特性 ↔ 标签
        // ═══════════════════════════════════════════════════════════════

        /// <summary>取玩家手动给某特性打上的标签 key 集合。永不返回 null。</summary>
        public static HashSet<string> GetAssignedTags(string traitDefName)
        {
            HashSet<string> result = [];
            if (traitDefName.NullOrEmpty())
            {
                return result;
            }

            List<TraitTagAssignment> assignments = Qing_Mod.Settings?.TraitTagAssignments;
            if (assignments == null)
            {
                return result;
            }

            for (int i = 0; i < assignments.Count; i++)
            {
                TraitTagAssignment assignment = assignments[i];
                if (assignment?.traitDefName == traitDefName && assignment.tagKeys != null)
                {
                    for (int j = 0; j < assignment.tagKeys.Count; j++)
                    {
                        result.Add(assignment.tagKeys[j]);
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// 设置某特性的标签集合（覆盖式写回）。
        /// </summary>
        /// <remarks>
        /// 用「整体覆盖」而不是「逐个增删」，是因为编辑器对话框的语义就是「确认时提交最终勾选结果」，
        /// 覆盖写回天然幂等，也不会因为中途取消而留下半套数据。
        /// </remarks>
        public static void SetAssignedTags(string traitDefName, ICollection<string> tagKeys)
        {
            if (Qing_Mod.Settings == null || traitDefName.NullOrEmpty())
            {
                return;
            }

            Qing_Mod.Settings.TraitTagAssignments ??= [];
            List<TraitTagAssignment> assignments = Qing_Mod.Settings.TraitTagAssignments;

            // 先摘掉这个特性的旧归属
            for (int i = assignments.Count - 1; i >= 0; i--)
            {
                if (assignments[i]?.traitDefName == traitDefName)
                {
                    assignments.RemoveAt(i);
                }
            }

            // 再写入新归属。
            // 注意：加了「显式接管」语义后，空集合也必须落一条记录 ——
            // 否则玩家把内置标签全部取消后，XML 预置归属会在下次重建索引时重新长回来。

            TraitTagAssignment fresh = new()
            {
                traitDefName = traitDefName,
                tagKeys = tagKeys == null ? [] : [.. tagKeys],
                overrideXml = true,
            };
            assignments.Add(fresh);

            TraitPoolRegistry.InvalidateCache();
        }

        // ═══════════════════════════════════════════════════════════════
        //  颜色工具
        // ═══════════════════════════════════════════════════════════════

        /// <summary>把十六进制串解析成 Color；失败回退灰色。</summary>
        public static Color ParseColor(string colorHex)
        {
            if (colorHex.NullOrEmpty())
            {
                return Color.gray;
            }

            string hex = colorHex.StartsWith("#") ? colorHex : "#" + colorHex;
            return ColorUtility.TryParseHtmlString(hex, out Color parsed) ? parsed : Color.gray;
        }
    }
}
