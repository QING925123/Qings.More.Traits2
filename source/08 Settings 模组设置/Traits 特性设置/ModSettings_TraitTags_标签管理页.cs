using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace QING_Traits
{
    /// <summary>
    /// 设置界面 · 标签管理页（特性设置的第二个二级页签）
    /// </summary>
    /// <remarks>
    /// 【这一页解决什么问题】
    /// 池系统本质上是「按口径分类特性」，但玩家并不需要理解「池」这个概念 ——
    /// 他们真正想干的是「给这批特性归个类，然后只看这一类」。
    /// 所以界面层只暴露「标签」：内置 9 个分类标签 + 最多 3 个玩家自定义标签，
    /// 池（包括标签池）在幕后自动生成，玩家一次都不用碰。
    ///
    /// 【为什么不放池的开关】
    /// 池是作者侧的口径（哪些池参与抽取、抽几个、受不受刷新率影响），
    /// 玩家在设置里关掉一个池只会让某个抽取点悄悄刷不出东西，属于给自己埋坑。
    /// 所以这一页只有「看标签 / 建标签 / 改标签 / 删标签 / 给特性打标签」这几件事。
    ///
    /// 【内置标签为什么也能勾掉】
    /// 内置标签的默认归属写在 XML 的 traitDefNames 里，但玩家的每一次显式编辑
    /// 都会在 TraitTagAssignment 上打 overrideXml 标记，索引重建时以玩家记录为准。
    /// 详见 TraitPoolRegistry.ApplyUserTags。
    /// </remarks>
    public partial class Qing_Mod
    {
        /// <summary>标签行高。34 与特性列表行高一致，视觉上更整齐。</summary>
        private const float TraitTagRowHeight = 34f;

        /// <summary>标签页滚动位置。</summary>
        private Vector2 scrollPositionTraitTags = Vector2.zero;

        /// <summary>简化特性列表的行高（比标签行矮，一屏能看更多）。</summary>
        private const float TagAssignRowHeight = 26f;

        /// <summary>特性列表的搜索词。</summary>
        private string tagAssignSearch = string.Empty;

        /// <summary>特性列表的来源筛选（"All" 表示不过滤）。</summary>
        private string tagAssignSource = "All";

        /// <summary>特性列表的池筛选（"All" 表示不过滤）。</summary>
        private string tagAssignPool = "All";

        /// <summary>简化特性列表固定按刷新率排序（由作者决定，玩家不可调）。</summary>

        /// <summary>是否正在按住标签方块横向拖动（批量打 / 取消同一个标签）。</summary>


        /// <summary>拖动中的标签 key —— 只有同一列能连成一片，换列即视为新的拖动。</summary>


        /// <summary>拖动要写入的目标状态（true = 打上，false = 取消）。</summary>


        /// <summary>是否正在按住「粘贴」按钮纵向拖动（批量套用剪贴板里的标签组合）。</summary>
        private bool isDraggingPasteTags;

        /// <summary>刷新率序缓存。随注册表版本 / 设置版本 / 语言切换失效（#26）。</summary>
        private static List<TagPickerEntry> cachedTagPickerEntries;
        private static int cachedTagPickerVersion = -1;
        private static int cachedTagPickerDisplayRevision = -1;
        private static string cachedTagPickerLang;

        /// <summary>来源（模组名）列表缓存。</summary>
        private static List<string> cachedTraitModSources;
        private static int cachedModSourcesVersion = -1;
        private static string cachedModSourcesLang;

        /// <summary>内置标签列表缓存（#26）。</summary>
        private static List<TraitPool.QING_TraitTagDef> cachedBuiltinTagDefs;
        private static int cachedBuiltinTagVersion = -1;
        private static string cachedBuiltinTagLang;

        /// <summary>筛选结果缓存（#26）：筛选条件与数据版本均不变时复用。</summary>
        private static List<TagPickerEntry> cachedFilteredPickerTraits;
        private static string cachedFilterText;
        private static string cachedFilterSource;
        private static string cachedFilterPool;
        private static int cachedFilterVersion = -1;
        private static int cachedFilterDisplayRevision = -1;
        private static string cachedFilterLang;

        private static string CurrentLangFolder => LanguageDatabase.activeLanguage?.folderName;

        /// <summary>
        /// 绘制标签管理页
        /// </summary>
        private void DoTraitTagSettings(Rect inRect)
        {
            List<TraitPool.QING_TraitTagDef> builtinTags = GetBuiltinTagDefs();
            List<TraitPool.UserTraitTag> customTags = TraitPool.TraitPoolUserTags.GetCustomTags();
            IReadOnlyList<TraitPool.QING_TraitTagDef> allTags = TraitPool.TraitPoolRegistry.GetAllTagsSorted();
            bool canCreate = !TraitPool.TraitPoolUserTags.IsFull();

            // 特性列表（给特性打标签用）先算好：外层内容高度要跟着它变，
            // 而且这里刻意不嵌套第二层 ScrollView —— IMGUI 里嵌套滚动会把滚轮事件同时喂给内外两层。
            List<TagPickerEntry> pickerTraits = allTags.Count == 0 ? [] : GetFilteredPickerTraits();

            // 行数粗略估算：说明(2 行高) + 内置标题(1) + 内置标签 + 空档(1) + 自定义标题(1) + 自定义标签 + 新建按钮(1)
            int rowCount = 5 + builtinTags.Count + customTags.Count + (canCreate ? 1 : 0);
            float tagAssignHeight = 12f + 28f
                + (allTags.Count == 0 ? TraitTagRowHeight : 30f + pickerTraits.Count * TagAssignRowHeight);
            float totalHeight = rowCount * TraitTagRowHeight + 20f + tagAssignHeight;

            if (batchHistory.Count > 0)
            {
                DrawBatchUndo(new Rect(inRect.xMax - 148f, inRect.y, 148f, 28f));
                inRect.yMin += 32f;
            }
            Rect viewRect = new(0f, 0f, inRect.width - 20f, totalHeight);
            Widgets.BeginScrollView(inRect, ref scrollPositionTraitTags, viewRect);

            float y = 0f;

            // ── 顶部说明：两行，讲清「标签 → 池筛选」这条链路 ──
            GUI.color = Color.gray;
            Widgets.Label(new Rect(0f, y, viewRect.width, TraitTagRowHeight * 2f), "QING_TraitTag_Intro".Translate());
            GUI.color = Color.white;
            y += TraitTagRowHeight * 2f;

            // ── 内置标签 ──
            Widgets.Label(new Rect(0f, y, viewRect.width, TraitTagRowHeight), "QING_TraitTag_BuiltinHeader".Translate());
            y += TraitTagRowHeight;

            if (builtinTags.Count == 0)
            {
                GUI.color = Color.gray;
                Widgets.Label(new Rect(10f, y, viewRect.width - 10f, TraitTagRowHeight),
                    "QING_TraitTag_BuiltinEmpty".Translate());
                GUI.color = Color.white;
                y += TraitTagRowHeight;
            }
            else
            {
                for (int i = 0; i < builtinTags.Count; i++)
                {
                    DrawTagRow(new Rect(0f, y, viewRect.width, TraitTagRowHeight), builtinTags[i]);
                    y += TraitTagRowHeight;
                }
            }

            y += TraitTagRowHeight * 0.5f;

            // ── 自定义标签 ──
            Widgets.Label(new Rect(0f, y, viewRect.width, TraitTagRowHeight), "QING_TraitTag_CustomHeader".Translate());
            y += TraitTagRowHeight;

            if (customTags.Count == 0)
            {
                GUI.color = Color.gray;
                Widgets.Label(new Rect(10f, y, viewRect.width - 10f, TraitTagRowHeight),
                    "QING_TraitTag_CustomEmpty".Translate());
                GUI.color = Color.white;
                y += TraitTagRowHeight;
            }
            else
            {
                for (int i = 0; i < customTags.Count; i++)
                {
                    DrawCustomTagRow(new Rect(0f, y, viewRect.width, TraitTagRowHeight), customTags[i]);
                    y += TraitTagRowHeight;
                }
            }

            // ── 新建按钮 ──
            if (canCreate)
            {
                Rect createRect = new(0f, y + 4f, 200f, TraitTagRowHeight - 8f);
                if (QingUIControls.Button(createRect, "QING_TraitTag_Create".Translate()))
                {
                    OpenCreateTagDialog(customTags.Count);
                }
            }

            y += TraitTagRowHeight;

            // ── 给特性打标签：简化版特性列表 ──
            y += 12f;
            Widgets.Label(new Rect(0f, y, viewRect.width - 140f, 24f),
                "QING_TraitTag_PickerHeader".Translate());
            using (QingUI.WithAnchor(TextAnchor.MiddleRight))
            {
                GUI.color = Color.gray;
                Widgets.Label(new Rect(viewRect.width - 140f, y, 140f, 24f),
                    "QING_TraitTag_PickerCount".Translate(pickerTraits.Count));
                GUI.color = Color.white;
            }
            y += 28f;

            if (allTags.Count == 0)
            {
                GUI.color = Color.gray;
                Widgets.Label(new Rect(10f, y, viewRect.width - 10f, TraitTagRowHeight),
                    "QING_TraitTag_PickerEmpty".Translate());
                GUI.color = Color.white;
                y += TraitTagRowHeight;
            }
            else
            {
                // 筛选条：搜索 + 来源 + 池。这一页读的是全局特性表（含原版与其它模组），
                // 没有筛选的话想找某一个特性要滚几百行。
                DrawTagAssignFilterBar(y, viewRect.width);
                y += 30f;

                for (int i = 0; i < pickerTraits.Count; i++)
                {
                    Rect rowRect = new(0f, y, viewRect.width, TagAssignRowHeight);

                    // 手动裁剪：几百个特性全画一遍会白烧掉大量 GUI 时间
                    float screenY = rowRect.y - scrollPositionTraitTags.y;
                    if (screenY > inRect.height || screenY + TagAssignRowHeight < 0f)
                    {
                        y += TagAssignRowHeight;
                        continue;
                    }

                    DrawTraitTagAssignRow(rowRect, pickerTraits[i], allTags);
                    y += TagAssignRowHeight;
                }
            }

            Widgets.EndScrollView();

            // 拖动状态收尾：鼠标一松就断，避免滑出列表后还在改数据
            if (Event.current.rawType == EventType.MouseUp)
            {
                isDraggingPasteTags = false;
            }
        }

        /// <summary>
        /// 特性列表顶部的筛选条：搜索框 + 来源下拉 + 池下拉。
        /// </summary>
        private void DrawTagAssignFilterBar(float y, float width)
        {
            Rect searchRect = new(0f, y, 240f, 26f);
            tagAssignSearch = Widgets.TextField(searchRect, tagAssignSearch ?? string.Empty) ?? string.Empty;

            // 来源：与「特性设置」页的「来源」筛选同义，只是这里筛的是整个 TraitDef 表
            Rect sourceRect = new(searchRect.xMax + 10f, y, 190f, 26f);
            string sourceLabel = tagAssignSource == "All"
                ? "QING_TraitTag_SourceAll".Translate()
                : tagAssignSource;
            if (QingUIControls.Button(sourceRect, "QING_TraitTag_SourceLabel".Translate(Truncate(sourceLabel, 18))))
            {
                List<FloatMenuOption> options = [];
                options.Add(new FloatMenuOption("QING_TraitTag_SourceAll".Translate(), delegate
                {
                    tagAssignSource = "All";
                }));

                List<string> sources = GetTraitModSources();
                for (int i = 0; i < sources.Count; i++)
                {
                    string captured = sources[i];
                    options.Add(new FloatMenuOption(captured, delegate
                    {
                        tagAssignSource = captured;
                    }));
                }

                Find.WindowStack.Add(new FloatMenu(options));
            }

            // 池：复用特性列表页那套「玩家可见池」（无限制池 + 级别池 + 标签池）
            Rect poolRect = new(sourceRect.xMax + 10f, y, 190f, 26f);
            string poolLabel = tagAssignPool == "All"
                ? "QING_TraitTag_PoolAll".Translate()
                : TraitPool.TraitPoolUtility.GetPoolLabel(tagAssignPool);
            if (QingUIControls.Button(poolRect, "QING_TraitTag_PoolLabel".Translate(Truncate(poolLabel, 16))))
            {
                List<FloatMenuOption> options = [];
                options.Add(new FloatMenuOption("QING_TraitTag_PoolAll".Translate(), delegate
                {
                    tagAssignPool = "All";
                }));

                List<string> poolKeys = TraitPool.TraitPoolRegistry.GetFilterablePoolKeys();
                for (int i = 0; i < poolKeys.Count; i++)
                {
                    string capturedKey = poolKeys[i];
                    string label = TraitPool.TraitPoolUtility.GetPoolLabel(capturedKey);
                    options.Add(new FloatMenuOption(label, delegate
                    {
                        tagAssignPool = capturedKey;
                    }));
                }

                Find.WindowStack.Add(new FloatMenu(options));
            }

            // 这里刻意不做「排序切换」按钮：简化列表固定按刷新率（几率）降序，
            // 与作者的意图一致 —— 玩家要按名字找东西，用上面的搜索框就够了。
        }

        /// <summary>
        /// 取「内置标签」（XML 里定义的 QING_TraitTagDef）。
        /// </summary>
        /// <remarks>
        /// 运行期自定义标签也会被塞进同一个 tagDefs 字典，靠 key 前缀区分。
        /// 这里筛掉自定义标签，是为了让界面把两类标签分区展示（内置不可删，自定义可删）。
        /// </remarks>
        private static List<TraitPool.QING_TraitTagDef> GetBuiltinTagDefs()
        {
            int version = TraitPool.TraitPoolRegistry.IndexVersion;
            string lang = CurrentLangFolder;
            if (cachedBuiltinTagDefs != null && cachedBuiltinTagVersion == version && cachedBuiltinTagLang == lang)
            {
                return cachedBuiltinTagDefs;
            }

            List<TraitPool.QING_TraitTagDef> result = [];
            IReadOnlyList<TraitPool.QING_TraitTagDef> allTags = TraitPool.TraitPoolRegistry.GetAllTagsSorted();
            for (int i = 0; i < allTags.Count; i++)
            {
                TraitPool.QING_TraitTagDef tag = allTags[i];
                if (tag?.defName.NullOrEmpty() != false)
                {
                    continue;
                }

                if (tag.defName.StartsWith(TraitPool.TraitPoolUserTags.KeyPrefix, StringComparison.Ordinal))
                {
                    continue;
                }

                result.Add(tag);
            }

            cachedBuiltinTagDefs = result;
            cachedBuiltinTagVersion = version;
            cachedBuiltinTagLang = lang;
            return result;
        }

        /// <summary>
        /// 绘制一行内置标签：色块 + 名字 + 条目数（内置标签不可删除、不可改名）。
        /// </summary>
        private static void DrawTagRow(Rect row, TraitPool.QING_TraitTagDef tag)
        {
            DrawTagSwatch(row, tag.GetColor());

            Rect labelRect = new(row.x + 26f, row.y, row.width - 130f, row.height);
            Widgets.Label(labelRect, tag.LabelCap);

            int count = TraitPool.TraitPoolRegistry.GetEntryCount(tag.GetPoolKey());
            Rect countRect = new(row.xMax - 96f, row.y, 96f, row.height);
            using (QingUI.WithAnchor(TextAnchor.MiddleRight))
            {
                GUI.color = Color.gray;
                Widgets.Label(countRect, "QING_TraitPool_EntryCount".Translate(count));
                GUI.color = Color.white;
            }

            if (!tag.description.NullOrEmpty())
            {
                TooltipHandler.TipRegion(row, tag.description);
            }
        }

        /// <summary>
        /// 绘制一行自定义标签：色块 + 名字（可点击改名）+ 换色 + 删除。
        /// </summary>
        private void DrawCustomTagRow(Rect row, TraitPool.UserTraitTag userTag)
        {
            if (userTag == null)
            {
                return;
            }

            DrawTagSwatch(row, TraitPool.TraitPoolUserTags.ParseColor(userTag.colorHex));

            // 名字本身是个按钮：点一下弹改名窗
            Rect nameRect = new(row.x + 26f, row.y + 4f, row.width - 220f, row.height - 8f);
            if (QingUIControls.Button(nameRect, userTag.label ?? userTag.key))
            {
                string key = userTag.key;
                Find.WindowStack.Add(new Dialog_TraitTagName("QING_TraitTag_RenameTitle".Translate(),
                    userTag.label, newLabel => TraitPool.TraitPoolUserTags.RenameTag(key, newLabel)));
            }

            // 换色：弹色盘，点一下色块就换（比列一串十六进制码好认）
            Rect colorRect = new(row.xMax - 186f, row.y + 4f, 90f, row.height - 8f);
            if (QingUIControls.Button(colorRect, "QING_TraitTag_ChangeColor".Translate()))
            {
                string key = userTag.key;
                Find.WindowStack.Add(new Dialog_TraitTagColor(userTag.colorHex,
                    hex => TraitPool.TraitPoolUserTags.SetTagColor(key, hex)));
            }

            // 删除：给一次确认，避免误触
            Rect deleteRect = new(row.xMax - 90f, row.y + 4f, 90f, row.height - 8f);
            if (QingUIControls.Button(deleteRect, "QING_TraitTag_Delete".Translate()))
            {
                string key = userTag.key;
                string label = userTag.label ?? key;
                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                    "QING_TraitTag_DeleteConfirm".Translate(label),
                    () => TraitPool.TraitPoolUserTags.DeleteTag(key)));
            }
        }

        /// <summary>
        /// 简化列表的一行：一个「特性 + 档位」组合。口径与「特性列表」页的行完全一致。
        /// </summary>
        /// <remarks>
        /// 必须按 (TraitDef, TraitDegreeData) 建行，不能只按 TraitDef。
        /// 反例：Humanoid Alien Races 的 xenophile / xenophobe 就是同一个 TraitDef 的两个档位，
        /// 只按 TraitDef 建行会少画出一行。
        /// </remarks>
        private struct TagPickerEntry
        {
            public TraitDef Def;
            public TraitDegreeData Data;
            public string Label;
            public string PlainLabel;
            public string ModSource;

            /// <summary>
            /// 悬浮提示的惰性取值器（构建缓存时创建一次，之后每帧零分配）。
            ///
            /// 【为什么要有它】旧写法是 TooltipHandler.TipRegion(rect, GetDetailedTraitTip(def, data))，
            /// 字符串在调用处就已经求值 —— 于是每帧每一条可见行都要现造一个临时 Pawn
            /// （CreateTemporaryPawn 里还带全部 SkillRecord、HediffSet、Ideo、Genes……）外加 StringBuilder。
            /// 改传委托后，只有鼠标真正停在那一行、tooltip 正在显示时才会求值。
            /// </summary>
            public Func<string> TipGetter;

            /// <summary>
            /// tooltip 在 TooltipHandler 里的稳定唯一 id。
            /// 同一行跨帧必须一致，否则 activeTips 里会反复新建条目导致提示闪烁。
            /// </summary>
            public int TipId;
        }

        /// <summary>取全部 (特性 × 档位) 行，按几率降序、同几率按名字。</summary>
        private static List<TagPickerEntry> GetTagPickerEntriesByRefreshRate()
        {
            int version = TraitPool.TraitPoolRegistry.IndexVersion;
            int displayRevision = Settings?.DisplayRevision ?? 0;
            string lang = CurrentLangFolder;
            if (cachedTagPickerEntries != null
                && cachedTagPickerVersion == version
                && cachedTagPickerDisplayRevision == displayRevision
                && cachedTagPickerLang == lang)
            {
                return cachedTagPickerEntries;
            }

            // 版本/语言变化：丢弃条目缓存并连带丢弃来源列表与筛选缓存
            cachedTagPickerEntries = BuildTagPickerEntries();

            // 排序规则照搬「特性列表」页：OrderByDescending(commonality).ThenBy(PlainLabel)
            cachedTagPickerEntries.Sort(CompareEntriesByRefreshRate);
            cachedTagPickerVersion = version;
            cachedTagPickerDisplayRevision = displayRevision;
            cachedTagPickerLang = lang;
            cachedTraitModSources = null;
            cachedFilteredPickerTraits = null;
            return cachedTagPickerEntries;
        }

        /// <summary>把整个特性表摊平成 (特性 × 档位) 行。</summary>
        private static List<TagPickerEntry> BuildTagPickerEntries()
        {
            List<TagPickerEntry> rows = [];

            // 与「特性列表」页一致：先把 TraitDef 按 defName 排一遍，保证同一个 def 的多个档位挨在一起
            List<TraitDef> defs = new(DefDatabase<TraitDef>.AllDefsListForReading);
            defs.Sort((a, b) => string.Compare(a?.defName, b?.defName, StringComparison.Ordinal));

            for (int i = 0; i < defs.Count; i++)
            {
                TraitDef def = defs[i];
                if (def == null || TraitAvailability.IsInternal(def))
                {
                    continue;
                }

                string modSource = def.modContentPack?.Name ?? "Unknown";

                if (def.degreeDatas.NullOrEmpty())
                {
                    rows.Add(MakeEntry(def, null, modSource));
                    continue;
                }

                for (int j = 0; j < def.degreeDatas.Count; j++)
                {
                    rows.Add(MakeEntry(def, def.degreeDatas[j], modSource));
                }
            }

            return rows;
        }

        /// <summary>造一行。名字取法与「特性列表」页 DrawRow 一致：degreeData.label ?? def.label。</summary>
        private static TagPickerEntry MakeEntry(TraitDef def, TraitDegreeData data, string modSource)
        {
            string raw = data != null && !data.label.NullOrEmpty() ? data.label : def.label;
            if (raw.NullOrEmpty())
            {
                raw = def.defName;
            }

            TagPickerEntry entry = new()
            {
                Def = def,
                Data = data,
                Label = raw,
                PlainLabel = raw.StripTags(),
                ModSource = modSource,
                // 提示文本走惰性委托：闭包在这里（构建期）创建一次，
                // 之后每帧只是把同一个委托塞给 TooltipHandler，不再构造任何对象。
                // data 为 null 时（没有 degreeDatas 的特性）回退到 def.description，
                // 与旧版 DrawTraitTagAssignRow 的两分支行为一致。
                TipGetter = () => data != null
                    ? GetDetailedTraitTip(def, data)
                    : (def.description ?? string.Empty),
                // defName 的稳定哈希 + 档位：同一行跨帧恒定，同 def 的不同档位也不会撞。
                // StableStringHash 是原版专为「跨运行稳定」提供的哈希，比 string.GetHashCode 靠谱。
                TipId = GenText.StableStringHash(def.defName) * 31 + (data?.degree ?? int.MinValue),
            };

            return entry;
        }

        /// <summary>排序比较器：刷新率从高到低，同几率按名字。</summary>
        private static int CompareEntriesByRefreshRate(TagPickerEntry a, TagPickerEntry b)
        {
            float ca = GetEntryCommonality(a);
            float cb = GetEntryCommonality(b);
            if (Math.Abs(ca - cb) > 0.0001f)
            {
                return cb.CompareTo(ca);
            }

            return CompareEntriesByName(a, b);
        }

        /// <summary>排序比较器：纯按名字（与画行同一份字符串，不会再出现比较键全空）。</summary>
        private static int CompareEntriesByName(TagPickerEntry a, TagPickerEntry b)
        {
            return string.Compare(a.PlainLabel, b.PlainLabel, StringComparison.CurrentCulture);
        }

        /// <summary>排序用几率：这一档的实际刷新率。</summary>
        private static float GetEntryCommonality(TagPickerEntry entry)
        {
            if (entry.Def == null || entry.Data == null)
            {
                return 0f;
            }

            return Settings.GetCommonality(entry.Def, entry.Data);
        }
        /// <summary>取全部特性来源（模组名），去重排序（只算一次）。</summary>
        private static List<string> GetTraitModSources()
        {
            int version = TraitPool.TraitPoolRegistry.IndexVersion;
            string lang = CurrentLangFolder;
            if (cachedTraitModSources != null && cachedModSourcesVersion == version && cachedModSourcesLang == lang)
            {
                return cachedTraitModSources;
            }

            HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
            List<string> result = [];
            List<TagPickerEntry> all = GetTagPickerEntriesByRefreshRate();
            for (int i = 0; i < all.Count; i++)
            {
                string name = all[i].ModSource;
                if (name.NullOrEmpty())
                {
                    continue;
                }

                if (seen.Add(name))
                {
                    result.Add(name);
                }
            }

            result.Sort(StringComparer.OrdinalIgnoreCase);
            cachedTraitModSources = result;
            cachedModSourcesVersion = version;
            cachedModSourcesLang = lang;
            return cachedTraitModSources;
        }

        /// <summary>按当前搜索词、来源、池过滤 (特性 × 档位) 行。</summary>
        private List<TagPickerEntry> GetFilteredPickerTraits()
        {
            // 固定刷新率序（玩家不可调），缓存里已经排好
            List<TagPickerEntry> all = GetTagPickerEntriesByRefreshRate();
            string needle = (tagAssignSearch ?? string.Empty).Trim();
            bool byText = needle.Length > 0;
            bool bySource = tagAssignSource != "All";
            bool byPool = tagAssignPool != "All";

            if (!byText && !bySource && !byPool)
            {
                return all;
            }

            // 筛选结果缓存（#26）：条件与数据版本都没变时直接复用上一帧结果
            int version = TraitPool.TraitPoolRegistry.IndexVersion;
            int displayRevision = Settings?.DisplayRevision ?? 0;
            string lang = CurrentLangFolder;
            if (cachedFilteredPickerTraits != null
                && cachedFilterVersion == version
                && cachedFilterDisplayRevision == displayRevision
                && cachedFilterLang == lang
                && cachedFilterText == needle
                && cachedFilterSource == tagAssignSource
                && cachedFilterPool == tagAssignPool)
            {
                return cachedFilteredPickerTraits;
            }

            List<TagPickerEntry> result = [];
            for (int i = 0; i < all.Count; i++)
            {
                TagPickerEntry entry = all[i];
                if (entry.Def == null)
                {
                    continue;
                }

                // 名字和 defName 都能搜，方便按内部名定位
                if (byText
                    && entry.PlainLabel.IndexOf(needle, StringComparison.OrdinalIgnoreCase) < 0
                    && entry.Def.defName.IndexOf(needle, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                if (bySource && !entry.ModSource.Equals(tagAssignSource, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (byPool && !TraitMatchesPool(entry, tagAssignPool))
                {
                    continue;
                }

                result.Add(entry);
            }

            // 这里刻意不再 result.Sort(CompareEntriesByRefreshRate)：
            // 源列表 cachedTagPickerEntries 在构建时就是按同一个比较器排好序的，
            // 而筛选只是按原顺序取子集 —— 子集天然有序。
            // 旧代码每帧白跑一遍 O(n log n) 排序，且每次比较都要进 GetCommonality 拼一次字符串键。
            cachedFilteredPickerTraits = result;
            cachedFilterText = needle;
            cachedFilterSource = tagAssignSource;
            cachedFilterPool = tagAssignPool;
            cachedFilterVersion = version;
            cachedFilterDisplayRevision = displayRevision;
            cachedFilterLang = lang;
            return result;
        }

        /// <summary>这一行（特性 + 档位）是否落在该池里。</summary>
        private static bool TraitMatchesPool(TagPickerEntry entry, string poolKey)
        {
            if (entry.Def == null || poolKey.NullOrEmpty())
            {
                return false;
            }

            TraitDegreeData data = entry.Data;
            if (data == null && !entry.Def.degreeDatas.NullOrEmpty())
            {
                data = entry.Def.degreeDatas[0];
            }

            if (data == null)
            {
                return false;
            }

            return TraitPool.TraitPoolRegistry.PoolContains(poolKey, entry.Def, data);
        }

        /// <summary>
        /// 绘制简化特性列表的一行：特性名 + 右侧每个标签一个开关方块 + 复制 / 粘贴。
        /// </summary>
        /// <remarks>
        /// 这里画的是「当前实际归属」（含 XML 预置与玩家手动两层合并后的结果）。
        /// 点掉内置标签同样能生效：SetAssignedTags 会给这条记录打 overrideXml，
        /// 之后索引重建就以玩家记录为准，不会再被 XML 加回来。
        /// </remarks>
        /// <summary>
        /// 画一行「特性 + 设置标签按钮 + 复制 / 粘贴」。
        /// </summary>
        /// <remarks>
        /// 标签不再横排成一列色块 —— 自定义标签以后会长到几十个，横排必然撑爆行宽。
        /// 改成二级按钮：一级只放一个「设置标签」，点开才是一个勾选列表，
        /// 列表里点一下亮、再点一下灰下去，即时生效。
        /// </remarks>
        private void DrawTraitTagAssignRow(Rect rowRect, TagPickerEntry entry, IReadOnlyList<TraitPool.QING_TraitTagDef> allTags)
        {
            // 行是按 (特性 × 档位) 建的；标签仍按 TraitDef 归属 —— 同一 def 的所有档位共享一套标签
            TraitDef def = entry.Def;
            if (def == null || allTags == null || allTags.Count == 0)
            {
                return;
            }

            IReadOnlySet<string> current = TraitPool.TraitPoolRegistry.GetTagsFor(def);

            const float icon = 20f;
            const float iconGap = 4f;
            const float tagButtonWidth = 110f;

            // ── 右侧控件从右往左摆：粘贴 → 复制 → 设置标签 ──
            float bx = rowRect.xMax - icon - iconGap;

            Rect pasteRect = new(bx - icon, rowRect.y + 3f, icon, icon);
            bx -= icon + iconGap;

            Rect copyRect = new(bx - icon, rowRect.y + 3f, icon, icon);
            bx -= icon + iconGap;

            Rect tagButtonRect = new(bx - tagButtonWidth, rowRect.y + 1f, tagButtonWidth, TagAssignRowHeight - 2f);
            bx -= tagButtonWidth + iconGap;

            // ── 左侧：特性名 ──
            // 宽度按「按钮左边还剩多少」现算，再夹一个下限 —— 任何布局异常都不该把文字挤成负宽度
            float labelWidth = Mathf.Max(80f, bx - rowRect.x - 6f);
            Rect labelRect = new(rowRect.x + 4f, rowRect.y, labelWidth, rowRect.height);

            // 名字在 MakeEntry 里就算好了（degreeData.label ?? def.label），
            // 与「特性设置」页的 DrawRow 同一口径 —— 不用 def.LabelCap，那个在本工程 1.7 上取不到文本。
            using (QingUI.WithAnchor(TextAnchor.MiddleLeft))
            {
                Widgets.Label(labelRect, entry.Label);
            }

            // 细节 tooltip 用这一档自己的 degreeData，而不是 def.degreeDatas[0]。
            // 传 TipSignal（textGetter 重载）而不是字符串：求值推迟到「真的显示 tooltip」那一刻，
            // 每帧的开销从「每可见行造一个临时 Pawn」降到「悬停那一行才造」。
            // uniqueId 用行数据里预置的 TipId，保证同一行跨帧稳定。
            if (entry.TipGetter != null)
            {
                TraitMechanismHover.Selection(labelRect, def, entry.Data, new TipSignal(entry.TipGetter, entry.TipId));
            }
            else
            {
                TooltipHandler.TipRegion(labelRect, def.description ?? string.Empty);
            }

            // ── 设置标签（二级入口） ──
            string tagButtonLabel = current.Count > 0
                ? "QING_TraitTag_SetTagsWithCount".Translate(current.Count)
                : "QING_TraitTag_SetTags".Translate();

            if (QingUIControls.Button(tagButtonRect, tagButtonLabel))
            {
                Find.WindowStack.Add(new Dialog_TraitTagEditor(def));
            }

            // ── 复制 ──
            TooltipHandler.TipRegion(copyRect, "QING_TraitTag_CopyTooltip".Translate());
            if (Widgets.ButtonImage(copyRect, TexButton.Copy))
            {
                CopyTraitTags(def);
            }

            // ── 粘贴（支持按住拖动批量套用） ──
            DrawBatchButton(pasteRect, iconGap, BatchField.Tags);
            TooltipHandler.TipRegion(pasteRect, "QING_TraitTag_PasteTooltip".Translate());
            if (Widgets.ButtonImage(pasteRect, TexButton.Paste))
            {
                PasteTraitTags(def);
            }

            if (Mouse.IsOver(pasteRect))
            {
                if (Event.current.type == EventType.MouseDown && Event.current.button == 0)
                {
                    isDraggingPasteTags = true;
                    PasteTraitTags(def);
                    Event.current.Use();
                }
                else if (isDraggingPasteTags && Event.current.type == EventType.Repaint)
                {
                    PasteTraitTags(def);
                }
            }
        }

        /// <summary>
        /// 把某个特性的某个标签设为指定状态（幂等：已经是目标状态就直接返回）。
        /// </summary>
        private static void ApplyTagState(TraitDef def, string tagKey, bool on)
        {
            if (def == null || tagKey.NullOrEmpty())
            {
                return;
            }

            IReadOnlySet<string> current = TraitPool.TraitPoolRegistry.GetTagsFor(def);
            bool already = current.Contains(tagKey);
            if (already == on)
            {
                return;
            }

            HashSet<string> next = new(current);
            if (on)
            {
                next.Add(tagKey);
            }
            else
            {
                next.Remove(tagKey);
            }

            TraitPool.TraitPoolUserTags.SetAssignedTags(def.defName, next);
        }

        /// <summary>把这个特性的标签组合复制到剪贴板（逗号分隔的标签 key）。</summary>
        private static void CopyTraitTags(TraitDef def)
        {
            if (def == null)
            {
                return;
            }

            IReadOnlySet<string> current = TraitPool.TraitPoolRegistry.GetTagsFor(def);
            if (current.Count == 0)
            {
                Messages.Message("QING_TraitTag_MsgCopyEmpty".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            List<string> keys = [.. current];
            keys.Sort(StringComparer.Ordinal);
            GUIUtility.systemCopyBuffer = string.Join(",", keys);
            Messages.Message("QING_TraitTag_MsgCopied".Translate(keys.Count), MessageTypeDefOf.NeutralEvent, false);
        }

        /// <summary>把剪贴板里的标签组合套到这个特性上（未知 key 会被忽略）。</summary>
        private static void PasteTraitTags(TraitDef def)
        {
            if (def == null)
            {
                return;
            }

            var tags = ParsePasteTags(GUIUtility.systemCopyBuffer ?? string.Empty);
            if (tags.Count == 0)
            {
                Messages.Message("QING_TraitTag_MsgPasteInvalid".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }
            TraitPool.TraitPoolUserTags.SetAssignedTags(def.defName, tags);
        }

        private static HashSet<string> ParsePasteTags(string buffer)
        {
            HashSet<string> parsed = new(StringComparer.Ordinal);
            string[] parts = buffer.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                string key = parts[i].Trim();
                if (key.Length == 0)
                {
                    continue;
                }

                // 只认当前注册表里真实存在的标签，防止粘进来一堆脏 key
                if (TraitPool.TraitPoolRegistry.GetTagDef(key) == null)
                {
                    continue;
                }

                parsed.Add(key);
            }

            return parsed;
        }

        /// <summary>画一个 16×16 的标签色块。</summary>
        private static void DrawTagSwatch(Rect row, Color color)
        {
            Rect swatchRect = new(row.x, row.y + (row.height - 16f) * 0.5f, 16f, 16f);
            Widgets.DrawBoxSolid(swatchRect, color);
            Widgets.DrawBox(swatchRect, 1);
        }

        /// <summary>
        /// 打开「新建自定义标签」命名窗。
        /// <param name="existingCount">已有自定义标签数量，用于生成默认名</param>
        private void OpenCreateTagDialog(int existingCount)
        {
            string defaultColor = TraitPool.TraitPoolUserTags.PaletteHex[existingCount % TraitPool.TraitPoolUserTags.PaletteHex.Length];
            Find.WindowStack.Add(new Dialog_TraitTagName("QING_TraitTag_CreateTitle".Translate(),
                "QING_TraitTag_DefaultName".Translate(existingCount + 1),
                newLabel =>
                {
                    if (TraitPool.TraitPoolUserTags.CreateTag(newLabel, defaultColor) == null)
                    {
                        Messages.Message("QING_TraitTag_CreateFailed".Translate(), MessageTypeDefOf.RejectInput, false);
                    }
                }));
        }
    }

    /// <summary>
    /// 通用单行文本输入窗。
    /// </summary>
    /// <remarks>
    /// 只用来自定义标签的「新建 / 改名」，所以写得非常克制：
    /// 一个输入框 + 取消/确定，确定时把去掉首尾空白的文本交给回调。
    /// 空文本视为取消（不关闭窗口），避免建出无名标签。
    /// </remarks>
    public class Dialog_TraitTagName : Window
    {
        private readonly string title;
        private readonly Action<string> onAccept;
        private string buffer;

        public override Vector2 InitialSize => new(440f, 180f);

        public Dialog_TraitTagName(string title, string initialText, Action<string> onAccept)
        {
            this.title = title;
            this.onAccept = onAccept;
            buffer = initialText ?? string.Empty;

            forcePause = true;
            absorbInputAroundWindow = true;
            closeOnClickedOutside = true;
            closeOnAccept = false; // 由我们自己决定什么时候关
            doCloseX = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, 0f, inRect.width, 32f), title ?? string.Empty);
            Text.Font = GameFont.Small;

            buffer = Widgets.TextField(new Rect(0f, 42f, inRect.width, 32f), buffer ?? string.Empty)
                ?? string.Empty;

            Rect buttonRow = new(0f, inRect.height - 34f, inRect.width, 34f);
            Rect cancelRect = new(buttonRow.x, buttonRow.y, 120f, 34f);
            Rect okRect = new(buttonRow.xMax - 120f, buttonRow.y, 120f, 34f);

            if (QingUIControls.Button(cancelRect, "Cancel".Translate()))
            {
                Close();
            }

            if (QingUIControls.Button(okRect, "OK".Translate()))
            {
                string trimmed = buffer.Trim();
                if (trimmed.Length == 0)
                {
                    // 空名字不接受：停在窗口里让玩家改，不要静默关窗
                    return;
                }

                onAccept?.Invoke(trimmed);
                Close();
            }
        }
    }

    /// <summary>
    /// 标签换色用的色盘。
    /// </summary>
    /// <remarks>
    /// 比起在 FloatMenu 里列十行十六进制码，色盘让玩家直接用眼睛挑 ——
    /// 标签本来就是纯视觉上的分类，颜色本身就是信息，不该让人去读 #FF6B9D。
    /// </remarks>
    public class Dialog_TraitTagColor : Window
    {
        private new const float Margin = 10f;
        private const float Spacing = 12f;
        private const float FooterHeight = 40f;

        private readonly Action<string> onPick;

        private Color curColor;
        private Color originalColor;
        private bool hsvDragging;
        private string[] textfieldBuffers = new string[6];
        private Color textfieldColorBuffer;
        private string previousFocusedControlName = string.Empty;

        public override Vector2 InitialSize => new(650f, 680f);

        public Dialog_TraitTagColor(string currentHex, Action<string> onPick)
        {
            this.onPick = onPick;
            curColor = TraitPool.TraitPoolUserTags.ParseColor(currentHex);
            originalColor = curColor;

            forcePause = true;
            absorbInputAroundWindow = true;
            closeOnClickedOutside = true;
            doCloseX = true;
            doCloseButton = false;
        }

        public override void DoWindowContents(Rect inRect)
        {
            float curY = 0f;

            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, curY, inRect.width, 35f), "QING_TraitTag_ColorTitle".Translate());

            curY += 35f;
            Widgets.DrawLineHorizontal(0f, curY, inRect.width);
            curY += Spacing;

            // 与「特性设置」页的颜色选择器共用同一套色盘组件，
            // 免得这里冒出一个风格不同的简化色板。
            Rect controlRect = new(0f, curY, inRect.width, 320f);
            QingColorUIUtility.DrawColorControlGroup(
                controlRect, ref curColor, ref hsvDragging,
                ref textfieldBuffers, ref textfieldColorBuffer, previousFocusedControlName);

            curY += 320f + Spacing;

            // ── 预览 ──
            Rect previewRect = new(Margin, curY, inRect.width - (Margin * 2f), 100f);
            Widgets.DrawBoxSolid(previewRect, new Color(0.1f, 0.1f, 0.1f, 0.5f));
            Widgets.DrawMenuSection(previewRect);

            Rect previewLabelRect = new(previewRect.x + 10f, previewRect.y + 8f, previewRect.width - 20f, 24f);
            GUI.color = Color.gray;
            Text.Font = GameFont.Tiny;
            Widgets.Label(previewLabelRect, "QING_ColorPicker_Preview".Translate());
            GUI.color = Color.white;

            Rect previewTextRect = previewRect.ContractedBy(10f);
            Text.Anchor = TextAnchor.MiddleCenter;
            Text.Font = GameFont.Medium;
            Widgets.Label(previewTextRect, "<size=30><b>" + "QING_TraitTag_ColorPreviewText".Translate().Colorize(curColor) + "</b></size>");
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;

            // ── 底部：取消 / 确定 ──
            float footerY = inRect.height - FooterHeight;
            float btnW = 150f;
            float twoBtnTotalWidth = (btnW * 2f) + 15f;

            if (QingUIControls.Button(new Rect((inRect.width - twoBtnTotalWidth) / 2f, footerY, btnW, FooterHeight), "Cancel".Translate()))
            {
                Close();
            }

            if (QingUIControls.Button(new Rect(((inRect.width - twoBtnTotalWidth) / 2f) + btnW + 15f, footerY, btnW, FooterHeight), "OK".Translate()))
            {
                onPick?.Invoke(ColorUtility.ToHtmlStringRGB(curColor));
                SoundStarter.PlayOneShotOnCamera(SoundDefOf.Click, null);
                Close();
            }
        }
    }
}
