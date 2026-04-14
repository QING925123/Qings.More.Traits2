#nullable enable
using System.Text;
using HarmonyLib;
using RimWorld;
using Verse;

namespace QING_Traits.Patches
{
    [StaticConstructorOnStartup]
    public static class Patch_技能描述补丁
    {
        private static bool HasVSEMod => ModsConfig.IsActive("OskarPotocki.VanillaSkillsExpanded");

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

                Pawn pawn = Traverse.Create(skill).Field("pawn").GetValue<Pawn>();
                if (pawn == null)
                {
                    return null;
                }

                float forgetRateFactor = pawn.GetStatValue(QING_TraitsDefOf.QING_SkillForgetRateFactor, true);

                StringBuilder stringBuilder = new StringBuilder();
                stringBuilder.Append(description);
                stringBuilder.AppendLine();
                stringBuilder.AppendLine();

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
                Log.Error($"[QING_Traits] 技能描述补丁错误: {ex}");
                return null;
            }
        }
    }
}
