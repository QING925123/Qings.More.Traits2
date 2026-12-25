using HarmonyLib;
using RimWorld;
using Verse;
using System;
using System.Collections.Generic;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 特性健康状态免疫补丁
    /// 拦截健康状态的添加，检查角色是否有免疫该健康状态的特性
    /// 参考灵体捕手的实现方式
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class Patch_TraitHediffImmunity
    {
        static Patch_TraitHediffImmunity()
        {
            Qing_PatchManager.Qing_EventSystem.OnHediffAdding += OnHediffAdding;
        }

        private static bool? OnHediffAdding(Pawn pawn, Hediff hediff, BodyPartRecord part, DamageInfo? dinfo)
        {
            try
            {
                if (hediff == null || pawn == null)
                {
                    return null;
                }

                if (pawn.story == null || pawn.story.traits == null)
                {
                    return null;
                }

                foreach (var trait in pawn.story.traits.allTraits)
                {
                    if (trait == null || trait.Suppressed || trait.def == null)
                    {
                        continue;
                    }

                    var immunityExtension = trait.def.GetModExtension<TraitHediffImmunityExtension>();
                    if (immunityExtension != null && immunityExtension.IsImmuneTo(hediff.def))
                    {
                        if (immunityExtension.showImmunityNotification)
                        {
                            ShowImmunityNotification(pawn, hediff.def, immunityExtension);
                        }

                        return false;
                    }
                }

                return null;
            }
            catch (Exception ex)
            {
                LogUtil.Error($"特性健康状态免疫补丁错误: {ex}");
                return null;
            }
        }

        private static void ShowImmunityNotification(Pawn pawn, HediffDef hediffDef, TraitHediffImmunityExtension extension)
        {
            if (pawn == null || hediffDef == null)
            {
                return;
            }

            string message;
            if (!string.IsNullOrEmpty(extension.customImmunityMessageText))
            {
                message = extension.customImmunityMessageText.Replace("{PAWN}", pawn.Name.ToString());
            }
            else if (!string.IsNullOrEmpty(extension.customImmunityMessage))
            {
                message = extension.customImmunityMessage.Translate().Replace("{PAWN}", pawn.Name.ToString());
            }
            else
            {
                message = string.Format("QING_TraitHediffImmunity_ImmuneMessage".Translate(), pawn.Name, hediffDef.label);
            }

            Messages.Message(message, pawn, MessageTypeDefOf.PositiveEvent, true);
        }
    }
}
