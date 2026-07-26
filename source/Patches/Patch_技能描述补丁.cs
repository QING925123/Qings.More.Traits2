#nullable enable
using System.Text;
using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.Utilities;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 技能描述补丁
    /// 在技能描述中显示遗忘速度相关信息
    /// </summary>
    [StaticConstructorOnStartup]
    public static class Patch_技能描述补丁
    {
        /// <summary>
        /// VSE是否加载（使用统一的模组检测工具）
        /// </summary>
        private static bool HasVSEMod => ModDetectionUtility.IsVSELoaded;

        // 使用 FieldRef 替代 Traverse，性能更好
        private static readonly AccessTools.FieldRef<SkillRecord, Pawn> pawnRef =
            AccessTools.FieldRefAccess<SkillRecord, Pawn>("pawn");

        static Patch_技能描述补丁()
        {
            Qing_PatchManager.Qing_EventSystem.OnSkillDescriptionBuilding += OnSkillDescriptionBuilding;
        }

        private static string? OnSkillDescriptionBuilding(SkillRecord skill, string description)
        {
            try
            {
                if (Qing_Mod.Settings == null || !Qing_Mod.Settings.ShowSkillForgetRate)
                {
                    return null;
                }

                Pawn pawn = pawnRef(skill);
                if (pawn == null)
                {
                    return null;
                }

                float forgetRateFactor = pawn.GetStatValue(QING_TraitsDefOf.QING_SkillForgetRateFactor, true);

                StringBuilder stringBuilder = new();
                stringBuilder.Append(description);
                stringBuilder.AppendLine();
                stringBuilder.AppendLine();

                // 根据VSE是否加载显示不同的文本
                if (HasVSEMod)
                {
                    stringBuilder.AppendLine("QING_ForgetRate_VSE".Translate().AsTipTitle() + ": " + forgetRateFactor.ToStringPercent());
                }
                else
                {
                    stringBuilder.AppendLine("QING_ForgetRate".Translate().AsTipTitle() + ": " + forgetRateFactor.ToStringPercent());
                }

                stringBuilder.AppendLine("  - " + "QING_BaseValue".Translate() + ": 100%");
                stringBuilder.AppendLine("  - " + "QING_TraitEffect".Translate() + ": " + (forgetRateFactor - 1f).ToStringPercent());

                if (forgetRateFactor > 1f)
                {
                    stringBuilder.AppendLine("  - " + "QING_Effect_Faster".Translate());
                }
                else if (forgetRateFactor < 1f)
                {
                    stringBuilder.AppendLine("  - " + "QING_Effect_Slower".Translate());
                }
                else
                {
                    stringBuilder.AppendLine("  - " + "QING_Effect_Normal".Translate());
                }

                return stringBuilder.ToString();
            }
            catch (System.Exception ex)
            {
                LogUtil.Error($"[QING_Traits] 技能描述补丁错误: {ex}");
                return null;
            }
        }
    }
}
