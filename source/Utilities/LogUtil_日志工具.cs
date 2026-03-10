using Verse;

namespace QING_Traits
{
    public static class LogUtil
    {
        private const string Prefix = "[青的更多特性]";

        public static void Message(string text)
        {
            if (Qing_Mod.Settings != null && Qing_Mod.Settings.ShowDebugLog)
            {
                Log.Message($"{Prefix} {text}");
            }
        }

        public static void Warning(string text)
        {
            Log.Warning($"{Prefix} {text}");
        }

        public static void Error(string text)
        {
            Log.Error($"{Prefix} {text}");
        }

        public static void ErrorOnce(string text, int key)
        {
            Log.ErrorOnce($"{Prefix} {text}", key);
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