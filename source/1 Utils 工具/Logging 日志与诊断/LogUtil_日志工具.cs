using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 统一日志工具类
    /// - Message 级别：受 ShowDebugLog 开关控制，用于调试信息
    /// - Warning / Error / ErrorOnce 级别：始终输出，用于警告和错误
    /// </summary>
    public static class LogUtil
    {
        // 日志前缀：日志是给所有玩家（含英文玩家）与作者排查用的，
        // 因此统一改成英文 mod 名，避免非中文玩家在 Player.log 里看到中文前缀
        private const string Prefix = "[Qing's More Traits]";

        // ================ Message（受调试开关控制） ================

        /// <summary>
        /// 输出调试日志（受 ShowDebugLog 开关控制）
        /// </summary>
        public static void Message(string text)
        {
            if (Qing_Mod.Settings != null && Qing_Mod.Settings.ShowDebugLog)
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
            if (Qing_Mod.Settings != null && Qing_Mod.Settings.ShowDebugLog)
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