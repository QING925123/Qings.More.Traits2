using HarmonyLib;
using RimWorld;
using Verse;
using System.Reflection.Emit;
using System.Collections.Generic;
using System.Linq;
using QING_Traits.Utilities;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 技能遗忘速度补丁
    /// 当VSE（Vanilla Skills Expanded）未加载时，应用自定义的遗忘速度计算
    /// </summary>
    [StaticConstructorOnStartup]
    public static class Patch_技能遗忘速度
    {
        /// <summary>
        /// VSE是否加载（使用统一的模组检测工具）
        /// </summary>
        private static bool HasVSEMod => ModDetectionUtility.IsVSELoaded;

        // 使用 FieldRef 替代 Traverse，性能更好
        private static readonly AccessTools.FieldRef<SkillRecord, Pawn> pawnRef =
            AccessTools.FieldRefAccess<SkillRecord, Pawn>("pawn");

        static Patch_技能遗忘速度()
        {
            // 当VSE未加载时，应用我们的遗忘速度计算
            if (!HasVSEMod)
            {
                Qing_PatchManager.Qing_EventSystem.OnSkillForgetRateCalculated += OnSkillForgetRateCalculated;
            }
        }

        private static float? OnSkillForgetRateCalculated(SkillRecord skillRecord, float forgetRate)
        {
            try
            {
                // 如果VSE已加载，不处理（VSE有自己的遗忘系统）
                if (HasVSEMod || skillRecord == null)
                {
                    return null;
                }

                Pawn pawn = pawnRef(skillRecord);
                if (pawn == null)
                {
                    return null;
                }

                // 检查 QING_SkillForgetRateFactor 是否存在
                if (QING_TraitsDefOf.QING_SkillForgetRateFactor == null)
                {
                    return null;
                }

                float factor = pawn.GetStatValue(QING_TraitsDefOf.QING_SkillForgetRateFactor, true);
                return forgetRate * factor;
            }
            catch (System.Exception ex)
            {
                LogUtil.Error($"[QING_Traits] 技能遗忘速度补丁错误: {ex}");
                return null;
            }
        }
    }
}
