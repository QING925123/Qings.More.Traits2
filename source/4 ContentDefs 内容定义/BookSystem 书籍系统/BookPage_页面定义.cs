using System.Collections.Generic;
using System.IO;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 说明书的单页定义
    /// </summary>
    public class BookPage(string id, string label, int depth, string parentId = null, string pageType = null, string labelKey = null)
    {
        public string id = id;                 // 唯一标识，同时也是 md 文件名（不含扩展名）
        public string label = label;              // 显示名称（中文硬编码，兼容旧代码）
        public string labelKey = labelKey;           // 翻译 key（非 null 时优先使用 Translate()，支持多语言）
        public int depth = depth;                 // 缩进层级（0=章, 1=节, 2=小节）
        public string parentId = parentId;           // 父页面 ID
        public string pageType = pageType;           // 页面类型：null/md=普通md页, trait_gallery=特性一览
        public List<BookPage> children = []; // 子页面

        /// <summary>是否为章节标题页（无独立 md，自动生成子页面列表）</summary>
        public bool IsSectionHeader => depth == 0;

        /// <summary>是否需要从游戏数据渲染（而非 md 文件）</summary>
        public bool IsDataPage => pageType == "trait_gallery" || pageType == "trait_browser";

        /// <summary>获取本地化显示名称</summary>
        public string DisplayLabel => labelKey != null ? labelKey.Translate() : label;
    }

    /// <summary>
    /// 说明书页面数据定义
    /// 改为懒加载，避免 Mod 加载时的静态初始化 NRE
    /// </summary>
    internal static class BookContentDef
    {
        private static List<BookPage> allPages;
        private static readonly Dictionary<string, BookPage> PageMap = [];
        private static bool initialized;

        /// <summary>
        /// 确保已初始化（在窗口打开时调用）
        /// </summary>
        public static void EnsureInitialized()
        {
            if (initialized) return;
            BuildPageTree();
            initialized = true;
        }

        /// <summary>
        /// 所有页面（按遍历顺序排列，即 prev/next 顺序）
        /// </summary>
        public static List<BookPage> AllPages
        {
            get
            {
                EnsureInitialized();
                return allPages;
            }
        }

        /// <summary>
        /// 根据 id 查找页面
        /// </summary>
        public static BookPage GetPage(string id)
        {
            EnsureInitialized();
            PageMap.TryGetValue(id, out var page);
            return page;
        }

        /// <summary>
        /// 获取某个页面的上一个页面
        /// </summary>
        public static BookPage GetPrevPage(string currentId)
        {
            var list = AllPages;
            for (int i = 1; i < list.Count; i++)
            {
                if (list[i].id == currentId)
                    return list[i - 1];
            }
            return null;
        }

        /// <summary>
        /// 获取某个页面的下一个页面
        /// </summary>
        public static BookPage GetNextPage(string currentId)
        {
            var list = AllPages;
            for (int i = 0; i < list.Count - 1; i++)
            {
                if (list[i].id == currentId)
                    return list[i + 1];
            }
            return null;
        }

        /// <summary>
        /// 获取 md 文件的实际路径（优先级：多语言版 → 默认版）
        /// </summary>
        public static string GetMdFilePath(string pageId)
        {
            string modRoot = LoadedModManager.GetMod<Qing_Mod>().Content.RootDir;
            string langFolder = LanguageDatabase.activeLanguage.folderName;

            // 优先级 1: BookContents/{lang}/{id}.md
            string path = Path.Combine(modRoot, "BookContents", langFolder, $"{pageId}.md");
            if (File.Exists(path)) return path;

            // 优先级 2: BookContents/{id}.md
            path = Path.Combine(modRoot, "BookContents", $"{pageId}.md");
            if (File.Exists(path)) return path;

            return null;
        }

        /// <summary>
        /// 读取 md 文件内容，不存在则返回 null
        /// </summary>
        public static string LoadMdContent(string pageId)
        {
            string path = GetMdFilePath(pageId);
            if (path == null) return null;
            return File.ReadAllText(path);
        }

        // ============================================================
        // 目录树定义
        // ============================================================

        private static void BuildPageTree()
        {
            allPages = [];
            var map = new Dictionary<string, BookPage>();

            // 扁平定义，depth: 0=章标题, 1=节, 2=子节
            var raw = new (string id, string label, int depth, string parentId, string pageType, string labelKey)[]
            {
                // ══════ 一、欢迎与总览 ══════
                ("ch1_welcome",  "一、欢迎与总览", 0, null, null, "QING_Glossary_Ch1_Welcome"),
                ("ch1_author",   "作者的话（含声明）", 1, "ch1_welcome", null, "QING_Glossary_Ch1_Author"),
                ("ch1_status",   "Mod 状态（版本/DLC 检测）", 1, "ch1_welcome", null, "QING_Glossary_Ch1_Status"),

                // ══════ 二、特性图鉴 ══════
                ("ch2_traits",       "二、特性图鉴（核心模块）", 0, null, null, "QING_Glossary_Ch2_Traits"),
                ("ch2_rarity",       "等级速览表", 1, "ch2_traits", null, "QING_Glossary_Ch2_Rarity"),
                ("ch2_byrarity",     "按等级浏览", 1, "ch2_traits", "trait_browser", "QING_Glossary_Ch2_ByRarity"),
                ("ch2_console",      "MOD 控制台操作说明", 1, "ch2_traits", null, "QING_Glossary_Ch2_Console"),

                // ══════ 三、机制库与词条库 ══════
                ("ch3_glossary", "三、机制库与词条库", 0, null, null, "QING_Glossary_Ch3_Glossary"),
                ("ch3_tags",     "机制库详解", 1, "ch3_glossary", null, "QING_Glossary_Ch3_Tags"),
                // 特性分类标签（人格/战斗/…）——与上一行的「机制库详解」是两套东西，别合并
                ("ch3_trait_tags", "特性标签系统", 1, "ch3_glossary", null, "QING_Glossary_Ch3_TraitTags"),
                ("ch3_common",   "通用词条", 1, "ch3_glossary", null, "QING_Glossary_Ch3_Common"),
                ("ch3_common_attributes", "新增属性", 2, "ch3_common", null, "QING_Glossary_Ch3_Common_Attributes"),
                ("ch3_dlc",      "DLC 专属词条", 1, "ch3_glossary", null, "QING_Glossary_Ch3_Dlc"),
                ("ch3_royalty",  "皇权：「晋衔」「降衔」", 2, "ch3_dlc", null, "QING_Glossary_Ch3_Royalty"),
                ("ch3_ideology", "文化：「仪轨」", 2, "ch3_dlc", null, "QING_Glossary_Ch3_Ideology"),
                ("ch3_biotech",  "生物科技：（预留）", 2, "ch3_dlc", null, "QING_Glossary_Ch3_Biotech"),
                ("ch3_anomaly",  "异象：「祭牲」", 2, "ch3_dlc", null, "QING_Glossary_Ch3_Anomaly"),
                ("ch3_odyssey",  "奥德赛：「逐星」", 2, "ch3_dlc", null, "QING_Glossary_Ch3_Odyssey"),

                // ══════ 四、背景与世界观 ══════
                ("ch4_lore",           "四、背景与世界观", 0, null, null, "QING_Glossary_Ch4_Lore"),
                ("ch4_baseline",       "环世界原版基调", 1, "ch4_lore", null, "QING_Glossary_Ch4_Baseline"),
                ("ch4_shroud",         "虚境概念（群星引用说明）", 1, "ch4_lore", null, "QING_Glossary_Ch4_Shroud"),

                // ══════ 五、操作与实战 ══════
                ("ch5_gameplay", "五、操作与实战", 0, null, null, "QING_Glossary_Ch5_Gameplay"),
                ("ch5_howto",    "如何获取特性", 1, "ch5_gameplay", null, "QING_Glossary_Ch5_HowTo"),
                // 第五条获取途径：人生事件三选一。紧跟在「如何获取特性」后面，别拆到别的章
                ("ch5_events",   "事件触发：因人生经历获得特性", 1, "ch5_gameplay", null, "QING_Glossary_Ch5_Events"),
                ("ch5_qa",       "常见问题（Q&A）", 1, "ch5_gameplay", null, "QING_Glossary_Ch5_QA"),

                // ══════ 六、更新与版本 ══════
                ("ch6_updates",  "六、更新与版本", 0, null, null, "QING_Glossary_Ch6_Updates"),
                ("ch6_announce", "更新公告", 1, "ch6_updates", null, "QING_Glossary_Ch6_Announce"),

                // ══════ 七、作者与反馈 ══════
                ("ch7_feedback", "七、作者与反馈", 0, null, null, "QING_Glossary_Ch7_Feedback"),
                ("ch7_authors",  "作者与反馈渠道", 1, "ch7_feedback", null, "QING_Glossary_Ch7_Authors"),
                ("ch7_survey",   "调查问卷入口", 1, "ch7_feedback", null, "QING_Glossary_Ch7_Survey"),
            };

            // 创建所有节点
            foreach (var (id, label, depth, parentId, pageType, labelKey) in raw)
            {
                var page = new BookPage(id, label, depth, parentId, pageType, labelKey);
                map[id] = page;
            }

            // 建立父子关系
            foreach (var page in map.Values)
            {
                if (page.parentId != null && map.TryGetValue(page.parentId, out var parent))
                {
                    parent.children.Add(page);
                }
            }

            // 深度优先遍历生成扁平列表
            static void DfsCollect(BookPage node)
            {
                allPages.Add(node);
                foreach (var child in node.children)
                    DfsCollect(child);
            }

            foreach (var page in map.Values)
            {
                if (page.depth == 0)
                    DfsCollect(page);
            }

            // 填充 PageMap
            foreach (var page in allPages)
                PageMap[page.id] = page;
        }
    }
}
