using System;
using System.Collections.Generic;

namespace QING_Traits
{
    /// <summary>
    /// 【公告条目类型】
    ///
    /// 为什么不直接用一个字符串 kind：
    ///   类型决定图标、颜色、默认排序权重，散成字符串比较迟早会写错一个字母
    ///   然后整类公告静默消失（没有编译错误，只有表现异常）。
    ///   枚举让编译器替我们兜住这件事。
    /// </summary>
    internal enum NoticeKind
    {
        /// <summary>版本更新（默认类型）</summary>
        Update = 0,

        /// <summary>热修 / 紧急修复</summary>
        Hotfix = 1,

        /// <summary>玩法引导（第一次玩该看什么）</summary>
        Guide = 2,

        /// <summary>一般消息 / 作者的话</summary>
        News = 3,
    }

    /// <summary>
    /// 【一条公告】
    ///
    /// 数据来源有两处，解析后都归一到这个类型：
    ///   1. `About/Notices/*.md` —— 按条目切分，标题行 + Markdown 正文
    ///   2. `About/Notices/Notices.xml` —— 显式结构化条目（id / kind / titleKey / bodyKey）
    ///
    /// 设计取舍：
    ///   Body 保存的是 **Markdown 原文**，不是解析结果。
    ///   解析（<see cref="MarkdownRenderer.Parse"/>）是昂贵的，只在窗口真正要绘制时
    ///   做一次并缓存在 <see cref="ParsedBody"/> 里；数据模型本身保持轻量，
    ///   这样仓库层可以在游戏启动时就扫描完所有文件而不卡加载。
    /// </summary>
    internal sealed class NoticeEntry
    {
        /// <summary>稳定标识。已读状态以它为键，改名等于「又变成未读」，慎改。</summary>
        public string Id;

        /// <summary>条目类型，影响图标与配色</summary>
        public NoticeKind Kind;

        /// <summary>标题（已按当前语言解析）</summary>
        public string Title;

        /// <summary>正文 Markdown 原文（已按当前语言解析）</summary>
        public string Body;

        /// <summary>版本号，如 "2.7"；无则空串</summary>
        public string Version;

        /// <summary>日期显示文本，如 "2026-12-21"；无则空串</summary>
        public string DateText;

        /// <summary>来源文件名（不含路径），用于同一文件内去重与调试</summary>
        public string SourceFile;

        /// <summary>
        /// 排序权重。数值大的排前面。
        /// 解析时按「文件内出现顺序」递减赋值，保证作者写的顺序就是显示顺序。
        /// </summary>
        public int Order;

        /// <summary>是否未读。由 <see cref="NoticeReadState"/> 在装载后回填。</summary>
        public bool IsUnread;

        /// <summary>
        /// 正文的 Markdown 解析缓存。第一次绘制时填充，之后复用。
        /// 语言切换时必须清空 —— 因为 Body 会随语言重建。
        /// </summary>
        public List<MarkdownLine> ParsedBody;

        /// <summary>
        /// 解析正文为 Markdown 行（带缓存）。
        /// 空正文返回空列表而不是 null，让调用方不用到处判空。
        /// </summary>
        public List<MarkdownLine> GetParsedBody()
        {
            if (ParsedBody == null)
            {
                ParsedBody = string.IsNullOrEmpty(Body)
                    ? new List<MarkdownLine>()
                    : MarkdownRenderer.Parse(Body);
            }
            return ParsedBody;
        }

        /// <summary>清空解析缓存（语言切换、正文重建后调用）</summary>
        public void InvalidateParsedBody()
        {
            ParsedBody = null;
        }

        /// <summary>
        /// 类型对应的翻译键后缀，用于取「更新 / 热修 / 引导 / 消息」这类角标文字。
        /// </summary>
        public string KindLabelKey => Kind switch
        {
            NoticeKind.Hotfix => "QING_Notice_Kind_Hotfix",
            NoticeKind.Guide => "QING_Notice_Kind_Guide",
            NoticeKind.News => "QING_Notice_Kind_News",
            _ => "QING_Notice_Kind_Update",
        };

        /// <summary>类型角标颜色，与 <see cref="QingTheme"/> 的语义色对齐</summary>
        public UnityEngine.Color KindColor => Kind switch
        {
            NoticeKind.Hotfix => QingTheme.Danger,
            NoticeKind.Guide => QingTheme.Success,
            NoticeKind.News => QingTheme.AccentAmber,
            _ => QingTheme.AccentCyan,
        };
    }
}
