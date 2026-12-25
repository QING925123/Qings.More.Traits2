using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 【公告文件解析器】
    ///
    /// 支持两种源文件，都在 `About/Notices/` 下：
    ///
    /// ── ① Markdown（推荐，写更新日志用这个）──────────────
    /// ```markdown
    /// <!-- lang:zh -->
    /// # 2.7 特性更新
    /// date: 2026-12-21
    /// kind: update
    ///
    /// 这次主要补了公告系统本身。
    ///
    /// ## 新增
    /// - 公告板窗口
    /// - 已读追踪
    ///
    /// # 2.6.1 热修
    /// date: 2026-12-18
    /// kind: hotfix
    /// - 修了某某崩溃
    ///
    /// <!-- lang:en -->
    /// # 2.7 Trait Update
    /// ...
    /// ```
    ///
    /// 约定：
    ///   · **一级标题 `# ` 是一条公告的起点**，正文里请用 `##` 及以下做小节。
    ///   · 一级标题后紧跟的若干 `key: value` 行是元数据（date / kind / version / id），
    ///     顺序随意，遇到第一个空行或非元数据行即结束。
    ///   · 元数据行之后到下一个一级标题之间，全部是该条公告的 Markdown 正文。
    ///   · 文件里一个一级标题都没有时，整个文件当一条公告，标题取文件名。
    ///
    /// ── ② XML（适合需要精确控制 id / 翻译键的引导类公告）──
    /// ```xml
    /// &lt;QingNotices&gt;
    ///   &lt;li&gt;
    ///     &lt;id&gt;qing.guide.traitworkbench&lt;/id&gt;
    ///     &lt;kind&gt;guide&lt;/kind&gt;
    ///     &lt;titleKey&gt;QING_Notice_GuideBench_Title&lt;/titleKey&gt;
    ///     &lt;bodyKey&gt;QING_Notice_GuideBench_Body&lt;/bodyKey&gt;
    ///   &lt;/li&gt;
    /// &lt;/QingNotices&gt;
    /// ```
    ///   `titleKey` / `bodyKey` 走 Translate，与项目 Keyed 翻译体系一致；
    ///   也允许直接写 `&lt;title&gt;` / `&lt;body&gt;` 内联文本（优先级低于 Key）。
    /// </summary>
    internal static class NoticeFileParser
    {
        /// <summary>Markdown 条目的一级标题前缀</summary>
        private const string EntryHeader = "# ";

        /// <summary>
        /// 解析单个 Markdown 文件为若干条目。
        /// 语言筛选在这里做（先筛语言再切条目），因为语言标记可能横跨多个条目。
        /// </summary>
        /// <param name="raw">文件全文</param>
        /// <param name="fileName">文件名，用于回退标题与 SourceFile 字段</param>
        /// <param name="langCode">当前语言短码</param>
        /// <param name="orderSeed">排序基准，调用方按文件顺序递减传入</param>
        public static List<NoticeEntry> ParseMarkdown(string raw, string fileName, string langCode, int orderSeed)
        {
            var result = new List<NoticeEntry>();
            if (string.IsNullOrEmpty(raw)) return result;

            string text = NoticeLangSplitter.Extract(raw, langCode);
            if (string.IsNullOrEmpty(text)) return result;

            string[] lines = text.Split(["\r\n", "\r", "\n"], StringSplitOptions.None);

            NoticeEntry current = null;
            var body = new StringBuilder();

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];

                if (IsEntryHeader(line))
                {
                    // 收尾上一条
                    FlushEntry(result, current, body);

                    current = new NoticeEntry
                    {
                        Title = line.Substring(EntryHeader.Length).Trim(),
                        Kind = NoticeKind.Update,
                        Version = string.Empty,
                        DateText = string.Empty,
                        SourceFile = fileName,
                        Order = orderSeed - result.Count,
                    };
                    body.Clear();

                    // 吞掉紧跟的元数据行（直到空行或非元数据行）
                    i = ConsumeMetadata(lines, i + 1, current);
                    continue;
                }

                if (current != null)
                {
                    body.AppendLine(line);
                }
                else if (!string.IsNullOrWhiteSpace(line))
                {
                    // 首个一级标题之前有内容 —— 视为无标题正文，挂到隐式条目上
                    current = new NoticeEntry
                    {
                        Title = Path.GetFileNameWithoutExtension(fileName),
                        Kind = NoticeKind.Update,
                        Version = string.Empty,
                        DateText = string.Empty,
                        SourceFile = fileName,
                        Order = orderSeed - result.Count,
                    };
                    body.Clear();
                    body.AppendLine(line);
                }
            }

            FlushEntry(result, current, body);

            // 全部条目都没标题也没正文 —— 不产出空条目
            return result;
        }

        /// <summary>把当前累积的条目落到结果列表里（正文为空也保留，标题本身可能是全部信息）</summary>
        private static void FlushEntry(List<NoticeEntry> result, NoticeEntry entry, StringBuilder body)
        {
            if (entry == null) return;

            entry.Body = body.ToString().Trim();
            entry.InvalidateParsedBody();

            if (string.IsNullOrEmpty(entry.Id))
            {
                // 用「文件名 + 标题」生成稳定 id。
                // 标题改了 id 就变，已读状态会重置 —— 这是有意的：
                // 标题都改了，说明内容确实变了，重新提醒一次是合理的。
                entry.Id = BuildFallbackId(entry.SourceFile, entry.Title);
            }

            result.Add(entry);
        }

        /// <summary>由文件名与标题拼一个稳定 id</summary>
        private static string BuildFallbackId(string fileName, string title)
        {
            string baseName = Path.GetFileNameWithoutExtension(fileName);
            string slug = Slugify(title);
            return string.IsNullOrEmpty(slug) ? baseName : baseName + "." + slug;
        }

        /// <summary>把标题压成只含小写字母数字与点的短标识</summary>
        private static string Slugify(string title)
        {
            if (string.IsNullOrEmpty(title)) return string.Empty;

            var sb = new StringBuilder(title.Length);
            bool lastWasDot = false;
            for (int i = 0; i < title.Length; i++)
            {
                char c = title[i];
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))
                {
                    sb.Append(c);
                    lastWasDot = false;
                }
                else if (c >= 'A' && c <= 'Z')
                {
                    sb.Append(char.ToLowerInvariant(c));
                    lastWasDot = false;
                }
                else if (!lastWasDot && sb.Length > 0)
                {
                    sb.Append('.');
                    lastWasDot = true;
                }
            }
            return sb.ToString().Trim('.');
        }

        /// <summary>该行是否是一级标题（`# ` 开头，且不是 `##` 及以上）</summary>
        private static bool IsEntryHeader(string line)
        {
            if (string.IsNullOrEmpty(line)) return false;
            if (!line.StartsWith(EntryHeader, StringComparison.Ordinal)) return false;
            // "# " 后面必须还有内容，且不能是 "##"
            if (line.Length <= EntryHeader.Length) return false;
            return line[1] != '#';
        }

        /// <summary>
        /// 从 startIndex 开始读元数据行，读到非元数据行时返回「最后一个元数据行的索引」。
        /// 调用方的 for 循环会 ++，所以返回的是需要被跳过的位置。
        /// </summary>
        private static int ConsumeMetadata(string[] lines, int startIndex, NoticeEntry entry)
        {
            int i = startIndex;
            int lastMeta = startIndex - 1;

            while (i < lines.Length)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) break; // 空行结束元数据区

                int colon = line.IndexOf(':');
                if (colon <= 0) break; // 不是 key: value，说明正文开始了

                string key = line.Substring(0, colon).Trim().ToLowerInvariant();
                string value = line.Substring(colon + 1).Trim();

                switch (key)
                {
                    case "date":
                        entry.DateText = value;
                        break;
                    case "kind":
                        entry.Kind = ParseKind(value);
                        break;
                    case "version":
                        entry.Version = value;
                        break;
                    case "id":
                        entry.Id = value;
                        break;
                    default:
                        // 未知键不当作元数据 —— 很可能是正文里恰好有冒号，
                        // 直接退出，把这一行留给正文。
                        return lastMeta;
                }

                lastMeta = i;
                i++;
            }

            return lastMeta;
        }

        /// <summary>解析 kind 字符串；无法识别时回退到 Update</summary>
        private static NoticeKind ParseKind(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return NoticeKind.Update;
            switch (raw.Trim().ToLowerInvariant())
            {
                case "hotfix":
                case "fix":
                    return NoticeKind.Hotfix;
                case "guide":
                case "tutorial":
                    return NoticeKind.Guide;
                case "news":
                case "info":
                    return NoticeKind.News;
                default:
                    return NoticeKind.Update;
            }
        }

        /// <summary>
        /// 解析 Notices.xml。文件不存在或格式错误时返回空列表 ——
        /// 公告系统是锦上添花，任何异常都不该拖垮游戏加载。
        /// </summary>
        public static List<NoticeEntry> ParseXml(string path, string langCode, int orderSeed)
        {
            var result = new List<NoticeEntry>();
            if (!File.Exists(path)) return result;

            try
            {
                var doc = new XmlDocument();
                doc.Load(path);

                XmlNode root = doc.DocumentElement;
                if (root == null) return result;

                int index = 0;
                foreach (XmlNode node in root.ChildNodes)
                {
                    if (node.NodeType != XmlNodeType.Element) continue;

                    var entry = new NoticeEntry
                    {
                        Id = TextOf(node, "id"),
                        Kind = ParseKind(TextOf(node, "kind")),
                        Version = TextOf(node, "version"),
                        DateText = TextOf(node, "date"),
                        SourceFile = Path.GetFileName(path),
                        Order = orderSeed - index,
                    };

                    string titleKey = TextOf(node, "titleKey");
                    string bodyKey = TextOf(node, "bodyKey");

                    entry.Title = !string.IsNullOrEmpty(titleKey)
                        ? titleKey.Translate().ToString()
                        : TextOf(node, "title");

                    entry.Body = !string.IsNullOrEmpty(bodyKey)
                        ? bodyKey.Translate().ToString()
                        : TextOf(node, "body");

                    if (string.IsNullOrEmpty(entry.Id))
                    {
                        entry.Id = BuildFallbackId(entry.SourceFile, entry.Title);
                    }

                    // 标题与正文都空的条目没有意义，跳过
                    if (string.IsNullOrEmpty(entry.Title) && string.IsNullOrEmpty(entry.Body)) continue;

                    entry.InvalidateParsedBody();
                    result.Add(entry);
                    index++;
                }
            }
            catch (Exception ex)
            {
                LogUtil.Warning("[QING Notices] 解析 " + Path.GetFileName(path) + " 失败：" + ex.Message);
            }

            return result;
        }

        /// <summary>安全读取子节点文本，缺失返回空串</summary>
        private static string TextOf(XmlNode parent, string name)
        {
            XmlNode child = parent?[name];
            return child?.InnerText?.Trim() ?? string.Empty;
        }

        /// <summary>
        /// 从日期文本里取一个可排序的值。解析失败返回 <see cref="DateTime.MinValue"/>。
        /// 支持 `2026-12-21`、`2026/12/21`、`2026.12.21` 三种写法。
        /// </summary>
        public static DateTime TryParseDate(string text)
        {
            if (string.IsNullOrEmpty(text)) return DateTime.MinValue;
            string normalized = text.Trim().Replace('/', '-').Replace('.', '-');
            return DateTime.TryParse(normalized, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out DateTime dt)
                ? dt
                : DateTime.MinValue;
        }
    }
}
