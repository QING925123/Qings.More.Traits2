using System;
using System.Collections.Generic;
using System.IO;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 【公告仓库】—— 扫描、解析、排序、缓存
    ///
    /// 生命周期：
    ///   <see cref="Reload"/> 在游戏启动（LongEvent 之后）与语言切换时调用，
    ///   把 `About/Notices/` 下的所有源文件解析成 <see cref="Entries"/>。
    ///   之后窗口只管读，不再碰磁盘。
    ///
    /// 缓存失效条件只有两个：语言变了、手动 Reload。
    /// 公告文件在游戏运行期间不会变（改了也得重启游戏才生效），
    /// 所以没必要做文件时间戳轮询 —— 那是白烧 CPU。
    /// </summary>
    internal static class NoticeRepository
    {
        /// <summary>公告目录名（相对 Mod 根）</summary>
        private const string NoticesFolder = "Notices";

        /// <summary>结构化公告文件名</summary>
        private const string XmlFileName = "Notices.xml";

        /// <summary>已解析的公告，按 <see cref="NoticeEntry.Order"/> 降序</summary>
        private static readonly List<NoticeEntry> entries = new();

        /// <summary>上次装载时使用的语言短码，用于判断是否需要重载</summary>
        private static string loadedLang;

        /// <summary>是否已完成过至少一次装载</summary>
        private static bool loadedOnce;

        /// <summary>只读访问已解析公告</summary>
        public static IReadOnlyList<NoticeEntry> Entries => entries;

        /// <summary>公告总数</summary>
        public static int Count => entries.Count;

        /// <summary>未读数量</summary>
        public static int UnreadCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < entries.Count; i++)
                {
                    if (entries[i].IsUnread) n++;
                }
                return n;
            }
        }

        /// <summary>最近一条公告；没有则 null</summary>
        public static NoticeEntry Latest => entries.Count > 0 ? entries[0] : null;

        /// <summary>
        /// 确保已装载，且语言与当前一致。
        /// 每帧调用也安全 —— 语言没变时只是两次字符串比较。
        /// </summary>
        public static void EnsureLoaded()
        {
            string lang = CurrentLangCode();
            if (loadedOnce && loadedLang == lang) return;
            Reload(lang);
        }

        /// <summary>当前语言短码</summary>
        public static string CurrentLangCode()
        {
            try
            {
                return NoticeLangSplitter.NormalizeLang(LanguageDatabase.activeLanguage?.folderName);
            }
            catch
            {
                return "en";
            }
        }

        /// <summary>
        /// 全量重载。异常一律吞掉并记日志：
        /// 公告是附加功能，不能因为一个坏文件让模组加载失败。
        /// </summary>
        public static void Reload(string langCode = null)
        {
            entries.Clear();
            loadedLang = langCode ?? CurrentLangCode();
            loadedOnce = true;

            try
            {
                string root = ModRoot();
                if (string.IsNullOrEmpty(root)) return;

                string dir = Path.Combine(root, "About", NoticesFolder);
                if (!Directory.Exists(dir)) return;

                // 排序基准：文件越多、条目越多，Order 跨度越大。
                // 用 1000 起步，给单个文件内的条目留足空间，不会互相撞。
                int orderSeed = 1000;

                // ── Markdown 文件：按文件名排序，保证装载顺序稳定 ──
                string[] mdFiles = Directory.GetFiles(dir, "*.md", SearchOption.TopDirectoryOnly);
                Array.Sort(mdFiles, StringComparer.OrdinalIgnoreCase);

                for (int i = 0; i < mdFiles.Length; i++)
                {
                    try
                    {
                        string raw = File.ReadAllText(mdFiles[i]);
                        List<NoticeEntry> parsed = NoticeFileParser.ParseMarkdown(
                            raw, Path.GetFileName(mdFiles[i]), loadedLang, orderSeed);
                        entries.AddRange(parsed);
                    }
                    catch (Exception ex)
                    {
                        LogUtil.Warning("[QING Notices] 解析 " + Path.GetFileName(mdFiles[i]) + " 失败：" + ex.Message);
                    }
                }

                // ── XML 文件：放在 md 之后，Order 递减一点，让 XML 条目排在后面 ──
                string xmlPath = Path.Combine(dir, XmlFileName);
                if (File.Exists(xmlPath))
                {
                    List<NoticeEntry> parsed = NoticeFileParser.ParseXml(xmlPath, loadedLang, orderSeed - 500);
                    entries.AddRange(parsed);
                }

                Sort();

                // 回填未读状态
                NoticeReadState.EnsureLoaded();
                for (int i = 0; i < entries.Count; i++)
                {
                    entries[i].IsUnread = !NoticeReadState.IsRead(entries[i].Id);
                }

                // 首次见面只留最新一条
                NoticeReadState.MarkFirstSeen(entries);
                for (int i = 0; i < entries.Count; i++)
                {
                    entries[i].IsUnread = !NoticeReadState.IsRead(entries[i].Id);
                }
            }
            catch (Exception ex)
            {
                LogUtil.Warning("[QING Notices] 装载公告失败：" + ex.Message);
            }
        }

        /// <summary>
        /// 排序规则：先按 Order 降序（文件内书写顺序），
        /// Order 相同时按日期降序，最后按标题兜底，保证结果稳定。
        /// </summary>
        private static void Sort()
        {
            entries.Sort(static (a, b) =>
            {
                int cmp = b.Order.CompareTo(a.Order);
                if (cmp != 0) return cmp;

                DateTime da = NoticeFileParser.TryParseDate(a.DateText);
                DateTime db = NoticeFileParser.TryParseDate(b.DateText);
                cmp = db.CompareTo(da);
                if (cmp != 0) return cmp;

                return string.Compare(a.Title, b.Title, StringComparison.Ordinal);
            });
        }

        /// <summary>取本 Mod 的根目录</summary>
        private static string ModRoot()
        {
            try
            {
                ModContentPack pack = LoadedModManager.GetMod<Qing_Mod>()?.Content;
                return pack?.RootDir;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>把指定公告标记为已读并落盘</summary>
        public static void MarkRead(NoticeEntry entry)
        {
            if (entry == null) return;
            NoticeReadState.MarkRead(entry.Id);
            entry.IsUnread = false;
        }

        /// <summary>全部标记为已读并落盘</summary>
        public static void MarkAllRead()
        {
            NoticeReadState.MarkAllRead(entries);
            for (int i = 0; i < entries.Count; i++)
            {
                entries[i].IsUnread = false;
            }
        }

        /// <summary>清空已读状态（重新提醒）</summary>
        public static void ResetReadState()
        {
            NoticeReadState.ClearAll();
            for (int i = 0; i < entries.Count; i++)
            {
                entries[i].IsUnread = true;
            }
        }

        /// <summary>落盘（窗口关闭、游戏退出时调用）</summary>
        public static void Flush()
        {
            NoticeReadState.Flush();
        }
    }
}
