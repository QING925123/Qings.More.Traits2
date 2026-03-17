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
    [HarmonyPatch(typeof(Pawn_HealthTracker), "AddHediff", [
        typeof(Hediff), typeof(BodyPartRecord), typeof(DamageInfo?), typeof(DamageWorker.DamageResult)
    ])]
    public static class Patch_TraitHediffImmunity
    {
        /// <summary>
        /// 前置补丁，用于检查角色是否免疫指定的健康状态
        /// </summary>
        /// <param name="__instance">Pawn_HealthTracker实例</param>
        /// <param name="hediff">要添加的健康状态</param>
        /// <param name="part">身体部位</param>
        /// <param name="dinfo">伤害信息</param>
        /// <param name="result">伤害结果</param>
        /// <returns>是否继续执行原始逻辑</returns>
        [HarmonyPrefix]
        public static bool Prefix(Pawn_HealthTracker __instance, Hediff hediff, BodyPartRecord part, DamageInfo? dinfo, DamageWorker.DamageResult result)
        {
            // 使用丢弃符号标记未使用的参数
            _ = part;
            _ = dinfo;
            _ = result;

            // 检查参数是否有效
            if (hediff == null || __instance == null)
            {
                return true; // 继续执行原始逻辑
            }

            // 获取Pawn对象（使用Traverse工具）
            Pawn pawn = Traverse.Create(__instance).Field("pawn").GetValue<Pawn>();
            
            if (pawn == null || pawn.story == null || pawn.story.traits == null)
            {
                return true; // 继续执行原始逻辑
            }

            // 检查角色的所有特性是否有免疫该健康状态的扩展
            foreach (var trait in pawn.story.traits.allTraits)
            {
                if (trait == null || trait.def == null)
                {
                    continue;
                }

                // 获取特性的健康状态免疫扩展
                var immunityExtension = trait.def.GetModExtension<TraitHediffImmunityExtension>();
                if (immunityExtension != null && immunityExtension.IsImmuneTo(hediff.def))
                {
                    // 显示免疫通知
                    if (immunityExtension.showImmunityNotification)
                    {
                        ShowImmunityNotification(pawn, hediff.def, immunityExtension);
                    }

                    // 阻止添加健康状态
                    return false;
                }
            }

            // 如果没有免疫特性，继续执行原始逻辑
            return true;
        }

        /// <summary>
        /// 显示免疫通知
        /// </summary>
        /// <param name="pawn">免疫的角色</param>
        /// <param name="hediffDef">被免疫的健康状态</param>
        /// <param name="extension">免疫扩展</param>
        private static void ShowImmunityNotification(Pawn pawn, HediffDef hediffDef, TraitHediffImmunityExtension extension)
        {
            if (pawn == null || hediffDef == null)
            {
                return;
            }

            string message;
            if (!string.IsNullOrEmpty(extension.customImmunityMessageText))
            {
                // 优先使用直接文本消息，支持 {PAWN} 占位符
                message = extension.customImmunityMessageText.Replace("{PAWN}", pawn.Name.ToString());
            }
            else if (!string.IsNullOrEmpty(extension.customImmunityMessage))
            {
                // 使用翻译key的自定义消息，支持 {PAWN} 占位符
                message = extension.customImmunityMessage.Translate().Replace("{PAWN}", pawn.Name.ToString());
            }
            else
            {
                // 使用默认消息格式 {0}免疫了{1}
                message = string.Format("QING_TraitHediffImmunity_ImmuneMessage".Translate(), pawn.Name, hediffDef.label);
            }

            Messages.Message(message, pawn, MessageTypeDefOf.PositiveEvent, true);
        }
    }
}
