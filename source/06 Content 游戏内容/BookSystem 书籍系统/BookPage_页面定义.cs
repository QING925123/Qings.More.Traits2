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
        public bool IsDataPage => pageType != null;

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
            if (list[0].id == currentId) return GetPage("home");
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
            if (currentId == "home") return list[0];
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

            string current = Path.Combine(modRoot, "1.7", "BookContents");
            string localized = Path.Combine(current, langFolder, $"{pageId}.md");
            if (File.Exists(localized)) return localized;
            string standard = Path.Combine(current, $"{pageId}.md");
            if (File.Exists(standard)) return standard;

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
                ("ch1_welcome", "入门指南", 0, null, null, "QING_Manual_ch1_welcome"),
                ("start", "快速开始", 1, "ch1_welcome", null, "QING_Manual_start"),
                ("ch1_status", "版本与运行环境", 1, "ch1_welcome", "status", "QING_Manual_ch1_status"),
                ("ch5_howto", "如何获取特性", 1, "ch1_welcome", null, "QING_Manual_ch5_howto"),
                ("ch2_traits", "特性图鉴", 0, null, null, "QING_Manual_ch2_traits"),
                ("ch2_byrarity", "浏览全部特性", 1, "ch2_traits", "trait_browser", "QING_Manual_ch2_byrarity"),
                ("ch2_rarity", "稀有度速览", 1, "ch2_traits", null, "QING_Manual_ch2_rarity"),
                ("ch3_trait_tags", "分类标签", 1, "ch2_traits", null, "QING_Manual_ch3_trait_tags"),
                ("conflicts", "互斥关系", 1, "ch2_traits", null, "QING_Manual_conflicts"),
                ("ch3_glossary", "机制百科", 0, null, null, "QING_Manual_ch3_glossary"),
                ("ch3_tags", "机制详解", 1, "ch3_glossary", null, "QING_Manual_ch3_tags"),
                ("ch3_common", "通用词条", 1, "ch3_glossary", null, "QING_Manual_ch3_common"),
                ("ch3_common_attributes", "新增属性", 1, "ch3_glossary", null, "QING_Manual_ch3_common_attributes"),
                ("pools", "特性池", 1, "ch3_glossary", null, "QING_Manual_pools"),
                ("fit", "角色适配", 1, "ch3_glossary", null, "QING_Manual_fit"),
                ("bonds", "羁绊系统", 1, "ch3_glossary", null, "QING_Manual_bonds"),
                ("expansions", "DLC联动", 0, null, null, "QING_Manual_expansions"),
                ("ch3_dlc", "联动概览", 1, "expansions", null, "QING_Manual_ch3_dlc"),
                ("ch3_royalty", "皇权", 1, "expansions", null, "QING_Manual_ch3_royalty"),
                ("ch3_ideology", "文化", 1, "expansions", null, "QING_Manual_ch3_ideology"),
                ("ch3_biotech", "生物科技", 1, "expansions", null, "QING_Manual_ch3_biotech"),
                ("ch3_anomaly", "异象", 1, "expansions", null, "QING_Manual_ch3_anomaly"),
                ("ch3_odyssey", "奥德赛", 1, "expansions", null, "QING_Manual_ch3_odyssey"),
                ("ch5_gameplay", "操作与帮助", 0, null, null, "QING_Manual_ch5_gameplay"),
                ("ch5_events", "人生事件", 1, "ch5_gameplay", null, "QING_Manual_ch5_events"),
                ("ch2_console", "模组设置", 1, "ch5_gameplay", null, "QING_Manual_ch2_console"),
                ("monitor", "特性监视与性能监控", 1, "ch5_gameplay", null, "QING_Manual_monitor"),
                ("ch5_qa", "常见问题", 1, "ch5_gameplay", null, "QING_Manual_ch5_qa"),
                ("ch7_feedback", "关于本模组", 0, null, null, "QING_Manual_ch7_feedback"),
                ("ch1_author", "作者的话与声明", 1, "ch7_feedback", null, "QING_Manual_ch1_author"),
                ("ch4_baseline", "世界观", 1, "ch7_feedback", null, "QING_Manual_ch4_baseline"),
                ("ch4_shroud", "虚境概念", 1, "ch7_feedback", null, "QING_Manual_ch4_shroud"),
                ("ch7_authors", "致谢与反馈", 1, "ch7_feedback", null, "QING_Manual_ch7_authors"),
                ("ch7_survey", "调查问卷", 1, "ch7_feedback", null, "QING_Manual_ch7_survey"),
            };

            PageMap["home"] = new BookPage("home", "首页", 0, pageType: "home", labelKey: "QING_Manual_Home");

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
