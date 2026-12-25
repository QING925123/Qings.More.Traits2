using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 统一日志工具类
    /// - Message 级别：受 ShowDebugLog 开关控制，用于调试信息
    /// - Warning / Error / ErrorOnce 级别：始终输出，用于警告和错误
    /// </summary>
    internal static class LogUtil
    {
        // 日志前缀：日志是给所有玩家（含英文玩家）与作者排查用的，
        // 因此统一改成英文 mod 名，避免非中文玩家在 Player.log 里看到中文前缀
        private const string Prefix = "[Qing's More Traits]";

        // ================ 启动报告排版符号 ================
        //
        // 为什么只能用「字符 + 缩进」而不是富文本颜色：
        //   1.7 的 Debug log 窗口（LudeonTK.EditWindow_Log.DoMessagesListing）用
        //   DevGUI.Label → GUI.Label(rect, label, Text.CurFontStyle) 渲染，不走
        //   Widgets.Label，因此**不解析 <color> 富文本**；
        //   行高又被 Math.Min(Text.TinyFontSupported ? 30f : Text.LineHeight, ...)
        //   封顶，多行文本会被裁掉。
        //   → 结论：美化只能靠字符与缩进，且必须一条日志一行。
        //
        // 颜色仍由原版 LogMessageType 决定（Message 白 / Warning 黄 / Error 红），
        // 所以 Info 级日志里不要指望用颜色做区分。
        //
        // 【符号取舍：为什么正常条目不打勾】
        //   实测 1.7 的日志窗口里 "√"(U+221A) 会被渲染成小写 "v"——字体缺该字形，
        //   FreeType 回退到了错误的 glyph。同类风险还有 "×"(U+00D7) 与制表符 "─│├"。
        //   因此这里改成「正常行为空白占位、只有异常行才打标记」：
        //     · 左边缘天然对齐，不需要任何可能缺字的符号；
        //     · 视觉上异常行会自己"跳"出来，比满屏对勾更容易扫。
        //   "◆"(U+25C6) 与 "◇"(U+25C7) 已实测可正常显示，用于区块与明细标题。
        private const string MarkSection = "◆";
        private const string MarkDetail = "◇";
        private const string MarkHint = "!";
        private const string MarkFail = "x";
        private const string MarkNone = "  ";   // 正常条目的标记列占位：两格空白
        private const string IndentBody = "  ";
        private const string IndentDetail = "     "; // 5 空格：与「2 缩进 + 2 标记 + 1 空格」的正文列对齐
        private const string Separator = " · ";
        private const int LabelWidth = 6; // 标签列宽度，按显示宽度计（中日韩字符占 2）

        // ================ Report（不受调试开关控制，用于启动自检） ================

        /// <summary>
        /// 输出必让玩家与作者看到的常规报告（**不受 ShowDebugLog 开关控制**）
        /// 仅用于启动自检这几行，常规调试信息请继续用 Message。
        /// </summary>
        public static void Report(string text)
        {
            Log.Message($"{Prefix} {text}");
        }

        /// <summary> 区块标题：输出形如「◆ 青的更多特性 2 · 启动自检」 </summary>
        public static void Section(string title)
        {
            Report($"{MarkSection} {title}");
        }

        /// <summary> 区块内的正常条目：标记列留空，只有异常行才打标记 </summary>
        public static void Item(string label, string body)
        {
            Item(MarkNone, label, body);
        }

        /// <summary> 区块内条目（自定义标记），输出形如「  ! 待补     1 个补丁类…」 </summary>
        /// <param name="mark">行首标记，固定 2 个字符宽：MarkNone / MarkHint / MarkFail</param>
        /// <param name="label">标签列，自动补齐到 LabelWidth 显示宽度</param>
        /// <param name="body">正文列</param>
        public static void Item(string mark, string label, string body)
        {
            Report($"{IndentBody}{mark} {PadLabel(label)}{body}");
        }

        /// <summary> 提示条目（存在异常但不影响运行），打 ! 标记 </summary>
        public static void Hint(string label, string body)
        {
            Item(MarkHint, label, body);
        }

        /// <summary> 失败条目，打 x 标记 </summary>
        public static void Fail(string label, string body)
        {
            Item(MarkFail, label, body);
        }

        // ================ Detail（受调试开关控制，用于展开明细） ================

        /// <summary> 明细区块标题：输出形如「◇ 明细 · 补丁模块 14 个」（受 ShowDebugLog 控制） </summary>
        public static void Detail(string title)
        {
            Message($"{MarkDetail} 明细 · {title}");
        }

        /// <summary> 明细条目，五个空格缩进，与条目正文列对齐（受 ShowDebugLog 控制） </summary>
        public static void DetailItem(string text)
        {
            Message($"{IndentDetail}{text}");
        }

        // ================ 延迟明细（静态构造期收集，报告末尾统一输出） ================
        //
        // 为什么需要它：补丁类自己的静态构造函数在时间段上完全不可控——可能早于
        // PatchRegistry 的报告、也可能晚于。若它们直接调 Detail/DetailItem，
        // 就会出现「明细标题孤零零地夹在别人家的日志中间」这种破排版。
        // 所以静态构造期只把内容塞进缓冲区，等报告真正输出的那一刻按组统一 flush。

        /// <summary> 待输出的明细，按加入顺序保留分组顺序（不用 Dictionary，Dictionary 无序） </summary>
        private static readonly List<(string group, List<string> items)> deferredDetails = [];

        /// <summary> 静态构造期登记的延迟明细（不立即输出，等 FlushDeferredDetails） </summary>
        /// <param name="group">分组标题，同名的条目会合并到同一个明细区块</param>
        /// <param name="text">条目正文</param>
        public static void DeferDetail(string group, string text)
        {
            if (string.IsNullOrEmpty(group) || string.IsNullOrEmpty(text)) return;

            for (int i = 0; i < deferredDetails.Count; i++)
            {
                if (deferredDetails[i].group == group)
                {
                    deferredDetails[i].items.Add(text);
                    return;
                }
            }

            List<string> items = [text];
            deferredDetails.Add((group, items));
        }

        /// <summary> 把延迟明细按组输出（受 ShowDebugLog 控制），输出后清空缓冲区 </summary>
        public static void FlushDeferredDetails()
        {
            for (int i = 0; i < deferredDetails.Count; i++)
            {
                (string group, List<string> items) = deferredDetails[i];
                Detail($"{group}（{items.Count}）");
                for (int j = 0; j < items.Count; j++)
                {
                    DetailItem(items[j]);
                }
            }

            deferredDetails.Clear();
        }

        /// <summary>
        /// 把名称列表折成一行（明细里几十个模块名不再各占一行）
        /// </summary>
        public static string Join(IEnumerable<string> items, string separator = Separator)
        {
            if (items == null) return "";
            return string.Join(separator, items);
        }

        /// <summary>
        /// 按「显示宽度」补齐标签列：中日韩字符按 2 计，ASCII 按 1 计，
        /// 保证中文标签与英文标签在同一列对齐。至少补 1 个空格做分隔。
        /// </summary>
        private static string PadLabel(string label)
        {
            if (string.IsNullOrEmpty(label)) return new string(' ', LabelWidth + 1);

            int width = 0;
            for (int i = 0; i < label.Length; i++)
            {
                width += label[i] < 0x2E80 ? 1 : 2;
            }

            int pad = LabelWidth - width;
            if (pad < 1) pad = 1;
            return label + new string(' ', pad);
        }

        // ================ Message（受调试开关控制） ================

        private static Func<bool>? debugEnabledProvider;
        internal static bool IsDebugEnabled => debugEnabledProvider?.Invoke() == true;

        /// <summary>
        /// 由模组入口在加载设置后绑定一次。绑定前关闭调试输出，之后每次读取当前开关。
        /// </summary>
        internal static void BindDebugEnabledProvider(Func<bool> provider)
        {
            ArgumentNullException.ThrowIfNull(provider);
            debugEnabledProvider ??= provider;
        }

        /// <summary>
        /// 输出调试日志（受 ShowDebugLog 开关控制）
        /// </summary>
        public static void Message(string text)
        {
            if (IsDebugEnabled)
            {
                Log.Message($"{Prefix} {text}");
            }
        }

        /// <summary>
        /// 输出带模块名的调试日志（受 ShowDebugLog 开关控制）
        /// </summary>
        /// <param name="moduleName">模块名，用于定位日志来源</param>
        /// <param name="text">日志内容</param>
        public static void Message(string moduleName, string text)
        {
            if (IsDebugEnabled)
            {
                Log.Message($"{Prefix} [{moduleName}] {text}");
            }
        }

        // ================ Warning（始终输出） ================

        /// <summary>
        /// 输出警告日志（始终输出）
        /// </summary>
        public static void Warning(string text)
        {
            Log.Warning($"{Prefix} {text}");
        }

        /// <summary>
        /// 输出带模块名的警告日志（始终输出）
        /// </summary>
        public static void Warning(string moduleName, string text)
        {
            Log.Warning($"{Prefix} [{moduleName}] {text}");
        }

        // ================ Error（始终输出） ================

        /// <summary>
        /// 输出错误日志（始终输出）
        /// </summary>
        public static void Error(string text)
        {
            Log.Error($"{Prefix} {text}");
        }

        /// <summary>
        /// 输出一次性警告日志（始终输出，相同 key 只输出一次）
        ///
        /// 存在的理由：原版 <c>Verse.Log.WarningOnce</c> 不带 Mod 前缀，各补丁于是各自在消息里
        /// 手写 <c>[QING_Traits]</c>，结果同一份日志里出现两种前缀写法。转发到此即可统一。
        /// </summary>
        /// <param name="text">日志正文（不要再手写前缀）。</param>
        /// <param name="key">去重 key，沿用调用处原有的整数常量即可。</param>
        public static void WarningOnce(string text, int key)
        {
            Log.WarningOnce($"{Prefix} {text}", key);
        }

        /// <summary>
        /// 输出带模块名的错误日志（始终输出）
        /// </summary>
        public static void Error(string moduleName, string text)
        {
            Log.Error($"{Prefix} [{moduleName}] {text}");
        }

        // ================ ErrorOnce（始终输出） ================

        /// <summary>
        /// 输出一次性错误日志（始终输出，相同 key 只输出一次）
        /// </summary>
        public static void ErrorOnce(string text, int key)
        {
            Log.ErrorOnce($"{Prefix} {text}", key);
        }

        /// <summary>
        /// 输出带模块名的一次性错误日志（始终输出，相同 key 只输出一次）
        /// </summary>
        public static void ErrorOnce(string moduleName, string text, int key)
        {
            Log.ErrorOnce($"{Prefix} [{moduleName}] {text}", key);
        }

        /// <summary>
        /// 输出一次性异常日志（key 自动由「调用文件 + 行号」生成）
        ///
        /// 专供 catch 块使用：既不给静默吞异常留口子，又不会因为异常发生在每 tick 的热路径上
        /// 而把 Player.log 刷爆（同一个调用点只记录第一次）。
        ///
        /// 用法：<c>catch (Exception ex) { LogUtil.ErrorOnce(ex); }</c>
        ///
        /// 为什么 key 用文件+行号而不是手写常量：手写 key 会在复制粘贴时撞号
        /// （撞号 = 后来那处永远不刷日志），而调用点本身天然唯一。<c>string.GetHashCode()</c>
        /// 在 1.7 已通过 <c>WaylithClr.MonoStringHashCode</c> 对齐 Mono 行为，进程内稳定。
        /// </summary>
        /// <param name="ex">被捕获的异常。</param>
        /// <param name="context">可选：补一句「当时在做什么」，方便事后定位。</param>
        /// <param name="file">编译器自动填充，不需要手写。</param>
        /// <param name="line">编译器自动填充，不需要手写。</param>
        public static void ErrorOnce(
            Exception ex,
            string context = null,
            [CallerFilePath] string file = "",
            [CallerLineNumber] int line = 0)
        {
            string where = System.IO.Path.GetFileName(file);
            int key = unchecked((where + ":" + line).GetHashCode());
            string scene = string.IsNullOrEmpty(context) ? "" : $"（{context}）";
            ErrorOnce($"{where}:{line} 捕获到异常{scene}，已按保守策略继续，但请上报给作者：{ex}", key);
        }

        /// <summary>
        /// 统一格式化特性描述中的占位符（参考 Mod 设置界面的全量替换逻辑）
        /// </summary>
        public static string FormatDescription(string input)
        {
            if (string.IsNullOrEmpty(input)) return "";

            string name = "QING_Placeholder_PawnNameDef".Translate();
            string pronoun = "QING_Placeholder_PawnPronoun".Translate();
            string possessive = "QING_Placeholder_PawnPossessive".Translate();
            string objective = "QING_Placeholder_PawnObjective".Translate();

            return input.Replace("{PAWN_nameDef}", name)
                        .Replace("{PAWN_pronoun}", pronoun)
                        .Replace("{PAWN_possessive}", possessive)
                        .Replace("{PAWN_objective}", objective)
                        .Replace("[PAWN_nameDef]", name)
                        .Replace("[PAWN_pronoun]", pronoun)
                        .Replace("[PAWN_possessive]", possessive)
                        .Replace("[PAWN_objective]", objective)
                        // 补充一些常见的简写形式
                        .Replace("{PAWN_labelShort}", name)
                        .Replace("[PAWN_labelShort]", name)
                        .Replace("{pawn}", name)
                        .Replace("[pawn]", name)
                        .Replace("{PAWN}", name)
                        .Replace("[PAWN]", name);
        }
    }
}