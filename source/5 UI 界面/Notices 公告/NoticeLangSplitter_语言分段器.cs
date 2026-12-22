using System;
using System.Collections.Generic;
using System.Text;

namespace QING_Traits
{
    /// <summary>
    /// 【多语言正文分段器】
    ///
    /// 要解决的问题：
    ///   公告文件里同时写多种语言时，必须只把「当前语言那一段」拿出来显示，
    ///   否则中文玩家会看到一整段韩文。
    ///
    /// 两套策略，显式优先、启发式兜底：
    ///
    ///   ① 显式标记（推荐，作者可控）
    ///      ```markdown
    ///      <!-- lang:zh -->
    ///      ## 2.7 更新
    ///      - 新增了……
    ///
    ///      <!-- lang:en -->
    ///      ## 2.7 Update
    ///      - Added ...
    ///      ```
    ///      标记之后的所有内容归该语言，直到下一个标记出现。
    ///      标记大小写不敏感，`zh` / `zh-cn` / `zhs` 都归一成 `zh`。
    ///
    ///   ② Unicode 脚本统计（回退，无需作者做任何事）
    ///      按空行切成若干块，每块统计 CJK / 假名 / 谚文 / 西里尔 / 拉丁的字符占比，
    ///      占比最高者即该块的语言；与当前语言匹配的块拼接起来。
    ///
    /// 为什么不只做 ②：
    ///   纯统计在「中英混排」的句子里会判错，而且块切得越碎越容易误判。
    ///   作者能写标记时用 ①，写不了时 ② 也能给出可接受的结果。
    /// </summary>
    internal static class NoticeLangSplitter
    {
        /// <summary>语言标记前缀（不含方括号），匹配形如 `&lt;!-- lang:zh --&gt;`</summary>
        private const string LangMarkerOpen = "<!--";
        private const string LangMarkerKey = "lang:";

        /// <summary>
        /// 把整段文本按当前语言筛出可显示的部分。
        /// 找不到匹配时返回原文（宁可显示外文，也不要显示空白）。
        /// </summary>
        /// <param name="raw">原始全文</param>
        /// <param name="langCode">当前语言短码，如 zh / en / ja / ko</param>
        public static string Extract(string raw, string langCode)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;

            // ① 显式标记优先
            if (ContainsLangMarker(raw))
            {
                string explicitResult = ExtractByMarker(raw, langCode);
                if (!string.IsNullOrEmpty(explicitResult)) return explicitResult;
                // 有标记但没有当前语言 —— 说明作者漏了这门语言，
                // 此时不要回退到统计（标记存在即代表作者已声明分块意图），
                // 而是直接返回空，由上层提示「本语言暂无公告」。
                return string.Empty;
            }

            // ② 回退：Unicode 脚本统计
            string guessed = ExtractByScript(raw, langCode);
            return string.IsNullOrEmpty(guessed) ? raw : guessed;
        }

        /// <summary>文本里是否出现至少一个语言标记</summary>
        public static bool ContainsLangMarker(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return false;
            int idx = raw.IndexOf(LangMarkerKey, StringComparison.OrdinalIgnoreCase);
            while (idx >= 0)
            {
                // 必须落在注释里：往回找最近的 "<!--" 与最近的 "-->"，确认在中间
                int open = raw.LastIndexOf(LangMarkerOpen, idx, StringComparison.Ordinal);
                if (open >= 0)
                {
                    int close = raw.IndexOf("-->", idx, StringComparison.Ordinal);
                    if (close >= 0) return true;
                }
                idx = raw.IndexOf(LangMarkerKey, idx + 1, StringComparison.OrdinalIgnoreCase);
            }
            return false;
        }

        /// <summary>按显式标记提取指定语言的内容（多段之间用换行拼接）</summary>
        private static string ExtractByMarker(string raw, string langCode)
        {
            string target = NormalizeLang(langCode);
            var sb = new StringBuilder(raw.Length / 2);
            string currentLang = null;

            string[] lines = raw.Split(["\r\n", "\r", "\n"], StringSplitOptions.None);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (TryParseMarker(line, out string markerLang))
                {
                    currentLang = markerLang;
                    continue;
                }

                if (currentLang != null && currentLang == target)
                {
                    sb.AppendLine(line);
                }
            }

            return sb.ToString().Trim();
        }

        /// <summary>
        /// 识别一行是否是语言标记行。
        /// 允许前后有空白，允许标记行后面还跟着别的注释文字。
        /// </summary>
        private static bool TryParseMarker(string line, out string lang)
        {
            lang = null;
            if (string.IsNullOrEmpty(line)) return false;

            string trimmed = line.Trim();
            if (!trimmed.StartsWith(LangMarkerOpen, StringComparison.Ordinal)) return false;

            int keyIdx = trimmed.IndexOf(LangMarkerKey, StringComparison.OrdinalIgnoreCase);
            if (keyIdx < 0) return false;

            int start = keyIdx + LangMarkerKey.Length;
            int end = start;
            while (end < trimmed.Length && !char.IsWhiteSpace(trimmed[end]) && trimmed[end] != '-' && trimmed[end] != '*')
            {
                end++;
            }
            if (end <= start) return false;

            lang = NormalizeLang(trimmed.Substring(start, end - start));
            return true;
        }

        /// <summary>
        /// 按空行切块并做 Unicode 脚本统计，取与当前语言匹配的块。
        /// </summary>
        private static string ExtractByScript(string raw, string langCode)
        {
            string target = NormalizeLang(langCode);

            var blocks = new List<string>();
            var sb = new StringBuilder();

            string[] lines = raw.Split(["\r\n", "\r", "\n"], StringSplitOptions.None);
            for (int i = 0; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i]))
                {
                    if (sb.Length > 0)
                    {
                        blocks.Add(sb.ToString().TrimEnd());
                        sb.Clear();
                    }
                }
                else
                {
                    sb.AppendLine(lines[i]);
                }
            }
            if (sb.Length > 0) blocks.Add(sb.ToString().TrimEnd());

            if (blocks.Count == 0) return string.Empty;

            // 单块 —— 没什么可挑的，直接返回
            if (blocks.Count == 1) return blocks[0];

            var matched = new List<string>();
            for (int i = 0; i < blocks.Count; i++)
            {
                if (DetectScript(blocks[i]) == target) matched.Add(blocks[i]);
            }

            return matched.Count == 0 ? string.Empty : string.Join("\n\n", matched);
        }

        /// <summary>
        /// 统计一段文本的语言倾向。返回归一化后的短码。
        /// 只在「有明显多数」时才下判断，否则返回 null 表示判不出来。
        /// </summary>
        private static string DetectScript(string text)
        {
            int cjk = 0;      // 汉字
            int kana = 0;     // 日文假名
            int hangul = 0;   // 谚文
            int cyrillic = 0; // 西里尔
            int latin = 0;    // 拉丁字母

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c < 128)
                {
                    if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')) latin++;
                    continue;
                }

                if (c >= 0x4E00 && c <= 0x9FFF) cjk++;
                else if (c >= 0x3040 && c <= 0x30FF) kana++;
                else if (c >= 0xAC00 && c <= 0xD7AF) hangul++;
                else if (c >= 0x0400 && c <= 0x04FF) cyrillic++;
                else if (c >= 0x00C0 && c <= 0x024F) latin++;
            }

            int total = cjk + kana + hangul + cyrillic + latin;
            if (total < 8) return null; // 太短，统计不可信

            // 假名 + 汉字都多 → 日文；只有汉字多 → 中文
            if (kana > 0 && kana * 20 >= total) return "ja";
            if (hangul * 2 > total) return "ko";
            if (cyrillic * 2 > total) return "ru";
            if (cjk * 2 > total) return "zh";
            if (latin * 2 > total) return "en";
            return null;
        }

        /// <summary>
        /// 把游戏的语言文件夹名 / 各种写法归一成短码。
        ///
        /// RimWorld 的 folderName 形如 `ChineseSimplified (Simplified)`、
        /// `English`、`Japanese`，直接比较必然失败，所以统一走前缀匹配。
        /// </summary>
        public static string NormalizeLang(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "en";

            string s = raw.Trim().ToLowerInvariant();

            // 已经是短码
            if (s == "zh" || s == "zht" || s == "zhs" || s == "zh-cn" || s == "zh-tw") return "zh";
            if (s == "en") return "en";
            if (s == "ja") return "ja";
            if (s == "ko") return "ko";
            if (s == "ru") return "ru";
            if (s == "de") return "de";
            if (s == "fr") return "fr";
            if (s == "uk") return "uk";

            // 文件夹名全称
            if (s.StartsWith("chinesesimplified", StringComparison.Ordinal)) return "zh";
            if (s.StartsWith("chinesetraditional", StringComparison.Ordinal)) return "zh";
            if (s.StartsWith("english", StringComparison.Ordinal)) return "en";
            if (s.StartsWith("japanese", StringComparison.Ordinal)) return "ja";
            if (s.StartsWith("korean", StringComparison.Ordinal)) return "ko";
            if (s.StartsWith("russian", StringComparison.Ordinal)) return "ru";
            if (s.StartsWith("german", StringComparison.Ordinal)) return "de";
            if (s.StartsWith("french", StringComparison.Ordinal)) return "fr";
            if (s.StartsWith("ukrainian", StringComparison.Ordinal)) return "uk";

            return "en";
        }
    }
}
